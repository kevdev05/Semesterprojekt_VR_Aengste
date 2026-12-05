using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

/// <summary>
/// Starts the PC as host and the headset (Android) as client, and spawns the
/// networked VR avatar for every connecting client (never for the host).
///
/// Two connection modes:
///  - Relay:    both devices connect OUTWARD to Unity Relay (works through most firewalls).
///              The PC creates a session, the headset finds it by its name and joins.
///  - DirectIp: both devices talk directly over the local network.
///
/// Put this on a GameObject in the persistent scene, next to the NetworkManager.
/// The NetworkManager's "Player Prefab" field must stay EMPTY.
/// In Relay mode do NOT call StartHost/StartClient yourself: the session does it.
/// </summary>
public class NetworkBootstrap : MonoBehaviour
{
    public enum Role { Auto, Host, Client }
    public enum ConnectionMode { Relay, DirectIp }

    [Header("Mode")]
    [SerializeField] private ConnectionMode mode = ConnectionMode.Relay;
    [Tooltip("Auto: Android build = Client, everything else (PC, editor) = Host.")]
    [SerializeField] private Role role = Role.Auto;

    [Header("Relay (Unity Multiplayer Services)")]
    [Tooltip("Make this unique for you/your team, so the headset never joins a teammate's session.")]
    [SerializeField] private string sessionName = "VRDemo-CHANGE-ME";

    [Header("Direct IP (local network)")]
    [Tooltip("IP of the PC (shown on screen when the host runs). Used by the client.")]
    [SerializeField] private string hostIp = "192.168.0.10";
    [SerializeField] private ushort port = 7777;

    [Header("Avatar / Status")]
    [SerializeField] private NetworkObject vrAvatarPrefab;
    [Tooltip("Optional: a world-space TMP text, so the headset can show its status (OnGUI is not visible in VR).")]
    [SerializeField] private TMP_Text statusText;

    private bool isHost;
    private string status = "";
    private ISession session;

    private async void Start()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null)
        {
            Debug.LogError("NetworkBootstrap: no NetworkManager in the scene.", this);
            return;
        }

        // After a scene switch the NetworkManager of the first scene is still running.
        // This scene's copy is not needed: hand over the status text and remove the copy,
        // so no second session is started.
        if (nm.gameObject != gameObject)
        {
            NetworkBootstrap running = nm.GetComponent<NetworkBootstrap>();
            if (running != null && statusText != null)
            {
                running.statusText = statusText;
                statusText.text = running.status;
            }
            Destroy(gameObject);
            return;
        }

        isHost = role == Role.Host || (role == Role.Auto && Application.platform != RuntimePlatform.Android);

        if (isHost)
        {
            nm.OnClientConnectedCallback += OnClientConnected;
        }

        try
        {
            if (mode == ConnectionMode.Relay)
            {
                if (isHost) await StartRelayHost();
                else await StartRelayClient();
            }
            else
            {
                StartDirect(nm);
            }
        }
        catch (OperationCanceledException)
        {
            // Object was destroyed while waiting. Nothing to do.
        }
        catch (Exception e)
        {
            SetStatus("Connection failed: " + e.Message);
            Debug.LogException(e);
        }
    }

    // ---------- Relay ----------

    private async Task StartRelayHost()
    {
        SetStatus("Signing in ...");
        await SignInAsync();

        var options = new SessionOptions
        {
            Name = sessionName,
            MaxPlayers = 2,       // host + 1 client
            IsPrivate = false     // public, so the headset can find it by name
        }.WithRelayNetwork();

        // Creates the session AND starts the Netcode host.
        session = await MultiplayerService.Instance.CreateSessionAsync(options);
        SetStatus($"HOST (Relay)  |  Session: {sessionName}  |  Code: {session.Code}");
    }

    private async Task StartRelayClient()
    {
        SetStatus("Signing in ...");
        await SignInAsync();

        while (true)
        {
            destroyCancellationToken.ThrowIfCancellationRequested();
            SetStatus($"Searching for session '{sessionName}' ...");

            var results = await MultiplayerService.Instance.QuerySessionsAsync(new QuerySessionsOptions());
            foreach (var info in results.Sessions)
            {
                if (info.Name != sessionName) continue;

                try
                {
                    SetStatus("Session found, joining ...");
                    // Joins the session AND starts the Netcode client.
                    session = await MultiplayerService.Instance.JoinSessionByIdAsync(info.Id);
                    SetStatus("CLIENT (Relay): connected");
                    return;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("Joining failed, will retry: " + e.Message);
                }
            }

            await Task.Delay(2000, destroyCancellationToken);
        }
    }

    private static async Task SignInAsync()
    {
        if (UnityServices.State == ServicesInitializationState.Uninitialized)
        {
            await UnityServices.InitializeAsync();
        }

        if (!AuthenticationService.Instance.IsSignedIn)
        {
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }
    }

    // ---------- Direct IP ----------

    private void StartDirect(NetworkManager nm)
    {
        UnityTransport transport = nm.GetComponent<UnityTransport>();

        if (isHost)
        {
            // Listen on all network adapters so the headset can reach the PC.
            transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
            nm.StartHost();
            SetStatus($"HOST (direct)  |  IP: {GetLocalIps()}  Port: {port}");
        }
        else
        {
            transport.SetConnectionData(hostIp, port);
            nm.StartClient();
            SetStatus($"CLIENT (direct): connecting to {hostIp}:{port} ...");
        }
    }

    // ---------- Avatar ----------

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

    // ---------- Cleanup / status ----------

    private void OnDestroy()
    {
        if (NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.OnClientConnectedCallback -= OnClientConnected;
        }
    }

    // Leave/delete the session so no stale session stays listed.
    private async void OnApplicationQuit()
    {
        if (session == null) return;

        try
        {
            if (isHost) await session.AsHost().DeleteAsync();
            else await session.LeaveAsync();
        }
        catch (Exception)
        {
            // Ignore errors while quitting.
        }
    }

    private void SetStatus(string text)
    {
        status = text;
        if (statusText != null) statusText.text = text;
        Debug.Log(text);
    }

    // On-screen status for the PC (not visible inside the headset).
    private void OnGUI()
    {
        // Only needed when there is no status text in a window (e.g. the therapist window shows it).
        if (statusText != null && statusText.isActiveAndEnabled) return;
        GUI.Label(new Rect(10, 10, 1000, 30), status);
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