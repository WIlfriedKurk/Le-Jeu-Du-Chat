using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Leaderboards;
using UnityEngine;

/// <summary>
/// Classement mondial des parcours (Unity Leaderboards) : meilleur temps de chaque joueur, avec son pseudo.
/// Un classement par parcours, à créer dans Unity Cloud (tri croissant, on garde le meilleur temps).
/// </summary>
public static class OnlineLeaderboard
{
    /// <summary>Identifiant du classement de chaque carte de parcours (le même que dans Unity Cloud).</summary>
    public static string IdFor(int map)
    {
        switch (map)
        {
            case 5: return "usine";
            case 6: return "ciel";
            case 7: return "rails";
            case 8: return "port";
            case 9: return "entrainement";
            case 11: return "traversee";
            default: return null;
        }
    }

    public class Entry
    {
        public int rank;      // 1 = premier
        public string name;
        public float time;
        public bool me;
    }

    public class Board
    {
        public readonly List<Entry> top = new List<Entry>();
        public Entry mine;
        public string error;
        public float fetchedAt;
        public bool loading;
    }

    static readonly Dictionary<int, Board> boards = new Dictionary<int, Board>();
    static string nameSent;

    /// <summary>Nombre de temps lus pour chaque classement (le grand écran Classements en montre 20).</summary>
    public const int TopCount = 20;

    /// <summary>
    /// Profil de test (-profil X) : on lit les classements mais on n'y écrit rien,
    /// pour ne jamais envoyer les records du joueur sous une autre identité.
    /// </summary>
    static bool ReadOnly => Array.IndexOf(Environment.GetCommandLineArgs(), "-profil") >= 0 || ParkourRecords.Disabled;

    /// <summary>Relire ce classement au prochain affichage.</summary>
    public static void Invalidate(int map)
    {
        if (boards.TryGetValue(map, out var b)) b.fetchedAt = -999f;
    }

    /// <summary>Classement en mémoire (rechargé au plus toutes les 30 s) ; null si la carte n'a pas de classement.</summary>
    public static Board Get(int map)
    {
        if (IdFor(map) == null) return null;
        if (!boards.TryGetValue(map, out var b)) { b = new Board { fetchedAt = -999f }; boards[map] = b; }
        if (!b.loading && Time.realtimeSinceStartup - b.fetchedAt > 30f) _ = Refresh(map, b);
        return b;
    }

    /// <summary>Pseudo du compte Unity : sans espaces (règle du service), le suffixe #1234 est retiré à l'affichage.</summary>
    static async Task EnsureName()
    {
        string want = TagGameManager.Instance != null ? TagGameManager.Instance.PlayerName : "Joueur";
        want = (want ?? "Joueur").Trim().Replace(' ', '_');
        if (want.Length == 0) want = "Joueur";
        if (want.Length > 30) want = want.Substring(0, 30);
        if (nameSent == want) return;
        try
        {
            await AuthenticationService.Instance.UpdatePlayerNameAsync(want);
            nameSent = want;
        }
        catch (Exception e) { Debug.LogWarning("[Classement] Pseudo non envoyé : " + e.Message); }
    }

    public static string CleanName(string n)
    {
        if (string.IsNullOrEmpty(n)) return "Joueur";
        int hash = n.LastIndexOf('#');
        if (hash > 0) n = n.Substring(0, hash);
        return n.Replace('_', ' ');
    }

    static async Task Refresh(int map, Board b)
    {
        b.loading = true;
        try
        {
            await RelayLink.EnsureSignedIn();
            if (!ReadOnly) await EnsureName();
            string id = IdFor(map);
            var page = await LeaderboardsService.Instance.GetScoresAsync(id, new GetScoresOptions { Limit = TopCount });
            string myId = AuthenticationService.Instance.PlayerId;
            b.top.Clear();
            foreach (var e in page.Results)
                b.top.Add(new Entry { rank = e.Rank + 1, name = CleanName(e.PlayerName), time = (float)e.Score, me = e.PlayerId == myId });

            b.mine = null;
            try
            {
                var me = await LeaderboardsService.Instance.GetPlayerScoreAsync(id);
                b.mine = new Entry { rank = me.Rank + 1, name = CleanName(me.PlayerName), time = (float)me.Score, me = true };
            }
            catch { } // pas encore de temps envoyé

            // Records synchronisés dans les deux sens : un meilleur temps en ligne devient le record de ce PC…
            float local = ParkourRecords.Best(map);
            if (!ReadOnly && b.mine != null && b.mine.time > 0f && (local < 0f || b.mine.time < local - 0.005f))
            {
                ParkourRecords.Import(map, b.mine.time);
                local = b.mine.time;
            }
            // … et un record fait avant le classement en ligne (ou hors connexion) est envoyé
            if (local > 0f && !ReadOnly && (b.mine == null || local < b.mine.time - 0.005f))
            {
                await LeaderboardsService.Instance.AddPlayerScoreAsync(id, local);
                b.fetchedAt = -999f; // on relira avec le nouveau temps
                b.loading = false;
                _ = Refresh(map, b);
                return;
            }
            b.error = null;
        }
        catch (Exception e)
        {
            string m = e.Message ?? "";
            b.error = m.Contains("404") || m.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("not be found", StringComparison.OrdinalIgnoreCase) >= 0
                ? "Classement pas encore créé dans Unity Cloud"
                : "Classement indisponible (pas de connexion ?)";
            Debug.LogWarning($"[Classement] {IdFor(map)} : {m}");
        }
        b.fetchedAt = Time.realtimeSinceStartup;
        b.loading = false;
    }

    /// <summary>Envoie un temps d'arrivée (le service ne garde que le meilleur de chaque joueur).</summary>
    public static async void Submit(int map, float time)
    {
        string id = IdFor(map);
        if (id == null || time <= 0f || ReadOnly) return;
        try
        {
            await RelayLink.EnsureSignedIn();
            await EnsureName();
            await LeaderboardsService.Instance.AddPlayerScoreAsync(id, time);
            if (boards.TryGetValue(map, out var b)) b.fetchedAt = -999f; // relire au prochain affichage
            Debug.Log($"[Classement] Temps envoyé sur {id} : {time:0.00} s");
        }
        catch (Exception e) { Debug.LogWarning($"[Classement] Envoi raté sur {id} : {e.Message}"); }
    }

    /// <summary>Test : -testclassement : lit chaque classement et affiche ce qu'il contient.</summary>
    public static System.Collections.IEnumerator Test()
    {
        // -testenvoi : envoie d'abord un temps de 999 s sur l'Usine (à lancer avec -profil et -pseudo de test)
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-testenvoi") >= 0)
        {
            Submit(5, 999f);
            float wait = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < wait) yield return null;
        }
        for (int map = 5; map <= 11; map++) if (IdFor(map) != null) Get(map);
        float end = Time.realtimeSinceStartup + 20f;
        while (Time.realtimeSinceStartup < end) yield return null;
        for (int map = 5; map <= 11; map++)
        {
            if (IdFor(map) == null) continue;
            var b = Get(map);
            Debug.Log($"[Classement] {IdFor(map)} : {(b.error ?? (b.loading ? "en cours" : $"{b.top.Count} temps"))}{(b.mine != null ? $" · moi {b.mine.rank}e {b.mine.time:0.00} s" : "")}");
            foreach (var e in b.top) Debug.Log($"[Classement]    {e.rank}. {e.name} {e.time:0.00}");
        }
        Application.Quit();
    }

    /// <summary>Le pseudo a changé : il sera renvoyé au prochain envoi.</summary>
    public static void NameChanged() => nameSent = null;
}
