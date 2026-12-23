using System;
using Unity.Netcode;
using UnityEngine;
using TMPro;

// Componente de estado de jugador orientado a red.
// Gestiona una vida sincronizada mediante NetworkVariable (lectura global, escritura solo servidor)
// y actualiza un TMP_Text asociado en cada cliente cuando cambia el valor.
public class PlayerStats : NetworkBehaviour
{
    // Referencia al texto de UI (World Space) donde se muestra la vida.
    // Está serializado para permitir asignación manual si el prefab lo requiere,
    // pero en Awake se intenta autodescubrir con GetComponentInChildren.
    [SerializeField] private TMP_Text healthText;
    private Renderer render;

    // NetworkVariable: estado autoritativo replicado.
    // Everyone puede leer (todos los clientes ven la vida).
    // Solo Server puede escribir (modelo servidor-autoritativo).
    private NetworkVariable<int> health =
        new NetworkVariable<int>(
            100,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

    // Propiedad de lectura para acceder al valor sincronizado.
    // Importante: devolver el Value directamente implica que el “source of truth”
    // es la variable de red, no una copia local.
    public int Health => health.Value;

    private void Awake()
    {
        // Inicialización local del vínculo con la UI.
        // GetComponentInChildren asume que el TMP_Text está dentro del prefab.
        // En producción conviene evitar ambigüedad si hay varios textos:
        // se puede buscar por nombre o asignar explícitamente en Inspector.
        healthText = GetComponentInChildren<TMP_Text>();
        render = GetComponent<Renderer>();
    }

    public override void OnNetworkSpawn()
    {
        // OnNetworkSpawn se ejecuta cuando el objeto ya existe “en red”
        // y los flags IsServer/IsOwner son fiables.

        // Esta llamada solo tendrá efecto en servidor, porque ServerSetHealth corta si no IsServer.
        // Su objetivo real aquí es forzar clamp y establecer el valor inicial “limpio”.
        // En clientes es un no-op.
        ServerSetHealth(health.Value);

        // Personalización visual no autoritativa:
        // si no soy el owner, pongo el texto en rojo para distinguir mi jugador del resto.
        // Esto es puramente local y no necesita sincronización.
        if (!IsOwner && healthText != null)
            healthText.color = Color.red;
        else
            healthText.color = Color.green;

        // Suscripción al evento de cambio de la NetworkVariable.
        // Esto permite que cualquier cambio (hecho en servidor) se refleje automáticamente en clientes.
        health.OnValueChanged += OnHealthChanged;

        // Inicialización del UI con el valor actual.
        // Es importante porque OnValueChanged no se dispara “por existir”, solo cuando cambia.
        UpdateText(health.Value);

        ChangeColorRandomRpc();
    }

    private void OnHealthChanged(int oldValue, int newValue)
    {
        // Log de depuración: útil para verificar replicación y orden de eventos.
        // En producción se suele condicionar a un flag de debug para no saturar logs.
        Debug.Log($"[{name}] Vida: {oldValue} -> {newValue}");

        // Actualiza el UI con el nuevo valor.
        UpdateText(newValue);
    }

    public override void OnNetworkDespawn()
    {
        // Limpieza: evita handlers colgando si el objeto se destruye / despawnea.
        // Esto previene fugas lógicas (múltiples suscripciones) si el objeto reaparece.
        health.OnValueChanged -= OnHealthChanged;
    }

    public void ServerSetHealth(int value)
    {
        // Seguridad: este método define el “punto de escritura autoritativo”.
        // Aunque cualquier cliente pueda llamar al método, solo el servidor escribirá realmente.
        if (!IsServer) return;

        // Clamp: garantiza invariantes del estado (0..100).
        // Esto es importante porque centraliza reglas de juego en servidor.
        health.Value = Mathf.Clamp(value, 0, 100);
    }

    public void ServerResetHealth()
    {
        // Reset autoritativo en servidor.
        if (!IsServer) return;
        health.Value = 100;
    }

    private void UpdateText(int value)
    {
        // Actualización de UI local (cada cliente actualiza su propia copia del texto).
        // No hay lógica de red aquí, solo presentación.
        if (healthText != null)
            healthText.text = value.ToString();
    }

     [Rpc(SendTo.Server)]
    public void ChangeColorRandomRpc()
    {
        Color randomColor = new Color(UnityEngine.Random.value, UnityEngine.Random.value, UnityEngine.Random.value);
        ApplyRandomColorClientRpc(randomColor.r, randomColor.g, randomColor.b);
    }

    [Rpc(SendTo.ClientsAndHost)]
    private void ApplyRandomColorClientRpc(float r, float g, float b)
    {
        if (render != null)
            render.material.color = new Color(r, g, b);
    }
}