using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Une carte construite : son objet racine, sa taille et ses points de départ.</summary>
public class MapInfo
{
    public int id;
    public string name;
    public float half;
    public GameObject root;
    public readonly List<Vector3> spawns = new List<Vector3>();

    /// <summary>Direction de départ imposée (parcours), sinon on regarde vers l'extérieur.</summary>
    public float spawnYaw = float.NaN;

    // Parcours : zones de checkpoint dans l'ordre (la dernière est l'arrivée), points de réapparition, hauteur de chute
    public bool parkour;
    public float killY = -20f;
    public readonly List<Bounds> checkpoints = new List<Bounds>();
    public readonly List<Vector3> respawns = new List<Vector3>();
    public readonly List<float> respawnYaws = new List<float>();

    // Mécaniques posées sur la carte : barres de grind et plaques (accélération ou saut)
    public readonly List<MapRail> rails = new List<MapRail>();
    public readonly List<MapPad> pads = new List<MapPad>();

    /// <summary>Zones d'explication (parcours d'entraînement) : le texte s'affiche quand on y entre.</summary>
    public readonly List<(Bounds zone, string text)> tips = new List<(Bounds zone, string text)>();
}

/// <summary>Barre de grind : on saute dessus et on glisse le long (comme au skate).</summary>
public class MapRail
{
    public Vector3 a, b;
}

/// <summary>Plaque : accélération (speed, dans la direction dir) ou tremplin (launch = vitesse verticale).</summary>
public class MapPad
{
    public Bounds zone;
    public Vector3 dir;
    public float speed, launch;
    /// <summary>Tremplin de parcours : vitesse vers l'avant ramenée entre 75 % et 100 % de cette valeur (0 = libre).</summary>
    public float carry;
}

/// <summary>
/// Les cartes du jeu, construites en code au chargement.
/// Principes : grandes surfaces, accès faciles aux toits (rampes, planches, escalade murale),
/// ouvertures basses à passer en glissade, portes, et des chemins dans tous les sens.
/// </summary>
public static partial class MapLibrary
{
    public static readonly string[] Names = { "Arène", "Toits de la ville", "Labyrinthe", "Chantier", "Gare de triage", "Parcours : l'Usine", "Parcours : le Ciel", "Parcours : les Rails", "Parcours : le Port", "Entraînement", "Le Parc", "Parcours : la Grande Traversée", "Bac à sable" };

    public static readonly string[] Descriptions =
    {
        "Un grand terrain ouvert : halle à portes, murs à glisser, toits et plateformes.",
        "Des immeubles reliés par des rampes et des planches, certains sur pilotis pour glisser dessous.",
        "Des couloirs avec portes et trous à glisser, et des murs épais sur lesquels on peut courir.",
        "Quatre tours à étages reliées par des passerelles, une grue et une longue pente à dévaler.",
        "Des quais couverts, des wagons à glisser dessous ou à parcourir par le toit, et une passerelle.",
        "Parcours facile : sauts, glissades, escalade, course sur les murs et une grande pente.",
        "Parcours difficile en hauteur : cheminée à sauts muraux, virages sur les murs et piliers.",
        "Parcours de vitesse : plaques d'accélération, tremplins et barres de grind au-dessus du vide.",
        "Parcours qui mélange tout : grind, escalade, cheminée, tremplin, virages et une piste de glace qui glisse.",
        "Le tutoriel : chaque mouvement expliqué pas à pas, du saut au grind.",
        "Un skatepark au milieu des arbres : barres de grind, tremplins vers les feuillages, rampes de saut.",
        "Le grand parcours : tous les passages des autres parcours, enchaînés sur 300 mètres.",
        "Un terrain de jeu libre : rampes, rails, tremplins, glace, murs à escalader et à courir. Sans chrono.",
    };

    public static readonly string[] Tags = { "OUVERTE", "TOITS · PLANCHES", "COULOIRS · MURS", "HAUTEUR · PENTES", "WAGONS · QUAIS", "PARKOUR · FACILE", "PARKOUR · DIFFICILE", "PARKOUR · VITESSE", "PARKOUR · GLACE", "TUTORIEL", "SKATE · ARBRES", "PARKOUR · LONG", "LIBRE · TOUT ESSAYER" };

    /// <summary>Carte du parcours d'entraînement (bouton Tutoriel).</summary>
    public const int TutorialId = 9;

    /// <summary>Cartes de parcours (mode Parkour) ; les autres sont des cartes de chat.</summary>
    public static bool IsParkour(int id) => id >= 5 && id != 10 && id != SandboxId; // 10 : le Parc, une carte de chat ajoutée après les parcours

    /// <summary>Carte du mode Bac à sable.</summary>
    public const int SandboxId = 12;

    /// <summary>La carte va-t-elle avec ce mode ? (parcours en Parkour, bac à sable en Bac à sable, cartes de chat sinon)</summary>
    public static bool Fits(int id, GameMode m) =>
        m == GameMode.Parkour ? IsParkour(id) : m == GameMode.BacASable ? id == SandboxId : !IsParkour(id) && id != SandboxId;

    /// <summary>Première carte qui va avec ce mode.</summary>
    public static int FirstFor(GameMode m)
    {
        for (int i = 0; i < Count; i++) if (Fits(i, m)) return i;
        return 0;
    }

    public static int Count => Names.Length;

    public static MapInfo Build(int id, MapKit kit)
    {
        id = Mathf.Clamp(id, 0, Count - 1);
        var b = new Builder(kit, id);
        switch (id)
        {
            case 1: Rooftops(b); break;
            case 2: Maze(b); break;
            case 3: Construction(b); break;
            case 4: Station(b); break;
            case 5: CourseFactory(b); break;
            case 6: CourseSky(b); break;
            case 7: CourseRails(b); break;
            case 8: CoursePort(b); break;
            case 9: CourseTutorial(b); break;
            case 10: Park(b); break;
            case 11: CourseLong(b); break;
            case 12: Sandbox(b); break;
            default: Arena(b); break;
        }
        b.Finish();
        return b.info;
    }

    public enum Gap { Crawl, Door }

    // ================================================================ Outils de construction

    partial class Builder
    {
        public readonly MapInfo info;
        readonly MapKit kit;
        readonly Transform root;
        public readonly List<Rect> occupied = new List<Rect>();

        public const float CrawlTop = 1.4f; // on passe accroupi (1 m) avec de la marge, pas debout (2 m)
        public const float DoorTop = 2.7f;

        public Builder(MapKit kit, int id)
        {
            this.kit = kit;
            info = new MapInfo { id = id, name = Names[id] };
            root = new GameObject("Carte : " + Names[id]).transform;
            info.root = root.gameObject;
        }

        int boxCount;

        public GameObject Box(Vector3 center, Vector3 size, MapMat m, string name = "Bloc", bool register = true)
        {
            // Décalage de quelques millimètres sur le dessus : deux blocs voisins n'ont jamais leurs faces
            // exactement au même niveau, sinon l'image scintille (coins de murs, piliers, poteaux…)
            int axis = Mathf.Abs(size.x - size.z) < 0.05f ? 2 : (size.x > size.z ? 0 : 1); // un mur en X et un mur en Z ne sont jamais au même niveau
            float lift = axis * 0.012f + (boxCount++ % 3) * 0.002f;
            if (name != "Sol")
            {
                size.y += lift;
                center.y += lift / 2f;
            }
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(root, false);
            go.transform.position = center;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = kit.Get(m);
            if (register) occupied.Add(new Rect(center.x - size.x / 2f, center.z - size.z / 2f, size.x, size.z));
            return go;
        }

        public GameObject MinMax(Vector3 min, Vector3 max, MapMat m, string name = "Bloc", bool register = false) =>
            Box((min + max) / 2f, max - min, m, name, register);

        public void Floor(float half, MapMat m)
        {
            var go = Box(new Vector3(0f, -0.5f, 0f), new Vector3(half * 2f + 4f, 1f, half * 2f + 4f), m, "Sol", false);
            var r = go.GetComponent<Renderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            if (kit.grid != null)
            {
                var mat = new Material(kit.Get(m));
                var scale = new Vector2((half * 2f + 4f) / 2f, (half * 2f + 4f) / 2f);
                if (mat.HasProperty("_MainTex")) { mat.SetTexture("_MainTex", kit.grid); mat.SetTextureScale("_MainTex", scale); }
                if (mat.HasProperty("_BaseMap")) { mat.SetTexture("_BaseMap", kit.grid); mat.SetTextureScale("_BaseMap", scale); }
                r.sharedMaterial = mat;
            }
            info.half = half;
        }

        public void Borders(float half, float h, MapMat m)
        {
            Box(new Vector3(0f, h / 2f, half + 0.5f), new Vector3(half * 2f + 2f, h, 1f), m, "Bord", false);
            Box(new Vector3(0f, h / 2f, -half - 0.5f), new Vector3(half * 2f + 2f, h, 1f), m, "Bord", false);
            Box(new Vector3(half + 0.5f, h / 2f, 0f), new Vector3(1f, h, half * 2f + 2f), m, "Bord", false);
            Box(new Vector3(-half - 0.5f, h / 2f, 0f), new Vector3(1f, h, half * 2f + 2f), m, "Bord", false);
        }

        /// <summary>Rampe dont le bord haut est en "top", montant dans la direction yaw (0 = +Z).</summary>
        public void Ramp(Vector3 top, float rise, float angle, float width, MapMat m, float yaw)
        {
            float rad = angle * Mathf.Deg2Rad;
            float run = rise / Mathf.Tan(rad);
            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 bottom = new Vector3(top.x, top.y - rise, top.z) - dir * run;
            Plank(bottom, top, width, m, "Rampe", true);
        }

        /// <summary>
        /// Planche (ou rampe) dont la surface relie deux points. solidBelow : remplit le dessous
        /// (sinon on peut se glisser sous une rampe et y rester coincé).
        /// </summary>
        public void Plank(Vector3 from, Vector3 to, float width, MapMat m, string name = "Planche", bool solidBelow = false)
        {
            if (solidBelow)
            {
                Vector3 lo = from.y <= to.y ? from : to, hi = from.y <= to.y ? to : from;
                Vector3 flat = hi - lo;
                flat.y = 0f;
                float run = flat.magnitude;
                if (run > 0.5f && hi.y - lo.y > 0.6f)
                {
                    Vector3 dirFlat = flat / run;
                    bool alongX = Mathf.Abs(dirFlat.x) > Mathf.Abs(dirFlat.z);
                    int seg = Mathf.Clamp(Mathf.CeilToInt(run / 1.2f), 2, 16);
                    for (int i = 0; i < seg; i++)
                    {
                        float s0 = run * i / seg, s1 = run * (i + 1) / seg;
                        // Le remplissage reste juste sous la surface de la rampe (au point le plus bas du segment)
                        float topY = lo.y + (hi.y - lo.y) * (s0 / run) - 0.12f;
                        if (topY - lo.y < 0.15f) continue;
                        Vector3 mid = lo + dirFlat * ((s0 + s1) / 2f);
                        float len = s1 - s0 + 0.02f;
                        var size = alongX ? new Vector3(len, topY - lo.y, width * 0.96f) : new Vector3(width * 0.96f, topY - lo.y, len);
                        Box(new Vector3(mid.x, (lo.y + topY) / 2f, mid.z), size, m, "Dessous de rampe", false);
                    }
                }
            }

            const float th = 0.4f;
            Vector3 d = to - from;
            var rot = Quaternion.LookRotation(d.normalized, Vector3.up);
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(root, false);
            go.transform.rotation = rot;
            go.transform.position = (from + to) / 2f - rot * Vector3.up * (th / 2f);
            go.transform.localScale = new Vector3(width, th, d.magnitude);
            go.GetComponent<Renderer>().sharedMaterial = kit.Get(m);
            Vector3 c = (from + to) / 2f;
            float sx = Mathf.Abs(d.x) + width, sz = Mathf.Abs(d.z) + width;
            occupied.Add(new Rect(c.x - sx / 2f, c.z - sz / 2f, sx, sz));
        }

        /// <summary>Mur entre a et b (au sol) avec des ouvertures : à glisser (1,15 m) ou portes (2,7 m).</summary>
        public void Wall(Vector3 a, Vector3 b, float height, float thick, MapMat m, params (float t, float width, Gap kind)[] openings)
        {
            Vector3 d = b - a;
            d.y = 0f;
            float len = d.magnitude;
            Vector3 dir = d / len;
            bool alongX = Mathf.Abs(dir.x) > 0.5f;
            Vector3 Size(float l, float h) => alongX ? new Vector3(l, h, thick) : new Vector3(thick, h, l);
            Vector3 At(float s, float y) { var p = a + dir * s; p.y = y; return p; }

            var list = new List<(float t, float width, Gap kind)>(openings);
            list.Sort((x, y) => x.t.CompareTo(y.t));
            float cursor = 0f;
            foreach (var o in list)
            {
                float s0 = Mathf.Clamp(o.t * len - o.width / 2f, 0f, len);
                float s1 = Mathf.Clamp(o.t * len + o.width / 2f, 0f, len);
                if (s0 > cursor + 0.01f) Box(At((cursor + s0) / 2f, height / 2f), Size(s0 - cursor, height), m, "Mur");
                float top = o.kind == Gap.Crawl ? CrawlTop : DoorTop;
                if (height > top + 0.05f)
                    Box(At((s0 + s1) / 2f, (top + height) / 2f), Size(s1 - s0, height - top), o.kind == Gap.Crawl ? MapMat.Accent : m,
                        o.kind == Gap.Crawl ? "Trou à glisser" : "Linteau", false);
                cursor = s1;
            }
            if (len > cursor + 0.01f) Box(At((cursor + len) / 2f, height / 2f), Size(len - cursor, height), m, "Mur");
        }

        /// <summary>Immeuble sur pilotis : on peut glisser dessous.</summary>
        public void Stilted(Vector3 center, float sx, float sz, float top, MapMat m)
        {
            float gap = CrawlTop;
            Box(new Vector3(center.x, (gap + top) / 2f, center.z), new Vector3(sx, top - gap, sz), m, "Immeuble sur pilotis");
            float ex = sx / 2f - 0.6f, ez = sz / 2f - 0.6f;
            foreach (var px in new[] { -ex, 0f, ex })
                foreach (var pz in new[] { -ez, 0f, ez })
                {
                    if (px == 0f && pz == 0f) continue;
                    if (px != 0f && pz != 0f || (sx > 10f && sz > 10f))
                        Box(new Vector3(center.x + px, gap / 2f, center.z + pz), new Vector3(0.7f, gap, 0.7f), MapMat.Concrete, "Pilier", false);
                }
        }

        /// <summary>Rampe le long d'une façade (face = direction vers l'extérieur), du sol jusqu'au toit.</summary>
        public void FaceRamp(Vector3 center, float halfSize, Vector3 outward, float height, float width, MapMat m, float angle = 30f, float baseY = 0f)
        {
            Vector3 tangent = new Vector3(outward.z, 0f, -outward.x);
            float run = (height - baseY) / Mathf.Tan(angle * Mathf.Deg2Rad);
            Vector3 face = new Vector3(center.x, 0f, center.z) + outward * (halfSize + width / 2f + 0.02f);
            Vector3 top = face + tangent * (halfSize - 0.2f);
            top.y = height;
            Vector3 bottom = top - tangent * run;
            bottom.y = baseY;
            Plank(bottom, top, width, m, "Rampe d'accès", true);
        }

        /// <summary>Barre horizontale à glisser dessous, avec deux poteaux.</summary>
        public void SlideBar(Vector3 a, Vector3 b, float groundY, MapMat m, float bottomAbove = 1.4f, float thickness = 0.4f)
        {
            bool alongX = Mathf.Abs(b.x - a.x) > Mathf.Abs(b.z - a.z);
            float len = alongX ? Mathf.Abs(b.x - a.x) : Mathf.Abs(b.z - a.z);
            Vector3 mid = (a + b) / 2f;
            float y0 = groundY + bottomAbove;
            mid.y = y0 + thickness / 2f;
            Box(mid, alongX ? new Vector3(len, thickness, thickness) : new Vector3(thickness, thickness, len), m, "Barre à glisser", false);
            foreach (var p in new[] { a, b })
                Box(new Vector3(p.x, groundY + (y0 + thickness - groundY) / 2f, p.z), new Vector3(0.3f, y0 + thickness - groundY, 0.3f), m, "Poteau", false);
        }

        public void SlabWithHole(Vector3 center, float sx, float sz, float topY, float th, Rect hole, MapMat m)
        {
            float x0 = center.x - sx / 2f, x1 = center.x + sx / 2f, z0 = center.z - sz / 2f, z1 = center.z + sz / 2f;
            float y0 = topY - th;
            if (hole.xMin > x0) MinMax(new Vector3(x0, y0, z0), new Vector3(hole.xMin, topY, z1), m, "Dalle");
            if (hole.xMax < x1) MinMax(new Vector3(hole.xMax, y0, z0), new Vector3(x1, topY, z1), m, "Dalle");
            if (hole.yMin > z0) MinMax(new Vector3(hole.xMin, y0, z0), new Vector3(hole.xMax, topY, hole.yMin), m, "Dalle");
            if (hole.yMax < z1) MinMax(new Vector3(hole.xMin, y0, hole.yMax), new Vector3(hole.xMax, topY, z1), m, "Dalle");
        }

        public bool Overlaps(Rect r, float margin)
        {
            foreach (var o in occupied)
            {
                var e = new Rect(o.x - margin, o.y - margin, o.width + margin * 2f, o.height + margin * 2f);
                if (e.Overlaps(r)) return true;
            }
            return false;
        }

        public void Spawn(float x, float z) => info.spawns.Add(new Vector3(x, 0.05f, z));

        public void SpawnRing(float radius, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float a = i / (float)count * Mathf.PI * 2f + 0.3f;
                info.spawns.Add(new Vector3(Mathf.Cos(a) * radius, 0.05f, Mathf.Sin(a) * radius));
            }
        }

        public void Finish() => StaticBatchingUtility.Combine(root.gameObject);
    }

    // ================================================================ 1. Arène

    static void Arena(Builder b)
    {
        const float half = 54f;
        b.Floor(half, MapMat.Floor);
        b.Borders(half, 9f, MapMat.Border);

        // Couloir à sauts muraux et murs pour courir
        b.Box(new Vector3(-21f, 3f, 16f), new Vector3(0.6f, 6f, 22f), MapMat.Wall, "Couloir");
        b.Box(new Vector3(-16.5f, 3f, 16f), new Vector3(0.6f, 6f, 22f), MapMat.Wall, "Couloir");
        b.Box(new Vector3(13f, 2.75f, -21f), new Vector3(20f, 5.5f, 0.6f), MapMat.Wall, "Mur course");
        b.Box(new Vector3(43f, 2.75f, 10f), new Vector3(0.6f, 5.5f, 20f), MapMat.Wall, "Mur course");

        // Toits reliés par une passerelle, avec deux rampes
        b.Box(new Vector3(30f, 2.4f, 34f), new Vector3(12f, 4.8f, 10f), MapMat.Tall, "Toit A");
        b.Box(new Vector3(30f, 4.6f, 20f), new Vector3(2.4f, 0.4f, 18f), MapMat.Plat, "Passerelle");
        b.Box(new Vector3(30f, 2.4f, 4f), new Vector3(10f, 4.8f, 10f), MapMat.Tall, "Toit B");
        b.Ramp(new Vector3(30f, 4.8f, -1f), 4.8f, 24f, 3.2f, MapMat.Ramp, 0f);
        b.Ramp(new Vector3(24f, 4.8f, 34f), 4.8f, 24f, 3.2f, MapMat.Ramp, 90f);

        // Halle : murs avec portes et trous à glisser, toit accessible par une rampe
        Vector3 h = new Vector3(-28f, 0f, -28f);
        const float hs = 8f, hh = 4.4f;
        b.Wall(h + new Vector3(-hs, 0f, -hs), h + new Vector3(hs, 0f, -hs), hh, 0.6f, MapMat.Mid, (0.3f, 2.4f, Gap.Door), (0.72f, 2.4f, Gap.Crawl));
        b.Wall(h + new Vector3(-hs, 0f, hs), h + new Vector3(hs, 0f, hs), hh, 0.6f, MapMat.Mid, (0.5f, 2.6f, Gap.Door));
        b.Wall(h + new Vector3(-hs, 0f, -hs), h + new Vector3(-hs, 0f, hs), hh, 0.6f, MapMat.Mid, (0.5f, 2.4f, Gap.Crawl));
        b.Wall(h + new Vector3(hs, 0f, -hs), h + new Vector3(hs, 0f, hs), hh, 0.6f, MapMat.Mid, (0.35f, 2.4f, Gap.Crawl), (0.75f, 2.6f, Gap.Door));
        b.Box(h + new Vector3(0f, hh + 0.2f, 0f), new Vector3(hs * 2f + 0.6f, 0.4f, hs * 2f + 0.6f), MapMat.Roof, "Toit de la halle", false);
        b.FaceRamp(h, hs + 0.3f, Vector3.right, hh + 0.4f, 3f, MapMat.Ramp);

        // Plateformes en escalier vers une tour
        for (int i = 0; i < 5; i++)
            b.Box(new Vector3(-10f - i * 4.5f, 1.2f + i * 1.3f, 40f), new Vector3(2.8f, 0.4f, 2.8f), MapMat.Plat, "Plateforme");
        b.Box(new Vector3(-35f, 3.3f, 40f), new Vector3(7f, 6.6f, 7f), MapMat.Tall, "Tour"); // au niveau de la dernière plateforme
        b.Ramp(new Vector3(-35f, 6.6f, 36.5f), 6.6f, 27f, 2.6f, MapMat.Ramp, 0f); // et une rampe côté sud

        // Murs à glisser éparpillés
        foreach (var w in new[] { (new Vector3(-6f, 0f, -16f), true), (new Vector3(16f, 0f, 12f), false), (new Vector3(-40f, 0f, 6f), false), (new Vector3(6f, 0f, -40f), true), (new Vector3(40f, 0f, -36f), true) })
        {
            Vector3 c = w.Item1;
            Vector3 off = w.Item2 ? new Vector3(5f, 0f, 0f) : new Vector3(0f, 0f, 5f);
            b.Wall(c - off, c + off, 3.2f, 0.6f, MapMat.Wall, (0.5f, 2.6f, Gap.Crawl));
        }

        ArenaGameplay(b);

        var rnd = new System.Random(1234);
        float R(float a, float c) => a + (float)rnd.NextDouble() * (c - a);
        int placed = 0;
        for (int attempt = 0; attempt < 900 && placed < 48; attempt++)
        {
            float roll = (float)rnd.NextDouble();
            Vector3 size;
            MapMat m;
            if (roll < 0.4f) { size = new Vector3(R(1.5f, 3f), R(0.8f, 1.0f), R(1.5f, 3f)); m = MapMat.Low; }
            else if (roll < 0.72f) { size = new Vector3(R(2f, 5f), R(1.7f, 2.4f), R(2f, 5f)); m = MapMat.Mid; }
            else if (roll < 0.88f) { size = new Vector3(R(3f, 6f), R(3.2f, 4.6f), R(3f, 6f)); m = MapMat.Tall; }
            else
            {
                float len = R(8f, 12f);
                size = rnd.Next(2) == 0 ? new Vector3(len, R(4f, 5f), 0.6f) : new Vector3(0.6f, R(4f, 5f), len);
                m = MapMat.Wall;
            }
            Vector3 c = new Vector3(R(-half + 3f, half - 3f), size.y / 2f, R(-half + 3f, half - 3f));
            if (new Vector2(c.x, c.z).magnitude < 12f) continue;
            var rect = new Rect(c.x - size.x / 2f, c.z - size.z / 2f, size.x, size.z);
            if (b.Overlaps(rect, 3.2f)) continue;
            b.Box(c, size, m);
            placed++;
        }

        b.SlideBar(new Vector3(-5f, 0f, 16f), new Vector3(5f, 0f, 16f), 0f, MapMat.Accent);
        b.SlideBar(new Vector3(-5f, 0f, -16f), new Vector3(5f, 0f, -16f), 0f, MapMat.Accent);
        b.SpawnRing(7f, 14);
    }

    // ================================================================ 2. Toits de la ville

    static void Rooftops(Builder b)
    {
        const float half = 64f;
        const float spacing = 21f;
        const float size = 14f;
        b.Floor(half, MapMat.Asphalt);
        b.Borders(half, 16f, MapMat.Concrete);
        var rnd = new System.Random(42);

        var heights = new Dictionary<Vector2Int, float>();
        for (int i = -2; i <= 2; i++)
        {
            for (int j = -2; j <= 2; j++)
            {
                if (i == 0 && j == 0) continue; // place centrale
                bool inner = Mathf.Abs(i) <= 1 && Mathf.Abs(j) <= 1;
                int level = inner ? 1 : (((i * 3 + j * 5) & 1) == 0 ? 2 : 3);
                float h = 3.2f + 1.6f * level;
                heights[new Vector2Int(i, j)] = h;
                Vector3 c = new Vector3(i * spacing, 0f, j * spacing);
                MapMat mat = level == 1 ? MapMat.Roof : (level == 2 ? MapMat.Tall : MapMat.Concrete);

                if (rnd.Next(10) < 4) b.Stilted(c, size, size, h, mat);
                else b.Box(new Vector3(c.x, h / 2f, c.z), new Vector3(size, h, size), mat, "Immeuble");

                // Rampe le long de la façade tournée vers le centre : chaque toit est accessible depuis la rue
                Vector3 outward = Mathf.Abs(i) >= Mathf.Abs(j) ? new Vector3(-Mathf.Sign(i), 0f, 0f) : new Vector3(0f, 0f, -Mathf.Sign(j));
                b.FaceRamp(c, size / 2f, outward, h, 2.6f, MapMat.Ramp, 30f);

                // Détails sur le toit
                double roll = rnd.NextDouble();
                if (roll < 0.35)
                    b.Box(new Vector3(c.x + (float)(rnd.NextDouble() * 6 - 3), h + 0.45f, c.z + (float)(rnd.NextDouble() * 6 - 3)), new Vector3(1.6f, 0.9f, 1.6f), MapMat.Metal, "Climatiseur", false);
                else if (roll < 0.7)
                {
                    float e = size / 2f - 0.4f;
                    bool alongX = rnd.Next(2) == 0;
                    b.SlideBar(alongX ? new Vector3(c.x - e, 0f, c.z + 2f) : new Vector3(c.x + 2f, 0f, c.z - e),
                               alongX ? new Vector3(c.x + e, 0f, c.z + 2f) : new Vector3(c.x + 2f, 0f, c.z + e), h, MapMat.Accent);
                }
                else
                    b.Box(new Vector3(c.x - size / 4f, h + 1.1f, c.z - size / 4f), new Vector3(1.8f, 2.2f, 1.8f), MapMat.Wood, "Réservoir", false);
            }
        }

        // Planches entre les toits voisins (une rue sur deux) et panneaux pour courir sur les autres
        foreach (var kv in heights)
        {
            var p = kv.Key;
            foreach (var d in new[] { Vector2Int.right, Vector2Int.up })
            {
                var q = p + d;
                if (!heights.TryGetValue(q, out float hq)) continue;
                float hp = kv.Value;
                bool plank = ((p.x * 7 + p.y * 3 + d.x) & 1) == 0;
                Vector3 cp = new Vector3(p.x * spacing, 0f, p.y * spacing);
                Vector3 cq = new Vector3(q.x * spacing, 0f, q.y * spacing);
                Vector3 dir = new Vector3(d.x, 0f, d.y);
                Vector3 side = new Vector3(-d.y, 0f, d.x) * 3f;
                if (plank)
                {
                    Vector3 from = cp + dir * (size / 2f - 0.3f) + side; from.y = hp;
                    Vector3 to = cq - dir * (size / 2f - 0.3f) + side; to.y = hq;
                    b.Plank(from, to, 2.4f, MapMat.Wood);
                }
                else
                {
                    Vector3 mid = (cp + cq) / 2f - side;
                    float top = Mathf.Max(hp, hq);
                    var s = d.x != 0 ? new Vector3(spacing - size + 6f, 5f, 0.4f) : new Vector3(0.4f, 5f, spacing - size + 6f);
                    b.Box(new Vector3(mid.x, top + 1.2f, mid.z), s, MapMat.Wall, "Panneau", false);
                }
            }
        }

        RooftopsGameplay(b, heights, spacing, size);

        // Place centrale
        b.Box(new Vector3(0f, 0.45f, 0f), new Vector3(3f, 0.9f, 3f), MapMat.Concrete, "Fontaine");
        b.Box(new Vector3(0f, 1.3f, 0f), new Vector3(0.8f, 0.8f, 0.8f), MapMat.Accent, "Fontaine");
        b.SpawnRing(6f, 12);
        b.Spawn(0f, 9f);
        b.Spawn(0f, -9f);
    }

    // ================================================================ 3. Labyrinthe

    static void Maze(Builder b)
    {
        const float half = 48f;
        const int n = 8;
        const float cell = 12f;
        const float wallH = 5f; // assez bas pour être escaladé (saut face au mur + rebord)
        const float thick = 1.2f; // assez épais pour courir dessus
        b.Floor(half, MapMat.Floor);
        b.Borders(half, 7f, MapMat.Border);

        var rnd = new System.Random(77);
        bool[,] wallE = new bool[n, n], wallN = new bool[n, n];
        for (int x = 0; x < n; x++) for (int z = 0; z < n; z++) { wallE[x, z] = true; wallN[x, z] = true; }

        var visited = new bool[n, n];
        var stack = new Stack<Vector2Int>();
        stack.Push(Vector2Int.zero);
        visited[0, 0] = true;
        var dirs = new[] { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };
        while (stack.Count > 0)
        {
            var cur = stack.Peek();
            var options = new List<Vector2Int>();
            foreach (var d in dirs)
            {
                var nb = cur + d;
                if (nb.x >= 0 && nb.x < n && nb.y >= 0 && nb.y < n && !visited[nb.x, nb.y]) options.Add(d);
            }
            if (options.Count == 0) { stack.Pop(); continue; }
            var dd = options[rnd.Next(options.Count)];
            var next = cur + dd;
            if (dd == Vector2Int.right) wallE[cur.x, cur.y] = false;
            else if (dd == Vector2Int.left) wallE[next.x, next.y] = false;
            else if (dd == Vector2Int.up) wallN[cur.x, cur.y] = false;
            else wallN[next.x, next.y] = false;
            visited[next.x, next.y] = true;
            stack.Push(next);
        }
        for (int k = 0; k < 14; k++)
        {
            int x = rnd.Next(n - 1), z = rnd.Next(n - 1);
            if (rnd.Next(2) == 0) wallE[x, z] = false; else wallN[x, z] = false;
        }
        // Place centrale (4 cases) : ouverte à l'est et à l'ouest, murs au nord et au sud (pour les rampes)
        wallE[3, 3] = wallE[3, 4] = wallN[3, 3] = wallN[4, 3] = false;
        wallE[2, 3] = wallE[2, 4] = wallE[4, 3] = wallE[4, 4] = false;
        wallN[3, 4] = wallN[4, 4] = wallN[3, 2] = wallN[4, 2] = true;

        float origin = -half;
        int railCount = 0;
        void MazeWall(Vector3 a, Vector3 c, bool plaza)
        {
            double roll = plaza ? 1.0 : rnd.NextDouble();
            if (roll < 0.3) b.Wall(a, c, wallH, thick, MapMat.Wall, (0.5f, 2.6f, Gap.Crawl));
            else if (roll < 0.5) b.Wall(a, c, wallH, thick, MapMat.Wall, (0.5f, 2.6f, Gap.Door));
            else if (roll < 0.6) { b.Wall(a, c, 1.6f, thick, MapMat.Low); return; }
            else b.Wall(a, c, wallH, thick, MapMat.Wall);
            // Une barre de grind sur le dessus de certains murs hauts
            if (!plaza && railCount < 12 && rnd.NextDouble() < 0.35)
            {
                railCount++;
                Vector3 d = (c - a).normalized;
                b.Rail(a + d * 1.6f + Vector3.up * (wallH + 0.3f), c - d * 1.6f + Vector3.up * (wallH + 0.3f), false);
            }
        }
        float ext = thick / 2f;
        for (int x = 0; x < n; x++)
        {
            for (int z = 0; z < n; z++)
            {
                bool plazaEdge = (x == 3 || x == 4) && (z == 2 || z == 4);
                if (x < n - 1 && wallE[x, z])
                {
                    float wx = origin + (x + 1) * cell;
                    // Deux murs alignés ne se chevauchent pas (sinon leurs dessus scintillent)
                    float zs = z > 0 && wallE[x, z - 1] ? ext : -ext;
                    MazeWall(new Vector3(wx, 0f, origin + z * cell + zs), new Vector3(wx, 0f, origin + (z + 1) * cell + ext), false);
                }
                if (z < n - 1 && wallN[x, z])
                {
                    float wz = origin + (z + 1) * cell;
                    float xs = x > 0 && wallN[x - 1, z] ? ext : -ext;
                    MazeWall(new Vector3(origin + x * cell + xs, 0f, wz), new Vector3(origin + (x + 1) * cell + ext, 0f, wz), plazaEdge);
                }
            }
        }

        // Rampes de la place vers le dessus des murs : on peut ensuite courir sur tout le labyrinthe
        float north = origin + 5 * cell, south = origin + 3 * cell;
        b.Plank(new Vector3(-0.5f, 0f, north - thick / 2f - 1.4f), new Vector3(10.5f, wallH, north - thick / 2f - 1.4f), 2.6f, MapMat.Ramp, "Rampe vers les murs", true);
        b.Plank(new Vector3(0.5f, 0f, south + thick / 2f + 1.4f), new Vector3(-10.5f, wallH, south + thick / 2f + 1.4f), 2.6f, MapMat.Ramp, "Rampe vers les murs", true);

        // Accélérations vers les rampes de la place, tremplins vers le haut des murs dans les coins
        b.BoostPad(new Vector3(-3.5f, 0f, north - thick / 2f - 1.4f), 90f);
        b.BoostPad(new Vector3(3.5f, 0f, south + thick / 2f + 1.4f), -90f);
        foreach (var cellPos in new[] { new Vector2Int(1, 1), new Vector2Int(6, 1), new Vector2Int(1, 6), new Vector2Int(6, 6) })
        {
            Vector3 cc = new Vector3(origin + (cellPos.x + 0.5f) * cell, 0f, origin + (cellPos.y + 0.5f) * cell);
            if (wallE[cellPos.x, cellPos.y]) b.JumpPad(cc + new Vector3(cell / 2f - 2.6f, 0f, 0f), wallH, 90f, 2f);
            else if (wallN[cellPos.x, cellPos.y]) b.JumpPad(cc + new Vector3(0f, 0f, cell / 2f - 2.6f), wallH, 0f, 2f);
        }

        // Tour centrale, par sauts muraux dans le puits au sud, ou par le haut des murs
        b.Box(new Vector3(0f, 4f, 2f), new Vector3(3.2f, 8f, 3.2f), MapMat.Tall, "Tour");
        b.Box(new Vector3(-2.1f, 5f, -2.5f), new Vector3(0.6f, 10f, 6f), MapMat.Wall, "Puits");
        b.Box(new Vector3(2.1f, 5f, -2.5f), new Vector3(0.6f, 10f, 6f), MapMat.Wall, "Puits");
        b.Box(new Vector3(-7f, 0.45f, 6f), new Vector3(1.6f, 0.9f, 1.6f), MapMat.Low, "Caisse");
        b.Box(new Vector3(7f, 0.9f, -6f), new Vector3(2f, 1.8f, 2f), MapMat.Mid, "Caisse");

        int[,] spawnCells = { { 3, 3 }, { 4, 4 }, { 3, 4 }, { 4, 3 }, { 1, 1 }, { 6, 1 }, { 1, 6 }, { 6, 6 }, { 3, 0 }, { 4, 7 }, { 0, 3 }, { 7, 4 }, { 2, 5 }, { 5, 2 } };
        for (int i = 0; i < spawnCells.GetLength(0); i++)
        {
            float sx = origin + (spawnCells[i, 0] + 0.5f) * cell + (i < 4 ? (i % 2 == 0 ? -3f : 3f) : 0f);
            float sz = origin + (spawnCells[i, 1] + 0.5f) * cell;
            b.Spawn(sx, sz);
        }
    }

    // ================================================================ 4. Chantier

    static void Construction(Builder b)
    {
        const float half = 56f;
        b.Floor(half, MapMat.Concrete);
        b.Borders(half, 10f, MapMat.Metal);

        const float l1 = 3.2f, l2 = 6.4f, slab = 0.4f, size = 16f, tc = 26f;
        foreach (var sx in new[] { -1f, 1f })
        {
            foreach (var sz in new[] { -1f, 1f })
            {
                Vector3 t = new Vector3(tc * sx, 0f, tc * sz);
                float e = size / 2f;
                foreach (var px in new[] { -e + 0.3f, e - 0.3f })
                    foreach (var pz in new[] { -e + 0.3f, e - 0.3f })
                        b.Box(new Vector3(t.x + px, l2 / 2f, t.z + pz), new Vector3(0.6f, l2, 0.6f), MapMat.Metal, "Pilier", false);

                // Rez-de-chaussée : palissades avec portes et trous à glisser
                float wallTop = l1 - slab;
                b.Wall(t + new Vector3(-e, 0f, -e), t + new Vector3(e, 0f, -e), wallTop, 0.4f, MapMat.Wood, (0.3f, 2.6f, Gap.Door), (0.75f, 2.4f, Gap.Crawl));
                b.Wall(t + new Vector3(-e, 0f, e), t + new Vector3(e, 0f, e), wallTop, 0.4f, MapMat.Wood, (0.5f, 2.4f, Gap.Crawl));
                b.Wall(t + new Vector3(-e, 0f, -e), t + new Vector3(-e, 0f, e), wallTop, 0.4f, MapMat.Wood, (0.6f, 2.6f, Gap.Door));
                b.Wall(t + new Vector3(e, 0f, -e), t + new Vector3(e, 0f, e), wallTop, 0.4f, MapMat.Wood, (0.4f, 2.4f, Gap.Crawl));

                // Étage 1 plein ; étage 2 troué au-dessus de la rampe intérieure
                b.Box(new Vector3(t.x, l1 - slab / 2f, t.z), new Vector3(size, slab, size), MapMat.Wood, "Plancher");
                float rampX = t.x - sx * 4.5f;
                float rampRun = (l2 - l1) / Mathf.Tan(25f * Mathf.Deg2Rad);
                b.SlabWithHole(t, size, size, l2, slab, new Rect(rampX - 1.8f, t.z - 3.5f, 3.6f, rampRun + 1f), MapMat.Wood); // le trou s'arrête au sommet de la rampe
                b.Plank(new Vector3(rampX, l1, t.z - 3.5f + rampRun), new Vector3(rampX, l2, t.z - 3.5f), 2.6f, MapMat.Ramp, "Rampe intérieure", true);

                // Accès depuis le sol : rampe extérieure côté centre
                b.FaceRamp(t, e, new Vector3(-sx, 0f, 0f), l1, 2.8f, MapMat.Ramp, 25f);

                b.SlideBar(new Vector3(t.x - 1.2f * sx, 0f, t.z + sz * 3f), new Vector3(t.x + (e - 0.6f) * sx, 0f, t.z + sz * 3f), l1, MapMat.Accent); // à l'écart de la rampe intérieure
                b.Box(new Vector3(t.x + 3f * sx, l2 + 0.45f, t.z + 3f * sz), new Vector3(1.4f, 0.9f, 1.4f), MapMat.Low, "Caisse", false);
            }
        }

        // Passerelles à l'étage 2
        const float pw = 2.4f;
        float inner = tc - size / 2f;
        float y0 = l2 - slab;
        b.MinMax(new Vector3(-inner, y0, tc - pw / 2f), new Vector3(-4.5f, l2, tc + pw / 2f), MapMat.Plat, "Passerelle");
        b.MinMax(new Vector3(4.5f, y0, tc - pw / 2f), new Vector3(inner, l2, tc + pw / 2f), MapMat.Plat, "Passerelle");
        b.Box(new Vector3(0f, l2 + 1.6f, tc + 1.8f), new Vector3(14f, 4.5f, 0.4f), MapMat.Wall, "Panneau", false);
        b.MinMax(new Vector3(-inner, y0, -tc - pw / 2f), new Vector3(inner, l2, -tc + pw / 2f), MapMat.Plat, "Passerelle");
        b.SlideBar(new Vector3(-7f, 0f, -tc - pw / 2f), new Vector3(-7f, 0f, -tc + pw / 2f), l2, MapMat.Accent);
        b.SlideBar(new Vector3(7f, 0f, -tc - pw / 2f), new Vector3(7f, 0f, -tc + pw / 2f), l2, MapMat.Accent);
        foreach (var seg in new[] { new Vector2(-inner, -8f), new Vector2(-4.5f, 4.5f), new Vector2(8f, inner) })
            b.MinMax(new Vector3(tc - pw / 2f, y0, seg.x), new Vector3(tc + pw / 2f, l2, seg.y), MapMat.Plat, "Passerelle");
        b.MinMax(new Vector3(-tc - pw / 2f, y0, -inner), new Vector3(-tc + pw / 2f, l2, inner), MapMat.Plat, "Passerelle");
        b.Box(new Vector3(-tc, l2 + 0.45f, -5f), new Vector3(pw, 0.9f, 1.2f), MapMat.Low, "Caisse", false);
        b.Box(new Vector3(-tc, l2 + 0.45f, 6f), new Vector3(pw, 0.9f, 1.2f), MapMat.Low, "Caisse", false);

        // Grue centrale en colimaçon, et longue pente jusqu'à la passerelle sud
        b.Box(new Vector3(0f, 7f, 0f), new Vector3(1.2f, 14f, 1.2f), MapMat.Metal, "Mât");
        for (int k = 1; k <= 7; k++)
        {
            float a = k * 55f * Mathf.Deg2Rad;
            float top = 1.6f * k;
            b.Box(new Vector3(Mathf.Cos(a) * 3.1f, top / 2f, Mathf.Sin(a) * 3.1f), new Vector3(2.6f, top, 2.6f), k % 2 == 0 ? MapMat.Plat : MapMat.Mid, "Colimaçon");
        }
        float a7 = 7 * 55f * Mathf.Deg2Rad;
        Vector3 craneTop = new Vector3(Mathf.Cos(a7) * 3.1f, 11.2f, Mathf.Sin(a7) * 3.1f);
        b.Plank(new Vector3(craneTop.x, 11.2f, craneTop.z - 1.2f), new Vector3(craneTop.x, l2, -tc + pw / 2f - 0.1f), 2.4f, MapMat.Wood, "Grande pente");

        // Au sol : conteneurs avec rampes, tunnels à glisser
        var containers = new[]
        {
            new Vector3(-12f, 0f, 12f), new Vector3(12f, 0f, -12f), new Vector3(-40f, 0f, 2f), new Vector3(40f, 0f, -2f),
            new Vector3(2f, 0f, 42f), new Vector3(-2f, 0f, -42f),
        };
        for (int i = 0; i < containers.Length; i++)
        {
            var c = containers[i];
            bool alongX = i % 2 == 0;
            b.Box(new Vector3(c.x, 1.1f, c.z), alongX ? new Vector3(6f, 2.2f, 2.4f) : new Vector3(2.4f, 2.2f, 6f), i % 3 == 0 ? MapMat.Accent : MapMat.Metal, "Conteneur");
            if (i < 2) b.Ramp(alongX ? new Vector3(c.x - 3f, 2.2f, c.z) : new Vector3(c.x, 2.2f, c.z - 3f), 2.2f, 22f, 2.4f, MapMat.Wood, alongX ? 90f : 0f);
        }
        foreach (var c in new[] { new Vector3(-16f, 0f, -2f), new Vector3(16f, 0f, 2f), new Vector3(0f, 0f, -16f), new Vector3(0f, 0f, 16f) })
        {
            b.Box(new Vector3(c.x - 1.6f, 1.1f, c.z), new Vector3(0.6f, 2.2f, 4f), MapMat.Concrete, "Tunnel");
            b.Box(new Vector3(c.x + 1.6f, 1.1f, c.z), new Vector3(0.6f, 2.2f, 4f), MapMat.Concrete, "Tunnel");
            b.Box(new Vector3(c.x, 1.9f, c.z), new Vector3(2.6f, 1f, 4f), MapMat.Concrete, "Tunnel");
        }

        ConstructionGameplay(b, tc, size, l1, l2);
        b.SpawnRing(10f, 14);
    }
}
