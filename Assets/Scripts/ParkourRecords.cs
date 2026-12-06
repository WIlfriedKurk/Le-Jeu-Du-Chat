using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Meilleurs temps par parcours (gardés sur ce PC), médailles et « fantôme » du meilleur passage.
/// </summary>
public static class ParkourRecords
{
    /// <summary>Temps à battre pour l'or, l'argent et le bronze (secondes), par carte de parcours.</summary>
    static readonly Dictionary<int, float[]> Medals = new Dictionary<int, float[]>
    {
        { 5, new[] { 32f, 45f, 70f } },   // l'Usine
        { 6, new[] { 32f, 48f, 75f } },   // le Ciel
        { 7, new[] { 15f, 22f, 35f } },   // les Rails
        { 8, new[] { 30f, 42f, 65f } },   // le Port
        { 9, new[] { 75f, 110f, 180f } }, // Entraînement
        { 11, new[] { 60f, 85f, 130f } }, // la Grande Traversée
    };

    public static float[] MedalTimes(int map) => Medals.TryGetValue(map, out var m) ? m : null;

    /// <summary>0 = or, 1 = argent, 2 = bronze, -1 = aucune.</summary>
    public static int Medal(int map, float time)
    {
        var m = MedalTimes(map);
        if (m == null || time < 0f) return -1;
        for (int i = 0; i < 3; i++) if (time <= m[i]) return i;
        return -1;
    }

    public static string MedalName(int medal) => medal == 0 ? "OR" : medal == 1 ? "ARGENT" : medal == 2 ? "BRONZE" : "";

    public static Color MedalColor(int medal) => medal == 0 ? new Color(1f, 0.8f, 0.15f)
        : medal == 1 ? new Color(0.78f, 0.8f, 0.85f) : medal == 2 ? new Color(0.85f, 0.5f, 0.25f) : Color.white;

    static string Key(int map) => "record_parcours_" + map;

    /// <summary>Tests automatiques : ne rien enregistrer (les records restent ceux du joueur).</summary>
    public static bool Disabled;

    /// <summary>Meilleur temps sur ce PC (-1 si jamais fini).</summary>
    public static float Best(int map) => PlayerPrefs.GetFloat(Key(map), -1f);

    /// <summary>Enregistre le temps s'il bat le record ; renvoie vrai si c'est un nouveau record.</summary>
    public static bool Submit(int map, float time, List<GhostFrame> ghost)
    {
        if (Disabled) return false;
        float best = Best(map);
        if (best >= 0f && time >= best) return false;
        PlayerPrefs.SetFloat(Key(map), time);
        PlayerPrefs.Save();
        if (ghost != null && ghost.Count > 1) SaveGhost(map, ghost);
        return true;
    }

    /// <summary>Record repris du classement en ligne (meilleur que celui de ce PC) : sans fantôme.</summary>
    public static void Import(int map, float time)
    {
        if (Disabled || time <= 0f) return;
        float best = Best(map);
        if (best >= 0f && time >= best) return;
        PlayerPrefs.SetFloat(Key(map), time);
        PlayerPrefs.Save();
    }

    /// <summary>Résumé pour les cartes du menu : « Record 0:24,30 · OR ».</summary>
    public static string Summary(int map)
    {
        float best = Best(map);
        if (best < 0f) return "Pas encore de record";
        int medal = Medal(map, best);
        return $"Record {TagGameManager.FormatRaceTime(best)}" + (medal >= 0 ? " · " + MedalName(medal) : "");
    }

    // ---------------------------------------------------------------- Fantôme

    public struct GhostFrame
    {
        public float t;
        public Vector3 pos;
        public float yaw;
    }

    static string GhostPath(int map) => Path.Combine(Application.persistentDataPath, $"fantome_parcours_{map}.bin");

    static void SaveGhost(int map, List<GhostFrame> frames)
    {
        try
        {
            using (var w = new BinaryWriter(File.Open(GhostPath(map), FileMode.Create)))
            {
                w.Write(frames.Count);
                foreach (var f in frames)
                {
                    w.Write(f.t);
                    w.Write(f.pos.x); w.Write(f.pos.y); w.Write(f.pos.z);
                    w.Write(f.yaw);
                }
            }
        }
        catch (Exception e) { Debug.LogWarning("[Parcours] Fantôme non enregistré : " + e.Message); }
    }

    public static List<GhostFrame> LoadGhost(int map)
    {
        try
        {
            string path = GhostPath(map);
            if (!File.Exists(path)) return null;
            using (var r = new BinaryReader(File.OpenRead(path)))
            {
                int n = r.ReadInt32();
                if (n < 2 || n > 200000) return null;
                var list = new List<GhostFrame>(n);
                for (int i = 0; i < n; i++)
                    list.Add(new GhostFrame { t = r.ReadSingle(), pos = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), yaw = r.ReadSingle() });
                return list;
            }
        }
        catch { return null; }
    }

    /// <summary>Position du fantôme au temps t (interpolée entre deux images).</summary>
    public static bool Sample(List<GhostFrame> frames, float t, out Vector3 pos, out float yaw)
    {
        pos = default;
        yaw = 0f;
        if (frames == null || frames.Count < 2 || t > frames[frames.Count - 1].t) return false;
        int lo = 0, hi = frames.Count - 1;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (frames[mid].t <= t) lo = mid; else hi = mid;
        }
        var a = frames[lo];
        var b = frames[hi];
        float k = b.t > a.t ? Mathf.Clamp01((t - a.t) / (b.t - a.t)) : 0f;
        pos = Vector3.Lerp(a.pos, b.pos, k);
        yaw = Mathf.LerpAngle(a.yaw, b.yaw, k);
        return true;
    }
}
