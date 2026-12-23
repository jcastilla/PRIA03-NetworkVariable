using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(PlayerInput))]
[RequireComponent(typeof(CharacterMotorCC))]
public sealed class NetPredictedController : NetworkBehaviour
{
    // =================================================================================================
    //  NET DATA
    // =================================================================================================

    private struct InputCmd : INetworkSerializable
    {
        public ushort Seq;
        public Vector2 Move;
        public bool Jump;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Seq);
            serializer.SerializeValue(ref Move);
            serializer.SerializeValue(ref Jump);
        }
    }

    private struct Snapshot : INetworkSerializable
    {
        public ushort AckSeq;
        public Vector3 Pos;
        public float VelY;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref AckSeq);
            serializer.SerializeValue(ref Pos);
            serializer.SerializeValue(ref VelY);
        }
    }

    // =================================================================================================
    //  INSPECTOR SETTINGS
    // =================================================================================================

    [Header("Net")]
    [Tooltip("Snapshots por segundo (server -> todos). 20-30 recomendado.")]
    [SerializeField] private int snapshotRate = 30;

    [Header("Owner Reconcile")]
    [Tooltip("Error de posición permitido (m). Si tiembla, súbelo. 0.12-0.25 típico.")]
    [SerializeField] private float reconcilePosError = 0.16f;

    [Tooltip("Tamaño del buffer circular (ticks). 256-1024 típico.")]
    [SerializeField] private int bufferSize = 512;

    [Tooltip("Máximo de ticks a re-simular en reconcile (evita replays gigantes).")]
    [SerializeField] private int maxReplay = 120;

    [Header("Proxy Interpolation")]
    [Tooltip("Tiempo hacia atrás (seg) para interpolación de proxies. Más suave pero más delay.")]
    [SerializeField] private float interpBackTime = 0.12f;

    [Tooltip("Si el proxy está muy lejos del target (m), hace snap.")]
    [SerializeField] private float proxySnapDistance = 2.0f;

    [Tooltip("Factor de suavizado al acercarse al target (0..1).")]
    [Range(0f, 1f)]
    [SerializeField] private float proxyLerp = 0.40f;

    // =================================================================================================
    //  COMPONENTS
    // =================================================================================================

    private CharacterMotorCC _motor;
    private PlayerInput _pi;

    // =================================================================================================
    //  TICK
    // =================================================================================================

    private int _tickRate;
    private float _tickDt;
    private int _ticksPerSnapshot;

    // =================================================================================================
    //  OWNER INPUT CACHE
    // =================================================================================================

    private Vector2 _moveInput;
    private bool _jumpPressed;

    // =================================================================================================
    //  OWNER BUFFERS
    // =================================================================================================

    private ushort _nextSeq;
    private InputCmd[] _cmdBuf;
    private Vector3[] _predPosBuf;
    private float[] _predVelYBuf;

    // =================================================================================================
    //  SERVER ORDERED INPUT
    // =================================================================================================

    private InputCmd[] _srvCmdBuf;
    private bool[] _srvHasCmd;

    private bool _srvSeqInit;
    private ushort _srvNextSeq;
    private ushort _srvAckSeq;
    private int _serverTick;

    // =================================================================================================
    //  PROXY BUFFER
    // =================================================================================================

    private struct TimedState
    {
        public double ServerTime;
        public Vector3 Pos;
    }

    private const int PROXY_BUF = 32;
    private readonly TimedState[] _proxy = new TimedState[PROXY_BUF];
    private int _proxyCount;

    // =================================================================================================
    //  UNITY
    // =================================================================================================

    private void Awake()
    {
        _motor = GetComponent<CharacterMotorCC>();
        _pi = GetComponent<PlayerInput>();
    }

    public override void OnNetworkSpawn()
    {
        // TickRate desde Netcode
        _tickRate = (int)NetworkManager.NetworkConfig.TickRate;
        if (_tickRate <= 0) _tickRate = 60;
        _tickDt = 1f / _tickRate;

        // Snapshots
        snapshotRate = Mathf.Clamp(snapshotRate, 1, _tickRate);
        _ticksPerSnapshot = Mathf.Max(1, _tickRate / snapshotRate);

        // Buffers
        bufferSize = Mathf.Clamp(bufferSize, 128, 8192);
        _cmdBuf = new InputCmd[bufferSize];
        _predPosBuf = new Vector3[bufferSize];
        _predVelYBuf = new float[bufferSize];

        _srvCmdBuf = new InputCmd[bufferSize];
        _srvHasCmd = new bool[bufferSize];

        _srvSeqInit = false;
        _srvAckSeq = 0;
        _proxyCount = 0;

        // Proxies no deben leer input local
        if (!IsOwner && _pi != null)
            _pi.enabled = false;

        // Spawn autoritativo
        if (IsServer)
        {
            Vector3 spawnPos = _motor.ChooseSpawnPosition(OwnerClientId);
            _motor.Teleport(spawnPos);

            BroadcastSnapshotClientRpc(new Snapshot
            {
                AckSeq = _srvAckSeq,
                Pos = _motor.Position,
                VelY = _motor.VelocityY
            });
        }

        NetworkManager.NetworkTickSystem.Tick += OnNetworkTick;
    }

    public override void OnNetworkDespawn()
    {
        if (NetworkManager != null && NetworkManager.NetworkTickSystem != null)
            NetworkManager.NetworkTickSystem.Tick -= OnNetworkTick;
    }

    private void Update()
    {
        if (!IsSpawned) return;

        // Solo proxies puros interpolan
        if (IsClient && !IsServer && !IsOwner)
            ProxyInterpolate();
    }

    // =================================================================================================
    //  INPUT CALLBACKS (se quedan aquí para que “Network” sea el que decide qué mandar)
    // =================================================================================================

    public void OnMove(InputValue value)
    {
        _moveInput = value.Get<Vector2>();
    }

    public void OnJump(InputValue value)
    {
        if (value.isPressed) _jumpPressed = true;
    }

    // =================================================================================================
    //  TICK FLOW
    // =================================================================================================

    private void OnNetworkTick()
    {
        if (!IsSpawned) return;

        // 1) Owner predice + envía cmd
        if (IsOwner)
        {
            OwnerPredictOneTick();

            int seqToSend = (int)_nextSeq - 1;
            if (seqToSend >= 0)
            {
                int idx = ModSeq(seqToSend, bufferSize);
                SendInputServerRpc(_cmdBuf[idx]);
            }
        }

        // 2) Server simula (si no es owner/host)
        if (IsServer)
        {
            if (!IsOwner)
                ServerSimulateOneTick();

            _serverTick++;

            // 3) Snapshot
            if ((_serverTick % _ticksPerSnapshot) == 0)
            {
                BroadcastSnapshotClientRpc(new Snapshot
                {
                    AckSeq = _srvAckSeq,
                    Pos = _motor.Position,
                    VelY = _motor.VelocityY
                });
            }
        }
    }

    // =================================================================================================
    //  OWNER PREDICTION
    // =================================================================================================

    private void OwnerPredictOneTick()
    {
        bool jump = _jumpPressed;
        _jumpPressed = false;

        ushort seq = _nextSeq;
        int idx = ModSeq(seq, bufferSize);

        _cmdBuf[idx] = new InputCmd { Seq = seq, Move = _moveInput, Jump = jump };

        _motor.SimulateTick(_moveInput, jump, _tickDt);

        _predPosBuf[idx] = _motor.Position;
        _predVelYBuf[idx] = _motor.VelocityY;

        _nextSeq++;
    }

    // =================================================================================================
    //  SERVER RECEIVE + ORDERED SIM
    // =================================================================================================

    [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable)]
    private void SendInputServerRpc(InputCmd cmd)
    {
        if (!_srvSeqInit)
        {
            _srvSeqInit = true;
            _srvNextSeq = cmd.Seq;
            _srvAckSeq = (ushort)(_srvNextSeq - 1);
        }

        int idx = ModSeq(cmd.Seq, bufferSize);
        _srvCmdBuf[idx] = cmd;
        _srvHasCmd[idx] = true;
    }

    private void ServerSimulateOneTick()
    {
        if (!_srvSeqInit)
            return;

        ushort seq = _srvNextSeq;
        int idx = ModSeq(seq, bufferSize);

        Vector2 move = Vector2.zero;
        bool jump = false;

        if (_srvHasCmd[idx] && _srvCmdBuf[idx].Seq == seq)
        {
            move = _srvCmdBuf[idx].Move;
            jump = _srvCmdBuf[idx].Jump;
            _srvHasCmd[idx] = false;
        }
        else
        {
            move = Vector2.zero;
            jump = false;
        }

        _motor.SimulateTick(move, jump, _tickDt);

        _srvAckSeq = seq;
        _srvNextSeq++;
    }

    // =================================================================================================
    //  SNAPSHOT
    // =================================================================================================

    [Rpc(SendTo.ClientsAndHost, Delivery = RpcDelivery.Unreliable)]
    private void BroadcastSnapshotClientRpc(Snapshot snap)
    {
        // Owner reconcile
        if (IsOwner)
        {
            OwnerReconcile(snap);
            return;
        }

        // Host: no interpola
        if (IsServer)
            return;

        PushProxySnapshot(snap);
    }

    private void OwnerReconcile(Snapshot snap)
    {
        int newest = (int)_nextSeq - 1;
        int ack = snap.AckSeq;

        int oldest = (int)_nextSeq - bufferSize;
        if (ack < oldest || ack > newest)
            return;

        int ackIdx = ModSeq(ack, bufferSize);
        Vector3 predictedAtAck = _predPosBuf[ackIdx];

        float err = Vector3.Distance(predictedAtAck, snap.Pos);
        if (err <= reconcilePosError)
            return;

        // Rewind
        _motor.Teleport(snap.Pos);
        _motor.VelocityY = snap.VelY;

        // Replay
        int from = ack + 1;
        int to = newest;

        if (to - from > maxReplay)
            from = to - maxReplay;

        for (int s = from; s <= to; s++)
        {
            int idx = ModSeq(s, bufferSize);
            _motor.SimulateTick(_cmdBuf[idx].Move, _cmdBuf[idx].Jump, _tickDt);

            _predPosBuf[idx] = _motor.Position;
            _predVelYBuf[idx] = _motor.VelocityY;
        }
    }

    // =================================================================================================
    //  PROXY INTERP
    // =================================================================================================

    private void PushProxySnapshot(Snapshot snap)
    {
        double t = NetworkManager.ServerTime.Time;

        if (_proxyCount < PROXY_BUF)
        {
            _proxy[_proxyCount++] = new TimedState { ServerTime = t, Pos = snap.Pos };
        }
        else
        {
            for (int i = 1; i < PROXY_BUF; i++)
                _proxy[i - 1] = _proxy[i];

            _proxy[PROXY_BUF - 1] = new TimedState { ServerTime = t, Pos = snap.Pos };
        }
    }

    private void ProxyInterpolate()
    {
        if (_proxyCount <= 0) return;

        double renderTime = NetworkManager.ServerTime.Time - interpBackTime;

        if (_proxyCount == 1)
        {
            transform.position = _proxy[0].Pos;
            return;
        }

        TimedState a = _proxy[0];
        TimedState b = _proxy[_proxyCount - 1];

        for (int i = 0; i < _proxyCount - 1; i++)
        {
            var s0 = _proxy[i];
            var s1 = _proxy[i + 1];
            if (s0.ServerTime <= renderTime && s1.ServerTime >= renderTime)
            {
                a = s0; b = s1;
                break;
            }
        }

        double span = (b.ServerTime - a.ServerTime);
        float alpha = span > 0.00001 ? (float)((renderTime - a.ServerTime) / span) : 1f;
        alpha = Mathf.Clamp01(alpha);

        Vector3 target = Vector3.Lerp(a.Pos, b.Pos, alpha);

        if ((transform.position - target).sqrMagnitude > proxySnapDistance * proxySnapDistance)
            transform.position = target;
        else
            transform.position = Vector3.Lerp(transform.position, target, proxyLerp);
    }

    // =================================================================================================
    //  UTILS
    // =================================================================================================

    private static int ModSeq(int seq, int size)
    {
        int r = seq % size;
        return r < 0 ? r + size : r;
    }
}