using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine; 
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(NetworkTransform))]
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(NetworkRigidbody))]
[RequireComponent(typeof(PlayerInput))]
public class PlayerMovementRB_ServerAuth : NetworkBehaviour
{
    [Header("Movement")]
    [SerializeField] private float acceleration = 20f;
    [SerializeField] private float maxSpeed = 6f;
    [SerializeField] private float deadZone = 0.1f;

    private PlayerInput playerInput;
    private Rigidbody rb;
    private Vector2 moveInput;

    private void Awake()
    {
        playerInput = GetComponent<PlayerInput>();
        rb = GetComponent<Rigidbody>();
    }

    public override void OnNetworkSpawn()
    {
        // Solo el owner usa input
        if (!IsOwner)
            playerInput.enabled = false;

        // Recomendacion para cápsula: evitar vuelcos
        //rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;

        // Suaviza la representación total en la instancia autoritativa
        //rb.interpolation = RigidbodyInterpolation.Interpolate;
    }

    // New Input System: Action "Move" (Vector2)
    public void OnMove(InputValue value)
    {
        moveInput = value.Get<Vector2>();
    }

    private void FixedUpdate()
    {
        if (!IsOwner) return;

        // El cliente no aplica fuerzas: envía intención
        SendMoveIntentRpc(moveInput);
    }
    
    [Rpc(SendTo.Server)]
    private void SendMoveIntentRpc(Vector2 input)
    {
        Vector3 dir = new Vector3(input.x, 0f, input.y);

        if (dir.sqrMagnitude < deadZone * deadZone)
            return;
        
        // Limitar velocidad máxima (control estable)
        Vector3 horizontalVel = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        if(horizontalVel.magnitude >= maxSpeed)
            return;

        // Fuerza contínua (aceleración) en servidor
        rb.AddForce(dir.normalized * acceleration, ForceMode.Acceleration);
    }
    
}