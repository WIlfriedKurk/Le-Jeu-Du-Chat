using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public enum GameMode { Classique, Contamination, Bombe, Parkour, BacASable }
public enum GamePhase { Menu, Lobby, Playing, Over }
public enum SessionType { None, Local, Host, Client }

/// <summary>Un joueur humain sur ce PC (plusieurs en écran partagé).</summary>
public class LocalSlot
{
    public int index;
    public TagRunner runner;
    public PlayerParkour parkour;
    public Camera cam;
    public PlayerInputSource input;
    public string banner;
    public Color bannerColor;
    public float bannerUntil;
}

/// <summary>
/// Cœur du jeu : sessions (local, hôte, client), modes de jeu, règles, scores.
/// L'interface est dans TagGameManager.Hud.cs et TagGameManager.Menu.cs, le réseau dans TagGameManager.Net.cs.
/// </summary>
[DefaultExecutionOrder(-100)]
public partial class TagGameManager : MonoBehaviour
{
    public static TagGameManager Instance { get; private set; }

    [Header("Références")]
    public RunnerFactory factory;
    public Camera menuCamera;
    public MapKit mapKit;

    /// <summary>Carte choisie dans le menu, et carte actuellement construite.</summary>
    [HideInInspector] public int MapId;
    public MapInfo CurrentMap { get; private set; }

    /// <summary>Apparence du joueur 1 (écran Personnage).</summary>
    [HideInInspector] public CharacterLook PlayerLook = CharacterLook.Default(0);
    [HideInInspector] public string PlayerSign = "";

    /// <summary>Option de lancement : cacher les pseudos pendant la partie (révélés à la fin).</summary>
    [HideInInspector] public bool HideNames;

    [Header("Règles")]
    [Tooltip("Temps d'immobilité du premier chat au début de la manche")]
    public float startFreeze = 3f;
    [Tooltip("Mode classique : temps d'immobilité du nouveau chat")]
    public float tagFreeze = 1.5f;
    [Tooltip("Contamination : temps d'immobilité d'un joueur qui vient d'être contaminé")]
    public float contaminationFreeze = 1f;
    [Tooltip("Mode classique : le nouveau chat ne peut pas retoucher tout de suite celui qui l'a touché")]
    public float noTagBackTime = 3f;
    [Tooltip("Mode Bombe : durée de la mèche (le porteur explose quand elle arrive à zéro)")]
    public float bombFuse = 30f;
    [Tooltip("Mode Bombe : immobilité de celui qui reçoit la bombe")]
    public float bombFreeze = 1f;
    public float arenaHalfSize = 40f;

    public const int MaxRunners = 14;

    // Réglages choisis dans le menu
    [HideInInspector] public GameMode Mode = GameMode.Classique;
    [HideInInspector] public float RoundLength = 180f;
    [HideInInspector] public int BotCount = 4;
    [HideInInspector] public int LocalPlayerCount = 1;

    public GamePhase Phase { get; private set; } = GamePhase.Menu;
    public SessionType Session { get; private set; } = SessionType.None;
    public float TimeLeft { get; private set; }
    public bool Paused { get; private set; }

    public bool IsAuthority => Session != SessionType.Client;
    public bool IsOnline => Session == SessionType.Host || Session == SessionType.Client;
    public bool CanPlay => Phase == GamePhase.Playing && !Paused;
    public bool IsOver => Phase == GamePhase.Over;

    public readonly List<LocalSlot> Locals = new List<LocalSlot>();
    readonly Dictionary<int, TagRunner> byNetId = new Dictionary<int, TagRunner>();
    int nextNetId;

    string globalBanner;
    Color globalBannerColor = Color.yellow;
    float globalBannerUntil;
    string statusMessage;
    float statusUntil;

    // Tests automatiques (arguments de la ligne de commande)
    bool journal;
    float nextJournal;
    float quitAt = -1f;

    void Awake()
    {
        Instance = this;
        // Le jeu doit continuer quand la fenêtre n'a pas le focus, sinon les autres joueurs sont déconnectés
        Application.runInBackground = true;
        // Optimisation : ombres moins lointaines, deux cascades, synchronisation verticale
        QualitySettings.shadowDistance = 70f;
        QualitySettings.shadowCascades = 2;
        QualitySettings.vSyncCount = 1;
        Application.targetFrameRate = -1;
        LoadPrefs();
        var args = System.Environment.GetCommandLineArgs();
        journal = HasArg(args, "-journal");
    }

    void OnDestroy()
    {
        StopSession();
        if (Instance == this) Instance = null;
    }

    void OnApplicationQuit() { StopSession(); }

    void Start()
    {
        var args = System.Environment.GetCommandLineArgs();
        string mode = ArgValue(args, "-mode");
        if (mode != null)
        {
            string m = mode.ToLowerInvariant();
            Mode = m.StartsWith("cont") ? GameMode.Contamination : m.StartsWith("bomb") ? GameMode.Bombe : m.StartsWith("park") ? GameMode.Parkour : m.StartsWith("bac") || m.StartsWith("sand") ? GameMode.BacASable : GameMode.Classique;
        }
        string q = ArgValue(args, "-quitafter");
        if (q != null && float.TryParse(q, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float secs))
            quitAt = Time.realtimeSinceStartup + secs;
        string bots = ArgValue(args, "-bots");
        if (bots != null && int.TryParse(bots, out int nb)) BotCount = Mathf.Clamp(nb, 0, 10);
        string map = ArgValue(args, "-carte");
        if (map != null && int.TryParse(map, out int mapArg))
        {
            MapId = Mathf.Clamp(mapArg, 0, MapLibrary.Count - 1);
            if (MapLibrary.IsParkour(MapId)) Mode = GameMode.Parkour;
            else if (MapId == MapLibrary.SandboxId) Mode = GameMode.BacASable;
            else if (Mode == GameMode.Parkour || Mode == GameMode.BacASable) Mode = GameMode.Classique;
        }
        if (!MapLibrary.Fits(MapId, Mode)) MapId = MapLibrary.FirstFor(Mode);
        LoadMap(MapId);

        string joueurs = ArgValue(args, "-joueurs");
        NetSession.ForceWebSocket = HasArg(args, "-ws");
        string pseudoArg = ArgValue(args, "-pseudo");
        if (pseudoArg != null) { PlayerName = pseudoArg; pseudoFromArgs = true; } // test uniquement, jamais enregistré
        if (HasArg(args, "-testclassement")) { StartCoroutine(OnlineLeaderboard.Test()); return; }
        if (HasArg(args, "-testparcours"))
        {
            var test = gameObject.AddComponent<ParkourTest>();
            test.manager = this;
            StartCoroutine(test.Run(map != null && MapLibrary.IsParkour(MapId) ? new[] { MapId } : new[] { 5, 6, 7, 8, 9, 11 }));
            return;
        }
        if (HasArg(args, "-auditmaps"))
        {
            var audit = gameObject.AddComponent<MapAudit>();
            audit.manager = this;
            StartCoroutine(audit.Run());
            return;
        }
        string replay = ArgValue(args, "-testreplay");
        if (replay != null && float.TryParse(replay, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float rs)) testReplayAt = rs;
        string tl = ArgValue(args, "-testleave"), td = ArgValue(args, "-testdrop");
        if (tl != null) testLeaveAt = float.Parse(tl, System.Globalization.CultureInfo.InvariantCulture);
        if (td != null) testDropAt = float.Parse(td, System.Globalization.CultureInfo.InvariantCulture);
        string joinCode = ArgValue(args, "-code");
        if (HasArg(args, "-autocode")) { HostWithCode(); autoStartWhenPeer = !HasArg(args, "-noautostart"); }
        else if (joinCode != null) JoinWithCode(joinCode);
        else if (HasArg(args, "-autolocal") || joueurs != null)
            StartLocal(joueurs != null && int.TryParse(joueurs, out int nj) ? nj : 1);
        else if (HasArg(args, "-autohost")) { StartHost(NetSession.DefaultPort, "Hôte test"); autoStartWhenPeer = true; }
        else
        {
            string ip = ArgValue(args, "-autojoin");
            if (ip != null) JoinGame(ip, NetSession.DefaultPort, "Client test");
        }
    }

    bool autoStartWhenPeer;
    float testReplayAt = -1f, testLeaveAt = -1f, testDropAt = -1f;

    /// <summary>Tests en ligne : -testleave N (l'hôte quitte et passe la main), -testdrop N (le client perd la connexion).</summary>
    void UpdateNetTests()
    {
        if (testLeaveAt > 0f && Time.time >= testLeaveAt && Session == SessionType.Host)
        {
            testLeaveAt = -1f;
            Log("[Journal] Test : l'hôte quitte la partie");
            LeaveSession();
        }
        if (testDropAt > 0f && Time.time >= testDropAt && Session == SessionType.Client && net != null && net.Connected)
        {
            testDropAt = -1f;
            Log("[Journal] Test : coupure de connexion");
            net.Shutdown(false);
            OnDisconnected("Connexion perdue avec l'hôte.");
        }
    }
    float autoStartAt = -1f;

    static bool HasArg(string[] args, string name) => System.Array.IndexOf(args, name) >= 0;

    static string ArgValue(string[] args, string name)
    {
        int i = System.Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    // ---------------------------------------------------------------- Boucle

    void Update()
    {
        float dt = Time.deltaTime;

        if (net != null) net.Poll();

        foreach (var s in Locals)
        {
            if (s.input == null) continue;
            s.input.Poll(dt);
            if (!CanPlay) s.input.Clear();
        }

        HandleGlobalKeys();
        UpdateCursor();
        UpdateMenuCamera(dt);

        if (IsAuthority && Phase == GamePhase.Playing && !Paused) TickRules(dt);
        UpdateParkourLocal();
        UpdateGhost();
        UpdateOnline();
        UpdateNetTests();
        UpdateBombVisuals();
        if (net != null) TickNet(dt);

        if (autoStartWhenPeer && Phase == GamePhase.Lobby && net != null && net.Peers.Count > 0)
        {
            if (autoStartAt < 0f) autoStartAt = Time.time + 1f;
            else if (Time.time >= autoStartAt) { autoStartWhenPeer = false; BeginOnlineRound(); }
        }

        // Test : -testreplay N : l'hôte relance sur une autre carte de parcours au bout de N secondes
        if (testReplayAt > 0f && Time.time >= testReplayAt && Phase == GamePhase.Playing && IsAuthority)
        {
            testReplayAt = -1f;
            NextMode = Mode;
            NextMap = Mode == GameMode.Parkour ? (MapId == 5 ? 6 : 5) : (MapId + 1) % 5;
            Log($"[Journal] Test : relance sur la carte {NextMap}");
            Replay();
        }

        if (journal) WriteJournal();
        if (quitAt > 0f && Time.realtimeSinceStartup >= quitAt)
        {
            quitAt = -1f;
            StopSession();
            Application.Quit();
        }
    }

    // ---------------------------------------------------------------- Pour l'interface

    bool showOnlineMenu;

    /// <summary>Mis par l'interface : Échap est utilisé par un écran ouvert par-dessus le jeu.</summary>
    [HideInInspector] public bool UiBlocksEscape;

    /// <summary>Menu ouvert pendant une partie en ligne (le jeu continue derrière).</summary>
    public bool ShowOnlineMenu => showOnlineMenu;

    public event System.Action<string, Color> Toast;

    public string Status => Time.time < statusUntil ? statusMessage : null;

    public void Resume()
    {
        Paused = false;
        showOnlineMenu = false;
        mouseNeedsClick = false;
    }

    public void OpenMenuInGame()
    {
        if (Session == SessionType.Local && Phase == GamePhase.Playing) Paused = true;
        else showOnlineMenu = true;
    }

    void HandleGlobalKeys()
    {
        bool pausePressed = Input.GetKeyDown(KeyCode.Escape) || Bindings.Down(GameAction.Pause);
        for (int pad = 1; pad <= 4; pad++)
            if (Input.GetKeyDown((KeyCode)((int)KeyCode.Joystick1Button0 + (pad - 1) * 20 + 7))) pausePressed = true;

        if (UiBlocksEscape) pausePressed = false; // Échap sert à l'interface (options ouvertes, touche en attente)
        if (pausePressed && Phase == GamePhase.Playing)
        {
            if (Session == SessionType.Local && Phase == GamePhase.Playing) Paused = !Paused;
            else showOnlineMenu = !showOnlineMenu;
        }

        if (Phase == GamePhase.Over && IsAuthority && (Bindings.Down(GameAction.Checkpoint) || Bindings.Down(GameAction.Recommencer)) && !UiBlocksEscape) Replay();
    }

    public bool HasMouseLocal => Locals.Any(s => s.input != null && s.input.UsesMouse);

    void UpdateCursor()
    {
        bool wantLock = Phase == GamePhase.Playing && !Paused && !showOnlineMenu && HasMouseLocal;
        if (!wantLock)
        {
            if (Cursor.lockState != CursorLockMode.None) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            mouseNeedsClick = true;
            return;
        }
        // La souris est capturée tout de suite (plus besoin de cliquer), dès que la fenêtre du jeu est active
        if (Cursor.lockState != CursorLockMode.Locked && Application.isFocused)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            mouseNeedsClick = false;
        }
    }

    bool mouseNeedsClick = true;

    void UpdateMenuCamera(float dt)
    {
        if (menuCamera == null) return;
        bool show = Locals.Count == 0;
        if (menuCamera.gameObject.activeSelf != show) menuCamera.gameObject.SetActive(show);
        if (!show) return;
        float half = CurrentMap != null ? CurrentMap.half : 40f;
        float a = Time.time * 0.08f;
        menuCamera.transform.position = new Vector3(Mathf.Cos(a) * (half + 8f), half * 0.65f, Mathf.Sin(a) * (half + 8f));
        menuCamera.transform.LookAt(new Vector3(0f, 0f, 0f));
    }

    // ---------------------------------------------------------------- Bombe (affichage sur tous les PC)

    float nextBeep;

    void UpdateBombVisuals()
    {
        bool bomb = Mode == GameMode.Bombe && Phase == GamePhase.Playing;
        float fuse01 = bombFuse > 0f ? Mathf.Clamp01(TimeLeft / bombFuse) : 0f;
        TagRunner holder = null;
        foreach (var r in TagRunner.All)
        {
            bool on = bomb && r.IsIt && !r.Eliminated;
            if (r.visual) r.visual.SetBomb(on, fuse01);
            if (on) holder = r;
            if (Mode == GameMode.Bombe && r.itMarker && r.itMarker.activeSelf) r.itMarker.SetActive(false);
        }
        if (holder != null && Time.time >= nextBeep)
        {
            // Bip de plus en plus rapide : on entend où est la bombe
            nextBeep = Time.time + Mathf.Lerp(0.15f, 1.1f, fuse01);
            AudioSource.PlayClipAtPoint(Sfx.Beep, holder.Center + Vector3.up, 0.55f);
        }
    }

    // ---------------------------------------------------------------- Cartes

    /// <summary>Construit la carte demandée (et détruit l'ancienne).</summary>
    public void LoadMap(int id)
    {
        id = Mathf.Clamp(id, 0, MapLibrary.Count - 1);
        MapId = id;
        if (CurrentMap != null && CurrentMap.id == id && CurrentMap.root != null) return;
        if (CurrentMap != null && CurrentMap.root != null) Destroy(CurrentMap.root);
        if (mapKit == null) { Debug.LogWarning("[Jeu du Chat] Aucun MapKit : carte non construite"); return; }
        CurrentMap = MapLibrary.Build(id, mapKit);
        arenaHalfSize = CurrentMap.half;
        Log($"[Jeu du Chat] Carte chargée : {CurrentMap.name}");
    }

    /// <summary>Choix de carte depuis le menu ou le salon (l'hôte décide en ligne).</summary>
    public void SetMap(int id)
    {
        if (Session == SessionType.Client) return;
        MapId = Mathf.Clamp(id, 0, MapLibrary.Count - 1);
        if (Phase == GamePhase.Menu || Phase == GamePhase.Lobby) LoadMap(MapId);
    }

    // ---------------------------------------------------------------- Règles (hôte ou partie locale)

    void TickRules(float dt)
    {
        // Bac à sable : pas de chrono, pas de chat, la partie ne finit jamais (on quitte par le menu)
        if (Mode == GameMode.BacASable) { TimeLeft = RoundLength; return; }
        TimeLeft -= dt;
        var all = TagRunner.All;
        foreach (var r in all)
        {
            if (r.Eliminated) continue;
            if (r.IsIt) r.ItTime += dt;
            else r.FreeTime += dt;
        }

        if (Mode == GameMode.Parkour) { TickParkourRules(); return; }

        var living = TagRunner.Living.ToList();
        if (living.Count > 0 && !living.Any(r => r.IsIt))
            MakeIt(living[Random.Range(0, living.Count)], null, startFreeze);

        if (Mode == GameMode.Bombe)
        {
            if (living.Count <= 1 && all.Count > 1) { EndRound(); return; }
            if (TimeLeft <= 0f)
            {
                var holder = living.FirstOrDefault(r => r.IsIt);
                if (holder != null) Explode(holder);
            }
            return;
        }

        if (Mode == GameMode.Contamination && all.Count > 1 && all.All(r => r.IsIt)) EndRound();
        else if (TimeLeft <= 0f) EndRound();
    }

    int eliminationCounter;

    /// <summary>Mode Bombe : le porteur explose, devient spectateur, la bombe repart vers quelqu'un d'autre.</summary>
    void Explode(TagRunner holder)
    {
        eliminationCounter++;
        holder.EliminatedOrder = eliminationCounter;
        Vector3 at = holder.Center;
        holder.SetEliminated(true);
        OnExploded(holder, at);
        Log($"[Journal] {holder.displayName} a explosé ({TagRunner.Living.Count()} en vie)");

        var living = TagRunner.Living.ToList();
        if (living.Count <= 1) { EndRound(); return; }
        TimeLeft = bombFuse;
        MakeIt(living[Random.Range(0, living.Count)], null, startFreeze * 0.8f);
    }

    /// <summary>Effets d'une explosion (sur tous les PC).</summary>
    void OnExploded(TagRunner r, Vector3 at)
    {
        Fx.Explosion(at);
        foreach (var s in Locals)
        {
            float d = s.runner ? Vector3.Distance(s.runner.transform.position, at) : 99f;
            if (s.parkour && d < 18f) s.parkour.AddShake(Mathf.Lerp(2.2f, 0.3f, d / 18f));
            if (s.runner == r) SetBanner(s, "BOUM ! Tu as explosé… tu regardes la suite.", new Color(1f, 0.35f, 0.3f), 3f);
        }
        ShowGlobal($"{NameOf(r)} a explosé !", new Color(1f, 0.35f, 0.3f), 2.5f);
    }

    void EndRound()
    {
        TimeLeft = Mathf.Max(0f, TimeLeft);
        Phase = GamePhase.Over;
        Paused = false;
        NextMode = Mode;
        NextMap = MapId;
        Log("[Jeu du Chat] Fin de la manche : " + ResultsHeadline());
    }

    /// <summary>Nouvelle manche avec les mêmes joueurs : tout le monde revient au départ.</summary>
    public void ResetRound()
    {
        if (!IsAuthority) return;
        TimeLeft = Mode == GameMode.Bombe ? bombFuse : RoundLength;
        Paused = false;
        eliminationCounter = 0;
        var list = TagRunner.All.ToList();
        // Points de départ mélangés à chaque manche
        var order = Enumerable.Range(0, list.Count).OrderBy(_ => Random.value).ToList();
        for (int i = 0; i < list.Count; i++)
        {
            var r = list[i];
            r.ResetStats();
            r.SetIt(false, null, 0f);
            SpawnPoint(order[i], list.Count, out Vector3 pos, out float yaw);
            r.StartPos = pos;
            r.StartYaw = yaw;
            TeleportRunner(r, pos, yaw);
            r.SpawnSeq = NextSpawnSeq(); // toujours une nouvelle valeur, même si le coureur vient d'être recréé
        }
        Phase = GamePhase.Playing;
        ResetParkourRound();
        if (list.Count > 0 && Mode != GameMode.Parkour && Mode != GameMode.BacASable) MakeIt(list[Random.Range(0, list.Count)], null, startFreeze);
        string intro = Mode == GameMode.BacASable ? "Bac à sable : essaie tout, sans chrono !"
            : Mode == GameMode.Parkour ? "Parkour : atteins l'arrivée le plus vite possible !"
            : Mode == GameMode.Classique ? "Chat classique : évite d'être le chat !"
            : Mode == GameMode.Contamination ? "Contamination : survis le plus longtemps !"
            : $"Bombe : refile-la avant {bombFuse:0} secondes !";
        ShowGlobal(intro, Color.white, 2.5f);
    }

    int spawnSeqCounter;

    /// <summary>Numéro de placement jamais réutilisé : le client sait qu'il doit se replacer (nouvelle manche, nouvelle carte).</summary>
    int NextSpawnSeq()
    {
        spawnSeqCounter = spawnSeqCounter >= 30000 ? 1 : spawnSeqCounter + 1;
        return spawnSeqCounter;
    }

    static void TeleportRunner(TagRunner r, Vector3 pos, float yaw)
    {
        var pk = r.GetComponent<PlayerParkour>();
        if (pk) { pk.Teleport(pos, yaw); return; }
        var bot = r.GetComponent<BotBrain>();
        if (bot) { bot.Teleport(pos, yaw); return; }
        var px = r.GetComponent<NetProxy>();
        if (px) px.SetTarget(pos, yaw, true);
    }

    public void SpawnPoint(int i, int n, out Vector3 pos, out float yaw)
    {
        var spawns = CurrentMap != null ? CurrentMap.spawns : null;
        if (spawns != null && spawns.Count > 0)
        {
            pos = spawns[i % spawns.Count];
            if (i >= spawns.Count) pos += new Vector3(Random.Range(-1.5f, 1.5f), 0f, Random.Range(-1.5f, 1.5f));
        }
        else
        {
            float a = i / (float)Mathf.Max(1, n) * Mathf.PI * 2f + 0.3f;
            pos = new Vector3(Mathf.Cos(a) * 7f, 0.05f, Mathf.Sin(a) * 7f);
        }
        // Regarde vers l'extérieur : on fuit tout de suite (sauf direction imposée par la carte)
        if (CurrentMap != null && !float.IsNaN(CurrentMap.spawnYaw)) { yaw = CurrentMap.spawnYaw; return; }
        yaw = new Vector2(pos.x, pos.z).sqrMagnitude > 0.01f ? Mathf.Atan2(pos.x, pos.z) * Mathf.Rad2Deg : Random.Range(0f, 360f);
    }

    void MakeIt(TagRunner r, TagRunner by, float freeze)
    {
        r.SetIt(true, by, freeze);
        r.NoTagBackUntil = Time.time + noTagBackTime;
        OnBecameIt(r, by);
    }

    /// <summary>Appelé par Slap.TrySlap sur n'importe quel PC.</summary>
    public void RequestSlap(TagRunner from, TagRunner to, Vector3 push)
    {
        if (IsAuthority) ApplySlap(from, to, push);
        else
        {
            to.Flash();
            if (to.visual) to.visual.Hit();
            if (net != null) net.SendSlap(from.netId, to.netId, push);
        }
    }

    void ApplySlap(TagRunner from, TagRunner to, Vector3 push)
    {
        if (to.Eliminated || from.Eliminated) return;
        to.AddImpulse(push);
        to.Flash();
        to.HitCount++;
        if (to.visual) to.visual.Hit();
        Fx.Pow(to.Center + Vector3.up * 0.3f);

        if (Phase != GamePhase.Playing || !from.IsIt || from.IsFrozen || to.IsIt) return;

        if (Mode == GameMode.Classique || Mode == GameMode.Bombe)
        {
            if (to == from.LastTagger && Time.time < from.NoTagBackUntil)
            {
                ShowFor(from, "Pas de retour immédiat !", Color.white, 1.2f);
                return;
            }
            from.TagsMade++;
            to.TimesTagged++;
            from.SetIt(false, null, 0f);
            MakeIt(to, from, Mode == GameMode.Bombe ? bombFreeze : tagFreeze);
            Log($"[Journal] {from.displayName} a mis une claque à {to.displayName} : {(Mode == GameMode.Bombe ? "bombe passée" : "nouveau chat")}");
        }
        else
        {
            from.TagsMade++;
            to.TimesTagged++;
            MakeIt(to, from, contaminationFreeze);
            Log($"[Journal] {from.displayName} a contaminé {to.displayName} ({Survivors} survivant(s))");
        }
    }

    public int Survivors => TagRunner.All.Count(r => !r.IsIt && !r.Eliminated);
    public int ItCount => TagRunner.All.Count(r => r.IsIt && !r.Eliminated);
    public int AliveCount => TagRunner.All.Count(r => !r.Eliminated);

    /// <summary>Nom affiché pendant la partie (caché si l'option est active, révélé à la fin).</summary>
    public string NameOf(TagRunner r)
    {
        if (r == null) return "?";
        if (!HideNames || Phase == GamePhase.Over || r.IsLocalHuman) return r.displayName;
        return $"Coureur {r.netId + 1}";
    }

    /// <summary>Annonces quand quelqu'un devient chat (sur tous les PC).</summary>
    void OnBecameIt(TagRunner r, TagRunner by)
    {
        bool contamination = Mode == GameMode.Contamination;
        bool bomb = Mode == GameMode.Bombe;
        bool localConcerned = false;
        foreach (var s in Locals)
        {
            if (s.runner == r)
            {
                localConcerned = true;
                string text = bomb ? "TU AS LA BOMBE ! Refile-la vite !"
                    : contamination ? "CONTAMINÉ ! Attrape les survivants !"
                    : "TU ES LE CHAT ! Mets une claque à quelqu'un !";
                SetBanner(s, text, new Color(1f, 0.35f, 0.3f), 2.5f);
            }
            else if (by != null && s.runner == by)
            {
                localConcerned = true;
                string text = bomb ? $"Bombe refilée à {NameOf(r)} !"
                    : contamination ? $"Tu as contaminé {NameOf(r)} !"
                    : $"Touché ! {NameOf(r)} est le chat, fuis !";
                SetBanner(s, text, Color.white, 2f);
            }
        }
        if (!localConcerned || Locals.Count > 1)
        {
            string msg = bomb ? $"{NameOf(r)} a la bombe !"
                : contamination ? (by == null ? $"{NameOf(r)} est le premier chat !" : $"{NameOf(r)} est contaminé ! ({Survivors} survivant(s))")
                : $"{NameOf(r)} est le chat !";
            ShowGlobal(msg, Color.white, 1.8f);
        }
    }

    // ---------------------------------------------------------------- Sessions

    /// <summary>Partie sur ce PC : 1 à 4 joueurs en écran partagé + bots.</summary>
    public void StartLocal(int players)
    {
        StopSession();
        Session = SessionType.Local;
        LocalPlayerCount = Mathf.Clamp(players, 1, 4);
        SavePrefs();
        LoadMap(MapId);

        var rnd = new System.Random();
        for (int i = 0; i < LocalPlayerCount; i++)
        {
            PlayerInputSource input;
            if (LocalPlayerCount == 1) input = new CombinedInput();
            else if (i == 0) input = new KeyboardMouseInput();
            else input = new GamepadInput(i);
            string name = i == 0 ? PlayerName : $"Joueur {i + 1}";
            var look = i == 0 ? PlayerLook : CharacterLook.RandomFor(PlayerLook.color + i * 3, rnd);
            AddLocalSlot(i, LocalPlayerCount, input, name, look, i == 0 ? PlayerSign : "", nextNetId++, 0);
        }
        AddBots(Mode == GameMode.Parkour ? 0 : Mathf.Min(BotCount, MaxRunners - LocalPlayerCount), PlayerLook.color + 1); // pas de bots en course
        ResetRound();
    }

    public void StartHost(int port, string name)
    {
        StopSession();
        net = new NetSession { LocalLook = PlayerLook.Pack(), LocalSign = PlayerSign };
        if (!net.StartHost(port, name))
        {
            ShowStatus(net.Error);
            net = null;
            return;
        }
        HookNet();
        Session = SessionType.Host;
        Phase = GamePhase.Lobby;
        SavePrefs();
        Log($"[Réseau] Partie hébergée sur le port {port}");
    }

    public void JoinGame(string ip, int port, string name)
    {
        StopSession();
        net = new NetSession { LocalLook = PlayerLook.Pack(), LocalSign = PlayerSign };
        if (!net.StartClient(ip, port, name))
        {
            ShowStatus(net.Error);
            net = null;
            return;
        }
        HookNet();
        Session = SessionType.Client;
        Phase = GamePhase.Lobby;
        SavePrefs();
        Log($"[Réseau] Connexion à {ip}:{port}…");
    }

    /// <summary>Héberger par code (Unity Relay) : le salon s'ouvre, le code arrive quelques instants après.</summary>
    public async void HostWithCode()
    {
        StopSession();
        var s = new NetSession { LocalLook = PlayerLook.Pack(), LocalSign = PlayerSign };
        net = s;
        HookNet();
        Session = SessionType.Host;
        Phase = GamePhase.Lobby;
        SavePrefs();
        Log("[Réseau] Création d'un salon par code…");
        bool ok = await s.StartRelayHost(PlayerName);
        if (net != s) return; // annulé entre-temps
        if (!ok)
        {
            StopSession();
            ShowStatus(s.Error);
            return;
        }
        Log($"[Réseau] Salon créé, code : {s.JoinCode}");
    }

    /// <summary>Rejoindre avec le code de l'hôte.</summary>
    public async void JoinWithCode(string code)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        if (code.Length < 4) { ShowStatus("Entre le code donné par l'hôte."); return; }
        StopSession();
        var s = new NetSession { LocalLook = PlayerLook.Pack(), LocalSign = PlayerSign };
        net = s;
        HookNet();
        Session = SessionType.Client;
        Phase = GamePhase.Lobby;
        JoinAddress = code;
        SavePrefs();
        Log($"[Réseau] Connexion avec le code {code}…");
        bool ok = await s.StartRelayClient(code, PlayerName);
        if (net != s) return;
        if (!ok)
        {
            StopSession();
            ShowStatus(s.Error);
        }
    }

    /// <summary>L'hôte lance la manche depuis le salon.</summary>
    public void BeginOnlineRound()
    {
        if (Session != SessionType.Host) return;
        DestroyRunners();
        LoadMap(MapId);
        AddLocalSlot(0, 1, new CombinedInput(), net.LocalName, PlayerLook, PlayerSign, nextNetId++, 0);
        foreach (var p in net.Peers) CreateRemotePlayer(p);
        int humans = 1 + net.Peers.Count;
        AddBots(Mode == GameMode.Parkour ? 0 : Mathf.Min(BotCount, MaxRunners - humans), PlayerLook.color + 1 + net.Peers.Count);
        ResetRound();
    }

    public void StopSession()
    {
        ResetOnlineState();
        if (pendingHost != null) { pendingHost.Shutdown(); pendingHost = null; }
        if (net != null)
        {
            net.Shutdown();
            net = null;
        }
        DestroyRunners();
        nextNetId = 0;
        Session = SessionType.None;
        Phase = GamePhase.Menu;
        Paused = false;
        showOnlineMenu = false;
        lobbyNames.Clear();
    }

    void DestroyRunners()
    {
        foreach (var r in TagRunner.All.ToList())
        {
            if (r == null) continue;
            r.gameObject.SetActive(false); // sort tout de suite de la liste des coureurs
            Destroy(r.gameObject);
        }
        Locals.Clear();
        byNetId.Clear();
        // nextNetId n'est PAS remis à zéro ici : en ligne, une relance donne de nouveaux numéros,
        // sinon les clients prennent les nouveaux coureurs pour les anciens (mauvais pseudos)
    }

    void AddLocalSlot(int index, int count, PlayerInputSource input, string name, CharacterLook look, string sign, int netId, int ownerId)
    {
        var r = factory.CreateLocalHuman(index, count, input, name, look, sign);
        r.ownerId = ownerId;
        Register(r, netId);
        Locals.Add(new LocalSlot
        {
            index = index,
            runner = r,
            parkour = r.GetComponent<PlayerParkour>(),
            cam = r.GetComponentInChildren<Camera>(),
            input = input,
        });
    }

    void AddBots(int count, int firstColor)
    {
        var rnd = new System.Random();
        for (int i = 0; i < count; i++)
        {
            string name = RunnerFactory.BotNames[i % RunnerFactory.BotNames.Length];
            var look = CharacterLook.RandomFor((firstColor + i) % RunnerFactory.Palette.Length, rnd);
            var b = factory.CreateBot(name, look, look.sign ? CharacterLook.BotSigns[rnd.Next(CharacterLook.BotSigns.Length)] : "");
            b.ownerId = -1;
            Register(b, nextNetId++);
        }
    }

    void Register(TagRunner r, int netId)
    {
        r.netId = netId;
        byNetId[netId] = r;
    }

    public static Rect ViewportFor(int i, int n)
    {
        if (n <= 1) return new Rect(0f, 0f, 1f, 1f);
        if (n == 2) return i == 0 ? new Rect(0f, 0.5f, 1f, 0.5f) : new Rect(0f, 0f, 1f, 0.5f); // haut / bas
        float x = (i % 2) * 0.5f;
        float y = i < 2 ? 0.5f : 0f;
        return new Rect(x, y, 0.5f, 0.5f);
    }

    // ---------------------------------------------------------------- Annonces

    void SetBanner(LocalSlot s, string text, Color c, float duration)
    {
        s.banner = text;
        s.bannerColor = c;
        s.bannerUntil = Time.time + duration;
    }

    void ShowFor(TagRunner r, string text, Color c, float duration)
    {
        foreach (var s in Locals) if (s.runner == r) SetBanner(s, text, c, duration);
    }

    void ShowGlobal(string text, Color c, float duration)
    {
        globalBanner = text;
        globalBannerColor = c;
        globalBannerUntil = Time.time + duration;
        Toast?.Invoke(text, c);
    }

    public void ShowStatus(string text)
    {
        statusMessage = text;
        statusUntil = Time.time + 8f;
        Log("[Jeu du Chat] " + text);
    }

    // ---------------------------------------------------------------- Résultats

    /// <summary>Classement : le premier est le meilleur.</summary>
    public List<TagRunner> Ranking()
    {
        if (Mode == GameMode.Parkour) return ParkourRanking();
        if (Mode == GameMode.BacASable) return TagRunner.All.OrderBy(r => r.HitCount).ToList(); // le moins claqué en premier
        if (Mode == GameMode.Bombe)
            // Encore en vie d'abord, puis du dernier éliminé au premier
            return TagRunner.All.OrderBy(r => r.Eliminated ? 1 : 0).ThenByDescending(r => r.EliminatedOrder).ThenBy(r => r.ItTime).ToList();
        return Mode == GameMode.Classique
            ? TagRunner.All.OrderBy(r => r.ItTime).ToList()
            : TagRunner.All.OrderByDescending(r => r.FreeTime).ToList();
    }

    public string ResultsHeadline()
    {
        var rank = Ranking();
        if (rank.Count == 0) return "";
        if (Mode == GameMode.BacASable) return "Bac à sable";
        if (Mode == GameMode.Parkour)
            return rank[0].Finished ? $"Vainqueur : {rank[0].displayName} en {FormatRaceTime(rank[0].FinishTime)}" : "Personne n'a atteint l'arrivée…";
        if (Mode == GameMode.Bombe)
        {
            var alive = rank.Where(r => !r.Eliminated).ToList();
            return alive.Count == 1 ? $"Dernier debout : {alive[0].displayName} !" : "Plusieurs survivants : " + string.Join(", ", alive.Select(r => r.displayName));
        }
        if (Mode == GameMode.Classique)
        {
            var loser = rank[rank.Count - 1];
            return $"Perdant : {loser.displayName} (chat pendant {loser.ItTime:0} s)";
        }
        var survivors = rank.Where(r => !r.IsIt).ToList();
        if (survivors.Count > 0) return "Survivant(s) gagnant(s) : " + string.Join(", ", survivors.Select(r => r.displayName));
        return $"Dernier survivant : {rank[0].displayName} ({rank[0].FreeTime:0} s)";
    }

    // ---------------------------------------------------------------- Journal de test

    void Log(string msg)
    {
        if (journal || msg.StartsWith("[Jeu du Chat]") || msg.StartsWith("[Réseau]")) Debug.Log(msg);
    }

    void WriteJournal()
    {
        if (Time.time < nextJournal) return;
        nextJournal = Time.time + 2f;
        var sb = new System.Text.StringBuilder($"[Journal] t={Time.time:0.0} session={Session} phase={Phase} mode={Mode} reste={TimeLeft:0} |");
        foreach (var r in TagRunner.All)
        {
            var p = r.transform.position;
            sb.Append($" {r.displayName}#{r.netId}{(r.IsLocalHuman ? "(moi)" : "")}{(r.IsIt ? "[CHAT]" : "")}({p.x:0.0}/{p.y:0.0}/{p.z:0.0}) chat={r.ItTime:0}s libre={r.FreeTime:0}s;");
        }
        if (net != null) sb.Append($" | pairs={net.Peers.Count} connecté={net.Connected}");
        Debug.Log(sb.ToString());
    }

    // ---------------------------------------------------------------- Préférences

    public string PlayerName = "Joueur";
    bool pseudoFromArgs;
    public string JoinAddress = "127.0.0.1";
    public string PortText = NetSession.DefaultPort.ToString();

    void LoadPrefs()
    {
        PlayerName = PlayerPrefs.GetString("pseudo", "Joueur");
        JoinAddress = PlayerPrefs.GetString("ip", "127.0.0.1");
        PortText = PlayerPrefs.GetString("port", NetSession.DefaultPort.ToString());
        Mode = (GameMode)PlayerPrefs.GetInt("mode", 0);
        RoundLength = PlayerPrefs.GetFloat("duree", 180f);
        // Toujours une des durées du menu (2, 3, 5 ou 8 minutes)
        float[] allowed = { 120f, 180f, 300f, 480f };
        RoundLength = allowed.OrderBy(a => Mathf.Abs(a - RoundLength)).First();
        BotCount = PlayerPrefs.GetInt("bots", 4);
        LocalPlayerCount = PlayerPrefs.GetInt("locaux", 1);
        MapId = Mathf.Clamp(PlayerPrefs.GetInt("carte", 0), 0, MapLibrary.Count - 1);
        if (!System.Enum.IsDefined(typeof(GameMode), Mode)) Mode = GameMode.Classique;
        PlayerLook = CharacterLook.Unpack(PlayerPrefs.GetInt("apparence", CharacterLook.Default(0).Pack()));
        KeyboardMouseInput.Sensitivity = PlayerPrefs.GetFloat("sensi", 2.2f);
        GamepadInput.LookSpeed = PlayerPrefs.GetFloat("sensiManette", 200f);
    }

    /// <summary>Visite de captures en cours : rien n'est enregistré (elle peut être coupée à tout moment).</summary>
    public bool SuspendPrefs;

    public void SavePrefs()
    {
        if (SuspendPrefs) return;
        if (!pseudoFromArgs) PlayerPrefs.SetString("pseudo", PlayerName); // un pseudo de test ne remplace pas celui du joueur
        PlayerPrefs.SetString("ip", JoinAddress);
        PlayerPrefs.SetString("port", PortText);
        PlayerPrefs.SetInt("mode", (int)Mode);
        PlayerPrefs.SetFloat("duree", RoundLength);
        PlayerPrefs.SetInt("bots", BotCount);
        PlayerPrefs.SetInt("locaux", LocalPlayerCount);
        PlayerPrefs.SetInt("carte", MapId);
        PlayerPrefs.SetInt("apparence", PlayerLook.Pack());
        PlayerPrefs.SetFloat("sensi", KeyboardMouseInput.Sensitivity);
        PlayerPrefs.SetFloat("sensiManette", GamepadInput.LookSpeed);
        PlayerPrefs.Save();
    }
}
