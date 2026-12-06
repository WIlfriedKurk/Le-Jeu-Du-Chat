using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Pièces modélisées dans Blender (Assets/Resources/Personnages) : silhouettes du corps, motifs,
/// oreilles, chapeaux, bouche et accessoires. La forme du corps suit la même formule que le script Blender,
/// ce qui permet de poser les yeux, la bouche ou le chapeau pile sur la surface.
/// </summary>
public partial class RunnerFactory
{
    // ---------------------------------------------------------------- Forme du corps (même formule que dans Blender)

    static readonly float[] ShapeH = { 2f, 1.78f, 2.2f, 1.95f };
    static readonly float[] ShapeRb = { 0.46f, 0.57f, 0.38f, 0.56f };
    static readonly float[] ShapeRt = { 0.41f, 0.53f, 0.35f, 0.36f };
    static readonly float[] ShapeN = { 2.5f, 2.2f, 2.8f, 2.3f };
    /// <summary>Le corps est un peu aplati devant-derrière.</summary>
    public const float Flat = 0.92f;

    public static float BodyHeight(int s) => ShapeH[s];

    /// <summary>Rayon du corps à la hauteur y (0 aux pieds).</summary>
    public static float BodyRadius(int s, float y)
    {
        float h = ShapeH[s];
        float u = (y - h * 0.5f) / (h * 0.5f);
        if (Mathf.Abs(u) >= 1f) return 0f;
        float t = Mathf.Clamp01((u + 1f) * 0.5f);
        float rmax = ShapeRb[s] + (ShapeRt[s] - ShapeRb[s]) * t * t * (3f - 2f * t);
        return rmax * Mathf.Pow(1f - Mathf.Pow(Mathf.Abs(u), ShapeN[s]), 1f / ShapeN[s]);
    }

    public static float BodyMaxRadius(int s)
    {
        float m = 0f;
        for (int i = 1; i < 40; i++) m = Mathf.Max(m, BodyRadius(s, ShapeH[s] * i / 40f));
        return m;
    }

    /// <summary>Point du visage : à l'écart x, à la hauteur y, enfoncé de inset dans la surface avant.</summary>
    static Vector3 FacePoint(int s, float x, float y, float inset)
    {
        float r = BodyRadius(s, y);
        return new Vector3(x, y, Mathf.Sqrt(Mathf.Max(0f, r * r - x * x)) * Flat - inset);
    }

    public static float EyeHeight(int s) => ShapeH[s] * 0.775f;

    // ---------------------------------------------------------------- Maillages

    static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();

    static Mesh LoadMesh(string name)
    {
        if (meshes.TryGetValue(name, out var m)) return m;
        m = Resources.Load<Mesh>("Personnages/" + name);
        if (m == null)
        {
            var go = Resources.Load<GameObject>("Personnages/" + name);
            var mf = go ? go.GetComponentInChildren<MeshFilter>() : null;
            m = mf ? mf.sharedMesh : null;
        }
        if (m == null) Debug.LogWarning("[Personnage] Pièce introuvable : " + name);
        meshes[name] = m;
        return m;
    }

    static GameObject MeshPart(string mesh, Transform parent, Vector3 pos, Vector3 scale, Material mat, int layer,
        Vector3? euler = null, ShadowCastingMode shadows = ShadowCastingMode.On)
    {
        var m = LoadMesh(mesh);
        if (m == null) return null;
        var go = new GameObject(mesh);
        go.layer = layer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        if (euler.HasValue) go.transform.localRotation = Quaternion.Euler(euler.Value);
        go.AddComponent<MeshFilter>().sharedMesh = m;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = shadows;
        return go;
    }

    static readonly Color Ink = new Color(0.08f, 0.06f, 0.07f);
    static readonly Color Gold = new Color(1f, 0.78f, 0.18f);
    static readonly Color Straw = new Color(0.92f, 0.8f, 0.48f);
    static readonly Color Ivory = new Color(0.96f, 0.92f, 0.8f);

    /// <summary>Hauteur ajoutée par le chapeau (pour placer le marqueur du chat et la bombe au-dessus).</summary>
    static float HatExtra(int hat) => hat == 2 ? 0.4f : hat == 7 ? 0.35f : hat == 0 ? 0f : 0.2f;

    // ---------------------------------------------------------------- Corps

    /// <summary>Corps modélisé (ou capsule si la pièce manque), pieds et motif.</summary>
    GameObject BuildBody(Transform vis, CharacterLook look, Material bodyMat, int layer, List<Renderer> tint)
    {
        int s = look.Shape;
        var body = MeshPart("corps_" + CharacterLook.ShapeIds[s], vis, Vector3.zero, Vector3.one, bodyMat, layer)
            ?? Part(PrimitiveType.Capsule, "Fève", vis, new Vector3(0f, 1f, 0f), new Vector3(0.86f, 1f, 0.86f), bodyMat, layer);
        tint.Add(body.GetComponent<Renderer>());

        // Petits pieds
        float w = ShapeRb[s] / 0.46f;
        for (int side = -1; side <= 1; side += 2)
        {
            var foot = Part(PrimitiveType.Sphere, side < 0 ? "Pied G" : "Pied D", vis, new Vector3(0.17f * w * side, 0.06f, 0.12f * w),
                new Vector3(0.2f, 0.12f, 0.27f), bodyMat, layer);
            tint.Add(foot.GetComponent<Renderer>());
        }

        if (look.PatternIndex > 0)
        {
            Color c = look.BodyColor;
            float lum = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
            Color pc = look.PatternIndex == 1 ? Color.Lerp(c, Color.white, 0.62f)
                : lum < 0.3f ? Color.Lerp(c, Color.white, 0.45f) : Color.Lerp(c, Color.black, 0.55f);
            string id = look.PatternIndex == 1 ? "ventre" : look.PatternIndex == 2 ? "rayures" : "taches";
            MeshPart($"motif_{id}_{CharacterLook.ShapeIds[s]}", vis, Vector3.zero, Vector3.one, Colored(pc), layer, null, ShadowCastingMode.Off);
        }
        return body;
    }

    // ---------------------------------------------------------------- Tête : oreilles, chapeau, bouche, accessoire

    void BuildHead(Transform vis, CharacterLook look, Material bodyMat, int layer, List<Renderer> tint)
    {
        int s = look.Shape;
        float h = ShapeH[s];
        var accent = Colored(look.AccentColor);
        var pink = Colored(BeanPink);

        // Oreilles (modélisées pour le côté droit ; le côté gauche est le miroir)
        int ear = look.EarIndex;
        if (ear > 0)
        {
            float yb = h - 0.17f;
            float x = BodyRadius(s, yb) * 0.62f;
            for (int side = -1; side <= 1; side += 2)
            {
                var pivot = new GameObject(side < 0 ? "Oreille G" : "Oreille D").transform;
                pivot.SetParent(vis, false);
                pivot.gameObject.layer = layer;
                float tilt = ear == 3 ? 8f : ear == 5 ? 10f : 20f;
                pivot.localPosition = new Vector3(x * side, yb + 0.04f, 0f);
                pivot.localRotation = Quaternion.Euler(0f, 0f, -tilt * side);
                pivot.localScale = new Vector3(side, 1f, 1f);
                switch (ear)
                {
                    case 1: Ear(pivot, "oreille_chat", bodyMat, layer, tint); MeshPart("oreille_chat_int", pivot, Vector3.zero, Vector3.one, pink, layer, null, ShadowCastingMode.Off); break;
                    case 2: Ear(pivot, "oreille_ours", bodyMat, layer, tint); MeshPart("oreille_ours_int", pivot, Vector3.zero, Vector3.one, pink, layer, null, ShadowCastingMode.Off); break;
                    case 3: Ear(pivot, "oreille_lapin", bodyMat, layer, tint); MeshPart("oreille_lapin_int", pivot, Vector3.zero, Vector3.one, pink, layer, null, ShadowCastingMode.Off); break;
                    case 4: Ear(pivot, "antenne_tige", bodyMat, layer, tint); MeshPart("antenne_boule", pivot, Vector3.zero, Vector3.one, accent, layer); break;
                    default: MeshPart("corne", pivot, Vector3.zero, Vector3.one, Colored(Ivory), layer); break;
                }
            }
        }

        // Chapeau : posé un peu sous le sommet, à la taille de la tête
        int hat = look.HatIndex;
        if (hat > 0)
        {
            float yb = h - 0.15f;
            float k = BodyRadius(s, yb) / 0.27f;
            var root = new GameObject("Chapeau").transform;
            root.SetParent(vis, false);
            root.gameObject.layer = layer;
            root.localPosition = new Vector3(0f, yb, 0f);
            root.localScale = new Vector3(k, k, k * Flat);
            var one = Vector3.one;
            switch (hat)
            {
                case 1: MeshPart("chapeau_casquette", root, Vector3.zero, one, accent, layer); break;
                case 2:
                    MeshPart("chapeau_haut", root, Vector3.zero, one, Colored(new Color(0.1f, 0.1f, 0.12f)), layer);
                    MeshPart("chapeau_haut_b", root, Vector3.zero, one, accent, layer);
                    break;
                case 3:
                    MeshPart("chapeau_bonnet", root, Vector3.zero, one, accent, layer);
                    MeshPart("chapeau_bonnet_b", root, Vector3.zero, one, Colored(new Color(0.97f, 0.97f, 0.97f)), layer);
                    break;
                case 4:
                    MeshPart("chapeau_couronne", root, Vector3.zero, one, Colored(Gold), layer);
                    MeshPart("chapeau_couronne_b", root, Vector3.zero, one, accent, layer, null, ShadowCastingMode.Off);
                    break;
                case 5:
                {
                    MeshPart("chapeau_helice", root, Vector3.zero, one, accent, layer);
                    var blades = MeshPart("chapeau_helice_pales", root, new Vector3(0f, 0.27f, 0f), one, Colored(new Color(1f, 0.82f, 0.15f)), layer);
                    if (blades) blades.AddComponent<Spinner>().speed = 540f;
                    break;
                }
                case 6:
                    MeshPart("chapeau_paille", root, Vector3.zero, one, Colored(Straw), layer);
                    MeshPart("chapeau_paille_b", root, Vector3.zero, one, accent, layer);
                    break;
                default:
                {
                    var halo = MeshPart("chapeau_aureole", root, new Vector3(0f, 0.42f, 0f), one, Colored(new Color(1f, 0.88f, 0.35f)), layer, null, ShadowCastingMode.Off);
                    if (halo) { var sp = halo.AddComponent<Spinner>(); sp.speed = 40f; sp.bob = 0.03f; }
                    break;
                }
            }
        }

        // Bouche, sous les yeux
        int mouth = look.MouthIndex;
        float my = h * 0.69f;
        if (mouth > 0)
        {
            var ink = Colored(Ink);
            var p = FacePoint(s, 0f, my, 0.012f);
            var smile = MeshPart("bouche_sourire", vis, p + new Vector3(0f, 0.035f, 0f), mouth == 2 ? Vector3.one * 0.7f : Vector3.one, ink, layer, null, ShadowCastingMode.Off);
            if (mouth == 2)
            {
                if (smile) smile.transform.localPosition += new Vector3(0f, -0.02f, 0f);
                Part(PrimitiveType.Sphere, "Nez", vis, FacePoint(s, 0f, my + 0.06f, -0.01f), new Vector3(0.07f, 0.05f, 0.05f), pink, layer, null, ShadowCastingMode.Off);
                for (int side = -1; side <= 1; side += 2)
                    for (int i = 0; i < 3; i++)
                    {
                        var wp = FacePoint(s, 0.17f * side, my + 0.06f - i * 0.035f, 0.0f);
                        Part(PrimitiveType.Cylinder, "Moustache", vis, wp, new Vector3(0.012f, 0.1f, 0.012f), ink, layer,
                            new Vector3(0f, -20f * side, 90f + (i - 1) * 12f * side), ShadowCastingMode.Off);
                    }
            }
            else if (mouth == 3)
            {
                var white = Colored(new Color(0.98f, 0.98f, 0.98f));
                for (int side = -1; side <= 1; side += 2)
                    Part(PrimitiveType.Cube, "Dent", vis, FacePoint(s, 0.026f * side, my - 0.03f, 0.0f), new Vector3(0.046f, 0.055f, 0.025f), white, layer, null, ShadowCastingMode.Off);
            }
        }

        // Accessoire
        int acc = look.AccessoryIndex;
        if (acc == 1)
        {
            float ny = h * 0.6f;
            float r = BodyRadius(s, ny) + 0.035f;
            MeshPart("echarpe", vis, new Vector3(0f, ny, 0f), new Vector3(r / 0.45f, 1f, r / 0.45f * Flat), accent, layer);
        }
        else if (acc == 2)
        {
            float ey = EyeHeight(s);
            var p = FacePoint(s, 0.15f, ey, 0f);
            MeshPart("lunettes", vis, new Vector3(0f, ey, p.z + 0.055f), Vector3.one, accent, layer, null, ShadowCastingMode.Off);
        }
        else if (acc == 3)
        {
            float ny = h * 0.6f;
            MeshPart("noeud", vis, FacePoint(s, 0f, ny, -0.03f), Vector3.one, accent, layer, null, ShadowCastingMode.Off);
        }
    }

    static void Ear(Transform pivot, string mesh, Material bodyMat, int layer, List<Renderer> tint)
    {
        var e = MeshPart(mesh, pivot, Vector3.zero, Vector3.one, bodyMat, layer);
        if (e) tint.Add(e.GetComponent<Renderer>());
    }
}
