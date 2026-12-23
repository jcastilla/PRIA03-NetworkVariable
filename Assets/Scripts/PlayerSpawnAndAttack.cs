using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(PlayerStats))]
[RequireComponent(typeof(Collider))]
[RequireComponent(typeof(PlayerInput))]
public class PlayerSpawnAndAttack : NetworkBehaviour
{
    [SerializeField] private int damage = 10;

    private Collider myCollider;
    private PlayerInput playerInput;

    private void Awake()
    {
        myCollider = GetComponent<Collider>();
        playerInput = GetComponent<PlayerInput>();
    }

    public override void OnNetworkSpawn()
    {
        // El input debe ejecutarse solo en la instancia propietaria.
        // En cada cliente existen copias de todos los jugadores; sin esto, todos responderían al input local.
        if (playerInput != null)
            playerInput.enabled = IsOwner;

        // El servidor decide la posición inicial para mantener coherencia autoritativa.
        if (IsServer) DoSpawn();
    }

    private void DoSpawn()
    {
        // Ajuste vertical para evitar que el collider aparezca intersectando el suelo.
        float halfHeight = myCollider.bounds.extents.y;

        // Para prototipo es válido; en producción se cachea o se inyecta referencia.
        var sp = FindFirstObjectByType<SpawnPoints>();
        var point = sp.GetPoint((int)(OwnerClientId % 2));

        var pos = point.position;
        pos.y += halfHeight;

        transform.SetPositionAndRotation(pos, point.rotation);
    }

    // Callback del Input System (PlayerInput). El nombre debe coincidir con la acción configurada.
    public void OnAttack(InputValue value)
    {
        // Solo el owner puede solicitar el ataque desde su cliente.
        if (!IsOwner) return;

        // El cliente solicita; el servidor aplica y valida.
        AttackRpc(damage);
    }

    // Cliente pide → servidor decide y modifica estado autoritativo.
    [Rpc(SendTo.Server)]
    private void AttackRpc(int amount)
    {
        if (!IsServer) return;

        var n = FindFirstObjectByType<SimpleNetUI>();

        foreach (var obj in n.GetAllPlayerObjects())
        {
            // Evita auto-daño.
            if (obj.OwnerClientId == OwnerClientId)
                continue;

            var stats = obj.GetComponent<PlayerStats>();

            // Ajuste: calculamos el nuevo valor una sola vez en servidor.
            // Así la decisión de “muere o no” es consistente con el mismo valor que aplicamos.
            int newHealth = stats.Health - amount;

            stats.ServerSetHealth(newHealth);

            // Importante: comprobamos con newHealth (no releyendo stats.Health),
            // para no depender de cómo esté implementado el setter o de futuras reglas internas.
            if (newHealth <= 0)
                stats.ServerResetHealth();
        }
    }
}