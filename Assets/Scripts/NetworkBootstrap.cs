using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

/// <summary>
/// Starts the PC as host and the headset (Android) as client, and spawns the
/// networked VR avatar for every connecting client (never for the host).
/// Put this on a GameObject in the persistent scene, next to the NetworkManager.
/// The NetworkManager's "Player Prefab" field must stay EMPTY.
/// </summary>
public class NetworkBootstrap : MonoBehaviour
{
    public enum Role { Auto, Host, Client }

    [Header("Connection")]
    [Tooltip("Auto: Android build = Client, everything else (PC, editor) = Host.")]
    [SerializeField] private Role role = Role.Auto;
    [Tooltip("IP of the PC (shown on screen when the host runs). Used by the client.")]
    [SerializeField] private string hostIp = "192.168.0.10";
    [SerializeField] private ushort port = 7777;

    [Header("Avatar")]
    [SerializeField] private NetworkObject vrAvatarPrefab;

    private bool isHost;

    private void Start()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null)
        {
            Debug.LogError("NetworkBootstrap: no NetworkManager in the scene.", this);
            return;
        }

        UnityTransport transport = nm.GetComponent<UnityTransport>();
        isHost = role == Role.Host || (role == Role.Auto && Application.platform != RuntimePlatform.Android);

        if (isHost)
        {
            // Listen on all network adapters so the headset can reach the PC.
            transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
            nm.OnClientConnectedCallback += OnClientConnected;
            nm.StartHost();
            Debug.Log($"Host started. Headset connects to: {GetLocalIps()}:{port}");
        }
        else
        {
            transport.SetConnectionData(hostIp, port);
            nm.StartClient();
            Debug.Log($"Client connecting to {hostIp}:{port}");
        }
    }

    private void OnDestroy()
    {
        if (NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.OnClientConnectedCallback -= OnClientConnected;
        }
    }

    private void OnClientConnected(ulong clientId)
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (!nm.IsServer) return;
        if (clientId == NetworkManager.ServerClientId) return; // the PC host gets no avatar
        if (vrAvatarPrefab == null)
        {
            Debug.LogWarning("NetworkBootstrap: no VR avatar prefab assigned.", this);
            return;
        }

        NetworkObject avatar = Instantiate(vrAvatarPrefab);
        avatar.SpawnAsPlayerObject(clientId, true);
    }

    // Simple on-screen status so you can read the IP without any UI setup.
    private void OnGUI()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null) return;

        string text;
        if (isHost)
        {
            text = $"HOST  |  IP: {GetLocalIps()}  Port: {port}  |  Clients: {Mathf.Max(0, nm.ConnectedClientsIds.Count - 1)}";
        }
        else
        {
            text = nm.IsConnectedClient ? "CLIENT: connected" : $"CLIENT: connecting to {hostIp}:{port} ...";
        }

        GUI.Label(new Rect(10, 10, 800, 30), text);
    }

    private static string GetLocalIps()
    {
        List<string> ips = new List<string>();
        foreach (IPAddress ip in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
        {
            if (ip.AddressFamily == AddressFamily.InterNetwork) ips.Add(ip.ToString());
        }

        return ips.Count > 0 ? string.Join(", ", ips) : "unknown";
    }
}