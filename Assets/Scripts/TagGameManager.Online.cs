using UnityEngine;

/// <summary>
/// Partie en ligne qui survit aux coupures :
/// - un client qui perd la connexion se reconnecte tout seul au même salon (3 essais) ;
/// - un hôte qui quitte la partie la passe à un autre joueur, qui crée un nouveau salon où les autres sont envoyés.
/// </summary>
public partial class TagGameManager
{
    // Reconnexion automatique (client)
    string reconnectCode;
    int reconnectTries;
    float reconnectAt = -1f;

    // Passage de l'hôte (côté hôte qui s'en va)
    bool leaving;
    float leaveDeadline = -1f, leaveAt = -1f;
    NetSession.Peer successor;

    // Passage de l'hôte (côté joueur qui reprend la partie)
    NetSession pendingHost;

    void HookOnline()
    {
        net.PeerNewCode += OnPeerNewCode;
        net.MigrateRequested += OnMigrateRequested;
        net.MoveTo += OnMoveTo;
    }

    /// <summary>Quitter la partie depuis un menu : l'hôte passe la main s'il y a d'autres joueurs.</summary>
    public void LeaveSession()
    {
        if (leaving) return;
        if (Session == SessionType.Host && net != null && net.UsesRelay && net.Ready && net.Peers.Count > 0)
        {
            leaving = true;
            successor = net.Peers[0];
            leaveDeadline = Time.realtimeSinceStartup + 10f;
            net.SendMigrate(successor);
            ShowStatus($"Passage de l'hôte à {successor.name}…");
            Log($"[Réseau] Passage de l'hôte à {successor.name}");
            return;
        }
        StopSession();
    }

    void OnPeerNewCode(NetSession.Peer p, string code)
    {
        if (!leaving || p != successor || string.IsNullOrEmpty(code)) return;
        net.SendMoveTo(code, p.name, p);
        Log($"[Réseau] {p.name} reprend la partie (code {code})");
        leaveAt = Time.realtimeSinceStartup + 0.8f; // laisse le temps au message de partir
    }

    /// <summary>Ce client devient le nouvel hôte : il ouvre un salon et envoie son code à l'ancien hôte.</summary>
    async void OnMigrateRequested()
    {
        if (pendingHost != null || Session != SessionType.Client) return;
        ShowStatus("L'hôte s'en va : tu reprends la partie…");
        var s = new NetSession { LocalLook = PlayerLook.Pack(), LocalSign = PlayerSign };
        bool ok = await s.StartRelayHost(PlayerName);
        if (!ok || net == null || Session != SessionType.Client)
        {
            s.Shutdown(false);
            return;
        }
        pendingHost = s;
        net.SendNewCode(s.JoinCode);
        Log($"[Réseau] Nouveau salon prêt pour la reprise : {s.JoinCode}");
    }

    /// <summary>L'hôte part et un autre joueur a repris la partie : on le rejoint.</summary>
    void OnMoveTo(string code, string newHost)
    {
        if (pendingHost != null) return;
        ShowStatus($"{newHost} devient l'hôte : connexion…");
        Log($"[Réseau] Changement d'hôte : {newHost} (code {code})");
        reconnectTries = 0;
        JoinWithCode(code);
    }

    /// <summary>Le nouveau salon devient la partie en cours (même mode, même carte, même durée).</summary>
    void AdoptPendingHost()
    {
        var s = pendingHost;
        pendingHost = null;
        var keepMode = Mode;
        int keepMap = MapId;
        float keepLength = RoundLength;
        StopSession();
        net = s;
        HookNet();
        Session = SessionType.Host;
        Phase = GamePhase.Lobby;
        Mode = keepMode;
        MapId = keepMap;
        RoundLength = keepLength;
        autoStartWhenPeer = true; // la partie repart dès que les autres sont arrivés
        ShowStatus($"Tu es le nouvel hôte (code {s.JoinCode}).");
        Log($"[Réseau] Je suis le nouvel hôte, code {s.JoinCode}");
    }

    /// <summary>À appeler à chaque image.</summary>
    void UpdateOnline()
    {
        float now = Time.realtimeSinceStartup;
        if (pendingHost != null) pendingHost.Poll(); // les autres arrivent déjà dans le nouveau salon

        if (leaving && (now >= leaveDeadline || (leaveAt > 0f && now >= leaveAt)))
        {
            leaving = false;
            StopSession();
        }

        if (net != null && net.Connected) reconnectTries = 0;
        // Pseudo et apparence changés en cours de route : envoyés avec le signe de vie (client) ou l'état (hôte)
        if (net != null)
        {
            net.LocalLook = PlayerLook.Pack();
            net.LocalSign = PlayerSign;
            string clean = NetSession.Clean(PlayerName);
            if (!string.IsNullOrEmpty(clean)) net.LocalName = clean;
        }
        if (reconnectAt > 0f && Time.time >= reconnectAt)
        {
            reconnectAt = -1f;
            Log($"[Réseau] Reconnexion au salon {reconnectCode} (essai {reconnectTries}/3)");
            JoinWithCode(reconnectCode);
        }
    }

    /// <summary>Coupure : nouveau hôte, ou reconnexion automatique, sinon retour au menu.</summary>
    bool HandleDisconnect(string reason)
    {
        if (pendingHost != null) { AdoptPendingHost(); return true; }
        bool retry = Session == SessionType.Client && net != null && net.UsesRelay && net.WasConnected
                     && !reason.Contains("fermé") && reconnectTries < 3;
        if (!retry) return false;
        reconnectCode = net.JoinCode;
        reconnectTries++;
        StopSession();
        reconnectAt = Time.time + 1.5f;
        ShowStatus($"Connexion perdue : reconnexion ({reconnectTries}/3)…");
        Log($"[Réseau] Connexion perdue, nouvel essai dans 1,5 s");
        return true;
    }

    void ResetOnlineState()
    {
        leaving = false;
        leaveAt = leaveDeadline = -1f;
        successor = null;
    }
}
