using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>Un moyen de transporter les messages : UDP direct (réseau local) ou Unity Relay (code).</summary>
public interface INetLink
{
    /// <summary>Lit les messages reçus. onData(qui, données) ; onClosed(qui) quand une connexion se ferme (null = l'hôte).</summary>
    void Poll(Action<object, byte[]> onData, Action<object> onClosed);
    /// <summary>Envoie à un joueur (hôte) ou à l'hôte (client, "to" ignoré).</summary>
    void Send(object to, byte[] data);
    void Close();
}

/// <summary>
/// Session réseau. L'hôte fait tourner la partie (règles, bots) et envoie un état complet 20 fois par seconde.
/// Chaque client déplace son propre joueur et envoie sa position et ses claques.
/// Deux façons de se connecter : par code (Unity Relay, marche par Internet sans réglage) ou par adresse IP.
/// </summary>
public class NetSession
{
    public const int DefaultPort = 7777;
    public const int MaxPeers = 7;
    public const byte MsgHello = 1, MsgWelcome = 2, MsgState = 3, MsgSlap = 4, MsgSnapshot = 5, MsgBye = 6;
    // Passage de l'hôte : l'hôte demande à un joueur de reprendre la partie, celui-ci renvoie son code,
    // l'hôte l'envoie à tous les autres puis s'en va
    public const byte MsgMigrate = 7, MsgNewCode = 8, MsgMoveTo = 9;
    const byte ProtocolVersion = 5;

    public class Peer
    {
        public int id;
        public object key;
        public string name;
        public int look;
        public string sign = "";
        public string requested = ""; // pseudo demandé par le joueur (avant ajout d'un numéro s'il est déjà pris)
        public float lastHeard;
        public int lastSlapId = -1;
        public int impulseSeq;
        public Vector3 impulse;
    }

    public bool IsHost { get; private set; }
    public bool Connected { get; private set; }
    public bool Ready => link != null;
    public bool UsesRelay { get; private set; }
    public string JoinCode { get; private set; }
    public int MyId { get; private set; } = -1;
    public int Port { get; private set; }
    public string LocalName = "Joueur";
    public int LocalLook;
    public string LocalSign = "";
    public string Error;
    public readonly List<Peer> Peers = new List<Peer>();

    public event Action<Peer> PeerJoined, PeerLeft;
    /// <summary>Position d'un client, plus sa course (manche, checkpoint, temps d'arrivée) en mode Parkour.</summary>
    public event Action<Peer, Vector3, float, bool, int, int, float> PeerState;
    public event Action<Peer, int, int, Vector3> PeerSlap;
    public event Action<BinaryReader> SnapshotReceived;
    public event Action<string> Disconnected;
    public event Action<Peer, string> PeerNewCode;
    public event Action MigrateRequested;
    public event Action<string, string> MoveTo;

    /// <summary>Vrai si ce client a été connecté au moins une fois (pour savoir s'il faut se reconnecter).</summary>
    public bool WasConnected { get; private set; }

    INetLink link;
    float lastHeard, nextHello, joinStarted;
    bool triedWebSocket, fallingBack;

    /// <summary>Test : rejoindre directement par WebSocket (argument -ws).</summary>
    public static bool ForceWebSocket;

    /// <summary>Vrai si la connexion passe par WebSocket (réseau qui bloque l'UDP).</summary>
    public bool ViaWebSocket { get; private set; }
    int nextPeerId = 1, slapId;
    bool closed;

    // ---------------------------------------------------------------- Démarrage / arrêt

    /// <summary>Héberger par code : Unity Relay crée un salon et renvoie un code à 6 caractères.</summary>
    public async Task<bool> StartRelayHost(string name)
    {
        IsHost = true;
        UsesRelay = true;
        LocalName = Clean(name);
        MyId = 0;
        try
        {
            var (l, code) = await RelayLink.CreateHost(MaxPeers);
            if (closed) { l.Close(); return false; }
            link = l;
            JoinCode = code;
            return true;
        }
        catch (Exception e)
        {
            Error = RelayLink.Explain(e);
            Debug.LogWarning("[Réseau] " + e);
            return false;
        }
    }

    /// <summary>Rejoindre avec le code donné par l'hôte.</summary>
    public async Task<bool> StartRelayClient(string code, string name)
    {
        IsHost = false;
        UsesRelay = true;
        LocalName = Clean(name);
        JoinCode = code.Trim().ToUpperInvariant();
        try
        {
            var l = await RelayLink.Join(JoinCode, ForceWebSocket);
            if (closed) { l.Close(); return false; }
            link = l;
            ViaWebSocket = ForceWebSocket;
            triedWebSocket = ForceWebSocket;
            lastHeard = Time.realtimeSinceStartup;
            joinStarted = lastHeard;
            nextHello = 0f;
            return true;
        }
        catch (Exception e)
        {
            Error = RelayLink.Explain(e);
            Debug.LogWarning("[Réseau] " + e);
            return false;
        }
    }

    async Task FallbackToWebSocket()
    {
        try
        {
            var l = await RelayLink.Join(JoinCode, true);
            if (closed) { l.Close(); return; }
            link = l;
            ViaWebSocket = true;
            lastHeard = Time.realtimeSinceStartup;
            nextHello = 0f;
        }
        catch (Exception e)
        {
            Error = RelayLink.Explain(e);
            Debug.LogWarning("[Réseau] Repli WebSocket : " + e.Message);
            if (!closed) { closed = true; Disconnected?.Invoke(Error); }
        }
        finally { fallingBack = false; }
    }

    /// <summary>Héberger par adresse IP (réseau local ou VPN), port UDP.</summary>
    public bool StartHost(int port, string name)
    {
        try
        {
            link = UdpLink.Host(port);
            IsHost = true;
            Port = port;
            LocalName = Clean(name);
            MyId = 0;
            return true;
        }
        catch (Exception e)
        {
            Error = $"Impossible d'ouvrir le port {port} : {e.Message}";
            link = null;
            return false;
        }
    }

    public bool StartClient(string host, int port, string name)
    {
        try
        {
            link = UdpLink.Join(host, port);
            IsHost = false;
            Port = port;
            LocalName = Clean(name);
            lastHeard = Time.realtimeSinceStartup;
            nextHello = 0f;
            return true;
        }
        catch (Exception e)
        {
            Error = $"Impossible de rejoindre {host}:{port} : {e.Message}";
            link = null;
            return false;
        }
    }

    public void Shutdown(bool notify = true)
    {
        closed = true;
        if (link == null) return;
        if (notify)
        {
            var bye = new[] { MsgBye };
            if (IsHost) foreach (var p in Peers) link.Send(p.key, bye);
            else link.Send(null, bye);
        }
        try { link.Close(); } catch { }
        link = null;
        Connected = false;
        Peers.Clear();
    }

    // ---------------------------------------------------------------- Réception

    public void Poll()
    {
        float now = Time.realtimeSinceStartup;
        if (link == null)
        {
            if (fallingBack && !closed && now - lastHeard > 15f)
            {
                fallingBack = false;
                closed = true;
                Disconnected?.Invoke("Impossible de joindre l'hôte, même par WebSocket.");
            }
            return;
        }

        // Pas de réponse par UDP : le réseau bloque peut-être l'UDP, on retente par WebSocket
        if (!IsHost && UsesRelay && !Connected && !triedWebSocket && now - joinStarted > 5f)
        {
            triedWebSocket = true;
            var old = link;
            link = null;
            try { old.Close(); } catch { }
            fallingBack = true;
            lastHeard = now;
            Debug.Log("[Réseau] Pas de réponse en UDP, nouvel essai par WebSocket…");
            _ = FallbackToWebSocket();
            return;
        }

        link.Poll((from, data) =>
        {
            if (link == null || data == null || data.Length == 0) return;
            try { Handle(data, from, now); }
            catch (Exception e) { Debug.LogWarning("[Réseau] Paquet ignoré : " + e.Message); }
        }, who =>
        {
            if (IsHost)
            {
                var p = Peers.Find(x => Equals(x.key, who));
                if (p != null) { Peers.Remove(p); PeerLeft?.Invoke(p); }
            }
            else if (link != null)
            {
                Shutdown(false);
                Disconnected?.Invoke(Connected ? "Connexion perdue avec l'hôte." : "Impossible de joindre l'hôte.");
            }
        });
        if (link == null) return;

        if (IsHost)
        {
            for (int i = Peers.Count - 1; i >= 0; i--)
            {
                if (now - Peers[i].lastHeard > 10f)
                {
                    var p = Peers[i];
                    Peers.RemoveAt(i);
                    PeerLeft?.Invoke(p);
                }
            }
        }
        else
        {
            // Avant la connexion : on se présente ; ensuite : signe de vie chaque seconde (sinon, dans le salon,
            // le client n'envoie rien tant que la partie n'a pas commencé et l'hôte le croit parti)
            if (now >= nextHello)
            {
                nextHello = now + (Connected ? 1f : 0.5f);
                var ms = new MemoryStream();
                var w = new BinaryWriter(ms);
                w.Write(MsgHello);
                w.Write(ProtocolVersion);
                w.Write(LocalName);
                w.Write(LocalLook);
                w.Write(LocalSign ?? "");
                link.Send(null, ms.ToArray());
            }
            if (now - lastHeard > (Connected ? 10f : 12f))
            {
                string msg = Connected ? "Connexion perdue avec l'hôte."
                    : UsesRelay ? "Impossible de joindre l'hôte (code incorrect ou partie fermée)."
                    : "Impossible de joindre l'hôte (vérifie l'adresse, le port et le pare-feu).";
                Shutdown(false);
                Disconnected?.Invoke(msg);
            }
        }
    }

    void Handle(byte[] data, object from, float now)
    {
        var rd = new BinaryReader(new MemoryStream(data));
        byte type = rd.ReadByte();

        if (IsHost)
        {
            Peer p = Peers.Find(x => Equals(x.key, from));
            switch (type)
            {
                case MsgHello:
                {
                    byte version = rd.ReadByte();
                    if (version != ProtocolVersion) return;
                    string name = rd.ReadString();
                    int look = rd.ReadInt32();
                    string sign = CharacterLook.CleanSign(rd.ReadString());
                    if (p == null)
                    {
                        if (Peers.Count >= MaxPeers) return;
                        p = new Peer { id = nextPeerId++, key = from, name = UniqueName(Clean(name)), requested = Clean(name), look = look, sign = sign, lastHeard = now };
                        Peers.Add(p);
                        PeerJoined?.Invoke(p);
                    }
                    else
                    {
                        // Le signe de vie du client porte aussi son pseudo et son apparence : changés dans le salon, ils suivent
                        p.look = look;
                        p.sign = sign;
                        string wanted = Clean(name);
                        if (wanted != p.requested) { p.requested = wanted; p.name = ""; p.name = UniqueName(wanted); }
                    }
                    p.lastHeard = now;
                    var ms = new MemoryStream();
                    var w = new BinaryWriter(ms);
                    w.Write(MsgWelcome);
                    w.Write((short)p.id);
                    link.Send(from, ms.ToArray());
                    break;
                }
                case MsgState:
                {
                    if (p == null) return;
                    p.lastHeard = now;
                    Vector3 pos = ReadV3(rd);
                    float yaw = rd.ReadSingle();
                    bool crouched = rd.ReadBoolean();
                    int seq = rd.ReadInt16();
                    int cp = rd.ReadInt16();
                    float fin = rd.ReadSingle();
                    PeerState?.Invoke(p, pos, yaw, crouched, seq, cp, fin);
                    break;
                }
                case MsgSlap:
                {
                    if (p == null) return;
                    p.lastHeard = now;
                    int sid = rd.ReadInt32();
                    int fromId = rd.ReadInt16();
                    int to = rd.ReadInt16();
                    Vector3 push = ReadV3(rd);
                    if (sid <= p.lastSlapId) return; // doublon
                    p.lastSlapId = sid;
                    PeerSlap?.Invoke(p, fromId, to, push);
                    break;
                }
                case MsgBye:
                {
                    if (p == null) return;
                    Peers.Remove(p);
                    PeerLeft?.Invoke(p);
                    break;
                }
                case MsgNewCode:
                {
                    if (p == null) return;
                    p.lastHeard = now;
                    PeerNewCode?.Invoke(p, rd.ReadString());
                    break;
                }
            }
        }
        else
        {
            lastHeard = now;
            switch (type)
            {
                case MsgWelcome:
                    MyId = rd.ReadInt16();
                    Connected = true;
                    WasConnected = true;
                    break;
                case MsgMigrate:
                    MigrateRequested?.Invoke();
                    break;
                case MsgMoveTo:
                    MoveTo?.Invoke(rd.ReadString(), rd.ReadString());
                    break;
                case MsgSnapshot:
                    if (Connected) SnapshotReceived?.Invoke(rd);
                    break;
                case MsgBye:
                    Shutdown(false);
                    Disconnected?.Invoke("L'hôte a fermé la partie.");
                    break;
            }
        }
    }

    // ---------------------------------------------------------------- Envoi

    public void SendToAll(byte[] data)
    {
        if (link == null) return;
        foreach (var p in Peers) link.Send(p.key, data);
    }

    public void SendState(Vector3 pos, float yaw, bool crouched, int spawnSeq, int checkpoint, float finishTime)
    {
        if (!Connected || link == null) return;
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(MsgState);
        WriteV3(w, pos);
        w.Write(yaw);
        w.Write(crouched);
        w.Write((short)spawnSeq);
        w.Write((short)checkpoint);
        w.Write(finishTime);
        link.Send(null, ms.ToArray());
    }

    public void SendSlap(int fromNetId, int toNetId, Vector3 push)
    {
        if (!Connected || link == null) return;
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(MsgSlap);
        w.Write(++slapId);
        w.Write((short)fromNetId);
        w.Write((short)toNetId);
        WriteV3(w, push);
        var data = ms.ToArray();
        link.Send(null, data);
        link.Send(null, data); // envoyé deux fois : un paquet peut se perdre
    }

    public Peer FindPeer(int id) => Peers.Find(p => p.id == id);

    public void SendMigrate(Peer to)
    {
        if (link == null) return;
        link.Send(to.key, new[] { MsgMigrate });
    }

    public void SendNewCode(string code)
    {
        if (link == null) return;
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(MsgNewCode);
        w.Write(code ?? "");
        link.Send(null, ms.ToArray());
    }

    public void SendMoveTo(string code, string newHostName, Peer except)
    {
        if (link == null) return;
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(MsgMoveTo);
        w.Write(code ?? "");
        w.Write(newHostName ?? "");
        var data = ms.ToArray();
        foreach (var p in Peers) if (p != except) link.Send(p.key, data);
    }

    // ---------------------------------------------------------------- Outils

    public static void WriteV3(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
    public static Vector3 ReadV3(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

    public static string Clean(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) name = "Joueur";
        if (name.Length > 16) name = name.Substring(0, 16);
        return name;
    }

    string UniqueName(string name)
    {
        string result = name;
        int n = 2;
        while (result == LocalName || Peers.Exists(p => p.name == result)) result = $"{name} {n++}";
        return result;
    }

    /// <summary>Adresses IPv4 de ce PC, à donner aux amis qui veulent rejoindre par adresse IP.</summary>
    public static List<string> LocalAddresses()
    {
        var main = new List<string>();
        var others = new List<string>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                string desc = (ni.Description + " " + ni.Name).ToLowerInvariant();
                bool vpn = desc.Contains("radmin") || desc.Contains("zerotier") || desc.Contains("hamachi") || desc.Contains("tailscale");
                bool virtualCard = !vpn && (desc.Contains("virtualbox") || desc.Contains("hyper-v") || desc.Contains("vmware") || desc.Contains("vethernet") || desc.Contains("wsl"));
                if (virtualCard) continue;
                var props = ni.GetIPProperties();
                bool hasGateway = false;
                foreach (var g in props.GatewayAddresses)
                    if (g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)) hasGateway = true;
                foreach (var ua in props.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    string ip = ua.Address.ToString();
                    if (ip.StartsWith("169.254.") || main.Contains(ip) || others.Contains(ip)) continue;
                    (hasGateway || vpn ? main : others).Add(ip);
                }
            }
        }
        catch { }
        main.AddRange(others);
        return main;
    }
}

/// <summary>Transport UDP direct : réseau local, VPN, ou port ouvert sur la box.</summary>
public class UdpLink : INetLink
{
    UdpClient udp;
    IPEndPoint hostEp;
    bool isHost;

    public static UdpLink Host(int port)
    {
        var l = new UdpLink { udp = new UdpClient(new IPEndPoint(IPAddress.Any, port)), isHost = true };
        l.Prepare();
        return l;
    }

    public static UdpLink Join(string host, int port)
    {
        if (!IPAddress.TryParse(host.Trim(), out IPAddress addr))
        {
            addr = Array.Find(Dns.GetHostAddresses(host.Trim()), a => a.AddressFamily == AddressFamily.InterNetwork);
            if (addr == null) throw new Exception("adresse introuvable");
        }
        var l = new UdpLink { udp = new UdpClient(0), hostEp = new IPEndPoint(addr, port) };
        l.Prepare();
        return l;
    }

    void Prepare()
    {
        udp.Client.Blocking = false;
        try
        {
            // Évite que Windows coupe la réception après un paquet vers un joueur parti
            const int SIO_UDP_CONNRESET = -1744830452;
            udp.Client.IOControl(SIO_UDP_CONNRESET, new byte[] { 0, 0, 0, 0 }, null);
        }
        catch { }
    }

    public void Poll(Action<object, byte[]> onData, Action<object> onClosed)
    {
        for (int guard = 0; guard < 256 && udp != null; guard++)
        {
            int avail;
            try { avail = udp.Available; } catch { return; }
            if (avail <= 0) return;
            var ep = new IPEndPoint(IPAddress.Any, 0);
            byte[] data;
            try { data = udp.Receive(ref ep); }
            catch (SocketException) { continue; }
            catch (ObjectDisposedException) { return; }
            if (!isHost && (!ep.Address.Equals(hostEp.Address) || ep.Port != hostEp.Port)) continue;
            onData(isHost ? ep : null, data);
        }
    }

    public void Send(object to, byte[] data)
    {
        if (udp == null) return;
        var ep = isHost ? to as IPEndPoint : hostEp;
        if (ep == null) return;
        try { udp.Send(data, data.Length, ep); } catch { }
    }

    public void Close()
    {
        try { udp?.Close(); } catch { }
        udp = null;
    }
}
