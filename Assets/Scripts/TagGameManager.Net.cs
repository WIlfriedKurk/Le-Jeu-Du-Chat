using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

/// <summary>Partie en ligne : état envoyé par l'hôte, positions et claques envoyées par les clients.</summary>
public partial class TagGameManager
{
    NetSession net;
    float netTimer;
    public readonly List<string> lobbyNames = new List<string>();
    public readonly List<int> lobbyLooks = new List<int>();

    public NetSession Net => net;

    void HookNet()
    {
        net.PeerJoined += OnPeerJoined;
        net.PeerLeft += OnPeerLeft;
        net.PeerState += OnPeerState;
        net.PeerSlap += OnPeerSlap;
        net.SnapshotReceived += ApplySnapshot;
        net.Disconnected += OnDisconnected;
        HookOnline();
    }

    void TickNet(float dt)
    {
        netTimer -= dt;
        if (netTimer > 0f) return;
        netTimer = 0.05f; // 20 envois par seconde

        if (Session == SessionType.Host)
        {
            CollectRemoteImpulses();
            net.SendToAll(BuildSnapshot());
        }
        else if (Session == SessionType.Client && net.Connected && Locals.Count > 0 && Locals[0].runner != null)
        {
            var me = Locals[0];
            net.SendState(me.runner.transform.position, me.runner.transform.eulerAngles.y, me.parkour != null && me.parkour.Crouched,
                me.runner.SpawnSeq, me.runner.Checkpoint, me.runner.FinishTime);
        }
    }

    // ---------------------------------------------------------------- Côté hôte

    void OnPeerJoined(NetSession.Peer p)
    {
        ShowGlobal($"{p.name} a rejoint la partie", Color.white, 2f);
        Log($"[Réseau] {p.name} a rejoint (id {p.id})");
        if (Phase == GamePhase.Playing || Phase == GamePhase.Over)
        {
            // Arrivée en cours de partie : un bot laisse sa place si on est complet
            if (TagRunner.All.Count >= MaxRunners)
            {
                var bot = TagRunner.All.FirstOrDefault(r => r.ownerId == -1 && !r.IsIt);
                if (bot) RemoveRunner(bot);
            }
            var r = CreateRemotePlayer(p);
            SpawnPoint(Random.Range(0, 8), 8, out Vector3 pos, out float yaw);
            r.StartPos = pos;
            r.StartYaw = yaw;
            TeleportRunner(r, pos, yaw);
            r.SpawnSeq = NextSpawnSeq();
        }
    }

    void OnPeerLeft(NetSession.Peer p)
    {
        ShowGlobal($"{p.name} a quitté la partie", Color.white, 2f);
        Log($"[Réseau] {p.name} est parti");
        var r = TagRunner.All.FirstOrDefault(x => x.ownerId == p.id);
        if (r) RemoveRunner(r);
    }

    void RemoveRunner(TagRunner r)
    {
        byNetId.Remove(r.netId);
        r.gameObject.SetActive(false);
        Destroy(r.gameObject);
    }

    TagRunner CreateRemotePlayer(NetSession.Peer p)
    {
        var r = factory.CreateProxy(p.name, CharacterLook.Unpack(p.look), p.sign, true, true);
        r.ownerId = p.id;
        Register(r, nextNetId++);
        return r;
    }

    void OnPeerState(NetSession.Peer p, Vector3 pos, float yaw, bool crouched, int seq, int cp, float fin)
    {
        var r = TagRunner.All.FirstOrDefault(x => x.ownerId == p.id);
        if (r == null) return;
        // La course du client ne compte que pour la manche en cours (pas un message d'avant le redémarrage)
        if ((short)seq == (short)r.SpawnSeq)
        {
            r.Checkpoint = cp;
            r.FinishTime = fin;
        }
        var px = r.GetComponent<NetProxy>();
        if (px) px.SetTarget(pos, yaw, false);
        if (r.visual) r.visual.SetCrouched(crouched);
    }

    void OnPeerSlap(NetSession.Peer p, int fromNetId, int toNetId, Vector3 push)
    {
        if (!byNetId.TryGetValue(fromNetId, out var from) || from == null || from.ownerId != p.id) return;
        if (!byNetId.TryGetValue(toNetId, out var to) || to == null || to == from) return;
        // Tolérance pour le décalage réseau
        // Tolérance pour le décalage réseau (plus large par Internet, où le délai est plus long)
        float tolerance = net != null && net.UsesRelay ? 4f : 2.5f;
        if ((to.transform.position - from.transform.position).magnitude > Slap.Range + 0.45f + tolerance) return;
        from.SlapCount++;
        if (from.visual) from.visual.TriggerSwing();
        AudioSource.PlayClipAtPoint(Sfx.Clap, to.transform.position + Vector3.up, 0.9f);
        ApplySlap(from, to, push);
    }

    /// <summary>Les claques reçues par un joueur distant sont renvoyées à son PC.</summary>
    void CollectRemoteImpulses()
    {
        foreach (var r in TagRunner.All)
        {
            if (r.ownerId <= 0) continue;
            Vector3 imp = r.TakeImpulse();
            if (imp.sqrMagnitude < 0.0001f) continue;
            var peer = net.FindPeer(r.ownerId);
            if (peer == null) continue;
            peer.impulseSeq++;
            peer.impulse = imp;
        }
    }

    byte[] BuildSnapshot()
    {
        var ms = new MemoryStream(1024);
        var w = new BinaryWriter(ms);
        w.Write(NetSession.MsgSnapshot);
        w.Write((byte)Phase);
        w.Write((byte)Mode);
        w.Write((byte)MapId);
        w.Write(TimeLeft);
        w.Write(RoundLength);
        w.Write(HideNames);

        w.Write((byte)(net.Peers.Count + 1));
        w.Write(net.LocalName);
        w.Write(PlayerLook.Pack());
        foreach (var p in net.Peers)
        {
            w.Write(p.name);
            w.Write(p.look);
        }

        var list = TagRunner.All;
        w.Write((byte)list.Count);
        foreach (var r in list)
        {
            w.Write((short)r.netId);
            w.Write((short)r.ownerId);
            w.Write(r.look.Pack());
            w.Write(r.isPlayer);
            w.Write(r.displayName);
            w.Write(r.signText ?? "");
            w.Write((short)r.EliminatedOrder);
            NetSession.WriteV3(w, r.transform.position);
            w.Write(r.transform.eulerAngles.y);
            byte flags = 0;
            if (r.IsIt) flags |= 1;
            if (r.visual && r.visual.Crouched) flags |= 2;
            if (r.Eliminated) flags |= 4;
            w.Write(flags);
            w.Write(r.FrozenRemaining);
            w.Write(r.FreeTime);
            w.Write(r.ItTime);
            w.Write((short)r.TagsMade);
            w.Write((short)r.SlapCount);
            w.Write((short)r.HitCount);
            w.Write((short)r.SpawnSeq);
            w.Write((short)(r.LastTagger ? r.LastTagger.netId : -1));
            var peer = r.ownerId > 0 ? net.FindPeer(r.ownerId) : null;
            if (peer != null && r.displayName != peer.name) r.displayName = peer.name; // pseudo changé par le joueur
            if (r.ownerId == 0 && r.IsLocalHuman && r.displayName != net.LocalName) r.displayName = net.LocalName;
            w.Write((short)(peer?.impulseSeq ?? 0));
            NetSession.WriteV3(w, peer?.impulse ?? Vector3.zero);
            w.Write((short)r.Checkpoint);
            w.Write(r.FinishTime);
        }
        return ms.ToArray();
    }

    // ---------------------------------------------------------------- Côté client

    void ApplySnapshot(BinaryReader rd)
    {
        var phase = (GamePhase)rd.ReadByte();
        Mode = (GameMode)rd.ReadByte();
        int mapId = rd.ReadByte();
        bool mapChanged = CurrentMap == null || CurrentMap.id != mapId;
        if (mapChanged) LoadMap(mapId);
        TimeLeft = rd.ReadSingle();
        RoundLength = rd.ReadSingle();
        HideNames = rd.ReadBoolean();

        int ln = rd.ReadByte();
        lobbyNames.Clear();
        lobbyLooks.Clear();
        for (int i = 0; i < ln; i++)
        {
            lobbyNames.Add(rd.ReadString());
            lobbyLooks.Add(rd.ReadInt32());
        }

        int n = rd.ReadByte();
        var seen = new HashSet<int>();
        var pendingIt = new List<(TagRunner r, bool it, int by, float frozen)>();

        for (int i = 0; i < n; i++)
        {
            int netId = rd.ReadInt16();
            int ownerId = rd.ReadInt16();
            var look = CharacterLook.Unpack(rd.ReadInt32());
            bool human = rd.ReadBoolean();
            string name = rd.ReadString();
            string sign = rd.ReadString();
            int elimOrder = rd.ReadInt16();
            Vector3 pos = NetSession.ReadV3(rd);
            float yaw = rd.ReadSingle();
            byte flags = rd.ReadByte();
            float frozen = rd.ReadSingle();
            float free = rd.ReadSingle();
            float itTime = rd.ReadSingle();
            int tags = rd.ReadInt16();
            int slaps = rd.ReadInt16();
            int hits = rd.ReadInt16();
            int spawnSeq = rd.ReadInt16();
            int lastTagger = rd.ReadInt16();
            int impSeq = rd.ReadInt16();
            Vector3 imp = NetSession.ReadV3(rd);
            int checkpoint = rd.ReadInt16();
            float finish = rd.ReadSingle();

            seen.Add(netId);
            bool own = ownerId == net.MyId;

            if (!byNetId.TryGetValue(netId, out var r) || r == null)
            {
                if (own)
                {
                    // Nouvelle manche : l'ancien coureur de ce PC disparaît avant de créer le nouveau
                    foreach (var old in Locals.ToList()) if (old.runner) RemoveRunner(old.runner);
                    Locals.Clear();
                    AddLocalSlot(0, 1, new CombinedInput(), name, look, sign, netId, ownerId);
                    r = Locals[0].runner;
                    Locals[0].parkour.Teleport(pos, yaw);
                    r.StartPos = pos;
                    r.StartYaw = yaw;
                }
                else
                {
                    r = factory.CreateProxy(name, look, sign, human, false);
                    r.ownerId = ownerId;
                    Register(r, netId);
                    r.GetComponent<NetProxy>().SetTarget(pos, yaw, true);
                }
                r.SpawnSeq = spawnSeq;
                r.LastImpulseSeq = impSeq;
                r.SlapCount = slaps;
                r.HitCount = hits;
            }
            if (r.displayName != name) r.displayName = name; // pseudo changé dans le salon

            if (own)
            {
                if (spawnSeq != r.SpawnSeq || mapChanged)
                {
                    // Nouvelle manche, nouvelle carte ou replacement par l'hôte : départ et course remis à zéro
                    r.SpawnSeq = spawnSeq;
                    Locals[0].parkour.Teleport(pos, yaw);
                    r.StartPos = pos;
                    r.StartYaw = yaw;
                    r.Checkpoint = checkpoint;
                    r.FinishTime = finish;
                    r.RaceStarted = false;
                    r.RaceOffset = 0f;
                }
                if (impSeq != r.LastImpulseSeq)
                {
                    r.LastImpulseSeq = impSeq;
                    r.AddImpulse(imp);
                }
            }
            else
            {
                var px = r.GetComponent<NetProxy>();
                bool snap = spawnSeq != r.SpawnSeq;
                r.SpawnSeq = spawnSeq;
                if (px) px.SetTarget(pos, yaw, snap);
                if (r.visual) r.visual.SetCrouched((flags & 2) != 0);
                if (slaps > r.SlapCount && r.visual) r.visual.TriggerSwing();
                r.SlapCount = slaps;
                r.Checkpoint = checkpoint;
                r.FinishTime = finish;
            }

            if (hits > r.HitCount)
            {
                r.Flash();
                if (!own) AudioSource.PlayClipAtPoint(Sfx.Clap, pos + Vector3.up, 0.9f);
            }
            r.HitCount = hits;

            r.FreeTime = free;
            r.ItTime = itTime;
            r.TagsMade = tags;
            r.EliminatedOrder = elimOrder;
            bool eliminated = (flags & 4) != 0;
            if (eliminated != r.Eliminated)
            {
                if (eliminated) OnExploded(r, r.Center);
                r.SetEliminated(eliminated);
            }
            bool isIt = (flags & 1) != 0;
            if (isIt != r.IsIt) pendingIt.Add((r, isIt, lastTagger, frozen));
        }

        // Coureurs disparus de l'état de l'hôte
        foreach (var r in TagRunner.All.ToList())
        {
            if (r != null && !seen.Contains(r.netId))
            {
                RemoveRunner(r);
                Locals.RemoveAll(s => s.runner == r || s.runner == null);
            }
        }

        // Rôles appliqués après la création de tout le monde (pour retrouver qui a touché qui)
        foreach (var (r, it, by, frozen) in pendingIt)
        {
            TagRunner tagger = by >= 0 && byNetId.TryGetValue(by, out var t) ? t : null;
            r.SetIt(it, tagger, frozen);
            if (it) OnBecameIt(r, tagger);
        }

        if (phase != Phase)
        {
            Phase = phase;
            if (phase == GamePhase.Playing) { Paused = false; ResetParkourRound(); }
            if (phase == GamePhase.Over) Log("[Jeu du Chat] Fin de la manche : " + ResultsHeadline());
            if (phase == GamePhase.Lobby && Locals.Count > 0) DestroyRunners();
        }
    }

    void OnDisconnected(string reason)
    {
        if (HandleDisconnect(reason)) return;
        Log("[Réseau] " + reason);
        StopSession();
        ShowStatus(reason);
    }
}
