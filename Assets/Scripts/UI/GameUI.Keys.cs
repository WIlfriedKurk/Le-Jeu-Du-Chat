using System;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>Écran Touches : deux touches par action, clic sur une case puis appui sur la nouvelle touche.</summary>
public partial class GameUI
{
    int listenAction = -1, listenSlot;
    float listenSince;

    VisualElement BuildKeysPage()
    {
        var page = V("screen-center");
        var p = V("panel panel-wide");
        page.Add(p);
        p.Add(L("Touches", "h1"));
        p.Add(L("Clique sur une case puis appuie sur la touche voulue (clavier ou souris). Échap annule, Suppr efface la case. Échap ouvre toujours le menu. La manette garde ses boutons.", "muted"));
        p.style.maxHeight = 1040;
        var body = new ScrollView(ScrollViewMode.Vertical);
        body.style.flexShrink = 1;
        body.horizontalScrollerVisibility = ScrollerVisibility.Hidden;

        var header = V("bind-row");
        var hAction = L("ACTION", "h2");
        hAction.style.width = 330;
        var hKey = L("TOUCHE", "h2");
        hKey.style.width = 242;
        hKey.style.unityTextAlign = TextAnchor.MiddleCenter;
        var hAlt = L("AUTRE TOUCHE", "h2");
        hAlt.style.width = 230;
        hAlt.style.unityTextAlign = TextAnchor.MiddleCenter;
        foreach (var l in new[] { hAction, hKey, hAlt }) { l.style.marginTop = 0; l.style.marginBottom = 0; header.Add(l); }
        p.Add(header);
        p.Add(body);

        for (int a = 0; a < Bindings.Count; a++)
        {
            int action = a;
            if (a == 0 || a == Bindings.FirstMenuAction)
            {
                var section = L(a == 0 ? "DÉPLACEMENTS ET CLAQUE" : "PARCOURS, AIDE ET MENU", "card-tag");
                section.style.marginTop = a == 0 ? 6 : 18;
                body.Add(section);
            }
            var row = V("bind-row");
            row.Add(L(Bindings.Names[a], "bind-name"));
            for (int s = 0; s < 2; s++)
            {
                int slot = s;
                Action listen = () => { listenAction = action; listenSlot = slot; listenSince = Time.unscaledTime; };
                var b = new Button(listen) { userData = listen };
                b.AddToClassList("bind-key");
                menuRefreshers.Add(() =>
                {
                    bool on = listenAction == action && listenSlot == slot;
                    b.EnableInClassList("listening", on);
                    string text = on ? "Appuie sur une touche…" : Bindings.KeyName(Bindings.Get((GameAction)action, slot));
                    if (b.text != text) b.text = text;
                });
                row.Add(b);
            }
            body.Add(row);
        }

        var presets = V("row");
        presets.style.marginTop = 18;
        var az = B("Par défaut (AZERTY : ZQSD)", () => { listenAction = -1; Bindings.ResetAzerty(); }, "btn-small");
        az.style.marginRight = 12;
        presets.Add(az);
        presets.Add(B("QWERTY (WASD)", () => { listenAction = -1; Bindings.ResetQwerty(); }, "btn-small"));
        p.Add(presets);

        p.Add(Footer(B("Retour", () => { listenAction = -1; Go(MenuPage.Options); }, "btn-primary")));
        return page;
    }

    /// <summary>Capture la touche quand une case attend.</summary>
    void UpdateKeysPage()
    {
        if (listenAction < 0) return;
        if (Time.unscaledTime - listenSince < 0.15f) return; // ignore le clic qui a ouvert la capture
        var k = Bindings.PressedThisFrame();
        if (k == KeyCode.None) return;
        if (k == KeyCode.Escape) { listenAction = -1; return; }
        if (k == KeyCode.Delete) { Bindings.Set((GameAction)listenAction, listenSlot, KeyCode.None); listenAction = -1; return; }
        if (Bindings.IsReserved(k))
        {
            manager.ShowStatus($"La touche {Bindings.KeyName(k)} est réservée (Échap : menus).");
            return;
        }
        Bindings.Set((GameAction)listenAction, listenSlot, k);
        listenAction = -1;
    }
}
