using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Mode Parkour : course chronométrée sur une carte de parcours.
/// Chaque PC gère ses propres joueurs (checkpoints, chutes, réapparition) et l'hôte décide de la fin.
/// </summary>
public partial class TagGameManager
{
    public bool IsParkour => Mode == GameMode.Parkour;

    /// <summary>Nombre de zones à franchir (la dernière est l'arrivée).</summary>
    public int CheckpointCount => CurrentMap != null ? CurrentMap.checkpoints.Count : 0;

    /// <summary>Temps écoulé depuis le départ de la course.</summary>
    public float Elapsed => Mathf.Max(0f, RoundLength - TimeLeft);

    /// <summary>Chrono personnel du coureur (remis à zéro quand il recommence le parcours).</summary>
    public float RaceTime(TagRunner r) => r.RaceStarted ? Mathf.Max(0f, Elapsed - r.RaceOffset) : 0f;

    /// <summary>Recommencer le parcours depuis le départ, chrono à zéro (joueur de ce PC).</summary>
    public void RestartRace(LocalSlot s)
    {
        if (!IsParkour || Phase != GamePhase.Playing || s == null || s.runner == null || s.parkour == null) return;
        var r = s.runner;
        r.Checkpoint = 0;
        r.FinishTime = -1f;
        r.RaceOffset = Elapsed;
        r.RaceStarted = false; // le chrono repart au premier mouvement
        finishAnnounced.Remove(r);
        if (Locals.Count > 0 && s == Locals[0]) ghostRecording.Clear();
        s.parkour.Teleport(r.StartPos, r.StartYaw);
        SetBanner(s, "C'est reparti ! Chrono à zéro", Color.white, 1.6f);
    }

    /// <summary>Bouton du menu : tous les joueurs de ce PC recommencent.</summary>
    public void RestartLocalRaces()
    {
        foreach (var s in Locals) RestartRace(s);
        Resume();
    }

    readonly HashSet<TagRunner> finishAnnounced = new HashSet<TagRunner>();
    bool lastCallDone;

    public static string FormatRaceTime(float t)
    {
        if (t < 0f) return "—";
        int m = (int)(t / 60f);
        float s = t - m * 60f;
        return $"{m}:{s:00.00}";
    }

    /// <summary>Mode et carte de la manche suivante, choisis sur l'écran des résultats.</summary>
    [HideInInspector] public GameMode NextMode;
    [HideInInspector] public int NextMap;

    public void SetNextMode(GameMode m)
    {
        NextMode = m;
        if (!MapLibrary.Fits(NextMap, m))
            NextMap = MapLibrary.Fits(MapId, m) ? MapId : MapLibrary.FirstFor(m);
    }

    /// <summary>Rejouer : même manche, ou nouvelle partie si le mode ou la carte ont changé.</summary>
    public void Replay()
    {
        if (!IsAuthority) return;
        // Toujours une nouvelle partie complète : bots, durée, apparence et pseudos changés sont pris en compte
        Mode = NextMode;
        MapId = NextMap;
        SavePrefs();
        if (Session == SessionType.Local) StartLocal(LocalPlayerCount);
        else if (Session == SessionType.Host) BeginOnlineRound();
    }

    /// <summary>Choix du mode : la carte suit (cartes de parcours pour le Parkour, cartes de chat sinon).</summary>
    public void SetMode(GameMode m)
    {
        if (Session == SessionType.Client) return;
        Mode = m;
        FixMapForMode();
    }

    void FixMapForMode()
    {
        if (MapLibrary.Fits(MapId, Mode)) return;
        SetMap(MapLibrary.FirstFor(Mode));
    }

    /// <summary>Position de réapparition après le dernier checkpoint franchi.</summary>
    public void RespawnPoint(TagRunner r, out Vector3 pos, out float yaw)
    {
        var map = CurrentMap;
        int k = r.Checkpoint - 1;
        if (map != null && k >= 0 && k < map.respawns.Count)
        {
            pos = map.respawns[k];
            yaw = map.respawnYaws[k];
        }
        else
        {
            pos = r.StartPos;
            yaw = r.StartYaw;
        }

        // Zone de secours au départ : si le point de réapparition n'a pas de sol sous lui
        // (départ d'une ancienne carte, position pas encore reçue…), on revient sur la plateforme de départ
        if (map != null && map.spawns.Count > 0 && !HasGround(pos))
        {
            pos = map.spawns[Mathf.Abs(r.netId) % map.spawns.Count];
            yaw = float.IsNaN(map.spawnYaw) ? 0f : map.spawnYaw;
            r.StartPos = pos;
            r.StartYaw = yaw;
            r.Checkpoint = 0;
        }
    }

    static bool HasGround(Vector3 p) =>
        Physics.Raycast(p + Vector3.up * 0.6f, Vector3.down, 3f, ParkourUtil.Mask, QueryTriggerInteraction.Ignore);

    /// <summary>Checkpoints, arrivée et chutes des joueurs de ce PC (tous les PC).</summary>
    void UpdateParkourLocal()
    {
        if (Mode == GameMode.BacASable && Phase == GamePhase.Playing && CurrentMap != null) { UpdateSandboxLocal(); return; }
        if (!IsParkour || Phase != GamePhase.Playing || CurrentMap == null) return;
        var map = CurrentMap;
        int n = map.checkpoints.Count;
        foreach (var s in Locals)
        {
            var r = s.runner;
            if (r == null || s.parkour == null) continue;
            Vector3 body = r.transform.position + Vector3.up * 0.9f;

            // N'importe quelle zone plus loin que la dernière franchie compte (raccourcis permis) ;
            // l'arrivée suffit pour finir, même sans être passé par tous les checkpoints
            int reached = -1;
            if (!r.Finished)
                for (int k = n - 1; k >= r.Checkpoint; k--)
                    if (map.checkpoints[k].Contains(body)) { reached = k; break; }
            if (reached >= 0)
            {
                if (!r.RaceStarted) { r.RaceStarted = true; r.RaceOffset = Elapsed; }
                r.Checkpoint = reached + 1;
                AudioSource.PlayClipAtPoint(Sfx.Chime, body, 0.6f);
                Fx.Puff(r.transform.position, 6);
                if (r.Checkpoint >= n)
                {
                    r.FinishTime = RaceTime(r);
                    OnLocalFinish(s, r);
                }
                else SetBanner(s, $"Checkpoint {r.Checkpoint} / {n - 1}", new Color(0.25f, 0.9f, 0.75f), 1.6f);
            }

            if (CanPlay && RestartPressed(s)) { RestartRace(s); continue; }

            // Le chrono démarre quand le joueur bouge (avancer, sauter, s'éloigner du départ)
            if (!r.RaceStarted && !r.Finished && CanPlay)
            {
                bool moved = s.input != null && (s.input.Move.sqrMagnitude > 0.04f || s.input.JumpDown || s.input.CrouchDown);
                Vector3 off = r.transform.position - r.StartPos;
                off.y = 0f;
                if (moved || off.sqrMagnitude > 0.25f)
                {
                    r.RaceStarted = true;
                    r.RaceOffset = Elapsed;
                }
            }

            bool fell = r.transform.position.y < map.killY;
            if (fell || (CanPlay && RespawnPressed(s)))
            {
                RespawnPoint(r, out Vector3 pos, out float yaw);
                s.parkour.Teleport(pos, yaw);
                if (fell) SetBanner(s, r.Checkpoint > 0 ? "Retour au checkpoint" : "Retour au départ", Color.white, 1.2f);
            }
        }

        // Annonce des arrivées (sur tous les PC, y compris celles des autres joueurs)
        foreach (var r in TagRunner.All)
        {
            if (r == null || !r.Finished || finishAnnounced.Contains(r)) continue;
            finishAnnounced.Add(r);
            int place = TagRunner.All.Count(x => x.Finished && x.FinishTime < r.FinishTime) + 1;
            ShowGlobal($"{NameOf(r)} arrive {(place == 1 ? "1er" : place + "e")} en {FormatRaceTime(r.FinishTime)} !", new Color(1f, 0.82f, 0.2f), 3f);
        }
    }

    // ---------------------------------------------------------------- Records, médailles et fantôme

    readonly List<ParkourRecords.GhostFrame> ghostRecording = new List<ParkourRecords.GhostFrame>();
    List<ParkourRecords.GhostFrame> ghostPlayback;
    GameObject ghostObj;
    int ghostMap = -1;
    float nextGhostSample;

    /// <summary>Arrivée d'un joueur de ce PC : record, médaille, fantôme.</summary>
    void OnLocalFinish(LocalSlot s, TagRunner r)
    {
        int medal = ParkourRecords.Medal(MapId, r.FinishTime);
        string medalText = medal >= 0 ? " · MÉDAILLE " + ParkourRecords.MedalName(medal) : "";
        bool mine = Locals.Count > 0 && s == Locals[0];
        bool record = false;
        if (mine)
        {
            ghostRecording.Add(new ParkourRecords.GhostFrame { t = r.FinishTime, pos = r.transform.position, yaw = r.transform.eulerAngles.y });
            record = ParkourRecords.Submit(MapId, r.FinishTime, ghostRecording);
            OnlineLeaderboard.Submit(MapId, r.FinishTime); // classement mondial (le service garde ton meilleur temps)
            if (record) ghostPlayback = new List<ParkourRecords.GhostFrame>(ghostRecording);
        }
        Color c = medal >= 0 ? ParkourRecords.MedalColor(medal) : new Color(1f, 0.82f, 0.2f);
        SetBanner(s, (record ? "NOUVEAU RECORD ! " : "ARRIVÉE ! ") + FormatRaceTime(r.FinishTime) + medalText, c, 5f);
        AudioSource.PlayClipAtPoint(record ? Sfx.Record : Sfx.Chime, r.transform.position + Vector3.up, 0.9f);
    }

    /// <summary>Enregistre le passage du joueur 1 et fait avancer le fantôme de son meilleur passage.</summary>
    void UpdateGhost()
    {
        bool active = IsParkour && Phase == GamePhase.Playing && CurrentMap != null && CurrentMap.parkour && Locals.Count > 0 && Locals[0].runner != null;
        if (!active) { if (ghostObj) ghostObj.SetActive(false); return; }
        if (ghostMap != MapId)
        {
            ghostMap = MapId;
            ghostPlayback = ParkourRecords.LoadGhost(MapId);
        }
        var r = Locals[0].runner;

        if (r.RaceStarted && !r.Finished && Time.time >= nextGhostSample)
        {
            nextGhostSample = Time.time + 0.1f;
            ghostRecording.Add(new ParkourRecords.GhostFrame { t = RaceTime(r), pos = r.transform.position, yaw = r.transform.eulerAngles.y });
        }

        Vector3 gp = default;
        float gy = 0f;
        bool show = r.RaceStarted && ParkourRecords.Sample(ghostPlayback, r.Finished ? -1f : RaceTime(r), out gp, out gy);
        if (!show) { if (ghostObj) ghostObj.SetActive(false); return; }
        if (ghostObj == null)
        {
            ghostObj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            ghostObj.name = "Fantôme du record";
            Destroy(ghostObj.GetComponent<Collider>());
            ghostObj.transform.localScale = new Vector3(0.9f, 1f, 0.9f);
            var shader = Shader.Find("UI/Default");
            var mat = new Material(shader != null ? shader : Shader.Find("Sprites/Default")) { color = new Color(0.55f, 0.85f, 1f, 0.35f) };
            ghostObj.GetComponent<Renderer>().sharedMaterial = mat;
            ghostObj.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        ghostObj.SetActive(true);
        ghostObj.transform.SetPositionAndRotation(gp + Vector3.up, Quaternion.Euler(0f, gy, 0f));
    }

    /// <summary>Conseil affiché quand le joueur est dans une zone d'explication (parcours d'entraînement).</summary>
    public string TipFor(TagRunner r)
    {
        var map = CurrentMap;
        if (map == null || r == null || map.tips.Count == 0) return null;
        Vector3 p = r.transform.position + Vector3.up;
        foreach (var t in map.tips) if (t.zone.Contains(p)) return t.text;
        return null;
    }

    /// <summary>Bouton « Tutoriel » : parcours d'entraînement, seul.</summary>
    public void StartTutorial()
    {
        Mode = GameMode.Parkour;
        MapId = MapLibrary.TutorialId;
        StartLocal(1);
    }

    public bool IsSandbox => Mode == GameMode.BacASable;

    /// <summary>Bac à sable : l'hôte (ou la partie locale) termine pour passer aux résultats et choisir un autre mode.</summary>
    public void FinishSandbox()
    {
        if (!IsAuthority || !IsSandbox || Phase != GamePhase.Playing) return;
        Resume();
        EndRound();
    }

    /// <summary>Bac à sable : retour au point de départ (chute, touche checkpoint ou recommencer).</summary>
    void UpdateSandboxLocal()
    {
        var map = CurrentMap;
        foreach (var s in Locals)
        {
            var r = s.runner;
            if (r == null || s.parkour == null || r.Eliminated) continue;
            bool fell = r.transform.position.y < map.killY;
            if (fell || (CanPlay && (RespawnPressed(s) || RestartPressed(s))))
            {
                Vector3 pos = r.StartPos;
                float yaw = r.StartYaw;
                if (!HasGround(pos) && map.spawns.Count > 0) pos = map.spawns[Mathf.Abs(r.netId) % map.spawns.Count];
                s.parkour.Teleport(pos, yaw);
                SetBanner(s, "Retour au départ", Color.white, 1.2f);
            }
        }
    }

    /// <summary>Touche « checkpoint » (R par défaut), ou bouton Select / Back de la manette : revenir au dernier checkpoint.</summary>
    bool RespawnPressed(LocalSlot s)
    {
        if (s.input == null) return false;
        if (s.input.UsesMouse && Bindings.Down(GameAction.Checkpoint)) return true;
        if (Locals.Count == 1)
        {
            for (int pad = 1; pad <= 4; pad++)
                if (Input.GetKeyDown(PadButton(pad, 6))) return true;
            return false;
        }
        return s.index > 0 && Input.GetKeyDown(PadButton(s.index, 6));
    }

    /// <summary>Retour arrière au clavier, ou Y à la manette : recommencer le parcours.</summary>
    bool RestartPressed(LocalSlot s)
    {
        if (s.input == null) return false;
        if (s.input.UsesMouse && Bindings.Down(GameAction.Recommencer)) return true;
        if (Locals.Count == 1)
        {
            for (int pad = 1; pad <= 4; pad++)
                if (Input.GetKeyDown(PadButton(pad, 3))) return true;
            return false;
        }
        return s.index > 0 && Input.GetKeyDown(PadButton(s.index, 3));
    }

    static KeyCode PadButton(int pad, int button) => (KeyCode)((int)KeyCode.Joystick1Button0 + (pad - 1) * 20 + button);

    /// <summary>Règles de la course (hôte ou partie locale) : fin quand tout le monde est arrivé ou au bout du temps.</summary>
    void TickParkourRules()
    {
        var humans = TagRunner.All.Where(r => r.isPlayer).ToList();
        if (humans.Count > 0 && humans.All(r => r.Finished)) { EndRound(); return; }
        if (!lastCallDone && humans.Count > 1 && humans.Any(r => r.Finished))
        {
            lastCallDone = true;
            if (TimeLeft > 30f)
            {
                TimeLeft = 30f;
                ShowGlobal("Le premier est arrivé : 30 secondes pour finir !", Color.white, 3f);
            }
        }
        if (TimeLeft <= 0f) EndRound();
    }

    void ResetParkourRound()
    {
        finishAnnounced.Clear();
        ghostRecording.Clear();
        ghostMap = -1; // le fantôme sera rechargé pour la carte en cours
        lastCallDone = false;
    }

    /// <summary>Classement de la course : arrivés d'abord (le plus rapide en tête), puis le plus avancé.</summary>
    List<TagRunner> ParkourRanking()
    {
        var map = CurrentMap;
        float Remaining(TagRunner r)
        {
            if (map == null || r.Checkpoint >= map.checkpoints.Count) return 0f;
            return Vector3.Distance(r.transform.position, map.checkpoints[r.Checkpoint].center);
        }
        return TagRunner.All
            .OrderBy(r => r.Finished ? 0 : 1)
            .ThenBy(r => r.Finished ? r.FinishTime : 0f)
            .ThenByDescending(r => r.Checkpoint)
            .ThenBy(Remaining)
            .ToList();
    }

    /// <summary>Distance jusqu'à la prochaine zone (pour l'interface).</summary>
    public float DistanceToNext(TagRunner r)
    {
        var map = CurrentMap;
        if (map == null || r.Checkpoint >= map.checkpoints.Count) return 0f;
        return Vector3.Distance(r.transform.position, map.checkpoints[r.Checkpoint].center);
    }
}
