using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Interface du jeu (UI Toolkit, construite en code) : menus, interface en jeu, pause, résultats.
/// Le style est dans Assets/UI/Jeu.uss. Les menus sont dans GameUI.Menu.cs, le jeu dans GameUI.Hud.cs.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public partial class GameUI : MonoBehaviour
{
    public StyleSheet style;
    public TagGameManager manager;
    public Texture2D logo;

    UIDocument doc;
    VisualElement root, menuLayer, hudLayer, overlayLayer, toastLayer;
    GamePhase lastPhase = (GamePhase)(-1);
    bool built;

    static readonly Color Red = new Color(1f, 0.43f, 0.43f);
    static readonly Color White = new Color(1f, 0.96f, 0.91f);
    static readonly Color Dark = new Color(0.07f, 0.07f, 0.07f);

    void Start()
    {
        doc = GetComponent<UIDocument>();
        if (UpdateChecker.Instance == null) gameObject.AddComponent<UpdateChecker>();
        if (manager == null) manager = TagGameManager.Instance;
        LoadUiPrefs();

        root = doc.rootVisualElement;
        root.Clear();
        if (style != null) root.styleSheets.Add(style);
        root.AddToClassList("jeu-root");
        root.pickingMode = PickingMode.Ignore;

        hudLayer = Layer("hud");
        menuLayer = Layer("menus");
        overlayLayer = Layer("overlays");
        toastLayer = Layer("toasts");

        BuildMenus();
        BuildHud();
        BuildOverlays();
        BuildToasts();
        manager.Toast += OnToast;
        built = true;

        // Visite automatique avec captures d'écran : -captures <dossier>
        var args = Environment.GetCommandLineArgs();
        int ci = Array.IndexOf(args, "-captures");
        if (ci >= 0 && ci + 1 < args.Length) StartCoroutine(CaptureTour(args[ci + 1]));
    }

    System.Collections.IEnumerator CaptureTour(string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        manager.SuspendPrefs = true;
        void Snap(string n) => ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, n + ".png"));
        // Réglages du joueur restaurés à la fin : la visite ne doit rien changer à ses préférences
        var savedMode = manager.Mode;
        float savedLength = manager.RoundLength;
        int savedLocals = manager.LocalPlayerCount;
        var wait = new WaitForSeconds(1.2f);

        yield return new WaitForSeconds(2.5f);
        Snap("1_titre"); yield return wait;
        whatsNewOpen = false; // sans l'enregistrer : le joueur la verra quand même
        Go(MenuPage.Play); yield return wait; Snap("2_partie"); yield return wait;
        Go(MenuPage.Online); yield return wait; Snap("3_en_ligne"); yield return wait;
        Go(MenuPage.Options); yield return wait; Snap("4_options"); yield return wait;
        Go(MenuPage.Keys); yield return wait; Snap("4a_touches"); yield return wait;
        Go(MenuPage.Leaderboards); yield return new WaitForSeconds(5f); Snap("4f_classements"); yield return wait; OpenRecordKey(); yield return wait; Snap("4g_cle"); yield return wait;
        Go(MenuPage.Character); yield return new WaitForSeconds(2f); Snap("4b_personnage"); yield return wait;
        {
            // Quelques personnages remodelés, onglet par onglet
            var keepLook = manager.PlayerLook;
            var looks = new[]
            {
                new CharacterLook { color = 1, shape = 1, earStyle = 2, hat = 3, mouth = 1, accessory = 1, pattern = 1, handColor = 3, eyes = 1 },
                new CharacterLook { color = 5, shape = 2, earStyle = 1, hat = 2, mouth = 2, accessory = 2, pattern = 2, handColor = 1, eyes = 0 },
                new CharacterLook { color = 3, shape = 3, earStyle = 3, hat = 5, mouth = 3, accessory = 3, pattern = 3, handColor = 5, eyes = 3 },
                new CharacterLook { color = 10, shape = 0, earStyle = 5, hat = 7, mouth = 1, accessory = 0, pattern = 2, handColor = 4, eyes = 5 },
                new CharacterLook { color = 7, shape = 0, earStyle = 4, hat = 4, mouth = 2, accessory = 0, pattern = 3, handColor = 4, eyes = 2 },
                new CharacterLook { color = 11, shape = 1, earStyle = 0, hat = 6, mouth = 3, accessory = 1, pattern = 0, handColor = 3, eyes = 4 },
                new CharacterLook { color = 0, shape = 2, earStyle = 1, hat = 1, mouth = 1, accessory = 3, pattern = 1, handColor = 0, eyes = 1 },
            };
            for (int i = 0; i < looks.Length; i++)
            {
                characterTab = i % 4;
                manager.PlayerLook = looks[i];
                yield return new WaitForSeconds(1.2f);
                Snap($"4c_perso_{i}");
            }
            characterTab = 0;
            manager.PlayerLook = keepLook;
            yield return wait;
        }
        var savedLook = manager.PlayerLook;
        string savedSign = manager.PlayerSign;
        manager.PlayerSign = "Attrape-moi";
        manager.PlayerLook = new CharacterLook { color = 4, eyes = 1, eyeColor = 1, earStyle = 1, hand = 1, handColor = 0, sign = true, hat = 3, shape = 1 };
        yield return new WaitForSeconds(1.5f); Snap("4c_personnage_grands_yeux"); yield return wait;
        manager.PlayerLook = new CharacterLook { color = 3, eyes = 3, eyeColor = 4, earStyle = 0, hand = 2, handColor = 3, sign = true };
        yield return new WaitForSeconds(2.6f); Snap("4d_personnage_boxe"); yield return wait;
        manager.PlayerLook = new CharacterLook { color = 10, eyes = 5, eyeColor = 2, earStyle = 3, hand = 3, handColor = 4, hat = 6, shape = 3, pattern = 2 };
        yield return new WaitForSeconds(1.2f); Snap("4e_personnage_doigts"); yield return wait;
        manager.PlayerLook = savedLook;
        manager.PlayerSign = savedSign;
        int savedMap = manager.MapId;
        Go(MenuPage.Title);
        for (int m = 0; m < MapLibrary.Count; m++)
        {
            manager.SetMap(m);
            yield return new WaitForSeconds(2.5f);
            Snap($"carte_{m}");
            yield return wait;
        }
        manager.SetMap(savedMap);

        manager.StartHost(NetSession.DefaultPort, manager.PlayerName);
        yield return new WaitForSeconds(1.5f); Snap("5_salon"); yield return wait;
        // Salon rempli de joueurs fictifs (affichage seulement), qui arrivent les uns après les autres
        lobbyDemo = new List<(string, int)>();
        var demo = new[] { ("Alice", 2), ("Bob", 5), ("Zoé", 8), ("Max", 3), ("Lina", 6), ("Tom", 10), ("Nour", 1) };
        for (int d = 0; d < demo.Length; d++)
        {
            var lk = CharacterLook.RandomFor(demo[d].Item2, new System.Random(d * 7 + 3));
            lk.shape = d % 4; lk.hat = (d + 1) % 8; lk.earStyle = d % 6; lk.pattern = d % 4; lk.accessory = (d + 1) % 4; lk.mouth = 1 + d % 3;
            lobbyDemo.Add((demo[d].Item1, lk.Pack()));
            yield return new WaitForSeconds(0.35f);
            if (d == 2) { yield return new WaitForSeconds(1.5f); Snap("5a_salon_4_joueurs"); }
        }
        yield return new WaitForSeconds(0.25f); Snap("5b_salon_arrivee");
        yield return new WaitForSeconds(2f); Snap("5c_salon_plein"); yield return wait;
        lobbyDemo = null;
        manager.StopSession();

        // Bac à sable
        manager.SetMode(GameMode.BacASable);
        manager.StartLocal(1);
        yield return new WaitForSeconds(4f); Snap("6b_bac_a_sable"); yield return wait;
        manager.StopSession();

        manager.Mode = GameMode.Classique;
        manager.RoundLength = 180f;
        manager.StartLocal(1);
        yield return new WaitForSeconds(5f); Snap("6_jeu"); yield return wait;
        manager.OpenMenuInGame();
        yield return wait; Snap("7_pause"); yield return wait;
        manager.StopSession();

        manager.Mode = GameMode.Contamination;
        manager.RoundLength = 12f;
        manager.StartLocal(2);
        yield return new WaitForSeconds(6f); Snap("8_ecran_partage");
        yield return new WaitForSeconds(9f); Snap("9_resultats"); manager.SetNextMode(GameMode.Parkour); manager.NextMap = 8; yield return new WaitForSeconds(4f); Snap("9b_resultats_classement");
        yield return wait;
        manager.StopSession();

        // Mode Bombe avec une mèche courte pour voir l'explosion et le spectateur
        float savedFuse = manager.bombFuse;
        manager.bombFuse = 6f;
        manager.Mode = GameMode.Bombe;
        manager.StartLocal(1);
        yield return new WaitForSeconds(4.5f); Snap("10_bombe");
        yield return new WaitForSeconds(2.2f); Snap("11_explosion");
        yield return new WaitForSeconds(10f); Snap("12_bombe_suite");
        manager.bombFuse = savedFuse;
        manager.StopSession();

        // Les deux parcours, et les options ouvertes en pleine partie
        for (int m = 5; m < MapLibrary.Count; m++)
        {
            if (!MapLibrary.IsParkour(m)) continue;
            manager.SetMode(GameMode.Parkour);
            manager.SetMap(m);
            manager.StartLocal(1);
            yield return new WaitForSeconds(4f); Snap($"13_parcours_{m}");
            yield return wait;
        }
        manager.OpenMenuInGame();
        OpenOptionsOverlay();
        yield return wait; Snap("14_options_en_jeu"); yield return wait;
        manager.StopSession();
        manager.SetMode(GameMode.Classique);
        manager.SetMap(savedMap);
        manager.Mode = savedMode;
        manager.RoundLength = savedLength;
        manager.LocalPlayerCount = savedLocals;
        Application.Quit();
    }

    void OnDestroy()
    {
        if (manager != null) manager.Toast -= OnToast;
    }

    VisualElement Layer(string name)
    {
        var v = new VisualElement { name = name };
        v.AddToClassList("layer");
        v.pickingMode = PickingMode.Ignore;
        root.Add(v);
        return v;
    }

    void Update()
    {
        if (!built || manager == null) return;
        var phase = manager.Phase;
        bool inMenu = phase == GamePhase.Menu || phase == GamePhase.Lobby;

        if (phase != lastPhase)
        {
            OnPhaseChanged(lastPhase, phase);
            lastPhase = phase;
        }

        // Échap partout : revient en arrière (options, touches, sous-menus, résultats)
        bool listening = listenAction >= 0;
        if (Input.GetKeyDown(KeyCode.Escape) && !listening) HandleEscape(phase);

        // Options ouvertes en jeu : refermées si on reprend la partie
        if (optionsOverlay && phase == GamePhase.Playing && !manager.Paused && !manager.ShowOnlineMenu) CloseOptions();

        Show(menuLayer, inMenu || optionsOverlay);
        Show(hudLayer, !inMenu);
        if (inMenu || optionsOverlay) UpdateMenus();
        UpdateLobbyStage(inMenu && current == MenuPage.Lobby);
        if (!inMenu)
        {
            if (Bindings.Down(GameAction.Aide)) helpVisible = !helpVisible;
            UpdateHud();
        }
        UpdateOverlays();
        UpdateToasts();
        UpdateGamepadNav();
        manager.UiBlocksEscape = optionsOverlay || listenAction >= 0;
    }

    void HandleEscape(GamePhase phase)
    {
        if (optionsOverlay)
        {
            if (current == MenuPage.Keys) Go(MenuPage.Options);
            else CloseOptions();
            return;
        }
        if (phase == GamePhase.Over) { manager.LeaveSession(); return; }
        if (phase == GamePhase.Menu || phase == GamePhase.Lobby) NavBack(); // même chose que B à la manette
    }

    void OnPhaseChanged(GamePhase from, GamePhase to)
    {
        if (optionsOverlay) { optionsOverlay = false; listenAction = -1; SaveUiPrefs(); }
        if (to == GamePhase.Menu)
        {
            hostIps = null;
            Go(from == GamePhase.Lobby ? MenuPage.Online : MenuPage.Title);
            viewsSignature = -1;
        }
        if (to == GamePhase.Lobby) hostIps = null;
        if (to == GamePhase.Playing && from != GamePhase.Over) helpShownAt = Time.time;
        if (to == GamePhase.Over) nextResults = 0f;
    }

    // ---------------------------------------------------------------- Outils

    static Label L(string text, string classes = null)
    {
        var l = new Label(text);
        AddClasses(l, classes);
        return l;
    }

    static VisualElement V(string classes = null)
    {
        var v = new VisualElement();
        AddClasses(v, classes);
        return v;
    }

    static Button B(string text, Action onClick, string classes = null)
    {
        var b = new Button(onClick) { text = text, userData = onClick };
        b.AddToClassList("btn");
        AddClasses(b, classes);
        return b;
    }

    static void AddClasses(VisualElement e, string classes)
    {
        if (string.IsNullOrEmpty(classes)) return;
        foreach (var c in classes.Split(' '))
            if (c.Length > 0) e.AddToClassList(c);
    }

    static void Show(VisualElement v, bool show)
    {
        var d = show ? DisplayStyle.Flex : DisplayStyle.None;
        if (v.style.display.value != d) v.style.display = d;
    }

    static void IgnorePicking(VisualElement e)
    {
        e.pickingMode = PickingMode.Ignore;
        foreach (var c in e.Children()) IgnorePicking(c);
    }

    static string ColorDot(Color c) => ColorUtility.ToHtmlStringRGB(c);

    // ---------------------------------------------------------------- Annonces (fil d'actualité) et messages

    class ToastItem
    {
        public Label label;
        public float until;
    }

    readonly List<ToastItem> toasts = new List<ToastItem>();
    VisualElement feed, statusWrap;
    Label statusLabel;

    void BuildToasts()
    {
        feed = V("feed");
        feed.pickingMode = PickingMode.Ignore;
        toastLayer.Add(feed);

        statusWrap = V("status");
        statusWrap.pickingMode = PickingMode.Ignore;
        statusLabel = L("", "status-box");
        statusWrap.Add(statusLabel);
        toastLayer.Add(statusWrap);
        IgnorePicking(statusWrap);
    }

    void OnToast(string text, Color c)
    {
        var l = L(text, "toast");
        // Texte noir sur fond blanc ; la couleur de l'annonce devient un liseré à gauche
        l.style.borderLeftWidth = 6;
        l.style.borderLeftColor = c.r > 0.9f && c.g > 0.9f && c.b > 0.9f ? Dark : c;
        l.pickingMode = PickingMode.Ignore;
        feed.Add(l);
        toasts.Add(new ToastItem { label = l, until = Time.time + 4f });
        while (toasts.Count > 5)
        {
            toasts[0].label.RemoveFromHierarchy();
            toasts.RemoveAt(0);
        }
    }

    void UpdateToasts()
    {
        for (int i = toasts.Count - 1; i >= 0; i--)
        {
            var t = toasts[i];
            if (Time.time > t.until) t.label.AddToClassList("hide");
            if (Time.time > t.until + 0.5f)
            {
                t.label.RemoveFromHierarchy();
                toasts.RemoveAt(i);
            }
        }
        var ph = manager.Phase;
        Show(feed, ph == GamePhase.Playing);

        string st = manager.Status;
        Show(statusWrap, st != null);
        if (st != null && statusLabel.text != st) statusLabel.text = st;
    }

    // ---------------------------------------------------------------- Préférences d'affichage

    void LoadUiPrefs()
    {
        AudioListener.volume = PlayerPrefs.GetFloat("volume", 0.8f);
        PlayerParkour.FovSetting = PlayerPrefs.GetFloat("fov", 80f);
        PlayerParkour.AutoSprint = PlayerPrefs.GetInt("sprintAuto", 0) == 1;
        int q = PlayerPrefs.GetInt("qualite", -1);
        if (q >= 0 && q < QualitySettings.names.Length) QualitySettings.SetQualityLevel(q, true);
        helpVisible = PlayerPrefs.GetInt("aide", 1) == 1;
        Music.Volume = PlayerPrefs.GetFloat("musique", 0.3f);
        Music.Ensure();
    }

    void SaveUiPrefs()
    {
        PlayerPrefs.SetFloat("volume", AudioListener.volume);
        PlayerPrefs.SetFloat("fov", PlayerParkour.FovSetting);
        PlayerPrefs.SetInt("sprintAuto", PlayerParkour.AutoSprint ? 1 : 0);
        PlayerPrefs.SetInt("qualite", QualitySettings.GetQualityLevel());
        PlayerPrefs.SetInt("aide", helpVisible ? 1 : 0);
        PlayerPrefs.SetFloat("musique", Music.Volume);
        manager.SavePrefs();
    }
}
