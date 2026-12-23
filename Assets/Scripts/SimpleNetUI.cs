using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class SimpleNetUI : MonoBehaviour
{
    [SerializeField] private Button hostButton;
    [SerializeField] private Button clientButton;
    [SerializeField] private TMP_Text statusText;

    [Header("Limitación")]
    [SerializeField, Min(1)] private int maxPlayersTotal = 2;

    private NetworkManager nm;
    private bool callbacksHooked;

    private void Start()
    {
        nm = NetworkManager.Singleton;

        if (hostButton != null) hostButton.onClick.AddListener(StartHost);
        if (clientButton != null) clientButton.onClick.AddListener(StartClient);

        UpdateStatus("Sin iniciar");
    }

    private void OnDestroy()
    {
        UnhookCallbacks();
    }

    private void StartHost()
    {
        if (nm == null) return;

        // Connection Approval debe configurarse ANTES de arrancar el transporte.
        // Aquí habilitamos la aprobación y registramos el callback en el servidor (host).
        EnsureConnectionApprovalEnabled();
        HookCallbacksIfNeeded();

        bool ok = nm.StartHost();
        UpdateStatus(ok ? "Modo HOST" : "Error al iniciar HOST");
        if (ok) LockButtons();
    }

    private void StartClient()
    {
        if (nm == null) return;

        // El cliente no aprueba conexiones, pero sí puede escuchar callbacks para actualizar UI.
        HookCallbacksIfNeeded();

        bool ok = nm.StartClient();
        UpdateStatus(ok ? "Modo CLIENT" : "Error al iniciar CLIENT");
        if (ok) LockButtons();
    }

    private void EnsureConnectionApprovalEnabled()
    {
        // Solo tiene sentido en servidor/host. En cliente no se usa.
        // Se activa por código para no depender de que esté marcado en el Inspector.
        if (nm.NetworkConfig != null)
            nm.NetworkConfig.ConnectionApproval = true;
    }

    private void HookCallbacksIfNeeded()
    {
        if (callbacksHooked || nm == null) return;

        nm.OnClientConnectedCallback += OnClientConnected;
        nm.OnClientDisconnectCallback += OnClientDisconnected;

        // El callback de aprobación solo existe para el lado servidor.
        // En host, nm.IsServer aún no es true antes de StartHost, pero el callback puede registrarse igual.
        nm.ConnectionApprovalCallback += ApprovalCheck;

        callbacksHooked = true;
    }

    private void UnhookCallbacks()
    {
        if (!callbacksHooked || nm == null) return;

        nm.OnClientConnectedCallback -= OnClientConnected;
        nm.OnClientDisconnectCallback -= OnClientDisconnected;
        nm.ConnectionApprovalCallback -= ApprovalCheck;

        callbacksHooked = false;
    }

    private void ApprovalCheck(NetworkManager.ConnectionApprovalRequest request,
                               NetworkManager.ConnectionApprovalResponse response)
    {
        // Este callback se ejecuta en el servidor cuando un cliente intenta conectar.
        // Aquí decides si apruebas o rechazas antes de completar la conexión.
        // Es el sitio correcto para imponer el máximo de jugadores sin “conectar y expulsar”.

        int current = nm.ConnectedClientsList.Count;

        // En host, el servidor ya cuenta como 1. Por eso el total incluye al host.
        bool hasSlot = current < maxPlayersTotal;

        response.Approved = hasSlot;
        response.CreatePlayerObject = hasSlot;

        // Si lo deniegas, conviene indicar motivo (aparece en logs/diagnóstico).
        // Algunos transportes/flows lo usan para informar al cliente.
        if (!hasSlot)
            response.Reason = "Servidor lleno";

        // En NGO suele marcarse como no pendiente para completar la respuesta inmediatamente.
        response.Pending = false;
    }

    private void OnClientConnected(ulong clientId)
    {
        UpdatePlayersStatus();
    }

    private void OnClientDisconnected(ulong clientId)
    {
        UpdatePlayersStatus();
    }

    private void UpdatePlayersStatus()
    {
        if (nm == null || !nm.IsListening)
        {
            UpdateStatus("Sin iniciar");
            return;
        }

        // En host/servidor es el recuento real.
        // En cliente, ConnectedClientsList no siempre representa “todos”, según configuración.
        // Para docencia y pruebas simples puede valer; para producción, replica un contador desde servidor.
        int count = nm.ConnectedClientsList.Count;
        UpdateStatus($"Jugadores: {count}/{maxPlayersTotal}");
    }

    private void LockButtons()
    {
        if (hostButton != null) hostButton.interactable = false;
        if (clientButton != null) clientButton.interactable = false;
    }

    private void UpdateStatus(string msg)
    {
        if (statusText != null) statusText.text = msg;
    }

    // =========================================================
    // GET: PlayerObjects conectados y ya spawneados
    // =========================================================
    public List<NetworkObject> GetAllPlayerObjects()
    {
        var list = new List<NetworkObject>();
        if (nm == null || !nm.IsListening) return list;

        foreach (var c in nm.ConnectedClientsList)
        {
            var obj = c.PlayerObject;
            if (obj == null) continue;
            if (!obj.IsSpawned) continue;

            list.Add(obj);
        }

        return list;
    }
}