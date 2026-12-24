using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class Attack : NetworkBehaviour
{
    [Header("Attack")]
    [Tooltip("Distancia máxima del ataque.")]
    [SerializeField] private float attackRange = 2f;

    [Tooltip("Fuerza del empujón.")]
    [SerializeField] private float pushForce = 6f;

    [Tooltip("Tiempo entre ataques.")]
    [SerializeField] private float cooldown = 0.5f;

    [SerializeField] private int damage = 10;

    private float lastAttackTime;
    private CharacterMotorCC _cm;

    private void Awake()
    {
            _cm = GetComponent<CharacterMotorCC>();
    }

    // Input action
    public void OnAttack(InputValue value)
    {
        if (!IsOwner) return;

        if (!value.isPressed) return;

        if (Time.time - lastAttackTime < cooldown) return;

        lastAttackTime = Time.time;

        AttackServerRpc(transform.position, transform.forward);
    }

    [Rpc(SendTo.Server)]
    private void AttackServerRpc(Vector3 pos, Vector3 forward)
    {
        Collider[] hits = Physics.OverlapSphere(pos + forward, attackRange);
        var n = FindFirstObjectByType<SimpleNetUI>();
        var hitPlayers = new HashSet<CharacterMotorCC>();

        foreach (Collider c in hits)
        {
            CharacterMotorCC motor = c.GetComponent<CharacterMotorCC>();
            var stats = c.GetComponent<PlayerStats>();

            if (motor == null || motor == _cm || !hitPlayers.Add(motor)) continue;

            Vector3 dir = (motor.transform.position - pos).normalized;

            int newHealth = stats.Health - damage;
            stats.ServerSetHealth(newHealth);

            if (newHealth <= 0)
                stats.ServerResetHealth();

            motor.ApplyExternalForce(dir * pushForce);
        }

    }
}