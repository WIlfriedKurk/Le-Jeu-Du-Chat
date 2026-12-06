using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Fenêtre « Quoi de neuf ? » de l'accueil : les nouveautés de la version, expliquées simplement.
/// Elle s'ouvre toute seule la première fois qu'on lance une nouvelle version.
/// </summary>
public partial class GameUI
{
    /// <summary>Nouveautés de cette version (titre, phrase simple). À mettre à jour à chaque version.</summary>
    static readonly (string title, string text)[] WhatsNewItems =
    {
        ("Nouveaux personnages", "Les personnages sont remodelés, avec des petits pieds. Choisis ta silhouette : Fève, Boule, Grand ou Poire."),
        ("Plein de nouveaux styles", "Chapeaux (bonnet, couronne, hélice…), oreilles (ours, lapin, antennes, cornes), bouches, écharpe, lunettes, nœud papillon, rayures et taches."),
        ("Écran Personnage en onglets", "Corps, Visage, Tête, Main et panneau. Le bouton « Au hasard » invente un personnage pour toi."),
        ("Clé de transfert", "Dans Classements : copie ta clé, colle-la sur un autre PC, et tes records et ton personnage te suivent."),
        ("Classement en fin de manche", "Clique sur un parcours pour la manche suivante : son classement mondial s'affiche tout de suite."),
    };

    const string WhatsNewKey = "nouveautes_vues";

    VisualElement whatsNew;
    bool whatsNewOpen;
    float whatsNewOpenedAt;

    VisualElement BuildWhatsNew()
    {
        whatsNew = V("whats-new");
        var head = V("row spread");
        head.Add(L("NOUVEAU · VERSION " + UpdateChecker.CurrentVersion, "card-tag"));
        var close = B("×", CloseWhatsNew, "btn-small btn-ghost whats-new-x");
        head.Add(close);
        whatsNew.Add(head);
        whatsNew.Add(L("Quoi de neuf ?", "whats-new-title"));

        foreach (var (title, text) in WhatsNewItems)
        {
            var item = V("whats-new-item");
            item.Add(L(title, "strong"));
            var t = L(text, "whats-new-text");
            item.Add(t);
            whatsNew.Add(item);
        }

        var ok = B("C'est parti !", CloseWhatsNew, "btn-primary");
        ok.style.marginTop = 16;
        whatsNew.Add(ok);

        whatsNewOpen = PlayerPrefs.GetString(WhatsNewKey, "") != UpdateChecker.CurrentVersion;
        whatsNewOpenedAt = -10f;
        menuRefreshers.Add(UpdateWhatsNew);
        return whatsNew;
    }

    void OpenWhatsNew()
    {
        whatsNewOpen = true;
        whatsNewOpenedAt = -10f;
    }

    void CloseWhatsNew()
    {
        whatsNewOpen = false;
        PlayerPrefs.SetString(WhatsNewKey, UpdateChecker.CurrentVersion);
        PlayerPrefs.Save();
    }

    /// <summary>Glisse depuis la gauche en apparaissant.</summary>
    void UpdateWhatsNew()
    {
        bool show = whatsNewOpen && current == MenuPage.Title;
        Show(whatsNew, show);
        if (!show) { whatsNewOpenedAt = -10f; return; }
        if (whatsNewOpenedAt < 0f) whatsNewOpenedAt = Time.unscaledTime;
        float k = Mathf.Clamp01((Time.unscaledTime - whatsNewOpenedAt) / 0.45f);
        float e = 1f - Mathf.Pow(1f - k, 3f);
        whatsNew.style.opacity = e;
        whatsNew.style.translate = new Translate(new Length(-60f * (1f - e)), new Length(0f));
    }
}
