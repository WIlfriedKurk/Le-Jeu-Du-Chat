using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

/// <summary>
/// Installe les paquets du jeu en ligne par code (Unity Relay + Unity Transport).
/// En ligne de commande : -executeMethod PackageInstaller.InstallBatch (sans -quit).
/// </summary>
public static class PackageInstaller
{
    static AddAndRemoveRequest request;

    [MenuItem("Jeu du Chat/Installer les paquets du jeu en ligne")]
    public static void Install()
    {
        request = Client.AddAndRemove(new[] { "com.unity.services.relay", "com.unity.transport" });
        EditorApplication.update += Progress;
    }

    public static void InstallBatch()
    {
        Install();
        exitWhenDone = true;
    }

    static bool exitWhenDone;

    static void Progress()
    {
        if (request == null || !request.IsCompleted) return;
        EditorApplication.update -= Progress;
        if (request.Status == StatusCode.Success)
        {
            foreach (var p in request.Result) Debug.Log($"[Jeu du Chat] Paquet : {p.name}@{p.version}");
            Debug.Log("[Jeu du Chat] Paquets installés");
        }
        else Debug.LogError("[Jeu du Chat] Échec de l'installation des paquets : " + request.Error?.message);
        if (exitWhenDone) EditorApplication.Exit(request.Status == StatusCode.Success ? 0 : 1);
    }
}
