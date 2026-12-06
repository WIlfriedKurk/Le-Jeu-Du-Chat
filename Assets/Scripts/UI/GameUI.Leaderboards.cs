using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Écran Classements (bouton de l'accueil) : tous les parcours, ton record et ta place mondiale,
/// et le top 20 du parcours choisi, avec les temps des médailles.
/// </summary>
public partial class GameUI
{
    int lbSelected = 5;

    VisualElement BuildLeaderboardsPage()
    {
        var page = V("screen-center");
        var p = V("panel panel-xwide");
        page.Add(p);
        p.Add(L("Classements mondiaux", "h1"));
        var intro = L("Les meilleurs temps de tous les joueurs, sur chaque parcours. Ton temps est envoyé tout seul quand tu finis un parcours, seul ou en ligne. Ton record en ligne revient aussi sur ce PC.", "muted");
        intro.style.whiteSpace = WhiteSpace.Normal;
        p.Add(intro);

        var cols = V("row");
        cols.style.alignItems = Align.FlexStart;
        cols.style.marginTop = 16;
        var left = V();
        left.style.width = 430;
        left.style.marginRight = 32;
        var right = V("grow");
        cols.Add(left);
        cols.Add(right);
        p.Add(cols);

        // À gauche : un bouton par parcours, avec ton record, ta médaille et ta place
        for (int i = 0; i < MapLibrary.Count; i++)
        {
            if (OnlineLeaderboard.IdFor(i) == null) continue;
            int id = i;
            // Deux lignes : nom et record, puis type de parcours et place mondiale
            var c = V("card card-compact lb-course");
            var top = V("row spread");
            top.Add(L(MapLibrary.Names[i].Replace("Parcours : ", ""), "card-title"));
            var rec = L("", "card-tag");
            rec.style.marginBottom = 0;
            top.Add(rec);
            c.Add(top);
            var bottom = V("row spread");
            bottom.style.marginTop = 4;
            var tag = L(MapLibrary.Tags[i], "card-tag");
            tag.style.marginBottom = 0;
            bottom.Add(tag);
            var place = L("", "card-tag");
            place.style.marginBottom = 0;
            bottom.Add(place);
            c.Add(bottom);
            Action pick = () => lbSelected = id;
            c.RegisterCallback<ClickEvent>(_ => pick());
            c.focusable = true;
            c.userData = pick;
            menuRefreshers.Add(() =>
            {
                if (current != MenuPage.Leaderboards) return;
                c.EnableInClassList("selected", lbSelected == id);
                float best = ParkourRecords.Best(id);
                int medal = ParkourRecords.Medal(id, best);
                string r = best < 0f ? "PAS DE RECORD" : TagGameManager.FormatRaceTime(best) + (medal >= 0 ? " · " + ParkourRecords.MedalName(medal) : "");
                if (rec.text != r) rec.text = r;
                var b = OnlineLeaderboard.Get(id);
                string pl = b == null ? "" : b.mine != null ? $"{b.mine.rank}e MONDIAL" : b.error != null ? "HORS LIGNE" : b.loading ? "…" : "PAS CLASSÉ";
                if (place.text != pl) place.text = pl;
            });
            left.Add(c);
        }

        // À droite : temps des médailles, puis le top 20
        var medals = V("row");
        medals.style.marginBottom = 12;
        medals.style.flexWrap = Wrap.Wrap;
        var medalLabels = new List<Label>();
        for (int m = 0; m < 3; m++)
        {
            var chip = L("", "medal-chip");
            chip.style.borderLeftColor = ParkourRecords.MedalColor(m);
            medalLabels.Add(chip);
            medals.Add(chip);
        }
        right.Add(medals);
        menuRefreshers.Add(() =>
        {
            if (current != MenuPage.Leaderboards) return;
            var times = ParkourRecords.MedalTimes(lbSelected);
            for (int m = 0; m < 3; m++)
            {
                string t = times != null ? $"{ParkourRecords.MedalName(m)}  {TagGameManager.FormatRaceTime(times[m])}" : "";
                if (medalLabels[m].text != t) medalLabels[m].text = t;
            }
        });
        right.Add(LeaderboardPanel(() => lbSelected, () => current == MenuPage.Leaderboards, OnlineLeaderboard.TopCount));

        var actions = V("row");
        actions.style.marginTop = 14;
        var refresh = B("Actualiser", () => OnlineLeaderboard.Invalidate(lbSelected), "btn-small");
        refresh.style.marginRight = 12;
        actions.Add(refresh);
        actions.Add(B("Jouer ce parcours", () =>
        {
            manager.SetMode(GameMode.Parkour);
            manager.SetMap(lbSelected);
            Go(MenuPage.Play);
        }, "btn-small btn-primary"));
        var keyBtn = B("Clé de transfert", OpenRecordKey, "btn-small");
        keyBtn.style.marginLeft = 12;
        actions.Add(keyBtn);
        right.Add(actions);

        p.Add(Footer(B("Retour", () => Go(MenuPage.Title), "btn-primary")));
        return page;
    }

    void OpenLeaderboards()
    {
        lbSelected = MapLibrary.IsParkour(manager.MapId) && OnlineLeaderboard.IdFor(manager.MapId) != null ? manager.MapId : 5;
        Go(MenuPage.Leaderboards);
    }
}
