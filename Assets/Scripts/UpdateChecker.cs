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
    public const string CurrentVersion = "0.6.4";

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
        // Test : -autoupdate télécharge et installe tout seul ; -norestart n'ouvre pas le jeu ensuite
        autoInstall = Array.IndexOf(args, "-autoupdate") >= 0;
        noRestart = Array.IndexOf(args, "-norestart") >= 0;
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
            if (autoInstall && Status == State.Available) StartDownload();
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

    // ---------------------------------------------------------------- Téléchargement et installation dans le jeu

    public enum Download { None, Running, Ready, Failed }
    public Download DownloadStatus { get; private set; } = Download.None;
    public float DownloadProgress { get; private set; }
    public string DownloadError { get; private set; } = "";
    string zipPath;

    /// <summary>Vrai si le jeu peut se mettre à jour lui-même (jeu compilé Windows, zip disponible).</summary>
    public bool CanSelfUpdate =>
        !Application.isEditor && Application.platform == RuntimePlatform.WindowsPlayer &&
        !string.IsNullOrEmpty(DownloadUrl) && DownloadUrl.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>Télécharge la nouvelle version en arrière-plan (on peut continuer à jouer pendant ce temps).</summary>
    public void StartDownload()
    {
        if (!CanSelfUpdate) { OpenDownload(); return; }
        if (DownloadStatus == Download.Running || DownloadStatus == Download.Ready) return;
        StartCoroutine(DownloadRoutine());
    }

    IEnumerator DownloadRoutine()
    {
        DownloadStatus = Download.Running;
        DownloadProgress = 0f;
        string dir = System.IO.Path.Combine(Application.temporaryCachePath, "MiseAJour");
        System.IO.Directory.CreateDirectory(dir);
        zipPath = System.IO.Path.Combine(dir, $"JeuDuChat-{LatestVersion}.zip");
        using (var req = new UnityWebRequest(DownloadUrl, UnityWebRequest.kHttpVerbGET))
        {
            req.downloadHandler = new DownloadHandlerFile(zipPath) { removeFileOnAbort = true };
            req.SetRequestHeader("User-Agent", "JeuDuChat");
            var op = req.SendWebRequest();
            while (!op.isDone)
            {
                DownloadProgress = req.downloadProgress;
                yield return null;
            }
            if (req.result != UnityWebRequest.Result.Success)
            {
                DownloadStatus = Download.Failed;
                DownloadError = req.error;
                Debug.Log("[Mise à jour] Téléchargement raté : " + req.error);
                yield break;
            }
        }
        DownloadProgress = 1f;
        DownloadStatus = Download.Ready;
        Debug.Log($"[Mise à jour] Version {LatestVersion} téléchargée : {zipPath}");
        TagGameManager.Instance?.ShowStatus($"Version {LatestVersion} téléchargée : installe-la depuis l'écran titre ou les options.");
        if (autoInstall) InstallAndRestart();
    }

    bool autoInstall, noRestart;

    /// <summary>
    /// Ferme le jeu, remplace ses fichiers par ceux de la nouvelle version, puis le relance.
    /// Un petit script attend que le jeu soit fermé (on ne peut pas remplacer un programme en marche).
    /// </summary>
    public void InstallAndRestart()
    {
        if (DownloadStatus != Download.Ready || string.IsNullOrEmpty(zipPath)) return;
        string gameDir = System.IO.Path.GetDirectoryName(Application.dataPath);
        string exe = System.IO.Path.Combine(gameDir, System.IO.Path.GetFileNameWithoutExtension(Application.dataPath).Replace("_Data", "") + ".exe");
        string script = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(zipPath), "installer.bat");
        string log = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(zipPath), "installation.log");
        int pid = System.Diagnostics.Process.GetCurrentProcess().Id;
        string Ps(string s) => s.Replace("'", "''");
        string bat =
            "@echo off\r\n" +
            ":attente\r\n" +
            $"tasklist /FI \"PID eq {pid}\" | find \"{pid}\" >nul && (timeout /t 1 /nobreak >nul & goto attente)\r\n" +
            $"powershell -NoProfile -ExecutionPolicy Bypass -Command \"try {{ Expand-Archive -LiteralPath '{Ps(zipPath)}' -DestinationPath '{Ps(gameDir)}' -Force; 'ok' }} catch {{ 'erreur : ' + $_ }}\" > \"{log}\" 2>&1\r\n" +
            (noRestart ? "" : $"start \"\" \"{exe}\"\r\n");
        System.IO.File.WriteAllText(script, bat, new System.Text.UTF8Encoding(false));
        var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c \"{script}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden,
        };
        System.Diagnostics.Process.Start(psi);
        Debug.Log("[Mise à jour] Installation lancée, le jeu va redémarrer");
        TagGameManager.Instance?.StopSession();
        Application.Quit();
    }
    public void OpenPage() => Application.OpenURL(PageUrl);
}
