using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Construit la scène de jeu (arène de parkour, joueur, bots, gestionnaire de partie).
/// Menu : Jeu du Chat > Reconstruire l'arène.
/// </summary>
public static class ArenaBuilder
{
    const string ScenePath = "Assets/Scenes/Arene.unity";
    const string MatFolder = "Assets/Materials";
    const float Half = 40f;
    const int RunnerLayer = 2; // "Ignore Raycast" : les tests de parkour ne voient que le décor

    static readonly List<Rect> occupied = new List<Rect>();
    static Transform level;

    [MenuItem("Jeu du Chat/Reconstruire l'arène")]
    public static void BuildFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Build();
        EditorUtility.DisplayDialog("Jeu du Chat", "L'arène est prête. Appuie sur Play pour jouer !", "OK");
    }

    /// <summary>Point d'entrée en ligne de commande (-executeMethod ArenaBuilder.BuildBatch).</summary>
    public static void BuildBatch() => Build();

    [MenuItem("Jeu du Chat/Créer l'exécutable Windows")]
    public static void BuildGame()
    {
        if (!File.Exists(ScenePath)) Build();
        PlayerSettings.runInBackground = true;
        PlayerSettings.productName = "Jeu du Chat";
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = "Build/JeuDuChat.exe",
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        });
        Debug.Log("[Jeu du Chat] Résultat de la compilation : " + report.summary.result);
    }

    static void Build()
    {
        EnsureFolder("Assets", "Scenes");
        EnsureFolder("Assets", "Materials");
        occupied.Clear();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var mFloor = FloorMaterial();
        var mBorder = Mat("Bordure", new Color(0.22f, 0.24f, 0.29f));
        var mLow = Mat("Caisse", new Color(0.96f, 0.58f, 0.2f));
        var mMid = Mat("Bloc", new Color(0.3f, 0.58f, 0.95f));
        var mTall = Mat("Immeuble", new Color(0.86f, 0.87f, 0.92f));
        var mWall = Mat("MurCourse", new Color(0.5f, 0.85f, 0.42f));
        var mPlat = Mat("Plateforme", new Color(0.98f, 0.84f, 0.25f));
        var mRamp = Mat("Rampe", new Color(0.62f, 0.45f, 0.88f));
        var mSkin = Mat("Peau", new Color(1f, 0.8f, 0.65f));
        var mSleeve = Mat("Manche", new Color(0.2f, 0.45f, 0.95f));
        var mEye = Mat("Yeux", new Color(0.05f, 0.05f, 0.05f));
        var mMarker = Mat("MarqueurChat", new Color(1f, 0.15f, 0.1f), new Color(1.6f, 0.2f, 0.1f));

        SetupEnvironment();
        // --- Les cartes sont construites pendant le jeu (MapLibrary) avec ces matériaux ---
        var kitGo = new GameObject("Matériaux des cartes");
        var kit = kitGo.AddComponent<MapKit>();
        kit.grid = AssetDatabase.LoadAssetAtPath<Texture2D>($"{MatFolder}/Grille.png");
        var kitMats = new Material[System.Enum.GetValues(typeof(MapMat)).Length];
        kitMats[(int)MapMat.Floor] = Mat("SolCarte", Color.white);
        kitMats[(int)MapMat.Border] = mBorder;
        kitMats[(int)MapMat.Low] = mLow;
        kitMats[(int)MapMat.Mid] = mMid;
        kitMats[(int)MapMat.Tall] = mTall;
        kitMats[(int)MapMat.Wall] = mWall;
        kitMats[(int)MapMat.Plat] = mPlat;
        kitMats[(int)MapMat.Ramp] = mRamp;
        kitMats[(int)MapMat.Asphalt] = Mat("Asphalte", new Color(0.42f, 0.43f, 0.48f));
        kitMats[(int)MapMat.Concrete] = Mat("Beton", new Color(0.7f, 0.68f, 0.64f));
        kitMats[(int)MapMat.Metal] = Mat("Metal", new Color(0.45f, 0.55f, 0.65f));
        kitMats[(int)MapMat.Wood] = Mat("Bois", new Color(0.72f, 0.52f, 0.32f));
        kitMats[(int)MapMat.Roof] = Mat("Toit", new Color(0.82f, 0.45f, 0.38f));
        kitMats[(int)MapMat.Accent] = Mat("Accent", new Color(1f, 0.35f, 0.55f));
        kit.materials = kitMats;

        // --- Les coureurs sont créés pendant le jeu par la fabrique (menu, écran partagé, en ligne) ---
        var factoryGo = new GameObject("Fabrique de coureurs");
        var factory = factoryGo.AddComponent<RunnerFactory>();
        factory.bodyBase = Mat("CorpsChat", Color.white);
        factory.eyeMat = mEye;
        factory.markerMat = mMarker;
        factory.skinMat = mSkin;
        factory.sleeveMat = mSleeve;

        var menuCamGo = new GameObject("Camera du menu");
        menuCamGo.tag = "MainCamera";
        var menuCam = menuCamGo.AddComponent<Camera>();
        menuCam.fieldOfView = 55f;
        menuCamGo.AddComponent<AudioListener>();
        menuCamGo.transform.position = new Vector3(46f, 26f, 0f);
        menuCamGo.transform.LookAt(Vector3.zero);

        var manager = new GameObject("Partie").AddComponent<TagGameManager>();
        manager.arenaHalfSize = Half;
        manager.factory = factory;
        manager.menuCamera = menuCam;
        manager.mapKit = kit;
        menuCam.cullingMask = ~(1 << RunnerFactory.PreviewLayer);

        SetupLayers();
        SetupGamepadAxes();
        SetupInterface(manager);

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        Debug.Log("[Jeu du Chat] Arène construite : " + ScenePath);
    }

    // ---------------------------------------------------------------- Décor

    static void ScatterBlocks(Material mLow, Material mMid, Material mTall, Material mWall)
    {
        var rnd = new System.Random(1234);
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

        int placed = 0;
        for (int attempt = 0; attempt < 600 && placed < 38; attempt++)
        {
            float roll = (float)rnd.NextDouble();
            Vector3 size;
            Material m;
            string name;
            if (roll < 0.38f) { size = new Vector3(R(1.5f, 3f), R(0.8f, 1.0f), R(1.5f, 3f)); m = mLow; name = "Caisse"; }
            else if (roll < 0.68f) { size = new Vector3(R(2f, 5f), R(1.7f, 2.2f), R(2f, 5f)); m = mMid; name = "Bloc"; }
            else if (roll < 0.86f) { size = new Vector3(R(3f, 6f), R(3.5f, 6.5f), R(3f, 6f)); m = mTall; name = "Immeuble"; }
            else
            {
                float len = R(8f, 12f);
                size = rnd.Next(2) == 0 ? new Vector3(len, R(4f, 5f), 0.6f) : new Vector3(0.6f, R(4f, 5f), len);
                m = mWall;
                name = "Mur";
            }

            Vector3 c = new Vector3(R(-Half + 3f, Half - 3f), size.y / 2f, R(-Half + 3f, Half - 3f));
            if (new Vector2(c.x, c.z).magnitude < 10f) continue; // place centrale libre pour le départ
            var rect = new Rect(c.x - size.x / 2f, c.z - size.z / 2f, size.x, size.z);
            if (rect.xMin < -Half + 1f || rect.xMax > Half - 1f || rect.yMin < -Half + 1f || rect.yMax > Half - 1f) continue;
            if (Overlaps(rect, 2.6f)) continue;

            Box($"{name} {placed + 1}", c, size, m);
            placed++;
        }
    }

    static bool Overlaps(Rect r, float margin)
    {
        foreach (var o in occupied)
        {
            var e = new Rect(o.x - margin, o.y - margin, o.width + margin * 2f, o.height + margin * 2f);
            if (e.Overlaps(r)) return true;
        }
        return false;
    }

    static GameObject Box(string name, Vector3 center, Vector3 size, Material m, bool register = true)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(level, false);
        go.transform.position = center;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = m;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        if (register) occupied.Add(new Rect(center.x - size.x / 2f, center.z - size.z / 2f, size.x, size.z));
        return go;
    }

    /// <summary>Rampe qui monte vers +Z et arrive à la hauteur "rise" au point "top".</summary>
    static void Ramp(string name, Vector3 top, float rise, float angle, float width, Material m)
    {
        float rad = angle * Mathf.Deg2Rad;
        float run = rise / Mathf.Tan(rad);
        float length = rise / Mathf.Sin(rad);
        const float thickness = 0.4f;

        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(level, false);
        go.transform.rotation = Quaternion.Euler(-angle, 0f, 0f);
        Vector3 surfaceMid = new Vector3(top.x, rise / 2f, top.z - run / 2f);
        go.transform.position = surfaceMid - go.transform.up * (thickness / 2f);
        go.transform.localScale = new Vector3(width, thickness, length);
        go.GetComponent<Renderer>().sharedMaterial = m;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        occupied.Add(new Rect(top.x - width / 2f, top.z - run, width, run));
    }

    static void SetupEnvironment()
    {
        var sun = new GameObject("Soleil");
        var light = sun.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.15f;
        light.color = new Color(1f, 0.96f, 0.88f);
        light.shadows = LightShadows.Soft;
        sun.transform.rotation = Quaternion.Euler(52f, -35f, 0f);
        RenderSettings.sun = light;

        try
        {
            var sky = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            if (sky != null) RenderSettings.skybox = sky;
        }
        catch { /* pas de ciel par défaut : la couleur de fond suffit */ }

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.62f, 0.7f, 0.85f);
        RenderSettings.ambientEquatorColor = new Color(0.46f, 0.47f, 0.52f);
        RenderSettings.ambientGroundColor = new Color(0.25f, 0.25f, 0.28f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.72f, 0.8f, 0.9f);
        RenderSettings.fogStartDistance = 45f;
        RenderSettings.fogEndDistance = 160f;
    }

    // ---------------------------------------------------------------- Réglages du projet

    /// <summary>Interface UI Toolkit : réglages du panneau, thème par défaut et feuille de style du jeu.</summary>
    static void SetupInterface(TagGameManager manager)
    {
        EnsureFolder("Assets", "UI");
        const string themePath = "Assets/UI/Theme.tss";
        const string stylePath = "Assets/UI/Jeu.uss";
        const string panelPath = "Assets/UI/PanelSettings.asset";
        if (!File.Exists(themePath)) File.WriteAllText(themePath, "@import url(\"unity-theme://default\");\n");
        AssetDatabase.ImportAsset(themePath);
        AssetDatabase.ImportAsset(stylePath);

        var theme = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.ThemeStyleSheet>(themePath);
        var style = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.StyleSheet>(stylePath);
        if (theme == null) Debug.LogWarning("[Jeu du Chat] Thème UI introuvable : " + themePath);
        if (style == null) Debug.LogWarning("[Jeu du Chat] Feuille de style introuvable : " + stylePath);

        var ps = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(panelPath);
        if (ps == null)
        {
            ps = ScriptableObject.CreateInstance<UnityEngine.UIElements.PanelSettings>();
            AssetDatabase.CreateAsset(ps, panelPath);
        }
        ps.themeStyleSheet = theme;
        ps.scaleMode = UnityEngine.UIElements.PanelScaleMode.ScaleWithScreenSize;
        ps.referenceResolution = new Vector2Int(1920, 1080);
        ps.screenMatchMode = UnityEngine.UIElements.PanelScreenMatchMode.MatchWidthOrHeight;
        ps.match = 1f;
        EditorUtility.SetDirty(ps);

        var go = new GameObject("Interface");
        var doc = go.AddComponent<UnityEngine.UIElements.UIDocument>();
        doc.panelSettings = ps;
        var ui = go.AddComponent<GameUI>();
        ui.style = style;
        ui.manager = manager;

        // Logo (généré par Outils/Logo.ps1)
        const string logoPath = "Assets/UI/Logo.png";
        if (File.Exists(logoPath))
        {
            AssetDatabase.ImportAsset(logoPath);
            var importer = AssetImporter.GetAtPath(logoPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.SaveAndReimport();
            }
            ui.logo = AssetDatabase.LoadAssetAtPath<Texture2D>(logoPath);
        }
    }

    /// <summary>Calques de rendu pour l'écran partagé : chaque joueur ne voit pas son propre corps ni la main des autres.</summary>
    static void SetupLayers()
    {
        var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (asset == null || asset.Length == 0) return;
        var so = new SerializedObject(asset[0]);
        var layers = so.FindProperty("layers");
        if (layers == null) return;
        for (int i = 0; i < 4; i++)
        {
            layers.GetArrayElementAtIndex(8 + i).stringValue = "Corps" + (i + 1);
            layers.GetArrayElementAtIndex(12 + i).stringValue = "Main" + (i + 1);
        }
        layers.GetArrayElementAtIndex(RunnerFactory.PreviewLayer).stringValue = "Apercu";
        so.ApplyModifiedProperties();
    }

    /// <summary>Axes des manettes 1 à 4 (sticks et gâchettes) dans l'Input Manager.</summary>
    static void SetupGamepadAxes()
    {
        var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/InputManager.asset");
        if (asset == null || asset.Length == 0) return;
        var so = new SerializedObject(asset[0]);
        var axes = so.FindProperty("m_Axes");
        for (int pad = 1; pad <= 4; pad++)
        {
            AddAxis(axes, $"J{pad}X", pad, 0, false);
            AddAxis(axes, $"J{pad}Y", pad, 1, true);
            AddAxis(axes, $"J{pad}RX", pad, 3, false);
            AddAxis(axes, $"J{pad}RY", pad, 4, true);
            AddAxis(axes, $"J{pad}T", pad, 2, false);
            AddAxis(axes, $"J{pad}DX", pad, 5, false); // croix directionnelle
            AddAxis(axes, $"J{pad}DY", pad, 6, false);
        }

        // La navigation des menus à la manette est gérée par le jeu (GameUI.Nav) :
        // on retire les manettes des axes de navigation par défaut pour éviter les doubles actions.
        for (int i = 0; i < axes.arraySize; i++)
        {
            var e = axes.GetArrayElementAtIndex(i);
            string name = e.FindPropertyRelative("m_Name").stringValue;
            if ((name == "Horizontal" || name == "Vertical") && e.FindPropertyRelative("type").intValue == 2)
                e.FindPropertyRelative("m_Name").stringValue = "Manette " + name + " (inutilisé)";
            if (name == "Submit" || name == "Cancel")
            {
                foreach (var field in new[] { "positiveButton", "altPositiveButton", "negativeButton", "altNegativeButton" })
                {
                    var p = e.FindPropertyRelative(field);
                    if (p.stringValue.Contains("joystick")) p.stringValue = "";
                }
            }
        }
        so.ApplyModifiedProperties();
    }

    static void AddAxis(SerializedProperty axes, string name, int joy, int axis, bool invert)
    {
        SerializedProperty a = null;
        for (int i = 0; i < axes.arraySize; i++)
        {
            var e = axes.GetArrayElementAtIndex(i);
            if (e.FindPropertyRelative("m_Name").stringValue == name) { a = e; break; }
        }
        if (a == null)
        {
            axes.arraySize++;
            a = axes.GetArrayElementAtIndex(axes.arraySize - 1);
        }
        a.FindPropertyRelative("m_Name").stringValue = name;
        a.FindPropertyRelative("descriptiveName").stringValue = "";
        a.FindPropertyRelative("descriptiveNegativeName").stringValue = "";
        a.FindPropertyRelative("negativeButton").stringValue = "";
        a.FindPropertyRelative("positiveButton").stringValue = "";
        a.FindPropertyRelative("altNegativeButton").stringValue = "";
        a.FindPropertyRelative("altPositiveButton").stringValue = "";
        a.FindPropertyRelative("gravity").floatValue = 0f;
        a.FindPropertyRelative("dead").floatValue = 0.15f;
        a.FindPropertyRelative("sensitivity").floatValue = 1f;
        a.FindPropertyRelative("snap").boolValue = false;
        a.FindPropertyRelative("invert").boolValue = invert;
        a.FindPropertyRelative("type").intValue = 2; // axe de manette
        a.FindPropertyRelative("axis").intValue = axis;
        a.FindPropertyRelative("joyNum").intValue = joy;
    }

    // ---------------------------------------------------------------- Matériaux

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder($"{parent}/{name}")) AssetDatabase.CreateFolder(parent, name);
    }

    static Shader LitShader()
    {
        var s = Shader.Find("Standard");
        if (s == null) s = Shader.Find("Universal Render Pipeline/Lit");
        if (s == null) s = Shader.Find("Diffuse");
        return s;
    }

    static Material Mat(string name, Color c, Color? emission = null)
    {
        string path = $"{MatFolder}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(LitShader());
            AssetDatabase.CreateAsset(m, path);
        }
        m.color = c;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.15f);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
        if (emission.HasValue && m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material FloorMaterial()
    {
        string texPath = $"{MatFolder}/Grille.png";
        if (!File.Exists(texPath))
        {
            var tex = new Texture2D(128, 128);
            var a = new Color(0.36f, 0.38f, 0.43f);
            var b = new Color(0.31f, 0.33f, 0.37f);
            var line = new Color(0.5f, 0.52f, 0.58f);
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 128; x++)
                {
                    Color col = ((x / 64) + (y / 64)) % 2 == 0 ? a : b;
                    if (x % 64 < 2 || y % 64 < 2) col = line;
                    tex.SetPixel(x, y, col);
                }
            tex.Apply();
            File.WriteAllBytes(texPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath);
        }

        var t = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        var m = Mat("Sol", Color.white);
        if (t != null)
        {
            // 1 case = 1 mètre : aide à sentir la vitesse
            var scale = new Vector2((Half * 2f + 4f) / 2f, (Half * 2f + 4f) / 2f);
            if (m.HasProperty("_MainTex")) { m.SetTexture("_MainTex", t); m.SetTextureScale("_MainTex", scale); }
            if (m.HasProperty("_BaseMap")) { m.SetTexture("_BaseMap", t); m.SetTextureScale("_BaseMap", scale); }
        }
        EditorUtility.SetDirty(m);
        return m;
    }
}
