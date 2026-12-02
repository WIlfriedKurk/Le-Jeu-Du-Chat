using UnityEngine;

/// <summary>
/// Mécaniques de carte : barres de grind, plaques d'accélération et tremplins,
/// ajoutées sur toutes les cartes, plus le troisième parcours (vitesse).
/// </summary>
public static partial class MapLibrary
{
    /// <summary>Gravité de chute du joueur (gravité × multiplicateur de chute) : sert à régler les tremplins.</summary>
    const float FallGravity = 28f * 1.35f;

    partial class Builder
    {
        /// <summary>Barre de grind de a à b (hauteur du dessus de la barre). posts : poteaux jusqu'au sol groundY.</summary>
        public void Rail(Vector3 a, Vector3 b, bool posts = true, float groundY = 0f)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.5f) return;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Barre de grind";
            go.transform.SetParent(root, false);
            go.transform.rotation = Quaternion.LookRotation(d / len, Vector3.up);
            go.transform.position = (a + b) / 2f - Vector3.up * 0.08f;
            go.transform.localScale = new Vector3(0.16f, 0.16f, len);
            go.GetComponent<Renderer>().sharedMaterial = kit.Get(MapMat.Rail);
            Object.Destroy(go.GetComponent<Collider>()); // on glisse dessus par le grind, on ne bute pas dedans
            info.rails.Add(new MapRail { a = a, b = b });
            occupied.Add(new Rect(Mathf.Min(a.x, b.x) - 0.6f, Mathf.Min(a.z, b.z) - 0.6f, Mathf.Abs(d.x) + 1.2f, Mathf.Abs(d.z) + 1.2f));

            if (!posts) return;
            int n = Mathf.Max(2, Mathf.CeilToInt(len / 6f) + 1);
            for (int i = 0; i < n; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / (float)(n - 1));
                float h = p.y - 0.2f - groundY;
                if (h > 0.25f) Box(new Vector3(p.x, groundY + h / 2f, p.z), new Vector3(0.12f, h, 0.12f), MapMat.Rail, "Poteau de barre", false);
            }
        }

        /// <summary>Plaque d'accélération posée au sol en g, qui pousse dans la direction yaw.</summary>
        public void BoostPad(Vector3 g, float yaw, float speed = 20f)
        {
            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            bool alongZ = Mathf.Abs(dir.z) > 0.5f;
            Box(g + Vector3.up * 0.04f, new Vector3(2.6f, 0.08f, 2.6f), MapMat.Boost, "Plaque d'accélération", false);
            for (int k = 0; k < 2; k++)
            {
                Vector3 at = g + Vector3.up * 0.1f + dir * (-0.5f + k * 0.9f);
                Box(at, alongZ ? new Vector3(1.6f, 0.04f, 0.3f) : new Vector3(0.3f, 0.04f, 1.6f), MapMat.Finish, "Flèche", false);
            }
            info.pads.Add(new MapPad { zone = new Bounds(g + Vector3.up * 0.6f, new Vector3(2.6f, 1.4f, 2.6f)), dir = dir, speed = speed });
            occupied.Add(new Rect(g.x - 1.5f, g.z - 1.5f, 3f, 3f));
        }

        /// <summary>Tremplin posé au sol en g : envoie à "height" mètres plus haut, avec une poussée dans la direction yaw.</summary>
        public void JumpPad(Vector3 g, float height, float yaw = 0f, float push = 0f, float carry = 0f)
        {
            Box(g + Vector3.up * 0.06f, new Vector3(3f, 0.12f, 3f), MapMat.JumpPad, "Tremplin", false);
            Box(g + Vector3.up * 0.14f, new Vector3(1.2f, 0.06f, 1.2f), MapMat.Rail, "Tremplin", false);
            float launch = Mathf.Sqrt(2f * FallGravity * (height + 1.2f));
            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            info.pads.Add(new MapPad { zone = new Bounds(g + Vector3.up * 0.6f, new Vector3(3f, 1.4f, 3f)), dir = dir, speed = push, launch = launch, carry = carry });
            occupied.Add(new Rect(g.x - 1.5f, g.z - 1.5f, 3f, 3f));
        }
    }

    // ================================================================ Ajouts sur les cartes de chat

    /// <summary>Arène : barres, plaques et tremplins (posés avant les blocs au hasard, qui les évitent).</summary>
    static void ArenaGameplay(Builder b)
    {
        // Barre qui descend du Toit A jusqu'au sol, et une barre sur le haut du mur de course
        b.Rail(new Vector3(25f, 5.25f, 37.8f), new Vector3(6f, 1.1f, 37.8f));
        b.Rail(new Vector3(3.6f, 5.65f, -21f), new Vector3(22.4f, 5.65f, -21f), false);
        // Deux longues barres basses autour du centre
        b.Rail(new Vector3(-13f, 1.1f, -9f), new Vector3(13f, 1.1f, -9f));
        b.Rail(new Vector3(-13f, 1.1f, 9f), new Vector3(13f, 1.1f, 9f));
        // Accélérations vers les barres à glisser, et vers la rampe du Toit B
        b.BoostPad(new Vector3(0f, 0f, -12.5f), 180f);
        b.BoostPad(new Vector3(0f, 0f, 12.5f), 0f);
        b.BoostPad(new Vector3(30f, 0f, -15.5f), 0f);
        // Tremplins : sur la tour et sur le toit de la halle
        b.JumpPad(new Vector3(-35f, 0f, 46.5f), 6.6f, 180f, 4f);
        b.JumpPad(new Vector3(-28f, 0f, -16.8f), 4.8f, 180f, 3.5f);
        b.JumpPad(new Vector3(46f, 0f, 22.5f), 5.5f, 180f, 2.2f);
    }

    /// <summary>Toits : barres de grind entre les toits (rues sans planche), tremplins vers les plus hauts immeubles.</summary>
    static void RooftopsGameplay(Builder b, System.Collections.Generic.Dictionary<Vector2Int, float> heights, float spacing, float size)
    {
        float e = size / 2f;
        foreach (var kv in heights)
        {
            var p = kv.Key;
            foreach (var d in new[] { Vector2Int.right, Vector2Int.up })
            {
                var q = p + d;
                if (!heights.TryGetValue(q, out float hq)) continue;
                bool plank = ((p.x * 7 + p.y * 3 + d.x) & 1) == 0;
                if (plank) continue;
                Vector3 dir = new Vector3(d.x, 0f, d.y);
                Vector3 side = new Vector3(-d.y, 0f, d.x) * 5.6f;
                Vector3 cp = new Vector3(p.x * spacing, 0f, p.y * spacing), cq = new Vector3(q.x * spacing, 0f, q.y * spacing);
                Vector3 from = cp + dir * (e - 2.5f) + side; from.y = kv.Value + 0.45f;
                Vector3 to = cq - dir * (e - 2.5f) + side; to.y = hq + 0.45f;
                b.Rail(from, to, false);
            }

            // Tremplin au pied des immeubles les plus hauts (8 m), sur une façade côté rue
            if (kv.Value >= 7.9f)
            {
                Vector3 c = new Vector3(p.x * spacing, 0f, p.y * spacing);
                Vector3 toCenter = Mathf.Abs(p.x) >= Mathf.Abs(p.y) ? new Vector3(-Mathf.Sign(p.x), 0f, 0f) : new Vector3(0f, 0f, -Mathf.Sign(p.y));
                Vector3 tangent = new Vector3(toCenter.z, 0f, -toCenter.x);
                Vector3 pad = c + tangent * (e + 1.8f);
                if (Mathf.Abs(pad.x) < 62f && Mathf.Abs(pad.z) < 62f)
                    b.JumpPad(pad, kv.Value, Mathf.Atan2(-tangent.x, -tangent.z) * Mathf.Rad2Deg, 4f);
            }
        }
        // Accélérations dans les rues autour de la place
        b.BoostPad(new Vector3(12f, 0f, 0f), 90f);
        b.BoostPad(new Vector3(-12f, 0f, 0f), -90f);
        b.BoostPad(new Vector3(0f, 0f, 12f), 0f);
        b.BoostPad(new Vector3(0f, 0f, -12f), 180f);
    }

    /// <summary>Chantier : barres qui descendent des tours, accélérations sur la passerelle, tremplins vers l'étage 2.</summary>
    static void ConstructionGameplay(Builder b, float tc, float size, float l1, float l2)
    {
        float e = size / 2f;
        foreach (var sx in new[] { -1f, 1f })
            foreach (var sz in new[] { -1f, 1f })
            {
                Vector3 t = new Vector3(tc * sx, 0f, tc * sz);
                b.Rail(new Vector3(t.x + sx * (e - 1.2f), l1 + 0.45f, t.z), new Vector3(t.x + sx * (e + 14f), 1.1f, t.z));
                b.JumpPad(new Vector3(t.x + sx * (e + 2f), 0f, t.z + sz * 4.5f), l2, sx > 0 ? -90f : 90f, 4.5f);
            }
        b.BoostPad(new Vector3(-12f, l2, -tc), 90f);
        b.BoostPad(new Vector3(12f, l2, -tc), -90f);
        // Barres basses entre les conteneurs du milieu
        b.Rail(new Vector3(-8f, 1.1f, 20f), new Vector3(8f, 1.1f, 20f));
        b.Rail(new Vector3(-8f, 1.1f, -20f), new Vector3(8f, 1.1f, -20f));
    }

    /// <summary>Gare : on grinde sur les rails des voies et les rambardes de la passerelle, tremplins vers les marquises.</summary>
    static void StationGameplay(Builder b, float half, float[] tracks, float[] quays)
    {
        foreach (float tz in tracks)
            foreach (float off in new[] { -0.75f, 0.75f })
                b.info.rails.Add(new MapRail { a = new Vector3(-half, 0.12f, tz + off), b = new Vector3(half, 0.12f, tz + off) });
        b.Rail(new Vector3(16.7f, 7.85f, -40f), new Vector3(16.7f, 7.85f, 40f), true, 7f);
        b.Rail(new Vector3(19.3f, 7.85f, -40f), new Vector3(19.3f, 7.85f, 40f), true, 7f);
        for (int q = 0; q < quays.Length; q++)
        {
            bool west = q % 2 == 0; // côté de la rampe : le tremplin est à l'autre bout
            float x = west ? 33.5f : -33.5f;
            b.JumpPad(new Vector3(x, 1f, quays[q]), 4.5f, west ? -90f : 90f, 5f);
        }
        foreach (float tz in new[] { -16f, 0f, 16f })
            b.BoostPad(new Vector3(39f, 0f, tz + 3f), -90f);
    }

    // ================================================================ 8. Parcours : les Rails (vitesse)

    static void CourseRails(Builder b)
    {
        const float half = 96f;
        const float oz = -84f;
        b.Floor(half, MapMat.Void);
        b.info.parkour = true;
        b.info.killY = 2f;
        void P(float x0, float x1, float z0, float z1, float top, MapMat m, string name = "Plateforme") => b.Solid(x0, x1, z0 + oz, z1 + oz, top, m, name);
        Vector3 At(float x, float y, float z) => new Vector3(x, y, z + oz);

        // 1. Départ, et une plaque d'accélération pour franchir 12 m de vide
        P(-6f, 6f, -10f, 4f, 8f, MapMat.Concrete, "Départ");
        b.StartGrid(0f, -5f + oz, 8f, 0f);
        b.BoostPad(At(0f, 8f, 0.5f), 0f, 21f);
        P(-3f, 3f, 16f, 26f, 7f, MapMat.Plat);
        b.Checkpoint(At(0f, 7f, 19.5f), 0f, 6f);

        // 2. Grind au-dessus du vide (26 m en descente) jusqu'à la plateforme suivante
        b.Rail(At(0f, 8.1f, 23.5f), At(0f, 6.6f, 50f), false);
        P(-3f, 3f, 52f, 61f, 5.5f, MapMat.Concrete);
        b.Checkpoint(At(0f, 5.5f, 54.5f), 0f, 6f);

        // 3. Tremplin vers une plateforme 6,5 m plus haut
        b.JumpPad(At(0f, 5.5f, 57.5f), 6.5f);
        P(-3f, 3f, 65f, 74f, 12f, MapMat.Tall, "Plateforme haute");
        b.Checkpoint(At(-0.85f, 12f, 68f), 0f, 4.3f);

        // 4. Accélération puis course sur le mur au-dessus de 18 m de vide
        b.BoostPad(At(0f, 12f, 71.5f), 0f, 20f);
        b.MinMax(At(1.3f, 0f, 72f), At(1.9f, 18f, 96f), MapMat.Wall, "Mur de course", true);
        P(-3f, 1.3f, 92f, 103f, 11.5f, MapMat.Concrete);
        b.Checkpoint(At(-0.85f, 11.5f, 98f), 0f, 4.3f);

        // 5. Longue barre en pente : ça accélère, on s'envole au bout
        b.Rail(At(-0.5f, 12.4f, 101.5f), At(-0.5f, 6.4f, 126f), false);
        P(-3.5f, 3.5f, 132f, 144f, 4.5f, MapMat.Plat);
        b.Checkpoint(At(0f, 4.5f, 135f), 0f, 7f);

        // 6. Un linteau à passer en glissade, accélération et un dernier saut de 12 m
        b.Box(At(0f, (5.9f + 8.5f) / 2f, 140f), new Vector3(7f, 2.6f, 0.8f), MapMat.Accent, "Trou à glisser", false);
        b.BoostPad(At(0f, 4.5f, 142.5f), 0f, 21f);
        P(-3f, 3f, 156f, 165f, 4f, MapMat.Concrete);
        b.Checkpoint(At(0f, 4f, 157.5f), 0f, 6f);

        // 7. Tremplin final vers la tour d'arrivée
        b.JumpPad(At(0f, 4f, 160.5f), 6f);
        P(-3f, 3f, 168f, 178f, 10f, MapMat.Tall, "Tour d'arrivée");
        b.Checkpoint(At(0f, 10f, 173f), 0f, 6f, true);
    }

    // ================================================================ 9. Parcours : le Port (tout mélangé, avec de la glace)

    static void CoursePort(Builder b)
    {
        const float half = 62f;
        const float ox = -52f, oz = -49f;
        b.Floor(half, MapMat.Void);
        b.info.parkour = true;
        b.info.killY = 4f;
        void P(float x0, float x1, float z0, float z1, float top, MapMat m, string name = "Plateforme") => b.Solid(x0 + ox, x1 + ox, z0 + oz, z1 + oz, top, m, name);
        Vector3 At(float x, float y, float z) => new Vector3(x + ox, y, z + oz);

        // 1. Départ, saut, accélération et glissade sous un linteau, puis grind au-dessus du vide
        P(-6f, 6f, -10f, 4f, 10f, MapMat.Concrete, "Départ");
        b.StartGrid(ox, -5f + oz, 10f, 0f);
        P(-3f, 3f, 9f, 22f, 9f, MapMat.Plat);
        b.Checkpoint(At(0f, 9f, 11.5f), 0f, 6f);
        b.BoostPad(At(0f, 9f, 14.5f), 0f, 20f);
        b.Box(At(0f, (10.4f + 12.5f) / 2f, 17f), new Vector3(6.4f, 2.1f, 0.8f), MapMat.Accent, "Trou à glisser", false);
        b.Rail(At(0f, 10f, 20.5f), At(0f, 10f, 40f), false);

        // 2. Premier virage (vers la droite) et mur à escalader
        P(-3f, 12f, 42f, 50f, 9f, MapMat.Concrete);
        b.Checkpoint(At(0f, 9f, 45f), 0f, 6f);
        P(12f, 20f, 42f, 50f, 13.5f, MapMat.Tall, "Mur à escalader");
        b.Checkpoint(At(16f, 13.5f, 46f), 90f, 7.6f);

        // 3. Cheminée : course murale et saut mural d'un mur à l'autre
        b.MinMax(At(18f, 0f, 43.4f), At(46f, 20f, 44f), MapMat.Wall, "Mur de course", true);
        b.MinMax(At(18f, 0f, 47.6f), At(46f, 20f, 48.2f), MapMat.Wall, "Mur de course", true);
        P(46f, 56f, 41f, 51f, 12f, MapMat.Concrete);
        b.Checkpoint(At(47f, 12f, 46f), 90f, 9.6f);

        // 4. Tremplin vers une plateforme 6 m plus haut, puis longue barre en descente
        b.JumpPad(At(50f, 12f, 46f), 6.5f, 90f, 0f, 16f);
        P(60f, 70f, 41f, 51f, 18f, MapMat.Tall, "Plateforme haute");
        b.Checkpoint(At(63f, 18f, 46f), 90f, 9.6f);
        b.Rail(At(68.5f, 18.9f, 46f), At(92f, 12.4f, 46f), false);
        P(98f, 110f, 40f, 52f, 10.5f, MapMat.Concrete);
        b.Checkpoint(At(101f, 10.5f, 46f), 90f, 11.6f);

        // 5. Second virage (vers la gauche) sur une piste de glace : slalom, accélération, saut de 12 m
        P(98f, 110f, 52f, 72f, 10.5f, MapMat.Ice, "Glace");
        P(100f, 102f, 57f, 59f, 12f, MapMat.Low, "Bloc de glace");
        P(105f, 107f, 63f, 65f, 12f, MapMat.Low, "Bloc de glace");
        b.BoostPad(At(104f, 10.5f, 69.5f), 0f, 20f);
        P(98f, 110f, 84f, 100f, 10f, MapMat.Plat);
        b.Checkpoint(At(103.5f, 10f, 86f), 0f, 12f);

        // 6. Barre à glisser et tour d'arrivée à escalader
        b.SlideBar(At(98f, 0f, 90f), At(110f, 0f, 90f), 10f, MapMat.Accent);
        P(98f, 110f, 100f, 108f, 14.5f, MapMat.Tall, "Tour d'arrivée");
        b.Checkpoint(At(103.5f, 14.5f, 104f), 0f, 12f, true);
    }

    // ================================================================ 10. Entraînement (tutoriel)

    static void CourseTutorial(Builder b)
    {
        const float half = 108f;
        const float oz = -95f;
        b.Floor(half, MapMat.Void);
        b.info.parkour = true;
        b.info.killY = 2f;
        void P(float x0, float x1, float z0, float z1, float top, MapMat m, string name = "Plateforme") => b.Solid(x0, x1, z0 + oz, z1 + oz, top, m, name);
        Vector3 At(float x, float y, float z) => new Vector3(x, y, z + oz);
        // Zone d'explication : du sol de la section jusqu'à 6 m au-dessus
        void Tip(float z0, float z1, float y, string text) =>
            b.info.tips.Add((new Bounds(At(0f, y + 3f, (z0 + z1) / 2f), new Vector3(14f, 6f, z1 - z0)), text));

        // 1. Avancer et sauter
        P(-6f, 6f, -10f, 4f, 4f, MapMat.Concrete, "Départ");
        b.StartGrid(0f, -5f + oz, 4f, 0f);
        Tip(-10f, 4f, 4f, "Avance (ZQSD ou stick gauche) et saute (Espace ou A) pour franchir le trou.");
        P(-3f, 3f, 7f, 16f, 4f, MapMat.Plat);
        b.Checkpoint(At(0f, 4f, 9.5f), 0f, 6f);

        // 2. Sprint
        Tip(10.5f, 16f, 4f, "Maintiens le sprint (Maj ou LB) : ce trou fait 6 m, il faut de l'élan.");
        P(-3f, 3f, 22f, 36f, 4f, MapMat.Concrete);
        b.Checkpoint(At(0f, 4f, 24f), 0f, 6f);

        // 3. Glissade
        Tip(25f, 28f, 4f, "En courant, appuie sur Glisser (Ctrl ou B) pour passer sous le linteau rose.");
        b.Box(At(0f, (5.4f + 7.5f) / 2f, 30f), new Vector3(6f, 2.1f, 0.8f), MapMat.Accent, "Trou à glisser", false);

        // 4. Rebord
        Tip(31f, 36f, 4f, "Saute en avançant face à ce rebord de 2 m : tu t'y agrippes et tu montes.");
        P(-3f, 3f, 36f, 46f, 6f, MapMat.Mid);
        b.Checkpoint(At(0f, 6f, 38f), 0f, 6f);

        // 5. Escalade
        Tip(39.5f, 46f, 6f, "Pour un grand mur : saute face à lui en continuant d'avancer, tu l'escalades.");
        P(-3f, 3f, 46f, 54f, 10.5f, MapMat.Tall, "Mur à escalader");
        b.Checkpoint(At(0f, 10.5f, 48f), 0f, 6f);

        // 6. Course sur le mur
        Tip(49.5f, 54f, 10.5f, "Va contre le mur vert à droite, saute en avançant : tu cours dessus au-dessus du vide.");
        b.MinMax(At(1.4f, 0f, 50f), At(2f, 16f, 66f), MapMat.Wall, "Mur de course", true);
        P(-3f, 1.4f, 64f, 74f, 10f, MapMat.Concrete);
        b.Checkpoint(At(-0.8f, 10f, 66.5f), 0f, 4.4f);

        // 7. Saut mural dans une cheminée
        Tip(68f, 74f, 10f, "Cours sur un mur de la cheminée, puis saute : tu rebondis vers l'autre mur. Recommence !");
        b.MinMax(At(-2.3f, 0f, 72f), At(-1.7f, 18f, 94f), MapMat.Wall, "Mur de course", true);
        b.MinMax(At(1.7f, 0f, 72f), At(2.3f, 18f, 94f), MapMat.Wall, "Mur de course", true);
        P(-3f, 3f, 92f, 103f, 9.5f, MapMat.Concrete);
        b.Checkpoint(At(0f, 9.5f, 94.5f), 0f, 6f);

        // 8. Plaque d'accélération
        Tip(95.5f, 103f, 9.5f, "Passe sur la plaque orange pour être lancé à toute vitesse, puis saute au bout.");
        b.BoostPad(At(0f, 9.5f, 99f), 0f, 20f);
        P(-3f, 3f, 110f, 120f, 9f, MapMat.Plat);
        b.Checkpoint(At(0f, 9f, 112.5f), 0f, 6f);

        // 9. Tremplin
        Tip(113.5f, 116f, 9f, "La plaque bleue te propulse en hauteur : marche dessus.");
        b.JumpPad(At(0f, 9f, 117f), 6f);
        P(-3f, 3f, 124f, 134f, 15f, MapMat.Tall, "Plateforme haute");
        b.Checkpoint(At(0f, 15f, 126.5f), 0f, 6f);

        // 10. Grind
        Tip(127.5f, 131f, 15f, "Saute sur la barre grise : tu glisses dessus et tu accélères. Saute pour en sortir.");
        b.Rail(At(0f, 16f, 132f), At(0f, 13f, 156f), false);
        P(-3f, 3f, 160f, 170f, 11.5f, MapMat.Concrete);
        b.Checkpoint(At(0f, 11.5f, 162.5f), 0f, 6f);

        // 11. Glace
        Tip(163.5f, 170f, 11.5f, "Attention, la glace glisse : on garde son élan et on tourne difficilement.");
        P(-3f, 3f, 170f, 190f, 11.5f, MapMat.Ice, "Glace");
        P(-3f, -1f, 177f, 179f, 13f, MapMat.Low, "Bloc de glace");
        P(1f, 3f, 183f, 185f, 13f, MapMat.Low, "Bloc de glace");
        P(-3f, 3f, 190f, 200f, 11.5f, MapMat.Plat);
        Tip(190f, 200f, 11.5f, "Bravo ! R : revenir au checkpoint · Retour arrière : recommencer, chrono à zéro.");
        b.Checkpoint(At(0f, 11.5f, 195f), 0f, 6f, true);
    }
}