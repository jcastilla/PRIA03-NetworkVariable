using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerInput))]
public sealed class CharacterMotorCC : MonoBehaviour
{
    [Header("Spawn")]
    [Tooltip("Transform cuyos hijos se usarán como puntos de spawn aleatorios.")]
    [SerializeField] private Transform spawnRoot;

    [Tooltip("Si no hay spawnPoints, este offset se aplica al spawn por defecto (para evitar colisión con suelo).")]
    [SerializeField] private Vector3 fallbackSpawnOffset = new Vector3(0f, 0.25f, 0f);

    [Header("Movement (Horizontal)")]
    [Tooltip("Velocidad de desplazamiento en el plano XZ (unidades/seg).")]
    [SerializeField] private float speed = 6.0f;

    [Tooltip("Zona muerta del stick/teclas. Por debajo se considera 0.")]
    [SerializeField] private float deadZone = 0.12f;

    [Header("Movement (Vertical)")]
    [Tooltip("Aceleración gravitatoria (negativa). Ej: -20 a -35 para arcade. Unity default ~ -9.81.")]
    [SerializeField] private float gravity = -25f;

    [Tooltip("Altura de salto aproximada (m). Se traduce internamente a velocidad inicial.")]
    [SerializeField] private float jumpHeight = 1.5f;

    [Tooltip("Velocidad vertical máxima hacia abajo (terminal velocity).")]
    [SerializeField] private float maxFallSpeed = 35f;

    [Tooltip("Pequeña velocidad hacia abajo cuando estás en suelo (evita 'flotar' con CharacterController).")]
    [SerializeField] private float groundedStickDown = 2f;

    // ---------------- Components ----------------
    private CharacterController _cc;
    private PlayerInput _pi;

    // ---------------- Local input cache (opcional, para modo offline) ----------------
    private Vector2 _moveInput;
    private bool _jumpPressed;
    private Vector3 externalVelocity;

    // ---------------- State ----------------
    private float _velY;
    private Transform[] spawnPoints;

    // ---------------- Public API (para red) ----------------

    /// <summary>Posición actual (transform.position).</summary>
    public Vector3 Position => transform.position;

    /// <summary>Velocidad vertical actual (m/s).</summary>
    public float VelocityY
    {
        get => _velY;
        set => _velY = value;
    }

    /// <summary>¿Considerado en suelo por CharacterController?</summary>
    public bool IsGrounded => _cc != null && _cc.enabled && _cc.isGrounded;

    private void Awake()
    {
        _cc = GetComponent<CharacterController>();
        _pi = GetComponent<PlayerInput>();
        CacheSpawnPoints();

    }
    /// <summary>
    /// Busca y guarda los hijos con tag "Spawn".
    /// Solo se ejecuta una vez.
    /// </summary>
    private void CacheSpawnPoints()
    {
        if (spawnRoot == null) return;

        System.Collections.Generic.List<Transform> list = new();

        for (int i = 0; i < spawnRoot.childCount; i++)
        {
            Transform child = spawnRoot.GetChild(i);

            if (child.CompareTag("Spawn"))
                list.Add(child);
        }

        spawnPoints = list.ToArray();
    }
    // ---------------- Input System callbacks (modo offline o si quieres dejarlo aquí) ----------------

    public void OnMove(InputValue value)
    {
        _moveInput = value.Get<Vector2>();
    }

    public void OnJump(InputValue value)
    {
        if (value.isPressed) _jumpPressed = true;
    }

    // ---------------- Offline simulation example ----------------
    // Si quieres probar el motor sin red, puedes llamar a Tick con Time.deltaTime.
    private void Update()
    {
        // Esto es SOLO para test offline.
        // En red, el tick lo conducirá NetPredictedController.SimulateTick(...)
        // Puedes comentar esta sección si no quieres modo offline.
    }

    // ---------------- Core simulation ----------------

    /// <summary>
    /// Simula 1 tick de movimiento:
    /// - move: input XZ [-1..1]
    /// - jump: pulso de salto (solo se aplica si grounded)
    /// - dt: duración del tick (seg)
    /// Devuelve la posición final.
    /// </summary>
    public Vector3 SimulateTick(Vector2 move, bool jump, float dt)
    {
        Vector2 m = NormalizeInput(move);

        // Dirección horizontal
        Vector3 dir = new Vector3(m.x, 0f, m.y);
        if (dir.sqrMagnitude > 1f) dir.Normalize();

        bool grounded = IsGrounded;

        // Pegado al suelo
        if (grounded && _velY < 0f)
            _velY = -groundedStickDown;

        // Salto
        if (jump && grounded)
        {
            float g = Mathf.Abs(gravity);
            _velY = Mathf.Sqrt(2f * g * Mathf.Max(0.01f, jumpHeight));
        }

        // Gravedad
        _velY += gravity * dt;
        _velY = Mathf.Max(_velY, -maxFallSpeed);

        // Delta final
        Vector3 delta = (dir * speed + Vector3.up * _velY + externalVelocity) * dt;  //+ empujón

        if (_cc != null && _cc.enabled)
            _cc.Move(delta);
        else
            transform.position += delta;

        externalVelocity = Vector3.Lerp(externalVelocity, Vector3.zero, 10f * dt);  //disipo empujón

        return transform.position;
    }

    /// <summary>
    /// Teleport limpio (sin empujes del CharacterController).
    /// Úsalo para spawn o reconcile “hard”.
    /// </summary>
    public void Teleport(Vector3 pos)
    {
        bool wasEnabled = _cc != null && _cc.enabled;
        if (_cc != null) _cc.enabled = false;
        transform.position = pos;
        if (_cc != null) _cc.enabled = wasEnabled;
    }

    public Vector3 ChooseSpawnPosition()
    {
        Debug.Log(spawnPoints.Length);
        if (spawnPoints != null && spawnPoints.Length > 0)
        {
            int index = Random.Range(0, spawnPoints.Length);
            return spawnPoints[index].position;
        }

        return transform.position + fallbackSpawnOffset;
    }

    private Vector2 NormalizeInput(Vector2 m)
    {
        if (m.sqrMagnitude < deadZone * deadZone) return Vector2.zero;
        if (m.sqrMagnitude > 1f) m.Normalize();
        return m;
    }
    public void ApplyExternalForce(Vector3 force)
    {
        externalVelocity += force;
    }
}