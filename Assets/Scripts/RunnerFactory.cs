using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Crée les coureurs pendant le jeu (joueurs locaux, bots, joueurs distants) et l'aperçu du menu.
/// Personnage : corps allongé et arrondi, yeux, oreilles en option, main flottante personnalisable
/// (gant, patte de chat, gant de boxe, main à doigts), panneau à texte et bombe (mode Bombe).
/// </summary>
public partial class RunnerFactory : MonoBehaviour
{
    public Material bodyBase, eyeMat, markerMat, skinMat, sleeveMat;

    public static readonly Color[] Palette =
    {
        new Color(0.2f, 0.45f, 0.95f),
        new Color(1f, 0.6f, 0.15f),
        new Color(0.65f, 0.35f, 0.95f),
        new Color(0.35f, 0.85f, 0.4f),
        new Color(1f, 0.55f, 0.8f),
        new Color(1f, 0.9f, 0.25f),
        new Color(0.25f, 0.85f, 0.9f),
        new Color(0.94f, 0.94f, 0.94f),
        new Color(0.55f, 0.38f, 0.25f),
        new Color(0.7f, 0.95f, 0.3f),
        new Color(0.22f, 0.22f, 0.25f),
        new Color(0.95f, 0.75f, 0.55f),
        new Color(0.45f, 0.6f, 1f),
        new Color(0.85f, 0.45f, 0.25f),
    };

    public static readonly string[] BotNames =
        { "Minou", "Tigrou", "Félix", "Plume", "Caramel", "Moustache", "Réglisse", "Pacha", "Grisou", "Noisette" };

    public const int PreviewLayer = 16;
    static readonly Color BeanPink = new Color(1f, 0.62f, 0.72f);

    static Font signFont;

    static int Layer(string name, int fallback)
    {
        int l = LayerMask.NameToLayer(name);
        return l >= 0 ? l : fallback;
    }

    public static int BodyLayer(int slot) => Layer("Corps" + (slot + 1), 8 + slot);
    public static int HandLayer(int slot) => Layer("Main" + (slot + 1), 12 + slot);

    readonly Dictionary<Color, Material> matCache = new Dictionary<Color, Material>();

    /// <summary>Matériau partagé par couleur (instancié par le GPU : moins d'appels de rendu).</summary>
    public Material Colored(Color c)
    {
        if (matCache.TryGetValue(c, out var m) && m != null) return m;
        m = new Material(bodyBase) { color = c, enableInstancing = true };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        matCache[c] = m;
        return m;
    }

    // ---------------------------------------------------------------- Types de coureurs

    public TagRunner CreateLocalHuman(int slot, int slotCount, PlayerInputSource input, string name, CharacterLook look, string sign)
    {
        var root = NewRoot($"Joueur {slot + 1} ({name})", true);
        int bodyLayer = BodyLayer(slot);
        var runner = Setup(root, name, look, sign, true, bodyLayer);
        runner.IsLocalHuman = true;

        var camGo = new GameObject("Camera");
        camGo.transform.SetParent(root.transform, false);
        camGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
        var cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.03f;
        cam.farClipPlane = 260f;
        cam.rect = TagGameManager.ViewportFor(slot, slotCount);
        cam.depth = 1 + slot;
        int mask = ~0 & ~(1 << bodyLayer) & ~(1 << PreviewLayer);
        for (int i = 0; i < 4; i++) if (i != slot) mask &= ~(1 << HandLayer(i));
        cam.cullingMask = mask;
        if (slot == 0) camGo.AddComponent<AudioListener>();

        var hand = BuildFirstPersonHand(camGo.transform, HandLayer(slot), look);

        var pk = root.AddComponent<PlayerParkour>();
        pk.cam = cam;
        pk.input = input;
        pk.visual = runner.visual;
        float aspect = (Screen.width * cam.rect.width) / Mathf.Max(1f, Screen.height * cam.rect.height);
        pk.baseFov = aspect > 2.2f ? PlayerParkour.FovSetting - 22f : PlayerParkour.FovSetting;
        cam.fieldOfView = pk.baseFov;

        var slap = root.AddComponent<SlapHand>();
        slap.hand = hand;
        slap.cam = cam;
        slap.input = input;
        return runner;
    }

    public TagRunner CreateBot(string name, CharacterLook look, string sign)
    {
        var root = NewRoot("Bot " + name, true);
        var runner = Setup(root, name, look, sign, false, 0);
        root.AddComponent<BotBrain>();
        return runner;
    }

    /// <summary>Coureur contrôlé ailleurs. forwardImpulses = vrai côté hôte pour un joueur distant.</summary>
    public TagRunner CreateProxy(string name, CharacterLook look, string sign, bool isHuman, bool forwardImpulses)
    {
        var root = NewRoot((isHuman ? "Distant " : "Bot distant ") + name, false);
        var runner = Setup(root, name, look, sign, isHuman, 0);
        root.AddComponent<NetProxy>().forwardImpulses = forwardImpulses;
        return runner;
    }

    /// <summary>Personnage d'aperçu pour le menu (sans règles de jeu), sur le calque d'aperçu.</summary>
    public GameObject CreatePreview(CharacterLook look, string sign)
    {
        var root = new GameObject("Aperçu du personnage");
        root.layer = PreviewLayer;
        var visual = BuildCharacter(root, look, sign, PreviewLayer, out _, out var marker);
        Destroy(marker);
        if (visual.bomb) Destroy(visual.bomb);
        return root;
    }

    // ---------------------------------------------------------------- Construction

    static GameObject NewRoot(string name, bool withController)
    {
        var go = new GameObject(name);
        go.layer = 2; // Ignore Raycast : les tests de parkour ne voient que le décor
        if (withController)
        {
            var cc = go.AddComponent<CharacterController>();
            cc.height = 2f;
            cc.radius = 0.4f;
            cc.center = new Vector3(0f, 1f, 0f);
            cc.stepOffset = 0.45f;
            cc.slopeLimit = 50f;
            cc.skinWidth = 0.05f;
            cc.minMoveDistance = 0f;
        }
        return go;
    }

    TagRunner Setup(GameObject root, string name, CharacterLook look, string sign, bool isHuman, int visualLayer)
    {
        sign = CharacterLook.CleanSign(sign);
        var visual = BuildCharacter(root, look, sign, visualLayer, out var renderers, out var marker);
        var runner = root.AddComponent<TagRunner>();
        runner.displayName = name;
        runner.isPlayer = isHuman;
        runner.look = look;
        runner.signText = sign;
        runner.baseColor = look.BodyColor;
        runner.colorIndex = look.color;
        runner.bodyRenderers = renderers;
        runner.itMarker = marker;
        runner.visual = visual;
        return runner;
    }

    RunnerVisual BuildCharacter(GameObject root, CharacterLook look, string sign, int layer, out Renderer[] tinted, out GameObject marker)
    {
        var tint = new List<Renderer>();
        Color color = look.BodyColor;
        var bodyMat = new Material(bodyBase) { color = color }; // propre à ce personnage (il devient rouge quand il est chat)
        if (bodyMat.HasProperty("_BaseColor")) bodyMat.SetColor("_BaseColor", color);
        if (bodyMat.HasProperty("_Glossiness")) bodyMat.SetFloat("_Glossiness", 0.35f);

        var vis = new GameObject("Corps").transform;
        vis.SetParent(root.transform, false);
        vis.gameObject.layer = layer;

        int shape = look.Shape;
        float height = BodyHeight(shape);
        float maxR = BodyMaxRadius(shape);
        BuildBody(vis, look, bodyMat, layer, tint);
        var eyePivots = BuildEyes(vis, look, bodyMat, layer, tint);
        BuildHead(vis, look, bodyMat, layer, tint);

        // Main flottante, écartée selon la largeur du corps
        float spread = Mathf.Max(1f, (maxR + 0.19f) / RunnerVisual.HandRest.x);
        var hand = new GameObject("Main").transform;
        hand.SetParent(root.transform, false);
        hand.localPosition = new Vector3(RunnerVisual.HandRest.x * spread, RunnerVisual.HandRest.y, RunnerVisual.HandRest.z);
        hand.gameObject.layer = layer;
        BuildHand(hand, look, 1f, bodyMat, layer, ShadowCastingMode.On, tint, true);

        // Panneau à texte, planté dans le dos
        GameObject signGo = null;
        if (look.sign && sign.Length > 0)
        {
            signGo = BuildSign(root.transform, sign, layer);
            signGo.transform.localPosition = new Vector3(0f, height - 2f, -(maxR * Flat - 0.43f)); // suit la taille et le dos du corps
        }
        float top = height + HatExtra(look.HatIndex);

        // Marqueur au-dessus du chat (modes classique et contamination)
        var mk = Part(PrimitiveType.Cube, "Marqueur", root.transform, new Vector3(0f, top + 0.7f, 0f), Vector3.one * 0.35f, markerMat, layer,
            new Vector3(45f, 0f, 45f), ShadowCastingMode.Off);
        mk.SetActive(false);
        marker = mk;

        // Bombe (mode Bombe)
        var bomb = new GameObject("Bombe");
        bomb.transform.SetParent(root.transform, false);
        bomb.transform.localPosition = new Vector3(0f, top + 0.75f, 0f);
        bomb.layer = layer;
        Part(PrimitiveType.Sphere, "Boule", bomb.transform, Vector3.zero, Vector3.one * 0.55f, Colored(new Color(0.08f, 0.08f, 0.09f)), layer, null, ShadowCastingMode.Off);
        Part(PrimitiveType.Cylinder, "Mèche", bomb.transform, new Vector3(0f, 0.32f, 0f), new Vector3(0.08f, 0.1f, 0.08f), Colored(new Color(0.75f, 0.65f, 0.45f)), layer, null, ShadowCastingMode.Off);
        var light = Part(PrimitiveType.Sphere, "Étincelle", bomb.transform, new Vector3(0f, 0.45f, 0f), Vector3.one * 0.16f, markerMat, layer, null, ShadowCastingMode.Off);
        bomb.SetActive(false);

        tinted = tint.ToArray();
        var visual = root.AddComponent<RunnerVisual>();
        visual.body = vis;
        visual.hand = hand;
        visual.handSpread = spread;
        visual.eyes = eyePivots;
        visual.sign = signGo;
        visual.bomb = bomb;
        visual.bombLight = light.GetComponent<Renderer>();
        return visual;
    }

    Transform[] BuildEyes(Transform vis, CharacterLook look, Material bodyMat, int layer, List<Renderer> tint)
    {
        var white = Colored(new Color(0.98f, 0.98f, 0.98f));
        var pupil = Colored(look.PupilColor);
        var pivots = new List<Transform>();
        int style = look.EyeStyle;
        int shape = look.Shape;
        float ey = EyeHeight(shape);

        Transform Pivot(string name, Vector3 pos)
        {
            var p = new GameObject(name).transform;
            p.SetParent(vis, false);
            p.localPosition = pos;
            p.gameObject.layer = layer;
            pivots.Add(p);
            return p;
        }

        void Eye(Transform p, float size, float pupilSize, bool highlight)
        {
            Part(PrimitiveType.Sphere, "Blanc", p, Vector3.zero, new Vector3(size, size * 1.12f, size * 0.7f), white, layer, null, ShadowCastingMode.Off);
            Part(PrimitiveType.Sphere, "Pupille", p, new Vector3(0f, 0f, size * 0.3f), new Vector3(pupilSize, pupilSize * 1.1f, pupilSize * 0.5f), pupil, layer, null, ShadowCastingMode.Off);
            if (highlight)
                Part(PrimitiveType.Sphere, "Reflet", p, new Vector3(size * 0.15f, size * 0.18f, size * 0.42f), Vector3.one * size * 0.22f, white, layer, null, ShadowCastingMode.Off);
        }

        if (style == 5)
        {
            Eye(Pivot("Oeil", FacePoint(shape, 0f, ey - 0.03f, 0.06f)), 0.36f, 0.18f, true);
            return pivots.ToArray();
        }

        for (int side = -1; side <= 1; side += 2)
        {
            var p = Pivot(side < 0 ? "Oeil G" : "Oeil D", FacePoint(shape, 0.15f * side, ey, 0.045f));
            switch (style)
            {
                case 0:
                    Eye(p, 0.2f, 0.1f, false);
                    break;
                case 1:
                    p.localPosition = FacePoint(shape, 0.155f * side, ey - 0.02f, 0.055f);
                    Eye(p, 0.27f, 0.15f, true);
                    break;
                case 2:
                    Eye(p, 0.21f, 0.1f, false);
                    var lid = Part(PrimitiveType.Sphere, "Paupière", p, new Vector3(0f, 0.05f, 0.01f), new Vector3(0.23f, 0.15f, 0.17f), bodyMat, layer, null, ShadowCastingMode.Off);
                    tint.Add(lid.GetComponent<Renderer>());
                    break;
                case 3:
                    Eye(p, 0.2f, 0.1f, false);
                    Part(PrimitiveType.Cube, "Sourcil", p, new Vector3(0f, 0.13f, 0.04f), new Vector3(0.24f, 0.05f, 0.06f),
                        Colored(new Color(0.08f, 0.08f, 0.1f)), layer, new Vector3(0f, 0f, -22f * side), ShadowCastingMode.Off);
                    break;
                default:
                    Part(PrimitiveType.Sphere, "Point", p, new Vector3(0f, 0f, 0.03f), new Vector3(0.09f, 0.16f, 0.06f), pupil, layer, null, ShadowCastingMode.Off);
                    break;
            }
        }
        return pivots.ToArray();
    }

    /// <summary>Main de dessin animé selon le style choisi. withCuff : manchette (pas en vue joueur).</summary>
    void BuildHand(Transform hand, CharacterLook look, float s, Material cuffMat, int layer, ShadowCastingMode shadows, List<Renderer> tint, bool withCuff)
    {
        var main = Colored(look.HandColor);
        switch (look.HandStyle)
        {
            case 1: // Patte de chat : grosse patte ronde avec coussinets roses
            {
                var pink = Colored(BeanPink);
                Part(PrimitiveType.Sphere, "Patte", hand, Vector3.zero, new Vector3(0.28f, 0.2f, 0.3f) * s, main, layer, null, shadows);
                for (int i = 0; i < 4; i++)
                {
                    float x = (-0.09f + i * 0.06f) * s;
                    float z = (0.11f - Mathf.Abs(i - 1.5f) * 0.02f) * s;
                    Part(PrimitiveType.Sphere, "Coussinet", hand, new Vector3(x, 0.07f * s, z), new Vector3(0.055f, 0.035f, 0.055f) * s, pink, layer, null, ShadowCastingMode.Off);
                }
                Part(PrimitiveType.Sphere, "Coussinet central", hand, new Vector3(0f, 0.08f * s, -0.02f * s), new Vector3(0.12f, 0.04f, 0.1f) * s, pink, layer, null, ShadowCastingMode.Off);
                break;
            }
            case 2: // Gant de boxe
            {
                Part(PrimitiveType.Sphere, "Gant de boxe", hand, new Vector3(0f, 0f, 0.02f) * s, new Vector3(0.3f, 0.27f, 0.34f) * s, main, layer, null, shadows);
                Part(PrimitiveType.Sphere, "Pouce", hand, new Vector3(-0.13f, 0.03f, 0.02f) * s, new Vector3(0.12f, 0.12f, 0.17f) * s, main, layer, new Vector3(0f, -25f, 0f), shadows);
                Part(PrimitiveType.Cylinder, "Poignet", hand, new Vector3(0f, 0f, -0.15f) * s, new Vector3(0.24f, 0.07f, 0.24f) * s, Colored(new Color(0.96f, 0.96f, 0.96f)), layer, new Vector3(90f, 0f, 0f), shadows);
                withCuff = false;
                break;
            }
            case 3: // Main à doigts
            {
                Part(PrimitiveType.Sphere, "Paume", hand, Vector3.zero, new Vector3(0.22f, 0.1f, 0.2f) * s, main, layer, null, shadows);
                for (int i = 0; i < 4; i++)
                {
                    float x = (-0.075f + i * 0.05f) * s;
                    float len = (i == 1 || i == 2) ? 0.15f : 0.12f;
                    Part(PrimitiveType.Capsule, "Doigt", hand, new Vector3(x, 0f, (0.1f + len * 0.5f) * s), new Vector3(0.045f, len * 0.5f, 0.045f) * s, main, layer, new Vector3(90f, 0f, 0f), shadows);
                }
                Part(PrimitiveType.Capsule, "Pouce", hand, new Vector3(-0.12f, 0.01f, 0.05f) * s, new Vector3(0.05f, 0.06f, 0.05f) * s, main, layer, new Vector3(90f, -45f, 0f), shadows);
                break;
            }
            default: // Gant
            {
                Part(PrimitiveType.Sphere, "Gant", hand, Vector3.zero, new Vector3(0.24f, 0.2f, 0.28f) * s, main, layer, null, shadows);
                Part(PrimitiveType.Sphere, "Pouce", hand, new Vector3(-0.11f, 0.04f, 0.04f) * s, new Vector3(0.1f, 0.09f, 0.13f) * s, main, layer, new Vector3(0f, -30f, 0f), shadows);
                break;
            }
        }
        if (withCuff)
        {
            var cuff = Part(PrimitiveType.Cylinder, "Manchette", hand, new Vector3(0f, 0f, -0.15f) * s, new Vector3(0.22f, 0.04f, 0.22f) * s, cuffMat, layer, new Vector3(90f, 0f, 0f), shadows);
            tint?.Add(cuff.GetComponent<Renderer>());
        }
    }

    Transform BuildFirstPersonHand(Transform cam, int layer, CharacterLook look)
    {
        var hand = new GameObject("Main (vue joueur)").transform;
        hand.SetParent(cam, false);
        hand.localPosition = SlapHand.RestPos;
        hand.localRotation = SlapHand.RestRot;
        hand.gameObject.layer = layer;
        BuildHand(hand, look, 0.75f, Colored(look.BodyColor), layer, ShadowCastingMode.Off, null, false);
        return hand;
    }

    GameObject BuildSign(Transform root, string text, int layer)
    {
        var sign = new GameObject("Panneau");
        sign.transform.SetParent(root, false);
        sign.layer = layer;
        Part(PrimitiveType.Cylinder, "Bâton", sign.transform, new Vector3(0f, 1.9f, -0.42f), new Vector3(0.05f, 0.65f, 0.05f), Colored(new Color(0.55f, 0.4f, 0.25f)), layer, new Vector3(-8f, 0f, 0f));
        Part(PrimitiveType.Cube, "Planche", sign.transform, new Vector3(0f, 2.62f, -0.52f), new Vector3(1.0f, 0.42f, 0.05f), Colored(new Color(0.98f, 0.98f, 0.98f)), layer, new Vector3(-8f, 0f, 0f));

        if (signFont == null)
        {
            try { signFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
        }
        if (signFont != null)
        {
            float size = text.Length > 9 ? 0.022f : 0.028f;
            for (int side = 0; side < 2; side++)
            {
                var t = new GameObject(side == 0 ? "Texte arrière" : "Texte avant");
                t.transform.SetParent(sign.transform, false);
                t.layer = layer;
                bool back = side == 0;
                t.transform.localPosition = new Vector3(0f, 2.62f, back ? -0.56f : -0.48f);
                // Un TextMesh se lit depuis -Z : côté arrière tel quel, côté avant retourné
                t.transform.localRotation = Quaternion.Euler(-8f, back ? 0f : 180f, 0f);
                var tm = t.AddComponent<TextMesh>();
                tm.font = signFont;
                tm.text = text;
                tm.fontSize = 64;
                tm.characterSize = size;
                tm.anchor = TextAnchor.MiddleCenter;
                tm.alignment = TextAlignment.Center;
                tm.fontStyle = FontStyle.Bold;
                tm.color = new Color(0.07f, 0.07f, 0.07f);
                t.GetComponent<MeshRenderer>().sharedMaterial = SignTextMaterial();
            }
        }
        return sign;
    }

    static Material signTextMat;

    /// <summary>
    /// Le matériau par défaut des TextMesh s'affiche par-dessus tout (même à travers les murs).
    /// UI/Default respecte la profondeur : le texte est caché par la planche et le décor.
    /// </summary>
    static Material SignTextMaterial()
    {
        if (signTextMat != null) return signTextMat;
        var shader = Shader.Find("UI/Default");
        if (shader == null) return signFont.material;
        signTextMat = new Material(shader) { mainTexture = signFont.material.mainTexture };
        // La police dynamique peut agrandir sa texture quand de nouvelles lettres apparaissent
        Font.textureRebuilt += f => { if (f == signFont && signTextMat != null) signTextMat.mainTexture = f.material.mainTexture; };
        return signTextMat;
    }

    static GameObject Part(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Material m, int layer,
        Vector3? euler = null, ShadowCastingMode shadows = ShadowCastingMode.On)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        if (euler.HasValue) go.transform.localRotation = Quaternion.Euler(euler.Value);
        go.layer = layer;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = shadows;
        return go;
    }
}
