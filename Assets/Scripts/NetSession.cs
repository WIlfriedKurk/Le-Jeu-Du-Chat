using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using UnityEngine;

/// <summary>
/// Réseau maison en UDP, sans paquet ni service externe.
/// L'hôte fait tourner la partie (règles, bots) et envoie un état complet 20 fois par seconde.
/// Chaque client déplace son propre joueur et envoie sa position et ses claques.
/// </summary>
public class NetSession
{
    public const int DefaultPort = 7777;
    public const int MaxPeers = 7;
    public const byte MsgHello = 1, MsgWelcome = 2, MsgState = 3, MsgSlap = 4, MsgSnapshot = 5, MsgBye = 6;
    const byte ProtocolVersion = 3;

    public class Peer
    {
        public int id;
        public IPEndPoint ep;
        public string name;
        public int look;
        public string sign = "";
        public float lastHeard;
        public int lastSlapId = -1;
        public int impulseSeq;
        public Vector3 impulse;
    }

    public bool IsHost { get; private set; }
    public bool Connected { get; private set; }
    public int MyId { get; private set; } = -1;
    public int Port { get; private set; }
    public string LocalName = "Joueur";
    public int LocalLook;
    public string LocalSign = "";
    public string Error;
    public readonly List<Peer> Peers = new List<Peer>();

    public event Action<Peer> PeerJoined, PeerLeft;
    public event Action<Peer, Vector3, float, bool> PeerState;
    public event Action<Peer, int, int, Vector3> PeerSlap;
    public event Action<BinaryReader> SnapshotReceived;
    public event Action<string> Disconnected;

    UdpClient udp;
    IPEndPoint hostEp;
    float lastHeard, nextHello;
    int nextPeerId = 1, slapId;

    // ---------------------------------------------------------------- Démarrage / arrêt

    public bool StartHost(int port, string name)
    {
        try
        {
            udp = new UdpClient(new IPEndPoint(IPAddress.Any, port));
            Prepare();
            IsHost = true;
            Port = port;
            LocalName = Clean(name);
            MyId = 0;
            return true;
        }
        catch (Exception e)
        {
            Error = $"Impossible d'ouvrir le port {port} : {e.Message}";
            udp = null;
            return false;
        }
    }

    public bool StartClient(string host, int port, string name)
    {
        try
        {
            if (!IPAddress.TryParse(host.Trim(), out IPAddress addr))
            {
                addr = Array.Find(Dns.GetHostAddresses(host.Trim()), a => a.AddressFamily == AddressFamily.InterNetwork);
                if (addr == null) throw new Exception("adresse introuvable");
            }
            hostEp = new IPEndPoint(addr, port);
            udp = new UdpClient(0);
            Prepare();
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
            udp = null;
            return false;
        }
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

    public void Shutdown(bool notify = true)
    {
        if (udp == null) return;
        if (notify)
        {
            var bye = new[] { MsgBye };
            if (IsHost) foreach (var p in Peers) SendTo(bye, p.ep);
            else if (hostEp != null) SendTo(bye, hostEp);
        }
        try { udp.Close(); } catch { }
        udp = null;
        Connected = false;
        Peers.Clear();
    }

    // ---------------------------------------------------------------- Réception

    public void Poll()
    {
        if (udp == null) return;
        float now = Time.realtimeSinceStartup;

        for (int guard = 0; guard < 256 && udp != null; guard++)
        {
            int avail;
            try { avail = udp.Available; } catch { break; }
            if (avail <= 0) break;

            var ep = new IPEndPoint(IPAddress.Any, 0);
            byte[] data;
            try { data = udp.Receive(ref ep); }
            catch (SocketException) { continue; }
            catch (ObjectDisposedException) { return; }
            if (data == null || data.Length == 0) continue;

            try { Handle(data, ep, now); }
            catch (Exception e) { Debug.LogWarning("[Réseau] Paquet ignoré : " + e.Message); }
        }
        if (udp == null) return;

        if (IsHost)
        {
            for (int i = Peers.Count - 1; i >= 0; i--)
            {
                if (now - Peers[i].lastHeard > 6f)
                {
                    var p = Peers[i];
                    Peers.RemoveAt(i);
                    PeerLeft?.Invoke(p);
                }
            }
        }
        else
        {
            if (!Connected && now >= nextHello)
            {
                nextHello = now + 0.5f;
                var ms = new MemoryStream();
                var w = new BinaryWriter(ms);
                w.Write(MsgHello);
                w.Write(ProtocolVersion);
                w.Write(LocalName);
                w.Write(LocalLook);
                w.Write(LocalSign ?? "");
                SendTo(ms.ToArray(), hostEp);
            }
            if (now - lastHeard > (Connected ? 6f : 10f))
            {
                string msg = Connected ? "Connexion perdue avec l'hôte." : "Impossible de joindre l'hôte (vérifie l'adresse, le port et le pare-feu).";
                Shutdown(false);
                Disconnected?.Invoke(msg);
            }
        }
    }

    void Handle(byte[] data, IPEndPoint ep, float now)
    {
        var rd = new BinaryReader(new MemoryStream(data));
        byte type = rd.ReadByte();

        if (IsHost)
        {
            Peer p = Peers.Find(x => x.ep.Equals(ep));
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
                        p = new Peer { id = nextPeerId++, ep = ep, name = UniqueName(Clean(name)), look = look, sign = sign, lastHeard = now };
                        Peers.Add(p);
                        PeerJoined?.Invoke(p);
                    }
                    p.lastHeard = now;
                    var ms = new MemoryStream();
                    var w = new BinaryWriter(ms);
                    w.Write(MsgWelcome);
                    w.Write((short)p.id);
                    SendTo(ms.ToArray(), ep);
                    break;
                }
                case MsgState:
                {
                    if (p == null) return;
                    p.lastHeard = now;
                    Vector3 pos = ReadV3(rd);
                    float yaw = rd.ReadSingle();
                    bool crouched = rd.ReadBoolean();
                    PeerState?.Invoke(p, pos, yaw, crouched);
                    break;
                }
                case MsgSlap:
                {
                    if (p == null) return;
                    p.lastHeard = now;
                    int sid = rd.ReadInt32();
                    int from = rd.ReadInt16();
                    int to = rd.ReadInt16();
                    Vector3 push = ReadV3(rd);
                    if (sid <= p.lastSlapId) return; // doublon
                    p.lastSlapId = sid;
                    PeerSlap?.Invoke(p, from, to, push);
                    break;
                }
                case MsgBye:
                {
                    if (p == null) return;
                    Peers.Remove(p);
                    PeerLeft?.Invoke(p);
                    break;
                }
            }
        }
        else
        {
            if (!ep.Address.Equals(hostEp.Address) || ep.Port != hostEp.Port) return;
            lastHeard = now;
            switch (type)
            {
                case MsgWelcome:
                    MyId = rd.ReadInt16();
                    Connected = true;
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

    void SendTo(byte[] data, IPEndPoint ep)
    {
        if (udp == null || ep == null) return;
        try { udp.Send(data, data.Length, ep); } catch { }
    }

    public void SendToAll(byte[] data)
    {
        foreach (var p in Peers) SendTo(data, p.ep);
    }

    public void SendState(Vector3 pos, float yaw, bool crouched)
    {
        if (!Connected) return;
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(MsgState);
        WriteV3(w, pos);
        w.Write(yaw);
        w.Write(crouched);
        SendTo(ms.ToArray(), hostEp);
    }

    public void SendSlap(int fromNetId, int toNetId, Vector3 push)
    {
        if (!Connected) return;
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(MsgSlap);
        w.Write(++slapId);
        w.Write((short)fromNetId);
        w.Write((short)toNetId);
        WriteV3(w, push);
        var data = ms.ToArray();
        SendTo(data, hostEp);
        SendTo(data, hostEp); // envoyé deux fois : l'UDP peut perdre un paquet
    }

    public Peer FindPeer(int id) => Peers.Find(p => p.id == id);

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

    /// <summary>Adresses IPv4 de ce PC, à donner aux amis qui veulent rejoindre.</summary>
    public static List<string> LocalAddresses()
    {
        // Les cartes avec une passerelle (box, Wi-Fi) passent en premier ; les cartes virtuelles
        // (VirtualBox, Hyper-V, VMware) sont ignorées, sauf les VPN de jeu comme Radmin ou ZeroTier.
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
