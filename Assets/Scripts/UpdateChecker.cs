using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Vérifie au lancement s'il existe une version plus récente du jeu sur GitHub (dernière release publiée)
/// et garde le lien de téléchargement pour l'interface.
/// </summary>
public class UpdateChecker : MonoBehaviour
{
    /// <summary>Version de ce jeu (à augmenter à chaque release).</summary>
    public const string CurrentVersion = "0.6.1";

    const string LatestUrl = "https://api.github.com/repos/WIlfriedKurk/Le-Jeu-Du-Chat/releases/latest";

    public static UpdateChecker Instance { get; private set; }

    public enum State { Idle, Checking, UpToDate, Available, Failed }
    public State Status { get; private set; } = State.Idle;
    public string LatestVersion { get; private set; } = "";
    public string DownloadUrl { get; private set; } = "";
    public string PageUrl { get; private set; } = "";
    public bool Dismissed;

    /// <summary>Test : -fakeversion 0.5 fait croire au jeu qu'il est en 0.5.</summary>
    string localVersion = CurrentVersion;
    public string LocalVersion => localVersion;

    [Serializable] class Asset { public string name; public string browser_download_url; }
    [Serializable] class Release { public string tag_name; public string html_url; public Asset[] assets; }

    void Awake()
    {
        Instance = this;
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-fakeversion");
        if (i >= 0 && i + 1 < args.Length) localVersion = args[i + 1];
    }

    void Start()
    {
        // Pas de vérification pendant les tests automatiques sans écran (sauf demande explicite)
        bool forced = Array.IndexOf(Environment.GetCommandLineArgs(), "-checkupdate") >= 0;
        if (!Application.isBatchMode || forced) Check();
    }

    public void Check()
    {
        if (Status == State.Checking) return;
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        Status = State.Checking;
        using (var req = UnityWebRequest.Get(LatestUrl))
        {
            req.SetRequestHeader("User-Agent", "JeuDuChat");
            req.SetRequestHeader("Accept", "application/vnd.github+json");
            req.timeout = 10;
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success)
            {
                Status = State.Failed;
                Debug.Log("[Mise à jour] Vérification impossible : " + req.error);
                yield break;
            }
            Release rel = null;
            try { rel = JsonUtility.FromJson<Release>(req.downloadHandler.text); } catch { }
            if (rel == null || string.IsNullOrEmpty(rel.tag_name)) { Status = State.Failed; yield break; }

            LatestVersion = rel.tag_name.TrimStart('v', 'V');
            PageUrl = rel.html_url ?? "";
            DownloadUrl = PageUrl;
            if (rel.assets != null)
                foreach (var a in rel.assets)
                    if (a != null && a.name != null && a.name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) { DownloadUrl = a.browser_download_url; break; }

            Status = IsNewer(LatestVersion, localVersion) ? State.Available : State.UpToDate;
            Debug.Log($"[Mise à jour] Version locale {localVersion}, dernière {LatestVersion} : {(Status == State.Available ? "mise à jour disponible" : "à jour")}");
        }
    }

    /// <summary>Compare « 0.10 » et « 0.9 » nombre par nombre.</summary>
    public static bool IsNewer(string latest, string current)
    {
        var a = latest.Split('.');
        var b = current.Split('.');
        for (int i = 0; i < Mathf.Max(a.Length, b.Length); i++)
        {
            int x = i < a.Length && int.TryParse(a[i], out int xa) ? xa : 0;
            int y = i < b.Length && int.TryParse(b[i], out int yb) ? yb : 0;
            if (x != y) return x > y;
        }
        return false;
    }

    public void OpenDownload() => Application.OpenURL(string.IsNullOrEmpty(DownloadUrl) ? PageUrl : DownloadUrl);
    public void OpenPage() => Application.OpenURL(PageUrl);
}
