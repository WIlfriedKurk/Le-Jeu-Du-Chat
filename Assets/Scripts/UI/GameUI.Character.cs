using System;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Écran Personnage, en onglets : corps (couleur, silhouette, motif), visage (yeux, bouche),
/// tête (oreilles, chapeau, accessoire), main et panneau,
/// avec un aperçu 3D qui tourne et met des claques.
/// </summary>
public partial class GameUI
{
    static readonly Vector3 PreviewPos = new Vector3(0f, 400f, 0f);

    GameObject previewChar;
    Camera previewCam;
    RenderTexture previewRT;
    VisualElement previewImage;
    string previewKey = "";
    float nextPreviewSlap;
    TextField signField;
    int characterTab;

    VisualElement BuildCharacterPage()
    {
        var page = V("screen-center");
        var p = V("panel panel-xwide");
        page.Add(p);
        p.Add(L("Personnage", "h1"));

        var row = V("row");
        row.style.alignItems = Align.FlexStart;
        p.Add(row);

        // Aperçu
        var left = V("preview-box");
        previewImage = V("preview-image");
        left.Add(previewImage);
        var tools = V("row");
        tools.style.marginTop = 12;
        var test = B("Tester la claque", () => { if (previewChar) previewChar.GetComponent<RunnerVisual>()?.TriggerSwing(); }, "btn-small");
        tools.Add(test);
        var dice = B("Au hasard", () =>
        {
            var rnd = new System.Random();
            manager.PlayerLook = CharacterLook.RandomFor(rnd.Next(RunnerFactory.Palette.Length), rnd);
        }, "btn-small");
        dice.style.marginLeft = 10;
        tools.Add(dice);
        left.Add(tools);
        row.Add(left);

        // À droite : onglets (corps, visage, tête, main et panneau)
        var right = V("grow");
        right.style.marginLeft = 40;
        right.style.flexBasis = 0;
        row.Add(right);
        var tabNames = new[] { "Corps", "Visage", "Tête", "Main et panneau" };
        right.Add(ChoiceRow(tabNames, () => characterTab, i => characterTab = i));
        var tabs = new VisualElement[tabNames.Length];
        for (int i = 0; i < tabs.Length; i++)
        {
            int id = i;
            tabs[i] = V();
            tabs[i].style.marginTop = 4;
            right.Add(tabs[i]);
            menuRefreshers.Add(() => Show(tabs[id], characterTab == id));
        }

        VisualElement Section(VisualElement tab, string title)
        {
            var t = L(title, "h2");
            tab.Add(t);
            return t;
        }

        // Corps
        Section(tabs[0], "COULEUR");
        tabs[0].Add(SwatchRow(RunnerFactory.Palette.Length, i => RunnerFactory.Palette[i], () => manager.PlayerLook.color,
            i => SetLook(l => { l.color = i; return l; })));
        Section(tabs[0], "SILHOUETTE");
        tabs[0].Add(ChoiceRow(CharacterLook.Shapes, () => manager.PlayerLook.Shape, i => SetLook(l => { l.shape = i; return l; })));
        Section(tabs[0], "MOTIF");
        tabs[0].Add(ChoiceRow(CharacterLook.Patterns, () => manager.PlayerLook.PatternIndex, i => SetLook(l => { l.pattern = i; return l; })));

        // Visage
        Section(tabs[1], "YEUX");
        tabs[1].Add(ChoiceRow(CharacterLook.EyeStyles, () => manager.PlayerLook.EyeStyle, i => SetLook(l => { l.eyes = i; return l; })));
        Section(tabs[1], "COULEUR DES YEUX");
        tabs[1].Add(SwatchRow(CharacterLook.EyeColors.Length, i => CharacterLook.EyeColors[i], () => Mathf.Abs(manager.PlayerLook.eyeColor) % CharacterLook.EyeColors.Length,
            i => SetLook(l => { l.eyeColor = i; return l; })));
        Section(tabs[1], "BOUCHE");
        tabs[1].Add(ChoiceRow(CharacterLook.Mouths, () => manager.PlayerLook.MouthIndex, i => SetLook(l => { l.mouth = i; return l; })));

        // Tête
        Section(tabs[2], "OREILLES");
        tabs[2].Add(ChoiceRow(CharacterLook.EarStyles, () => manager.PlayerLook.EarIndex, i => SetLook(l => { l.earStyle = i; return l; })));
        Section(tabs[2], "CHAPEAU");
        tabs[2].Add(ChoiceRow(CharacterLook.Hats, () => manager.PlayerLook.HatIndex, i => SetLook(l => { l.hat = i; return l; })));
        Section(tabs[2], "ACCESSOIRE");
        tabs[2].Add(ChoiceRow(CharacterLook.Accessories, () => manager.PlayerLook.AccessoryIndex, i => SetLook(l => { l.accessory = i; return l; })));
        var accentHint = L("Le chapeau et l'accessoire prennent la couleur de la main (onglet « Main et panneau »).", "muted");
        accentHint.style.marginTop = 10;
        tabs[2].Add(accentHint);

        // Main et panneau
        Section(tabs[3], "MAIN");
        tabs[3].Add(ChoiceRow(CharacterLook.HandStyles, () => manager.PlayerLook.HandStyle, i => SetLook(l => { l.hand = i; return l; })));
        Section(tabs[3], "COULEUR DE LA MAIN ET DES ACCESSOIRES");
        tabs[3].Add(SwatchRow(CharacterLook.HandColorNames.Length, CharacterLook.HandSwatch, () => manager.PlayerLook.HandColorIndex,
            i => SetLook(l => { l.handColor = i; return l; })));
        Section(tabs[3], "PANNEAU");
        tabs[3].Add(ChoiceRow(new[] { "Avec panneau", "Sans" }, () => manager.PlayerLook.sign ? 0 : 1, i => SetLook(l => { l.sign = i == 0; return l; })));
        signField = new TextField { maxLength = 14, value = manager.PlayerSign };
        signField.AddToClassList("field");
        signField.style.marginTop = 12;
        signField.RegisterValueChangedCallback(e => manager.PlayerSign = CharacterLook.CleanSign(e.newValue));
        tabs[3].Add(signField);
        tabs[3].Add(L("Écris ce que tu veux (14 caractères). Les autres le lisent sur le panneau planté dans ton dos.", "muted"));

        p.Add(Footer(B("Retour", CloseOptions, "btn-primary"))); // revient au titre, au salon ou au jeu selon d'où on vient
        return page;
    }

    VisualElement SwatchRow(int count, Func<int, Color> color, Func<int> get, Action<int> set)
    {
        var box = V("swatches");
        for (int i = 0; i < count; i++)
        {
            int id = i;
            Action act = () => set(id);
            var b = new Button(act) { text = "", userData = act };
            b.AddToClassList("swatch");
            b.style.backgroundColor = color(i);
            menuRefreshers.Add(() => b.EnableInClassList("selected", get() == id));
            box.Add(b);
        }
        return box;
    }

    VisualElement ChoiceRow(string[] names, Func<int> get, Action<int> set)
    {
        var seg = V("seg");
        seg.style.flexWrap = Wrap.Wrap;
        for (int i = 0; i < names.Length; i++)
        {
            int id = i;
            Action act = () => set(id);
            var b = new Button(act) { text = names[i], userData = act };
            b.AddToClassList("seg-btn");
            b.style.marginBottom = 8;
            menuRefreshers.Add(() => b.EnableInClassList("selected", get() == id));
            seg.Add(b);
        }
        return seg;
    }

    void SetLook(Func<CharacterLook, CharacterLook> change)
    {
        manager.PlayerLook = change(manager.PlayerLook);
    }

    void SetPreviewActive(bool on)
    {
        if (on) EnsurePreview();
        if (previewCam) previewCam.enabled = on;
        if (previewChar) previewChar.SetActive(on);
        if (on && signField != null) signField.SetValueWithoutNotify(manager.PlayerSign);
    }

    void EnsurePreview()
    {
        if (previewCam != null) return;
        previewRT = new RenderTexture(560, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        previewRT.Create();

        var camGo = new GameObject("Caméra d'aperçu");
        previewCam = camGo.AddComponent<Camera>();
        previewCam.cullingMask = 1 << RunnerFactory.PreviewLayer;
        previewCam.clearFlags = CameraClearFlags.SolidColor;
        previewCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        previewCam.targetTexture = previewRT;
        previewCam.fieldOfView = 32f;
        previewCam.nearClipPlane = 0.1f;
        previewCam.farClipPlane = 20f;
        camGo.transform.position = PreviewPos + new Vector3(0f, 1.9f, 6.8f);
        camGo.transform.LookAt(PreviewPos + new Vector3(0f, 1.55f, 0f));

        EnsurePreviewLight();

        previewImage.style.backgroundImage = Background.FromRenderTexture(previewRT);
        previewKey = "";
    }

    Light previewLight;

    /// <summary>Lumière unique du calque d'aperçu (partagée par l'écran Personnage et la scène du salon).</summary>
    void EnsurePreviewLight()
    {
        if (previewLight != null) return;
        var lightGo = new GameObject("Lumière d'aperçu");
        previewLight = lightGo.AddComponent<Light>();
        previewLight.type = LightType.Directional;
        previewLight.intensity = 0.9f;
        previewLight.cullingMask = 1 << RunnerFactory.PreviewLayer;
        lightGo.transform.rotation = Quaternion.Euler(20f, 160f, 0f);
    }

    void UpdateCharacterPage()
    {
        if (previewCam == null) return;
        string key = manager.PlayerLook.Pack() + "|" + manager.PlayerSign;
        if (key != previewKey || previewChar == null)
        {
            if (previewChar) Destroy(previewChar);
            previewChar = manager.factory.CreatePreview(manager.PlayerLook, manager.PlayerSign);
            previewChar.transform.position = PreviewPos;
            previewKey = key;
            nextPreviewSlap = Time.time + 1.5f;
        }
        // Tourne lentement pour montrer le panneau dans le dos
        previewChar.transform.rotation = Quaternion.Euler(0f, Mathf.Sin(Time.time * 0.55f) * 80f, 0f);
        if (Time.time >= nextPreviewSlap)
        {
            nextPreviewSlap = Time.time + 3.5f;
            previewChar.GetComponent<RunnerVisual>()?.TriggerSwing();
        }
    }
}
