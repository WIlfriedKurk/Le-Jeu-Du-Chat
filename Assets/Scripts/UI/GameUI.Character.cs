using System;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Écran Personnage : couleur, yeux, oreilles, main (forme et couleur) et panneau à texte,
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
        var test = B("Tester la claque", () => { if (previewChar) previewChar.GetComponent<RunnerVisual>()?.TriggerSwing(); }, "btn-small");
        test.style.marginTop = 12;
        left.Add(test);
        row.Add(left);

        // Colonne 1 : corps et yeux
        var c1 = V("grow");
        c1.style.marginLeft = 40;
        c1.style.flexBasis = 0;
        row.Add(c1);
        var t1 = L("COULEUR", "h2");
        t1.style.marginTop = 0;
        c1.Add(t1);
        c1.Add(SwatchRow(RunnerFactory.Palette.Length, i => RunnerFactory.Palette[i], () => manager.PlayerLook.color,
            i => SetLook(l => { l.color = i; return l; })));
        c1.Add(L("YEUX", "h2"));
        c1.Add(ChoiceRow(CharacterLook.EyeStyles, () => manager.PlayerLook.EyeStyle, i => SetLook(l => { l.eyes = i; return l; })));
        c1.Add(L("COULEUR DES YEUX", "h2"));
        c1.Add(SwatchRow(CharacterLook.EyeColors.Length, i => CharacterLook.EyeColors[i], () => Mathf.Abs(manager.PlayerLook.eyeColor) % CharacterLook.EyeColors.Length,
            i => SetLook(l => { l.eyeColor = i; return l; })));
        c1.Add(L("OREILLES DE CHAT", "h2"));
        c1.Add(ChoiceRow(new[] { "Oui", "Non" }, () => manager.PlayerLook.ears ? 0 : 1, i => SetLook(l => { l.ears = i == 0; return l; })));

        // Colonne 2 : main et panneau
        var c2 = V("grow");
        c2.style.marginLeft = 40;
        c2.style.flexBasis = 0;
        row.Add(c2);
        var t2 = L("MAIN", "h2");
        t2.style.marginTop = 0;
        c2.Add(t2);
        c2.Add(ChoiceRow(CharacterLook.HandStyles, () => manager.PlayerLook.HandStyle, i => SetLook(l => { l.hand = i; return l; })));
        c2.Add(L("COULEUR DE LA MAIN", "h2"));
        c2.Add(SwatchRow(CharacterLook.HandColorNames.Length, CharacterLook.HandSwatch, () => manager.PlayerLook.HandColorIndex,
            i => SetLook(l => { l.handColor = i; return l; })));
        c2.Add(L("PANNEAU", "h2"));
        c2.Add(ChoiceRow(new[] { "Avec panneau", "Sans" }, () => manager.PlayerLook.sign ? 0 : 1, i => SetLook(l => { l.sign = i == 0; return l; })));
        signField = new TextField { maxLength = 14, value = manager.PlayerSign };
        signField.AddToClassList("field");
        signField.style.marginTop = 12;
        signField.RegisterValueChangedCallback(e => manager.PlayerSign = CharacterLook.CleanSign(e.newValue));
        c2.Add(signField);
        c2.Add(L("Écris ce que tu veux (14 caractères). Les autres le lisent sur le panneau planté dans ton dos.", "muted"));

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
