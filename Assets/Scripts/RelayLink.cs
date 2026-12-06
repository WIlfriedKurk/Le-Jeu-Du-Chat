using System;
using System.Linq;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using UnityEngine;

/// <summary>
/// Transport par Unity Relay : l'hôte reçoit un code à 6 caractères, les amis le tapent pour rejoindre.
/// Tout passe par les serveurs de Unity : aucun réglage de box ni adresse IP.
/// Nécessite que le projet soit relié à Unity Cloud (Edit > Project Settings > Services).
/// </summary>
public class RelayLink : INetLink
{
    NetworkDriver driver;
    NetworkPipeline pipeline;
    NativeList<NetworkConnection> connections;
    NetworkConnection toHost;
    bool isHost;
    bool disposed;

    // ---------------------------------------------------------------- Services Unity

    static Task initTask, signInTask;

    static System.Threading.Mutex profileLock;

    /// <summary>
    /// Le premier jeu lancé sur ce PC garde toujours le même compte anonyme (même joueur pour le classement) ;
    /// une deuxième copie ouverte en même temps prend un compte à part, pour ne pas se gêner en ligne.
    /// </summary>
    static string ProfileName()
    {
        // Test : -profil X utilise un compte anonyme à part (pour ne pas écrire sous l'identité du joueur)
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-profil");
        if (i >= 0 && i + 1 < args.Length) return args[i + 1];
        try
        {
            profileLock = new System.Threading.Mutex(true, "JeuDuChat_Profil", out bool first);
            if (first) return "joueur";
        }
        catch { }
        return "j" + (System.Diagnostics.Process.GetCurrentProcess().Id % 100000);
    }

    public static async Task EnsureSignedIn()
    {
        if (UnityServices.State != ServicesInitializationState.Initialized)
        {
            if (initTask == null)
            {
                var options = new InitializationOptions().SetProfile(ProfileName());
                initTask = UnityServices.InitializeAsync(options);
            }
            try { await initTask; }
            catch { initTask = null; throw; }
        }
        if (!AuthenticationService.Instance.IsSignedIn)
        {
            // Une seule connexion à la fois, partagée par toutes les demandes (classements, salon…)
            if (signInTask == null || signInTask.IsFaulted || signInTask.IsCanceled)
                signInTask = AuthenticationService.Instance.SignInAnonymouslyAsync();
            await signInTask;
        }
    }

    /// <summary>Message clair pour l'interface quand quelque chose échoue.</summary>
    public static string Explain(Exception e)
    {
        string m = e.Message ?? "";
        if (e is RelayServiceException rse)
        {
            if (rse.Reason == RelayExceptionReason.JoinCodeNotFound || rse.Reason == RelayExceptionReason.InvalidRequest)
                return "Code introuvable : vérifie le code, ou demande à l'hôte de recréer le salon.";
            return "Le service Relay a refusé la demande : " + rse.Reason;
        }
        if (m.IndexOf("project", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("cloud", StringComparison.OrdinalIgnoreCase) >= 0 || e is ServicesInitializationException)
            return "Jeu en ligne par code indisponible : le projet n'est pas relié à Unity Cloud.";
        if (e is AuthenticationException || e is RequestFailedException)
            return "Impossible de se connecter aux services Unity (vérifie ta connexion Internet).";
        return "Erreur réseau : " + m;
    }

    // ---------------------------------------------------------------- Création

    public static async Task<(RelayLink link, string code)> CreateHost(int maxConnections)
    {
        await EnsureSignedIn();
        var alloc = await RelayService.Instance.CreateAllocationAsync(maxConnections);
        string code = await RelayService.Instance.GetJoinCodeAsync(alloc.AllocationId);
        var ep = alloc.ServerEndpoints.First(e => e.ConnectionType == "dtls");
        var data = new RelayServerData(ep.Host, (ushort)ep.Port, alloc.AllocationIdBytes, alloc.ConnectionData, alloc.ConnectionData, alloc.Key, ep.Secure);

        var link = new RelayLink { isHost = true };
        link.Create(ref data);
        if (link.driver.Bind(NetworkEndpoint.AnyIpv4) != 0 || link.driver.Listen() != 0)
        {
            link.Close();
            throw new Exception("impossible de démarrer l'hôte Relay");
        }
        return (link, code);
    }

    /// <summary>
    /// Rejoindre avec un code. webSocket = vrai pour passer par WebSocket (port 443), utile sur les réseaux
    /// qui bloquent l'UDP (écoles, entreprises, certains partages de connexion). L'hôte reste en UDP :
    /// Unity Relay fait le pont entre les deux.
    /// </summary>
    public static async Task<RelayLink> Join(string code, bool webSocket = false)
    {
        await EnsureSignedIn();
        var join = await RelayService.Instance.JoinAllocationAsync(code);
        string type = webSocket ? "wss" : "dtls";
        var ep = join.ServerEndpoints.First(e => e.ConnectionType == type);
        var data = new RelayServerData(ep.Host, (ushort)ep.Port, join.AllocationIdBytes, join.ConnectionData, join.HostConnectionData, join.Key, ep.Secure, webSocket);

        var link = new RelayLink { isHost = false, WebSocket = webSocket };
        link.Create(ref data, webSocket);
        if (!webSocket && link.driver.Bind(NetworkEndpoint.AnyIpv4) != 0)
        {
            link.Close();
            throw new Exception("impossible de démarrer la connexion Relay");
        }
        link.toHost = link.driver.Connect(data.Endpoint);
        return link;
    }

    /// <summary>Vrai si ce lien passe par WebSocket (repli pour les réseaux sans UDP).</summary>
    public bool WebSocket { get; private set; }

    void Create(ref RelayServerData data, bool webSocket = false)
    {
        var settings = new NetworkSettings();
        settings.WithRelayParameters(ref data);
        driver = webSocket ? NetworkDriver.Create(new WebSocketNetworkInterface(), settings) : NetworkDriver.Create(settings);
        // Les états de la partie peuvent dépasser la taille d'un paquet : on les découpe
        pipeline = driver.CreatePipeline(typeof(FragmentationPipelineStage));
        connections = new NativeList<NetworkConnection>(8, Allocator.Persistent);
    }

    // ---------------------------------------------------------------- Échanges

    public void Poll(Action<object, byte[]> onData, Action<object> onClosed)
    {
        if (disposed) return;
        driver.ScheduleUpdate().Complete();

        if (isHost)
        {
            NetworkConnection c;
            while ((c = driver.Accept()) != default) connections.Add(c);

            for (int i = connections.Length - 1; i >= 0; i--)
            {
                var conn = connections[i];
                NetworkEvent.Type ev;
                while ((ev = driver.PopEventForConnection(conn, out var stream)) != NetworkEvent.Type.Empty)
                {
                    if (ev == NetworkEvent.Type.Data) onData(conn, Read(ref stream));
                    else if (ev == NetworkEvent.Type.Disconnect)
                    {
                        connections.RemoveAtSwapBack(i);
                        onClosed(conn);
                        break;
                    }
                    if (disposed) return;
                }
            }
        }
        else
        {
            NetworkEvent.Type ev;
            while (!disposed && (ev = toHost.PopEvent(driver, out var stream)) != NetworkEvent.Type.Empty)
            {
                if (ev == NetworkEvent.Type.Data) onData(null, Read(ref stream));
                else if (ev == NetworkEvent.Type.Disconnect) { onClosed(null); return; }
            }
        }
    }

    static byte[] Read(ref DataStreamReader stream)
    {
        var arr = new NativeArray<byte>(stream.Length, Allocator.Temp);
        stream.ReadBytes(arr);
        var bytes = arr.ToArray();
        arr.Dispose();
        return bytes;
    }

    public void Send(object to, byte[] data)
    {
        if (disposed) return;
        NetworkConnection conn = isHost ? (to is NetworkConnection nc ? nc : default) : toHost;
        if (conn == default) return;
        if (driver.BeginSend(pipeline, conn, out var writer) != 0) return;
        var arr = new NativeArray<byte>(data, Allocator.Temp);
        writer.WriteBytes(arr);
        arr.Dispose();
        driver.EndSend(writer);
    }

    public void Close()
    {
        if (disposed) return;
        disposed = true;
        try
        {
            if (driver.IsCreated)
            {
                if (isHost) for (int i = 0; i < connections.Length; i++) driver.Disconnect(connections[i]);
                else if (toHost != default) driver.Disconnect(toHost);
                driver.ScheduleUpdate().Complete();
                driver.Dispose();
            }
            if (connections.IsCreated) connections.Dispose();
        }
        catch (Exception e) { Debug.LogWarning("[Réseau] Fermeture Relay : " + e.Message); }
    }
}
