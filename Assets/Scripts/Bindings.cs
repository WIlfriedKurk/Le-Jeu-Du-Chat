using System;
using UnityEngine;

public enum GameAction { Avancer, Reculer, Gauche, Droite, Sauter, Sprint, Glisser, Claque, Checkpoint, Recommencer, Aide, Pause }

/// <summary>
/// Touches du clavier et de la souris, personnalisables (deux touches par action), enregistrées dans les préférences.
/// </summary>
public static class Bindings
{
    public static readonly string[] Names =
        { "Avancer", "Reculer", "Aller à gauche", "Aller à droite", "Sauter / escalader", "Sprint", "Glisser / s'accroupir", "Claque",
          "Revenir au checkpoint", "Recommencer (chrono à zéro)", "Afficher / cacher l'aide", "Pause / menu" };

    /// <summary>Première action de la partie « jeu et menus » (le reste : déplacements).</summary>
    public const int FirstMenuAction = (int)GameAction.Checkpoint;

    public static int Count => Names.Length;

    static readonly KeyCode[,] Azerty =
    {
        { KeyCode.Z, KeyCode.UpArrow },
        { KeyCode.S, KeyCode.DownArrow },
        { KeyCode.Q, KeyCode.LeftArrow },
        { KeyCode.D, KeyCode.RightArrow },
        { KeyCode.Space, KeyCode.None },
        { KeyCode.LeftShift, KeyCode.RightShift },
        { KeyCode.C, KeyCode.LeftControl },
        { KeyCode.Mouse0, KeyCode.None },
        { KeyCode.R, KeyCode.None },
        { KeyCode.Backspace, KeyCode.None },
        { KeyCode.H, KeyCode.None },
        { KeyCode.P, KeyCode.None },  // Échap marche toujours en plus
    };

    static readonly KeyCode[,] keys = new KeyCode[Names.Length, 2];
    static bool loaded;

    public static event Action Changed;

    static void EnsureLoaded()
    {
        if (loaded) return;
        loaded = true;
        for (int a = 0; a < Count; a++)
            for (int s = 0; s < 2; s++)
                keys[a, s] = (KeyCode)PlayerPrefs.GetInt($"touche_{a}_{s}", (int)Azerty[a, s]);
    }

    public static KeyCode Get(GameAction a, int slot)
    {
        EnsureLoaded();
        return keys[(int)a, slot];
    }

    /// <summary>Change une touche. Si elle servait déjà ailleurs, elle y est retirée.</summary>
    public static void Set(GameAction a, int slot, KeyCode k)
    {
        EnsureLoaded();
        if (k != KeyCode.None)
            for (int i = 0; i < Count; i++)
                for (int s = 0; s < 2; s++)
                    if (keys[i, s] == k) keys[i, s] = KeyCode.None;
        keys[(int)a, slot] = k;
        Save();
    }

    public static void ResetAzerty()
    {
        EnsureLoaded();
        for (int a = 0; a < Count; a++) for (int s = 0; s < 2; s++) keys[a, s] = Azerty[a, s];
        Save();
    }

    public static void ResetQwerty()
    {
        ResetAzerty();
        keys[(int)GameAction.Avancer, 0] = KeyCode.W;
        keys[(int)GameAction.Gauche, 0] = KeyCode.A;
        Save();
    }

    static void Save()
    {
        for (int a = 0; a < Count; a++)
            for (int s = 0; s < 2; s++)
                PlayerPrefs.SetInt($"touche_{a}_{s}", (int)keys[a, s]);
        PlayerPrefs.Save();
        Changed?.Invoke();
    }

    public static bool Held(GameAction a)
    {
        EnsureLoaded();
        var k0 = keys[(int)a, 0];
        var k1 = keys[(int)a, 1];
        return (k0 != KeyCode.None && Input.GetKey(k0)) || (k1 != KeyCode.None && Input.GetKey(k1));
    }

    public static bool Down(GameAction a)
    {
        EnsureLoaded();
        var k0 = keys[(int)a, 0];
        var k1 = keys[(int)a, 1];
        return (k0 != KeyCode.None && Input.GetKeyDown(k0)) || (k1 != KeyCode.None && Input.GetKeyDown(k1));
    }

    /// <summary>Texte court pour l'aide : la première touche de l'action.</summary>
    public static string Short(GameAction a)
    {
        var k = Get(a, 0);
        if (k == KeyCode.None) k = Get(a, 1);
        return KeyName(k);
    }

    public static string KeyName(KeyCode k)
    {
        switch (k)
        {
            case KeyCode.None: return "—";
            case KeyCode.Space: return "Espace";
            case KeyCode.LeftShift: return "Maj gauche";
            case KeyCode.RightShift: return "Maj droite";
            case KeyCode.LeftControl: return "Ctrl gauche";
            case KeyCode.RightControl: return "Ctrl droite";
            case KeyCode.LeftAlt: return "Alt";
            case KeyCode.RightAlt: return "Alt Gr";
            case KeyCode.Tab: return "Tab";
            case KeyCode.CapsLock: return "Verr. Maj";
            case KeyCode.Return: return "Entrée";
            case KeyCode.Backspace: return "Retour arrière";
            case KeyCode.UpArrow: return "Flèche haut";
            case KeyCode.DownArrow: return "Flèche bas";
            case KeyCode.LeftArrow: return "Flèche gauche";
            case KeyCode.RightArrow: return "Flèche droite";
            case KeyCode.Mouse0: return "Clic gauche";
            case KeyCode.Mouse1: return "Clic droit";
            case KeyCode.Mouse2: return "Clic molette";
            case KeyCode.Mouse3: return "Souris 4";
            case KeyCode.Mouse4: return "Souris 5";
        }
        string s = k.ToString();
        if (s.StartsWith("Alpha")) return s.Substring(5);
        if (s.StartsWith("Keypad")) return "Pavé " + s.Substring(6);
        return s;
    }

    /// <summary>Touches qu'on ne peut pas attribuer : Échap (menus, toujours actif) et Suppr (efface la case).</summary>
    public static bool IsReserved(KeyCode k) => k == KeyCode.Escape || k == KeyCode.Delete;

    static KeyCode[] candidates;

    /// <summary>La touche appuyée à cette image (clavier et souris), ou None.</summary>
    public static KeyCode PressedThisFrame()
    {
        if (candidates == null)
        {
            var all = (KeyCode[])Enum.GetValues(typeof(KeyCode));
            candidates = Array.FindAll(all, k => k != KeyCode.None && k < KeyCode.JoystickButton0);
        }
        foreach (var k in candidates)
            if (Input.GetKeyDown(k)) return k;
        return KeyCode.None;
    }
}
