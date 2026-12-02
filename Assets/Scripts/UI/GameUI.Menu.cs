using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>Écrans de menu : titre, partie sur ce PC, en ligne, salon, options.</summary>
public partial class GameUI
{
    enum MenuPage { Title, Play, Online, Lobby, Options, Character, Keys }

    MenuPage current = MenuPage.Title;
    readonly Dictionary<MenuPage, VisualElement> pages = new Dictionary<MenuPage, VisualElement>();
    readonly List<Action> menuRefreshers = new List<Action>();

    static readonly float[] Durations = { 120f, 180f, 300f, 480f };

    TextField pseudoField, ipField, portHostField, portJoinField, codeField;
    VisualElement devicesBox;
    float nextDeviceRefresh;

    VisualElement lobbyHostBox, lobbyWaitRow, lobbySpinner, lobbyPlayers, lobbySettings;
    Label lobbyTitle, lobbyAddress, lobbyStatus, lobbyHint, lobbyTip;
    Button lobbyStart;
    int lobbyHash = -1;
    List<string> hostIps;

    void BuildMenus()
    {
        pages[MenuPage.Title] = BuildTitle();
        pages[MenuPage.Play] = BuildPlay();
        pages[MenuPage.Online] = BuildOnline();
        pages[MenuPage.Lobby] = BuildLobby();
        pages[MenuPage.Options] = BuildOptions();
        pages[MenuPage.Character] = BuildCharacterPage();
        pages[MenuPage.Keys] = BuildKeysPage();
        foreach (var p in pages.Values) menuLayer.Add(p);
        Go(MenuPage.Title);
    }

    void Go(MenuPage page)
    {
        current = page;
        foreach (var kv in pages) Show(kv.Value, kv.Key == page);
        if (page == MenuPage.Title && pseudoField != null) pseudoField.SetValueWithoutNotify(manager.PlayerName);
        SetPreviewActive(page == MenuPage.Character);
    }

    void UpdateMenus()
    {
        if (manager.Phase == GamePhase.Lobby && current != MenuPage.Lobby && !optionsOverlay) Go(MenuPage.Lobby);
        if (manager.Phase == GamePhase.Menu && current == MenuPage.Lobby) Go(MenuPage.Online);

        foreach (var r in menuRefreshers) r();
        if (current == MenuPage.Play && Time.time >= nextDeviceRefresh)
        {
            nextDeviceRefresh = Time.time + 0.5f;
            RefreshDevices();
        }
        if (current == MenuPage.Lobby) UpdateLobby();
        if (current == MenuPage.Character) UpdateCharacterPage();
        if (current == MenuPage.Keys) UpdateKeysPage();
    }

    // ---------------------------------------------------------------- Écran titre

    VisualElement BuildTitle()
    {
        var page = V("layer title-shade");
        var side = V("title-side");
        page.Add(side);

        var logoImg = V("logo-img");
        if (logo != null) logoImg.style.backgroundImage = logo;
        side.Add(logoImg);
        side.Add(L("PARKOUR · CLAQUES · BOMBE", "logo-sub"));

        var row = V("pseudo-row");
        var lbl = L("Pseudo", "setting-label");
        lbl.style.width = 140;
        row.Add(lbl);
        pseudoField = new TextField { maxLength = 16, value = manager.PlayerName };
        pseudoField.AddToClassList("field");
        pseudoField.AddToClassList("grow");
        pseudoField.RegisterValueChangedCallback(e => manager.PlayerName = NetSession.Clean(e.newValue));
        row.Add(pseudoField);
        side.Add(row);

        side.Add(B("Jouer sur ce PC", () => Go(MenuPage.Play), "btn-primary"));
        side.Add(B("Jouer en ligne", () => Go(MenuPage.Online)));
        side.Add(B("Tutoriel", () => { SaveUiPrefs(); manager.StartTutorial(); }));
        side.Add(B("Personnage", () => Go(MenuPage.Character)));
        side.Add(B("Options", () => Go(MenuPage.Options)));
        side.Add(B("Quitter", () => { SaveUiPrefs(); Application.Quit(); }, "btn-ghost"));
        side.Add(UpdateBanner());
        side.Add(L("Version " + UpdateChecker.CurrentVersion, "version"));
        return page;
    }

    // ---------------------------------------------------------------- Mise à jour

    /// <summary>Bandeau « nouvelle version disponible » de l'écran titre.</summary>
    VisualElement UpdateBanner()
    {
        var box = V();
        box.style.marginTop = 18;
        box.style.paddingTop = 14;
        box.style.paddingBottom = 14;
        box.style.paddingLeft = 18;
        box.style.paddingRight = 18;
        box.style.backgroundColor = Dark;
        box.style.borderTopLeftRadius = box.style.borderTopRightRadius = box.style.borderBottomLeftRadius = box.style.borderBottomRightRadius = 16;
        var title = L("", "strong");
        title.style.color = Color.white;
        title.style.whiteSpace = WhiteSpace.Normal;
        box.Add(title);
        var row = V("row");
        row.style.marginTop = 10;
        var get = B("Télécharger", UpdateAction, "btn-small");
        get.style.marginRight = 10;
        row.Add(get);
        row.Add(B("Nouveautés", () => UpdateChecker.Instance?.OpenPage(), "btn-small"));
        var later = B("Plus tard", () => { if (UpdateChecker.Instance) UpdateChecker.Instance.Dismissed = true; }, "btn-small btn-ghost");
        later.style.marginLeft = 10;
        row.Add(later);
        box.Add(row);
        menuRefreshers.Add(() =>
        {
            var u = UpdateChecker.Instance;
            bool show = u != null && u.Status == UpdateChecker.State.Available && !u.Dismissed;
            Show(box, show);
            if (show) title.text = $"Nouvelle version {u.LatestVersion} disponible (tu as la {u.LocalVersion})";
            if (show) RefreshUpdateButton(get, u);
        });
        return box;
    }

    /// <summary>Télécharger (en arrière-plan, on peut jouer pendant ce temps), puis installer et redémarrer.</summary>
    static void UpdateAction()
    {
        var u = UpdateChecker.Instance;
        if (u == null) return;
        if (u.DownloadStatus == UpdateChecker.Download.Ready) u.InstallAndRestart();
        else u.StartDownload();
    }

    static void RefreshUpdateButton(Button b, UpdateChecker u)
    {
        string text = u.DownloadStatus == UpdateChecker.Download.Running ? $"Téléchargement… {u.DownloadProgress * 100f:0} %"
            : u.DownloadStatus == UpdateChecker.Download.Ready ? "Installer et redémarrer"
            : u.DownloadStatus == UpdateChecker.Download.Failed ? "Réessayer" : "Télécharger";
        if (b.text != text) b.text = text;
        b.SetEnabled(u.DownloadStatus != UpdateChecker.Download.Running);
    }

    /// <summary>Ligne des options : vérifier à la demande.</summary>
    VisualElement UpdateRow()
    {
        var row = V("setting");
        row.Add(L("Mise à jour", "setting-label"));
        var status = L("", "muted");
        status.style.flexGrow = 1;
        row.Add(status);
        var check = B("Vérifier", () => { var u = UpdateChecker.Instance; if (u) { u.Dismissed = false; u.Check(); } }, "btn-small");
        row.Add(check);
        var get = B("Télécharger", UpdateAction, "btn-small btn-primary");
        get.style.marginLeft = 10;
        row.Add(get);
        menuRefreshers.Add(() =>
        {
            var u = UpdateChecker.Instance;
            var st = u != null ? u.Status : UpdateChecker.State.Idle;
            status.text = st == UpdateChecker.State.Checking ? "Vérification…"
                : st == UpdateChecker.State.Available ? $"Version {u.LatestVersion} disponible (tu as la {u.LocalVersion})"
                : st == UpdateChecker.State.UpToDate ? $"Tu as la dernière version ({u.LocalVersion})"
                : st == UpdateChecker.State.Failed ? "Impossible de vérifier (pas de connexion ?)" : $"Version {UpdateChecker.CurrentVersion}";
            Show(get, st == UpdateChecker.State.Available);
            if (u != null && st == UpdateChecker.State.Available) RefreshUpdateButton(get, u);
        });
        return row;
    }

    // ---------------------------------------------------------------- Blocs de réglages réutilisables

    /// <summary>forNext : choix pour la manche suivante (écran des résultats) au lieu du réglage actuel.</summary>
    VisualElement ModeCards(Func<bool> editable, bool compact = false, bool forNext = false)
    {
        modeCompact = compact;
        modeForNext = forNext;
        var cards = V("cards");
        cards.Add(ModeCard(GameMode.Classique, "MODE 1", "Chat classique",
            "Le chat transmet son rôle d'une claque. À la fin, celui qui a été chat le plus longtemps perd.", editable));
        cards.Add(ModeCard(GameMode.Contamination, "MODE 2", "Contamination",
            "Chaque claque d'un chat contamine un survivant, qui chasse à son tour. Le dernier survivant gagne.", editable));
        cards.Add(ModeCard(GameMode.Bombe, "MODE 3", "Bombe",
            "Le porteur de la bombe a 30 secondes pour la refiler d'une claque. Sinon il explose et regarde la suite. Le dernier debout gagne.", editable));
        cards.Add(ModeCard(GameMode.Parkour, "MODE 4", "Parkour",
            "Une course chronométrée sur un parcours. Si tu tombes, tu repars du dernier checkpoint. Le plus rapide gagne (sans bots).", editable));
        return cards;
    }

    bool modeCompact, modeForNext;

    VisualElement ModeCard(GameMode mode, string tag, string title, string text, Func<bool> editable)
    {
        var c = V(modeCompact ? "card card-compact" : "card");
        c.Add(L(tag, "card-tag"));
        c.Add(L(title, "card-title"));
        if (!modeCompact) c.Add(L(text, "card-text"));
        bool next = modeForNext;
        Action select = () => { if (!editable()) return; if (next) manager.SetNextMode(mode); else manager.SetMode(mode); };
        c.RegisterCallback<ClickEvent>(_ => select());
        c.focusable = true;
        c.userData = select;
        menuRefreshers.Add(() =>
        {
            c.EnableInClassList("selected", (next ? manager.NextMode : manager.Mode) == mode);
            c.EnableInClassList("locked", !editable());
        });
        return c;
    }

    VisualElement Seg<T>(string label, IEnumerable<T> values, Func<T, string> name, Func<T> get, Action<T> set, Func<bool> editable)
    {
        var row = V("setting");
        row.Add(L(label, "setting-label"));
        var seg = V("seg");
        row.Add(seg);
        foreach (var v in values)
        {
            var val = v;
            Action act = () => { if (editable()) set(val); };
            var b = new Button(act) { text = name(val), userData = act };
            b.AddToClassList("seg-btn");
            seg.Add(b);
            menuRefreshers.Add(() =>
            {
                bool sel = EqualityComparer<T>.Default.Equals(get(), val);
                b.EnableInClassList("selected", sel);
                b.SetEnabled(editable() || sel);
            });
        }
        return row;
    }

    VisualElement Stepper(string label, Func<int> get, Action<int> set, int min, int max, Func<bool> editable)
    {
        var row = V("setting");
        row.Add(L(label, "setting-label"));
        Action dec = () => { if (editable()) set(Mathf.Max(min, get() - 1)); };
        var minus = new Button(dec) { text = "-", userData = dec };
        minus.AddToClassList("seg-btn");
        var value = L("", "stepper-value");
        Action inc = () => { if (editable()) set(Mathf.Min(max, get() + 1)); };
        var plus = new Button(inc) { text = "+", userData = inc };
        plus.AddToClassList("seg-btn");
        row.Add(minus);
        row.Add(value);
        row.Add(plus);
        menuRefreshers.Add(() =>
        {
            value.text = get().ToString();
            minus.SetEnabled(editable() && get() > min);
            plus.SetEnabled(editable() && get() < max);
        });
        return row;
    }

    VisualElement SliderRow(string label, float min, float max, Func<float> get, Action<float> set, Func<float, string> fmt)
    {
        var row = V("setting");
        row.Add(L(label, "setting-label"));
        var s = new Slider(min, max) { value = get() };
        s.AddToClassList("slider");
        var value = L(fmt(get()), "slider-value");
        s.RegisterValueChangedCallback(e =>
        {
            set(e.newValue);
            value.text = fmt(e.newValue);
        });
        row.Add(s);
        row.Add(value);
        return row;
    }

    VisualElement FieldRow(string label, string initial, int maxLength, out TextField field)
    {
        var row = V("setting");
        var l = L(label, "setting-label");
        l.style.width = 170;
        row.Add(l);
        field = new TextField { maxLength = maxLength, value = initial };
        field.AddToClassList("field");
        field.AddToClassList("grow");
        row.Add(field);
        return row;
    }

    VisualElement Footer(params Button[] buttons)
    {
        var f = V("footer");
        foreach (var b in buttons) f.Add(b);
        return f;
    }

    VisualElement MapCards(Func<bool> editable, bool compact = false, bool forNext = false)
    {
        bool next = forNext;
        var cards = V("cards");
        for (int i = 0; i < MapLibrary.Count; i++)
        {
            int id = i;
            var c = V("card card-compact");
            c.Add(L(MapLibrary.Tags[i], "card-tag"));
            c.Add(L(MapLibrary.Names[i], "card-title"));
            if (!compact) c.Add(L(MapLibrary.Descriptions[i], "card-text"));
            Label recordLabel = null;
            if (MapLibrary.IsParkour(i))
            {
                recordLabel = L("", "card-tag");
                recordLabel.style.marginTop = 6;
                c.Add(recordLabel);
            }
            Action pick = () => { if (!editable()) return; if (next) manager.NextMap = id; else manager.SetMap(id); };
            c.RegisterCallback<ClickEvent>(_ => pick());
            c.focusable = true;
            c.userData = pick;
            menuRefreshers.Add(() =>
            {
                bool parkour = (next ? manager.NextMode : manager.Mode) == GameMode.Parkour;
                Show(c, MapLibrary.IsParkour(id) == parkour); // cartes de parcours en mode Parkour seulement
                c.EnableInClassList("selected", (next ? manager.NextMap : manager.MapId) == id);
                if (recordLabel != null)
                {
                    string rec = ParkourRecords.Summary(id);
                    if (recordLabel.text != rec) recordLabel.text = rec;
                }
                c.EnableInClassList("locked", !editable());
            });
            cards.Add(c);
        }
        return cards;
    }

    /// <summary>Cartes sur deux lignes (pour la colonne étroite du salon).</summary>
    VisualElement MapCardsGrid(Func<bool> editable, bool forNext = false)
    {
        const int perLine = 3;
        var all = MapCards(editable, true, forNext);
        var grid = V();
        var cards = all.Children().ToList();
        bool? lastKind = null;
        // Les lignes sont refaites quand on passe d'un mode de chat au Parkour (cartes différentes)
        menuRefreshers.Add(() =>
        {
            bool kind = (forNext ? manager.NextMode : manager.Mode) == GameMode.Parkour;
            if (lastKind == kind) return;
            lastKind = kind;
            grid.Clear();
            var visible = cards.Where((c, i) => MapLibrary.IsParkour(i) == kind).ToList();
            for (int i = 0; i < visible.Count; i += perLine)
            {
                var line = V("cards");
                line.style.marginBottom = 12;
                for (int k = i; k < i + perLine; k++)
                {
                    if (k < visible.Count) { line.Add(visible[k]); continue; }
                    var filler = V("card-compact");
                    filler.style.flexGrow = 1;
                    filler.style.flexBasis = 0;
                    filler.style.marginLeft = 8;
                    filler.style.marginRight = 8;
                    filler.style.visibility = Visibility.Hidden;
                    line.Add(filler);
                }
                grid.Add(line);
            }
        });
        return grid;
    }

    /// <summary>Durée et bots sur une seule ligne.</summary>
    VisualElement SettingsRow(Func<bool> editable)
    {
        var row = V("row");
        row.style.flexWrap = Wrap.Wrap;
        var d = DurationSeg(editable);
        d.style.marginRight = 40;
        row.Add(d);
        var b = BotsStepper(editable);
        b.Q<Label>(className: "setting-label").style.width = 90;
        row.Add(b);

        // Option de lancement : pseudos cachés pendant la partie (révélés au classement final)
        var wrap = V();
        wrap.Add(row);
        wrap.Add(Seg("Pseudos en partie", new[] { false, true }, v => v ? "Cachés" : "Affichés",
            () => manager.HideNames, v => manager.HideNames = v, editable));
        return wrap;
    }

    VisualElement DurationSeg(Func<bool> editable) =>
        Seg("Durée", Durations, d => $"{d / 60f:0} min", () => manager.RoundLength, d => manager.RoundLength = d, editable);

    VisualElement BotsStepper(Func<bool> editable) =>
        Stepper("Bots", () => manager.BotCount, v => manager.BotCount = v, 0, 10, editable);

    // ---------------------------------------------------------------- Partie sur ce PC

    VisualElement BuildPlay()
    {
        var page = V("screen-center");
        var p = V("panel panel-wide");
        page.Add(p);

        p.Add(L("Partie sur ce PC", "h1"));
        p.Add(L("MODE DE JEU", "h2"));
        p.Add(ModeCards(() => true));
        p.Add(L("CARTE", "h2"));
        p.Add(MapCards(() => true));

        p.Add(L("RÉGLAGES", "h2"));
        p.Add(Seg("Joueurs sur ce PC", new[] { 1, 2, 3, 4 }, n => n == 1 ? "Seul" : $"{n} joueurs",
            () => manager.LocalPlayerCount, n => manager.LocalPlayerCount = n, () => true));
        devicesBox = V("chips");
        devicesBox.style.marginLeft = 260;
        p.Add(devicesBox);
        p.Add(SettingsRow(() => true));

        p.Add(Footer(
            B("Retour", () => Go(MenuPage.Title), "btn-ghost"),
            B("Lancer la partie", () => { SaveUiPrefs(); manager.StartLocal(manager.LocalPlayerCount); }, "btn-primary")));
        return page;
    }

    void RefreshDevices()
    {
        devicesBox.Clear();
        var names = Input.GetJoystickNames();
        bool PadOk(int pad) => pad - 1 < names.Length && !string.IsNullOrEmpty(names[pad - 1]);

        int n = manager.LocalPlayerCount;
        if (n == 1)
        {
            devicesBox.Add(L("Toi : clavier + souris" + (PadOk(1) ? " ou manette 1" : ""), "chip ok"));
            return;
        }
        devicesBox.Add(L("J1 : clavier + souris", "chip ok"));
        for (int i = 1; i < n; i++)
        {
            bool ok = PadOk(i);
            devicesBox.Add(L($"J{i + 1} : manette {i}{(ok ? "" : " (non branchée)")}", ok ? "chip ok" : "chip bad"));
        }
    }

    // ---------------------------------------------------------------- En ligne

    VisualElement BuildOnline()
    {
        var page = V("screen-center");
        var p = V("panel panel-wide");
        page.Add(p);

        p.Add(L("Jouer en ligne", "h1"));
        p.Add(L("Un joueur crée un salon et reçoit un code. Les autres tapent ce code pour le rejoindre, où qu'ils soient. Les bots complètent les places libres.", "muted"));

        var cols = V("columns");
        cols.style.marginTop = 22;
        cols.style.marginLeft = -12;
        cols.style.marginRight = -12;
        p.Add(cols);

        var host = V("column");
        host.Add(L("HÉBERGER", "h2"));
        host.Add(L("Crée un salon : un code à donner à tes amis s'affiche. Tu choisis le mode et la carte, puis tu lances.", "muted"));
        var create = B("Créer un salon", () => { SaveUiPrefs(); manager.HostWithCode(); }, "btn-primary");
        create.style.marginTop = 20;
        host.Add(create);
        cols.Add(host);

        var join = V("column");
        join.Add(L("REJOINDRE", "h2"));
        join.Add(L("Tape le code que l'hôte voit dans son salon.", "muted"));
        codeField = new TextField { maxLength = 8, value = "" };
        codeField.AddToClassList("field");
        codeField.AddToClassList("code-field");
        codeField.style.marginTop = 14;
        codeField.RegisterValueChangedCallback(e =>
        {
            string up = (e.newValue ?? "").ToUpperInvariant().Replace(" ", "");
            if (up != e.newValue) codeField.SetValueWithoutNotify(up);
        });
        join.Add(codeField);
        var go = B("Rejoindre", () => { SaveUiPrefs(); manager.JoinWithCode(codeField.value); }, "btn-primary");
        go.style.marginTop = 14;
        join.Add(go);
        cols.Add(join);

        // Option avancée : par adresse IP (réseau local, sans les services Unity)
        var advToggle = B("Par adresse IP (réseau local) ▾", null, "btn-ghost btn-small");
        advToggle.style.alignSelf = Align.FlexStart;
        advToggle.style.marginTop = 14;
        p.Add(advToggle);
        var adv = V("row");
        adv.style.flexWrap = Wrap.Wrap;
        adv.style.display = DisplayStyle.None;
        p.Add(adv);
        Action toggle = () => adv.style.display = adv.style.display == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None;
        advToggle.clicked += toggle;
        advToggle.userData = toggle;

        var ipRow = FieldRow("Adresse IP", manager.JoinAddress.Contains(".") ? manager.JoinAddress : "192.168.1.", 64, out ipField);
        ipRow.style.width = 560;
        adv.Add(ipRow);
        var portRow = FieldRow("Port", manager.PortText, 5, out portJoinField);
        portRow.style.width = 330;
        portRow.style.marginLeft = 20;
        adv.Add(portRow);
        portHostField = portJoinField;
        var ipButtons = V("row");
        ipButtons.style.marginTop = 10;
        var hostIp = B("Héberger par IP", () =>
        {
            manager.PortText = portJoinField.value;
            SaveUiPrefs();
            manager.StartHost(ParsePort(portJoinField.value), manager.PlayerName);
        }, "btn-small");
        hostIp.style.marginRight = 12;
        ipButtons.Add(hostIp);
        ipButtons.Add(B("Rejoindre par IP", () =>
        {
            manager.JoinAddress = ipField.value.Trim();
            manager.PortText = portJoinField.value;
            SaveUiPrefs();
            manager.JoinGame(manager.JoinAddress, ParsePort(portJoinField.value), manager.PlayerName);
        }, "btn-small"));
        adv.Add(ipButtons);

        p.Add(Footer(B("Retour", () => Go(MenuPage.Title), "btn-ghost")));
        return page;
    }

    static string QualityName(int i)
    {
        string n = QualitySettings.names[i];
        switch (n)
        {
            case "Very Low": return "Très basse";
            case "Low": return "Basse";
            case "Medium": return "Moyenne";
            case "High": return "Haute";
            case "Very High": return "Très haute";
            default: return n;
        }
    }

    static int ParsePort(string text) =>
        int.TryParse(text, out int p) && p > 0 && p < 65536 ? p : NetSession.DefaultPort;

    // ---------------------------------------------------------------- Salon

    VisualElement BuildLobby()
    {
        var page = V("screen-center");
        var p = V("panel panel-xwide");
        page.Add(p);

        lobbyTitle = L("Salon", "h1");
        p.Add(lobbyTitle);

        // Deux colonnes : à gauche l'adresse et les joueurs, à droite les réglages de la partie
        var cols = V("row");
        cols.style.alignItems = Align.FlexStart;
        var left = V();
        left.style.width = 560;
        left.style.marginRight = 40;
        var right = V("grow");
        cols.Add(left);
        cols.Add(right);
        p.Add(cols);
        var host = left;

        lobbyHostBox = V();
        lobbyHint = L("Donne ce code à tes amis :", "muted");
        lobbyHostBox.Add(lobbyHint);
        var box = V("address-box row spread");
        lobbyAddress = L("", "address");
        box.Add(lobbyAddress);
        box.Add(B("Copier", () =>
        {
            var n = manager.Net;
            GUIUtility.systemCopyBuffer = n != null && n.UsesRelay ? (n.JoinCode ?? "") : hostIps != null && hostIps.Count > 0 ? $"{hostIps[0]}:{n?.Port}" : "";
            manager.ShowStatus("Copié !");
        }, "btn-small"));
        lobbyHostBox.Add(box);
        lobbyTip = L("", "muted");
        lobbyHostBox.Add(lobbyTip);
        host.Add(lobbyHostBox);

        lobbyWaitRow = V("row");
        lobbyWaitRow.style.marginTop = 10;
        lobbySpinner = V("spinner");
        lobbyWaitRow.Add(lobbySpinner);
        lobbyStatus = L("", "h2");
        lobbyStatus.style.whiteSpace = WhiteSpace.Normal;
        lobbyStatus.style.flexShrink = 1;
        lobbyWaitRow.Add(lobbyStatus);
        host.Add(lobbyWaitRow);

        host.Add(L("JOUEURS", "h2"));
        lobbyPlayers = V("player-list");
        host.Add(lobbyPlayers);

        Func<bool> isHost = () => manager.Session == SessionType.Host;
        lobbySettings = V();
        var modeTitle = L("MODE DE JEU", "h2");
        modeTitle.style.marginTop = 0;
        lobbySettings.Add(modeTitle);
        lobbySettings.Add(ModeCards(isHost, true));
        lobbySettings.Add(L("CARTE", "h2"));
        lobbySettings.Add(MapCardsGrid(isHost));
        lobbySettings.Add(SettingsRow(isHost));
        right.Add(lobbySettings);

        lobbyStart = B("Lancer la partie", () => { SaveUiPrefs(); manager.BeginOnlineRound(); }, "btn-primary");
        p.Add(Footer(B("Quitter le salon", () => manager.LeaveSession(), "btn-ghost"), B("Options", OpenOptionsOverlay, "btn-ghost"), lobbyStart));
        return page;
    }

    void UpdateLobby()
    {
        bool host = manager.Session == SessionType.Host;
        var net = manager.Net;
        bool connected = net != null && net.Connected;

        lobbyTitle.text = host ? "Ton salon" : "Salon";
        Show(lobbyHostBox, host);
        Show(lobbyStart, host);
        bool hostWaiting = host && net != null && !net.Ready;
        Show(lobbyWaitRow, !host || hostWaiting);
        Show(lobbySpinner, !connected);
        lobbyStatus.text = hostWaiting ? "Création du salon…"
            : connected ? "Connecté ! En attente que l'hôte lance la partie…"
            : net != null && net.UsesRelay ? $"Connexion au salon {net.JoinCode}{(net.ViaWebSocket ? " (par WebSocket)" : "")}…" : $"Connexion à {manager.JoinAddress}…";
        lobbySpinner.style.rotate = new Rotate(new Angle(Time.time * 300f, AngleUnit.Degree));
        Show(lobbySettings, host || connected);

        Show(lobbyStart, host && net != null && net.Ready);
        if (host && net != null)
        {
            if (net.UsesRelay)
            {
                lobbyHint.text = "Donne ce code à tes amis :";
                lobbyAddress.text = net.JoinCode ?? "……";
                lobbyAddress.EnableInClassList("join-code", true);
                lobbyTip.text = "Ils cliquent sur Jouer en ligne, puis tapent ce code dans Rejoindre. Ça marche par Internet, sans réglage.";
            }
            else
            {
                if (hostIps == null) hostIps = NetSession.LocalAddresses();
                lobbyHint.text = "Donne cette adresse à tes amis :";
                lobbyAddress.EnableInClassList("join-code", false);
                lobbyAddress.text = hostIps.Count > 0 ? string.Join("    ", hostIps.Select(ip => $"{ip}:{net.Port}")) : "(aucune adresse réseau trouvée)";
                lobbyTip.text = "Même box ou même Wi-Fi : ça marche directement. Sinon, crée plutôt un salon avec un code.";
            }
        }

        List<string> names = host && net != null
            ? new[] { net.LocalName }.Concat(net.Peers.Select(x => x.name)).ToList()
            : manager.lobbyNames.ToList();
        List<int> looks = host && net != null
            ? new[] { manager.PlayerLook.Pack() }.Concat(net.Peers.Select(x => x.look)).ToList()
            : manager.lobbyLooks.ToList();
        int hash = (string.Join("|", names) + string.Join(",", looks)).GetHashCode();
        if (hash == lobbyHash) return;
        lobbyHash = hash;

        lobbyPlayers.Clear();
        for (int i = 0; i < names.Count; i++)
        {
            var card = V("player-card");
            var dot = V("dot");
            dot.style.backgroundColor = i < looks.Count ? CharacterLook.Unpack(looks[i]).BodyColor : RunnerFactory.Palette[i % RunnerFactory.Palette.Length];
            card.Add(dot);
            card.Add(L(names[i], "strong"));
            if (i == 0)
            {
                var tag = L("HÔTE", "badge win");
                card.Add(tag);
            }
            lobbyPlayers.Add(card);
        }
        if (names.Count == 0) lobbyPlayers.Add(L("…", "muted"));
    }

    // ---------------------------------------------------------------- Options

    /// <summary>Options ouvertes par-dessus le salon ou la partie (pause, menu en ligne).</summary>
    bool optionsOverlay;

    void OpenOptionsOverlay()
    {
        optionsOverlay = true;
        Go(MenuPage.Options);
    }

    void CloseOptions()
    {
        SaveUiPrefs();
        listenAction = -1;
        if (optionsOverlay)
        {
            optionsOverlay = false;
            Go(manager.Phase == GamePhase.Lobby ? MenuPage.Lobby : MenuPage.Title);
        }
        else Go(MenuPage.Title);
    }

    VisualElement BuildOptions()
    {
        var page = V("screen-center");
        var p = V("panel panel-wide");
        page.Add(p);

        p.Add(L("Options", "h1"));
        p.Add(L("CONTRÔLES", "h2"));
        p.Add(SliderRow("Sensibilité souris", 0.5f, 6f, () => KeyboardMouseInput.Sensitivity, v => KeyboardMouseInput.Sensitivity = v, v => v.ToString("0.0")));
        p.Add(SliderRow("Sensibilité manette", 60f, 400f, () => GamepadInput.LookSpeed, v => GamepadInput.LookSpeed = v, v => v.ToString("0")));
        var keysBtn = B("Modifier les touches", () => Go(MenuPage.Keys), "btn-small");
        keysBtn.style.alignSelf = Align.FlexStart;
        keysBtn.style.marginTop = 12;
        p.Add(keysBtn);

        p.Add(L("AFFICHAGE ET SON", "h2"));
        p.Add(SliderRow("Champ de vision", 60f, 110f, () => PlayerParkour.FovSetting, v => PlayerParkour.FovSetting = v, v => $"{v:0}°"));
        p.Add(SliderRow("Volume", 0f, 1f, () => AudioListener.volume, v => AudioListener.volume = v, v => $"{v * 100f:0} %"));
        p.Add(SliderRow("Musique", 0f, 1f, () => Music.Volume, v => Music.Volume = v, v => $"{v * 100f:0} %"));
        p.Add(Seg("Qualité", Enumerable.Range(0, QualitySettings.names.Length), QualityName,
            () => QualitySettings.GetQualityLevel(), i => QualitySettings.SetQualityLevel(i, true), () => true));
        p.Add(Seg("Fenêtre", new[] { true, false }, b => b ? "Plein écran" : "Fenêtré",
            () => Screen.fullScreen, b => Screen.fullScreen = b, () => true));
        p.Add(Seg("Aide en jeu", new[] { true, false }, b => b ? "Affichée" : "Cachée",
            () => helpVisible, b => helpVisible = b, () => true));
        p.Add(UpdateRow());

        p.Add(Footer(B("Retour", CloseOptions, "btn-primary")));
        return page;
    }
}
