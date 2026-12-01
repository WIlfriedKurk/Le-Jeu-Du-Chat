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
        if (MapLibrary.IsParkour(NextMap) != (m == GameMode.Parkour))
            NextMap = m == GameMode.Parkour && MapLibrary.IsParkour(MapId) == true ? MapId : Enumerable.Range(0, MapLibrary.Count).First(i => MapLibrary.IsParkour(i) == (m == GameMode.Parkour));
    }

    /// <summary>Rejouer : même manche, ou nouvelle partie si le mode ou la carte ont changé.</summary>
    public void Replay()
    {
        if (!IsAuthority) return;
        if (NextMode == Mode && NextMap == MapId) { ResetRound(); return; }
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
        bool wantParkour = Mode == GameMode.Parkour;
        if (MapLibrary.IsParkour(MapId) == wantParkour) return;
        int pick = Enumerable.Range(0, MapLibrary.Count).First(i => MapLibrary.IsParkour(i) == wantParkour);
        SetMap(pick);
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
    }

    /// <summary>Checkpoints, arrivée et chutes des joueurs de ce PC (tous les PC).</summary>
    void UpdateParkourLocal()
    {
        if (!IsParkour || Phase != GamePhase.Playing || CurrentMap == null) return;
        var map = CurrentMap;
        int n = map.checkpoints.Count;
        foreach (var s in Locals)
        {
            var r = s.runner;
            if (r == null || s.parkour == null) continue;
            Vector3 body = r.transform.position + Vector3.up * 0.9f;

            if (!r.Finished && r.Checkpoint < n && map.checkpoints[r.Checkpoint].Contains(body))
            {
                r.Checkpoint++;
                AudioSource.PlayClipAtPoint(Sfx.Beep, body, 0.7f);
                Fx.Puff(r.transform.position, 6);
                if (r.Checkpoint >= n)
                {
                    r.FinishTime = Elapsed;
                    SetBanner(s, $"ARRIVÉE ! {FormatRaceTime(r.FinishTime)}", new Color(1f, 0.82f, 0.2f), 4f);
                }
                else SetBanner(s, $"Checkpoint {r.Checkpoint} / {n - 1}", new Color(0.25f, 0.9f, 0.75f), 1.6f);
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

    /// <summary>R au clavier, ou bouton Select / Back de la manette : revenir au dernier checkpoint.</summary>
    bool RespawnPressed(LocalSlot s)
    {
        if (s.input == null) return false;
        if (s.input.UsesMouse && Input.GetKeyDown(KeyCode.R)) return true;
        if (Locals.Count == 1)
        {
            for (int pad = 1; pad <= 4; pad++)
                if (Input.GetKeyDown(PadButton(pad, 6))) return true;
            return false;
        }
        return s.index > 0 && Input.GetKeyDown(PadButton(s.index, 6));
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
