using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Interface en jeu : une vue par joueur local (écran partagé), chrono ou mèche de la bombe,
/// scores, aide, noms au-dessus des têtes, mode spectateur, pause et résultats.
/// </summary>
public partial class GameUI
{
    class View
    {
        public LocalSlot slot;
        public SlapHand slap;
        public VisualElement root, crosshair, hitmarker;
        public Label role, info, banner, freeze, speed, tip;
    }

    readonly List<View> views = new List<View>();
    VisualElement viewsRoot, tagsRoot, timerWrap, scorePanel, scoreRows, helpPanel, hintWrap;
    Label timerLabel, modeLabel, scoreTitle, hintLabel;
    readonly List<Label> tagPool = new List<Label>();
    readonly List<(VisualElement row, VisualElement dot, Label name, Label val)> scoreRowPool = new List<(VisualElement, VisualElement, Label, Label)>();

    bool helpVisible = true;
    float helpShownAt;
    int viewsSignature = -1;
    float nextScore;
    GameMode helpMode = (GameMode)(-1);
    string helpKeys = "";

    void BuildHud()
    {
        viewsRoot = V("layer");
        hudLayer.Add(viewsRoot);
        tagsRoot = V("layer");
        hudLayer.Add(tagsRoot);

        timerWrap = V("top-center");
        timerLabel = L("3:00", "timer-pill");
        modeLabel = L("", "mode-label");
        timerWrap.Add(timerLabel);
        timerWrap.Add(modeLabel);
        hudLayer.Add(timerWrap);

        scorePanel = V("score");
        scoreTitle = L("", "score-title");
        scoreRows = V();
        scorePanel.Add(scoreTitle);
        scorePanel.Add(scoreRows);
        hudLayer.Add(scorePanel);

        helpPanel = V("help");
        hudLayer.Add(helpPanel);

        hintWrap = V("hint-wrap");
        hintLabel = L("Reviens sur la fenêtre du jeu pour reprendre la souris", "hint");
        hintWrap.Add(hintLabel);
        hudLayer.Add(hintWrap);

        IgnorePicking(hudLayer);
    }

    void BuildHelp()
    {
        helpPanel.Clear();
        string title, rule;
        switch (manager.Mode)
        {
            case GameMode.Contamination:
                title = "CONTAMINATION";
                rule = "Survis le plus longtemps. Chaque claque d'un chat contamine un survivant.";
                break;
            case GameMode.Parkour:
                title = "PARKOUR";
                rule = $"Passe les checkpoints jusqu'à l'arrivée, le plus vite possible. {Bindings.Short(GameAction.Checkpoint)} ou Select : revenir au checkpoint · {Bindings.Short(GameAction.Recommencer)} ou Y : recommencer, chrono à zéro.";
                break;
            case GameMode.BacASable:
                title = "BAC À SABLE";
                rule = $"Pas de chrono, pas de chat : essaie tout ! Claque les autres pour t'amuser. {Bindings.Short(GameAction.Checkpoint)} ou Select : revenir au départ.";
                break;
            case GameMode.Bombe:
                title = "BOMBE";
                rule = "Refile la bombe d'une claque avant la fin de la mèche, sinon tu exploses.";
                break;
            default:
                title = "CHAT CLASSIQUE";
                rule = "Sois chat le moins longtemps possible. Le chat transmet son rôle d'une claque.";
                break;
        }
        helpPanel.Add(L(title, "help-title"));
        helpPanel.Add(L(rule, "help-line"));
        string move = Bindings.Short(GameAction.Avancer) + Bindings.Short(GameAction.Gauche) + Bindings.Short(GameAction.Reculer) + Bindings.Short(GameAction.Droite);
        if (move.Length > 4) move = $"{Bindings.Short(GameAction.Avancer)}/{Bindings.Short(GameAction.Gauche)}/{Bindings.Short(GameAction.Reculer)}/{Bindings.Short(GameAction.Droite)}";
        helpPanel.Add(L($"Clavier : {move} bouger · {Bindings.Short(GameAction.Sauter)} sauter · {Bindings.Short(GameAction.Sprint)} sprint · {Bindings.Short(GameAction.Glisser)} glisser · {Bindings.Short(GameAction.Claque)} claque", "help-line"));
        helpPanel.Add(L("Manette : A sauter · LB sprint · B glisser · X ou RB claque", "help-line"));
        helpPanel.Add(L("Saute face à un mur pour l'escalader · cours le long d'un mur puis saute pour rebondir", "help-line"));
        helpPanel.Add(L($"Glisse sous les ouvertures basses · {Bindings.Short(GameAction.Aide)} : cacher l'aide · Échap : " + (manager.Session == SessionType.Local ? "pause" : "menu"), "help-line"));
        IgnorePicking(helpPanel);
        helpMode = manager.Mode;
    }

    void UpdateHud()
    {
        bool outdated = viewsSignature < 0 || views.Count != manager.Locals.Count;
        for (int i = 0; !outdated && i < views.Count; i++) outdated = views[i].slot != manager.Locals[i];
        if (outdated)
        {
            RebuildViews();
            viewsSignature = 1;
        }
        foreach (var v in views) UpdateView(v);

        bool split = manager.Locals.Count > 1;
        bool bomb = manager.Mode == GameMode.Bombe;
        float tl = manager.TimeLeft;
        int t = Mathf.CeilToInt(tl);
        bool parkour = manager.IsParkour;
        var me0 = manager.Locals.Count > 0 ? manager.Locals[0].runner : null;
        if (parkour && me0 != null)
        {
            // Parkour : le grand chrono est celui de TA course (remis à zéro par Recommencer)
            float run = me0.Finished ? me0.FinishTime : manager.RaceTime(me0);
            timerLabel.text = TagGameManager.FormatRaceTime(run);
        }
        else timerLabel.text = manager.IsSandbox ? "LIBRE" : bomb ? (tl < 10f ? $"{tl:0.0}" : $"{t}") : $"{t / 60}:{t % 60:00}";
        timerLabel.EnableInClassList("bomb", bomb);
        timerLabel.EnableInClassList("urgent", manager.Phase == GamePhase.Playing && !manager.IsSandbox && (bomb ? tl <= 5f : t <= 10));
        modeLabel.text = manager.IsSandbox ? $"BAC À SABLE · {TagRunner.All.Count(r => r.isPlayer)} JOUEUR(S)"
            : manager.Mode == GameMode.Parkour ? $"{ParkourRecords.Summary(manager.MapId).ToUpperInvariant()} · FIN DANS {t / 60}:{t % 60:00} · {TagRunner.All.Count(r => r.Finished)} / {TagRunner.All.Count(r => r.isPlayer)} ARRIVÉ(S)"
            : manager.Mode == GameMode.Classique ? "CHAT CLASSIQUE"
            : manager.Mode == GameMode.Contamination ? $"CONTAMINATION · {manager.Survivors} SURVIVANT(S)"
            : $"BOMBE · {manager.AliveCount} EN VIE";
        timerWrap.style.top = split ? Length.Percent(50) : new Length(14f);
        timerWrap.style.marginTop = split ? -46f : 0f;

        if (Time.time >= nextScore)
        {
            nextScore = Time.time + 0.25f;
            UpdateScores();
        }

        string keysSig = Bindings.Short(GameAction.Sauter) + Bindings.Short(GameAction.Avancer) + Bindings.Short(GameAction.Checkpoint) + Bindings.Short(GameAction.Recommencer) + Bindings.Short(GameAction.Aide);
        if (helpMode != manager.Mode || helpKeys != keysSig) { BuildHelp(); helpKeys = keysSig; }
        Show(helpPanel, helpVisible && manager.Phase == GamePhase.Playing && Time.time - helpShownAt < 25f);

        bool needClick = manager.HasMouseLocal && UnityEngine.Cursor.lockState != CursorLockMode.Locked &&
                         manager.Phase == GamePhase.Playing && !manager.Paused && !manager.ShowOnlineMenu;
        Show(hintWrap, needClick);
        hudLayer.EnableInClassList("hud-split", split);

        UpdateNameTags();
    }

    // ---------------------------------------------------------------- Vues des joueurs

    void RebuildViews()
    {
        viewsRoot.Clear();
        views.Clear();
        bool split = manager.Locals.Count > 1;

        foreach (var s in manager.Locals)
        {
            var v = new View { slot = s, slap = s.runner ? s.runner.GetComponent<SlapHand>() : null };
            v.root = V("hud-view");
            if (split) { v.root.AddToClassList("split"); v.root.AddToClassList("split-border"); }

            Rect r = s.cam != null ? s.cam.rect : new Rect(0f, 0f, 1f, 1f);
            v.root.style.left = Length.Percent(r.x * 100f);
            v.root.style.top = Length.Percent((1f - r.yMax) * 100f);
            v.root.style.width = Length.Percent(r.width * 100f);
            v.root.style.height = Length.Percent(r.height * 100f);

            v.crosshair = V("crosshair");
            v.root.Add(v.crosshair);
            v.hitmarker = V("hitmarker");
            v.root.Add(v.hitmarker);

            var top = V("top-center");
            bool underTimer = manager.Locals.Count == 2 && views.Count == 1;
            top.style.top = !split ? 136f : underTimer ? 84f : 12f;
            if (split && s.runner)
                top.Add(L(s.runner.displayName, "player-name"));
            v.role = L("", "role-pill");
            v.info = L("", "info");
            top.Add(v.role);
            top.Add(v.info);
            v.root.Add(top);

            v.banner = L("", "banner");
            v.root.Add(v.banner);
            v.freeze = L("", "freeze");
            v.root.Add(v.freeze);
            v.speed = L("", "speed");
            v.root.Add(v.speed);

            // Conseil du parcours d'entraînement, en bas au centre
            v.tip = L("", "strong");
            v.tip.style.position = Position.Absolute;
            v.tip.style.bottom = Length.Percent(16);
            v.tip.style.left = Length.Percent(18);
            v.tip.style.right = Length.Percent(18);
            v.tip.style.unityTextAlign = TextAnchor.MiddleCenter;
            v.tip.style.whiteSpace = WhiteSpace.Normal;
            v.tip.style.fontSize = split ? 16 : 22;
            v.tip.style.color = Color.white;
            v.tip.style.backgroundColor = new Color(0.07f, 0.07f, 0.07f, 0.82f);
            v.tip.style.paddingTop = v.tip.style.paddingBottom = 12;
            v.tip.style.paddingLeft = v.tip.style.paddingRight = 20;
            v.tip.style.borderTopLeftRadius = v.tip.style.borderTopRightRadius = v.tip.style.borderBottomLeftRadius = v.tip.style.borderBottomRightRadius = 14;
            v.root.Add(v.tip);

            IgnorePicking(v.root);
            viewsRoot.Add(v.root);
            views.Add(v);
        }
    }

    void UpdateView(View v)
    {
        var me = v.slot.runner;
        if (me == null) return;
        var mode = manager.Mode;
        bool it = me.IsIt;
        string role, info = "";
        Color infoColor = new Color(0.93f, 0.93f, 0.93f); // texte clair sur le fond sombre du HUD
        string pill;

        if (me.Eliminated)
        {
            role = "SPECTATEUR";
            pill = "pill-out";
            var watched = v.slot.parkour ? v.slot.parkour.Spectating : null;
            info = watched != null ? $"Tu regardes {manager.NameOf(watched)} · saut ou clic pour changer" : "";
        }
        else if (mode == GameMode.BacASable)
        {
            pill = "pill-free";
            role = "BAC À SABLE";
            info = $"Claques reçues : {me.HitCount} · {Bindings.Short(GameAction.Checkpoint)} : revenir au départ";
        }
        else if (mode == GameMode.Parkour)
        {
            pill = "pill-free";
            int n = manager.CheckpointCount;
            string keys = $"{Bindings.Short(GameAction.Checkpoint)} : checkpoint · {Bindings.Short(GameAction.Recommencer)} / Y : recommencer";
            role = me.Finished ? "ARRIVÉ !" : $"CHECKPOINT {me.Checkpoint} / {Mathf.Max(0, n - 1)}";
            info = me.Finished ? $"Ton temps : {TagGameManager.FormatRaceTime(me.FinishTime)}"
                : !me.RaceStarted ? "Bouge pour lancer le chrono · " + keys
                : $"{(me.Checkpoint >= n - 1 ? "Arrivée" : "Prochain checkpoint")} à {manager.DistanceToNext(me):0} m · {TagGameManager.FormatRaceTime(manager.RaceTime(me))} · " + keys;
        }
        else if (it)
        {
            pill = "pill-it";
            role = mode == GameMode.Bombe ? "TU AS LA BOMBE" : mode == GameMode.Contamination ? "CONTAMINÉ" : "TU ES LE CHAT";
            var prey = Nearest(me, r => !r.IsIt, out float d);
            info = prey != null ? $"Cible la plus proche : {manager.NameOf(prey)} · {d:0} m" : "Plus personne à attraper !";
        }
        else
        {
            pill = "pill-free";
            role = mode == GameMode.Bombe ? "ÉVITE LA BOMBE" : mode == GameMode.Contamination ? "SURVIS !" : "FUIS LE CHAT !";
            var chat = Nearest(me, r => r.IsIt, out float d);
            if (chat != null)
            {
                info = mode == GameMode.Contamination ? $"{manager.ItCount} chat(s) · le plus proche à {d:0} m"
                    : mode == GameMode.Bombe ? $"La bombe : {manager.NameOf(chat)} · {d:0} m"
                    : $"Le chat ({manager.NameOf(chat)}) est à {d:0} m";
                if (d < 8f) infoColor = new Color(1f, 0.42f, 0.36f);
            }
        }
        if (v.role.text != role) v.role.text = role;
        v.role.EnableInClassList("pill-it", pill == "pill-it");
        v.role.EnableInClassList("pill-free", pill == "pill-free");
        v.role.EnableInClassList("pill-out", pill == "pill-out");
        if (v.info.text != info) v.info.text = info;
        Show(v.info, info.Length > 0);
        v.info.style.color = infoColor;

        bool showBanner = Time.time < v.slot.bannerUntil && !string.IsNullOrEmpty(v.slot.banner);
        if (showBanner)
        {
            if (v.banner.text != v.slot.banner) v.banner.text = v.slot.banner;
            v.banner.style.color = v.slot.bannerColor;
        }
        v.banner.EnableInClassList("show", showBanner);

        bool frozen = me.IsFrozen && manager.Phase == GamePhase.Playing && !me.Eliminated;
        Show(v.freeze, frozen);
        if (frozen) v.freeze.text = Mathf.CeilToInt(me.FrozenRemaining).ToString();

        string tip = manager.IsParkour || manager.IsSandbox ? manager.TipFor(me) : null;
        Show(v.tip, tip != null);
        if (tip != null && v.tip.text != tip) v.tip.text = tip;

        v.speed.text = v.slot.parkour && !me.Eliminated ? $"{v.slot.parkour.HorizontalSpeed * 3.6f:0} km/h" : "";

        Show(v.crosshair, !me.Eliminated);
        if (v.slot.cam && !me.Eliminated)
        {
            var target = Slap.FindTarget(me, v.slot.cam.transform.position, v.slot.cam.transform.forward);
            bool tagable = target != null && me.IsIt && !target.IsIt && !me.IsFrozen;
            v.crosshair.EnableInClassList("target", tagable);
            v.crosshair.EnableInClassList("target-free", target != null && !tagable);
        }
        v.hitmarker.EnableInClassList("show", v.slap != null && Time.time - v.slap.LastHitTime < 0.12f);
    }

    static TagRunner Nearest(TagRunner from, System.Func<TagRunner, bool> pred, out float dist)
    {
        TagRunner best = null;
        dist = float.MaxValue;
        foreach (var r in TagRunner.All)
        {
            if (r == from || r.Eliminated || !pred(r)) continue;
            float d = Vector3.Distance(r.transform.position, from.transform.position);
            if (d < dist) { dist = d; best = r; }
        }
        return best;
    }

    // ---------------------------------------------------------------- Scores

    void UpdateScores()
    {
        var mode = manager.Mode;
        scoreTitle.text = mode == GameMode.BacASable ? "BAC À SABLE · CLAQUES REÇUES"
            : mode == GameMode.Parkour ? "COURSE · LE PLUS RAPIDE GAGNE"
            : mode == GameMode.Classique ? "TEMPS PASSÉ CHAT · LE PLUS HAUT PERD"
            : mode == GameMode.Contamination ? "TEMPS DE SURVIE · LE PLUS HAUT GAGNE"
            : "BOMBE · LE DERNIER DEBOUT GAGNE";
        var rank = manager.Ranking();

        while (scoreRowPool.Count < rank.Count)
        {
            var row = V("score-row");
            var dot = V("dot");
            var name = L("", "score-name");
            var val = L("", "score-val");
            row.Add(dot);
            row.Add(name);
            row.Add(val);
            IgnorePicking(row);
            scoreRows.Add(row);
            scoreRowPool.Add((row, dot, name, val));
        }
        for (int i = 0; i < scoreRowPool.Count; i++)
        {
            var e = scoreRowPool[i];
            bool used = i < rank.Count;
            Show(e.row, used);
            if (!used) continue;
            var r = rank[i];
            e.dot.style.backgroundColor = r.IsIt ? new Color(1f, 0.23f, 0.19f) : r.baseColor;
            string suffix = r.Eliminated ? "  · éliminé" : r.IsIt ? (mode == GameMode.Bombe ? "  · bombe" : mode == GameMode.Classique ? "  · chat" : "  · contaminé") : "";
            e.name.text = $"{i + 1}. {manager.NameOf(r)}{suffix}";
            e.val.text = mode == GameMode.BacASable ? $"{r.HitCount}"
                : mode == GameMode.Parkour ? (r.Finished ? TagGameManager.FormatRaceTime(r.FinishTime) : $"CP {r.Checkpoint}")
                : mode == GameMode.Bombe ? (r.Eliminated ? "—" : "en vie") : $"{(mode == GameMode.Classique ? r.ItTime : r.FreeTime):0} s";
            e.row.EnableInClassList("me", r.IsLocalHuman);
            e.row.EnableInClassList("it", r.IsIt);
            e.row.EnableInClassList("out", r.Eliminated);
        }
    }

    // ---------------------------------------------------------------- Noms au-dessus des têtes

    void UpdateNameTags()
    {
        int used = 0;
        if (root.panel != null && !manager.HideNames)
        {
            foreach (var s in manager.Locals)
            {
                if (s.cam == null) continue;
                Rect px = s.cam.pixelRect;
                foreach (var r in TagRunner.All)
                {
                    if (r == s.runner || r.Eliminated) continue;
                    float lift = r.look.sign && r.signText.Length > 0 ? 3.05f : 2.35f;
                    Vector3 sp = s.cam.WorldToScreenPoint(r.transform.position + Vector3.up * lift);
                    if (sp.z <= 0.5f || sp.z > 45f) continue;
                    if (!px.Contains(new Vector2(sp.x, sp.y))) continue;

                    Vector2 p = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(sp.x, Screen.height - sp.y));
                    Label tag;
                    if (used < tagPool.Count) tag = tagPool[used];
                    else
                    {
                        tag = L("", "nametag");
                        tag.pickingMode = PickingMode.Ignore;
                        tagsRoot.Add(tag);
                        tagPool.Add(tag);
                    }
                    used++;
                    if (tag.text != r.displayName) tag.text = r.displayName;
                    tag.EnableInClassList("it", r.IsIt);
                    tag.style.left = p.x;
                    tag.style.top = p.y;
                    float k = Mathf.Clamp(1.4f - sp.z / 40f, 0.6f, 1.2f);
                    tag.style.scale = new Scale(new Vector3(k, k, 1f));
                    Show(tag, true);
                }
            }
        }
        for (int i = used; i < tagPool.Count; i++) Show(tagPool[i], false);
    }

    // ---------------------------------------------------------------- Pause, menu en ligne, résultats

    VisualElement pausePage, onlineMenuPage, resultsPage, resultsList, resultsNext;
    Button pauseRestart, onlineRestart, pauseEndSandbox, onlineEndSandbox;
    Label resultsHeadline, resultsWait;
    Button resultsReplay, resultsMenu;
    float nextResults;

    void BuildOverlays()
    {
        pauseRestart = B("Recommencer le parcours", () => manager.RestartLocalRaces());
        onlineRestart = B("Recommencer le parcours", () => manager.RestartLocalRaces());
        pauseEndSandbox = B("Terminer (changer de mode)", () => manager.FinishSandbox());
        onlineEndSandbox = B("Terminer (changer de mode)", () => manager.FinishSandbox());
        pausePage = SmallMenu("Pause",
            B("Reprendre", () => manager.Resume(), "btn-primary"),
            pauseRestart,
            pauseEndSandbox,
            B("Options", OpenOptionsOverlay),
            B("Menu principal", () => manager.StopSession(), "btn-ghost"));
        onlineMenuPage = SmallMenu("Menu",
            B("Reprendre", () => manager.Resume(), "btn-primary"),
            onlineRestart,
            onlineEndSandbox,
            B("Options", OpenOptionsOverlay),
            B("Quitter la partie", () => manager.LeaveSession(), "btn-ghost"));
        resultsPage = BuildResults();
        overlayLayer.Add(pausePage);
        overlayLayer.Add(onlineMenuPage);
        overlayLayer.Add(resultsPage);
        Show(pausePage, false);
        Show(onlineMenuPage, false);
        Show(resultsPage, false);
    }

    VisualElement SmallMenu(string title, params Button[] buttons)
    {
        var page = V("screen-center");
        var p = V("panel panel-small");
        page.Add(p);
        var t = L(title, "h1");
        t.style.unityTextAlign = TextAnchor.MiddleCenter;
        p.Add(t);
        foreach (var b in buttons) p.Add(b);
        return page;
    }

    /// <summary>Carte dont l'écran des résultats montre le classement : celle qu'on clique pour la suite si c'est un parcours.</summary>
    int ResultsBoardMap() =>
        manager.NextMode == GameMode.Parkour && OnlineLeaderboard.IdFor(manager.NextMap) != null ? manager.NextMap : manager.MapId;

    bool ResultsBoardVisible() =>
        OnlineLeaderboard.IdFor(ResultsBoardMap()) != null && (manager.IsParkour || manager.NextMode == GameMode.Parkour);

    VisualElement BuildResults()
    {
        var page = V("screen-center");
        var p = V("panel");
        p.style.width = 1500;
        page.Add(p);
        p.Add(L("Fin de la manche", "h1"));
        resultsHeadline = L("", "result-headline");
        p.Add(resultsHeadline);

        // À gauche le classement, à droite le mode et la carte de la manche suivante (hôte ou partie locale)
        var cols = V("row");
        cols.style.alignItems = Align.FlexStart;
        var left = V();
        left.style.width = 700;
        left.style.marginRight = 36;
        var scroll = new ScrollView(ScrollViewMode.Vertical);
        scroll.style.maxHeight = 520;
        menuRefreshers.Add(() => scroll.style.maxHeight = ResultsBoardVisible() ? 250 : 520); // place pour le classement mondial
        resultsList = V();
        scroll.Add(resultsList);
        left.Add(scroll);
        resultsWait = L("En attente de l'hôte pour la prochaine manche…", "muted");
        resultsWait.style.marginTop = 12;
        left.Add(resultsWait);
        left.Add(LeaderboardPanel(ResultsBoardMap, ResultsBoardVisible)); // classement du parcours choisi pour la suite, sinon de celui qu'on vient de faire
        cols.Add(left);

        resultsNext = V("grow");
        var nextTitle = L("MANCHE SUIVANTE", "h2");
        nextTitle.style.marginTop = 0;
        resultsNext.Add(nextTitle);
        var nextModes = ModeCards(() => manager.IsAuthority, true, true);
        nextModes.Query<Label>(className: "card-title").ForEach(l => l.style.fontSize = 16); // les 4 modes tiennent sur la ligne
        nextModes.Query<VisualElement>(className: "card").ForEach(cd => { cd.style.paddingLeft = 10; cd.style.paddingRight = 6; cd.style.marginLeft = 4; cd.style.marginRight = 4; });
        resultsNext.Add(nextModes);
        resultsNext.Add(L("CARTE", "h2"));
        resultsNext.Add(MapCardsGrid(() => manager.IsAuthority, true));
        resultsNext.Add(SettingsRow(() => manager.IsAuthority));
        var lookRow = V("row");
        lookRow.style.marginTop = 10;
        lookRow.Add(B("Personnage", OpenCharacterOverlay, "btn-small"));
        var opt = B("Options et touches", OpenOptionsOverlay, "btn-small");
        opt.style.marginLeft = 10;
        lookRow.Add(opt);
        resultsNext.Add(lookRow);
        var replayHint = L("", "muted");
        menuRefreshers.Add(() => { string h = $"{Bindings.Short(GameAction.Checkpoint)} : rejouer · Échap : menu"; if (replayHint.text != h) replayHint.text = h; });
        resultsNext.Add(replayHint);
        cols.Add(resultsNext);
        p.Add(cols);
        resultsMenu = B("Menu principal", () => manager.LeaveSession(), "btn-ghost");
        resultsReplay = B("Rejouer", () => manager.Replay(), "btn-primary");
        p.Add(Footer(resultsMenu, resultsReplay));
        return page;
    }

    void UpdateOverlays()
    {
        var ph = manager.Phase;
        Show(pausePage, ph == GamePhase.Playing && manager.Paused && !optionsOverlay);
        Show(onlineMenuPage, ph == GamePhase.Playing && manager.ShowOnlineMenu && !optionsOverlay);
        Show(resultsPage, ph == GamePhase.Over && !optionsOverlay);
        if (ph == GamePhase.Over && optionsOverlay) Show(menuLayer, true);
        Show(pauseRestart, manager.IsParkour);
        Show(pauseEndSandbox, manager.IsSandbox && manager.IsAuthority);
        Show(onlineEndSandbox, manager.IsSandbox && manager.IsAuthority);
        Show(onlineRestart, manager.IsParkour);
        if (ph == GamePhase.Over) foreach (var r in menuRefreshers) r(); // cartes de la manche suivante
        if (ph == GamePhase.Over && Time.time >= nextResults)
        {
            nextResults = Time.time + 0.5f;
            FillResults();
        }
    }

    void FillResults()
    {
        var mode = manager.Mode;
        var rank = manager.Ranking();
        resultsHeadline.text = manager.ResultsHeadline();
        resultsHeadline.style.color = mode == GameMode.Classique ? new Color(0.85f, 0.12f, 0.1f) : Dark;

        resultsList.Clear();
        bool anySurvivor = rank.Any(r => !r.IsIt);
        for (int i = 0; i < rank.Count; i++)
        {
            var r = rank[i];
            var row = V("rank-row");
            row.EnableInClassList("me", r.IsLocalHuman);
            for (int k = 1; k <= 3; k++) row.EnableInClassList("podium-" + k, i == k - 1 && rank.Count > 1);
            string medal = i == 0 ? " gold" : i == 1 ? " silver" : i == 2 ? " bronze" : "";
            row.Add(L($"{i + 1}", "rank-num" + medal));
            var dot = V("dot");
            dot.style.backgroundColor = r.baseColor;
            row.Add(dot);
            row.Add(L(r.displayName, "rank-name"));

            string stat;
            if (mode == GameMode.Parkour)
            {
                if (i == 0 && r.Finished) row.Add(L("VAINQUEUR", "badge win"));
                int medalRank = ParkourRecords.Medal(manager.MapId, r.FinishTime);
                if (r.Finished && medalRank >= 0) { var mb = L(ParkourRecords.MedalName(medalRank), "badge"); mb.style.backgroundColor = ParkourRecords.MedalColor(medalRank); mb.style.color = Dark; mb.style.marginLeft = 8; row.Add(mb); }
                stat = r.Finished ? $"arrivé en {TagGameManager.FormatRaceTime(r.FinishTime)}" : $"checkpoint {r.Checkpoint} / {Mathf.Max(0, manager.CheckpointCount - 1)}";
            }
            else if (mode == GameMode.Classique)
            {
                if (i == rank.Count - 1 && rank.Count > 1) row.Add(L("PERDANT", "badge lose"));
                else if (i == 0) row.Add(L("GAGNANT", "badge win"));
                stat = $"chat {r.ItTime:0} s · {r.TagsMade} claque(s)";
            }
            else if (mode == GameMode.Contamination)
            {
                if (!r.IsIt) row.Add(L("SURVIVANT", "badge win"));
                else if (!anySurvivor && i == 0) row.Add(L("DERNIER SURVIVANT", "badge win"));
                stat = $"{r.FreeTime:0} s de survie · {r.TagsMade} contamination(s)";
            }
            else
            {
                if (!r.Eliminated) row.Add(L("DERNIER DEBOUT", "badge win"));
                else if (i == rank.Count - 1) row.Add(L("PREMIER À EXPLOSER", "badge lose"));
                stat = r.Eliminated ? $"éliminé · bombe tenue {r.ItTime:0} s" : $"bombe tenue {r.ItTime:0} s · {r.TagsMade} passe(s)";
            }
            var s = L(stat, "rank-stat");
            s.style.marginLeft = 18;
            row.Add(s);
            resultsList.Add(row);
        }

        bool authority = manager.IsAuthority;
        Show(resultsReplay, authority);
        Show(resultsNext, authority);
        resultsReplay.text = manager.NextMode != manager.Mode || manager.NextMap != manager.MapId ? "Lancer la suite" : "Rejouer";
        Show(resultsWait, !authority);
        resultsMenu.text = authority ? "Menu principal" : "Quitter la partie";
    }
}
