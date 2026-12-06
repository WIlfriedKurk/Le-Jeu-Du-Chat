using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Navigation des menus à la manette (n'importe quelle manette branchée) :
/// stick gauche ou croix pour se déplacer, A pour valider, B pour revenir, gauche/droite sur un curseur.
/// </summary>
public partial class GameUI
{
    float navRepeatAt;
    Vector2Int navHeld;
    VisualElement navContainer;

    /// <summary>L'écran (ou la fenêtre) actuellement manipulable, ou null pendant le jeu.</summary>
    VisualElement ActiveNavContainer()
    {
        var ph = manager.Phase;
        if (optionsOverlay) return pages.TryGetValue(current, out var o) ? o : null;
        if (ph == GamePhase.Playing && manager.Paused) return pausePage;
        if (ph == GamePhase.Playing && manager.ShowOnlineMenu) return onlineMenuPage;
        if (ph == GamePhase.Over) return resultsPage;
        if (ph == GamePhase.Menu || ph == GamePhase.Lobby) return pages.TryGetValue(current, out var p) ? p : null;
        return null;
    }

    static float PadAxis(string name)
    {
        try { return Input.GetAxisRaw(name); } catch { return 0f; }
    }

    static Vector2 PadDirection()
    {
        Vector2 best = Vector2.zero;
        for (int pad = 1; pad <= 4; pad++)
        {
            var stick = new Vector2(PadAxis($"J{pad}X"), PadAxis($"J{pad}Y"));
            var dpad = new Vector2(PadAxis($"J{pad}DX"), PadAxis($"J{pad}DY"));
            if (stick.sqrMagnitude > best.sqrMagnitude) best = stick;
            if (dpad.sqrMagnitude > best.sqrMagnitude) best = dpad;
        }
        return best;
    }

    void UpdateGamepadNav()
    {
        var container = ActiveNavContainer();
        if (container != navContainer)
        {
            navContainer = container;
            if (container != null) FocusDefault(container);
        }
        if (container == null) return;

        // Direction quantifiée avec répétition quand on la maintient
        Vector2 d = PadDirection();
        Vector2Int q = Vector2Int.zero;
        if (Mathf.Abs(d.x) > 0.55f && Mathf.Abs(d.x) >= Mathf.Abs(d.y)) q.x = d.x > 0 ? 1 : -1;
        else if (Mathf.Abs(d.y) > 0.55f) q.y = d.y > 0 ? 1 : -1;
        if (q != navHeld)
        {
            navHeld = q;
            if (q != Vector2Int.zero) { NavMove(container, q); navRepeatAt = Time.unscaledTime + 0.38f; }
        }
        else if (q != Vector2Int.zero && Time.unscaledTime >= navRepeatAt)
        {
            NavMove(container, q);
            navRepeatAt = Time.unscaledTime + 0.11f;
        }

        if (Input.GetKeyDown(KeyCode.JoystickButton0)) NavSubmit(container);
        if (Input.GetKeyDown(KeyCode.JoystickButton1)) NavBack();
    }

    VisualElement Focused()
    {
        var f = root.panel?.focusController?.focusedElement as VisualElement;
        return f != null && IsShown(f) ? f : null;
    }

    static bool IsShown(VisualElement e)
    {
        if (e.panel == null || !e.enabledInHierarchy) return false;
        for (var p = e; p != null; p = p.parent)
            if (p.resolvedStyle.display == DisplayStyle.None || p.resolvedStyle.visibility == Visibility.Hidden) return false;
        return e.worldBound.width > 1f && e.worldBound.height > 1f;
    }

    static bool IsNavigable(VisualElement e) =>
        (e is Button || e is Slider || e.ClassListContains("card")) && e.focusable && e.enabledInHierarchy;

    List<VisualElement> NavCandidates(VisualElement container)
    {
        var list = new List<VisualElement>();
        container.Query<VisualElement>().ForEach(e => { if (IsNavigable(e) && IsShown(e)) list.Add(e); });
        return list;
    }

    void FocusDefault(VisualElement container)
    {
        var all = NavCandidates(container);
        VisualElement pick = all.Find(e => e.ClassListContains("btn-primary")) ?? (all.Count > 0 ? all[0] : null);
        pick?.Focus();
    }

    void NavMove(VisualElement container, Vector2Int dir)
    {
        var from = Focused();
        if (from == null || !container.Contains(from)) { FocusDefault(container); return; }

        // Curseur : gauche / droite change la valeur
        if (from is Slider s && dir.x != 0)
        {
            s.value = Mathf.Clamp(s.value + (s.highValue - s.lowValue) * 0.05f * dir.x, s.lowValue, s.highValue);
            return;
        }

        Vector2 c0 = from.worldBound.center;
        Vector2 want = new Vector2(dir.x, -dir.y); // l'interface a l'axe Y vers le bas
        VisualElement best = null;
        float bestScore = float.MaxValue;
        foreach (var e in NavCandidates(container))
        {
            if (e == from) continue;
            Vector2 delta = e.worldBound.center - c0;
            float along = Vector2.Dot(delta, want);
            if (along < 4f) continue;
            float across = Mathf.Abs(want.x != 0 ? delta.y : delta.x);
            float score = along + across * 2.2f;
            if (score < bestScore) { bestScore = score; best = e; }
        }
        if (best != null)
        {
            best.Focus();
            var scroll = best.GetFirstAncestorOfType<ScrollView>();
            scroll?.ScrollTo(best);
        }
    }

    void NavSubmit(VisualElement container)
    {
        var f = Focused();
        if (f == null || !container.Contains(f)) { FocusDefault(container); return; }
        if (f.userData is Action a) { a(); return; }
        using (var e = NavigationSubmitEvent.GetPooled())
        {
            e.target = f;
            f.SendEvent(e);
        }
    }

    void NavBack()
    {
        if (optionsOverlay)
        {
            if (current == MenuPage.Keys) Go(MenuPage.Options);
            else CloseOptions();
            return;
        }
        var ph = manager.Phase;
        if (ph == GamePhase.Playing && (manager.Paused || manager.ShowOnlineMenu)) { manager.Resume(); return; }
        if (ph == GamePhase.Lobby) { manager.LeaveSession(); return; }
        if (ph == GamePhase.Menu && current == MenuPage.Keys) { listenAction = -1; Go(MenuPage.Options); return; }
        if (ph == GamePhase.Menu && current == MenuPage.RecordKey) { Go(MenuPage.Leaderboards); return; }
        if (ph == GamePhase.Menu && current != MenuPage.Title)
        {
            SaveUiPrefs();
            Go(MenuPage.Title);
        }
    }

    /// <summary>Crée un bouton dont l'action est aussi déclenchée par la manette (A).</summary>
    static Button NavButton(string text, Action onClick, string classes)
    {
        var b = new Button(onClick) { text = text, userData = onClick };
        AddClasses(b, classes);
        return b;
    }
}
