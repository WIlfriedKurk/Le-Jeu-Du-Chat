using UnityEngine;

/// <summary>Cartes ajoutées : la Gare de triage (chat) et les deux parcours (mode Parkour).</summary>
public static partial class MapLibrary
{
    partial class Builder
    {
        /// <summary>Bloc plein du sol jusqu'à "top" (plateforme de parcours, tour, quai…).</summary>
        public GameObject Solid(float x0, float x1, float z0, float z1, float top, MapMat m, string name = "Plateforme") =>
            MinMax(new Vector3(x0, 0f, z0), new Vector3(x1, top, z1), m, name, true);

        /// <summary>Points de départ d'un parcours : deux rangées de 7 sur la plateforme de départ.</summary>
        public void StartGrid(float cx, float cz, float top, float yaw)
        {
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 right = Quaternion.Euler(0f, yaw + 90f, 0f) * Vector3.forward;
            for (int i = 0; i < 14; i++)
            {
                float lateral = -4.5f + (i % 7) * 1.5f;
                float back = i < 7 ? 0f : -2.6f;
                Vector3 p = new Vector3(cx, top + 0.05f, cz) + right * lateral + fwd * back;
                info.spawns.Add(p);
            }
            info.spawnYaw = yaw;
        }

        /// <summary>
        /// Portique de checkpoint (ou d'arrivée) posé au sol en g, qu'on traverse dans la direction yaw (0 = +Z, 90 = +X).
        /// On réapparaît juste après lui si on tombe plus loin.
        /// </summary>
        public void Checkpoint(Vector3 g, float yaw, float width, bool finish = false)
        {
            var mat = finish ? MapMat.Finish : MapMat.Checkpoint;
            bool spanX = Mathf.Abs(Mathf.Sin(yaw * Mathf.Deg2Rad)) < 0.5f; // on avance en Z : le portique s'étend en X
            Vector3 side = spanX ? Vector3.right : Vector3.forward;
            const float h = 3.6f;
            // Portique sans collision : on le traverse sans s'y cogner
            foreach (float s in new[] { -1f, 1f })
                Object.Destroy(Box(g + side * (width / 2f + 0.2f) * s + Vector3.up * (h / 2f), new Vector3(0.35f, h, 0.35f), mat, "Borne", false).GetComponent<Collider>());
            Object.Destroy(Box(g + Vector3.up * (h + 0.2f), spanX ? new Vector3(width + 0.75f, 0.4f, 0.35f) : new Vector3(0.35f, 0.4f, width + 0.75f), mat, finish ? "Arrivée" : "Checkpoint", false).GetComponent<Collider>());

            info.checkpoints.Add(new Bounds(g + Vector3.up * 3.5f, spanX ? new Vector3(width + 0.4f, 7.4f, 2.4f) : new Vector3(2.4f, 7.4f, width + 0.4f))); // haut : compte aussi en plein saut
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            info.respawns.Add(g + fwd * 1.3f + Vector3.up * 0.05f);
            info.respawnYaws.Add(yaw);
        }
    }

    // ================================================================ 5. Gare de triage (chat)

    static void Station(Builder b)
    {
        const float half = 56f;
        b.Floor(half, MapMat.Asphalt);
        b.Borders(half, 9f, MapMat.Concrete);

        // Rails le long de X (on marche dessus sans s'en rendre compte)
        float[] tracks = { -34f, -16f, 0f, 16f, 34f };
        foreach (float tz in tracks)
            foreach (float off in new[] { -0.75f, 0.75f })
                b.Box(new Vector3(0f, 0.06f, tz + off), new Vector3(half * 2f, 0.12f, 0.16f), MapMat.Metal, "Rail", false);

        // Wagons sur bogies : on glisse dessous (1,15 m), on court sur leurs toits
        float[][] wagons =
        {
            new[] { -38f, -23f, 7f, 22f },
            new[] { -30f, -15f, 15f, 30f },
            new[] { -34f, -19f, -4f, 24f },
            new[] { -32f, -2f, 13f, 28f },
            new[] { -36f, -6f, 9f, 24f },
        };
        for (int t = 0; t < tracks.Length; t++)
        {
            foreach (float wx in wagons[t])
            {
                float tz = tracks[t];
                bool accent = ((int)(wx + tz) & 1) == 0;
                b.MinMax(new Vector3(wx - 6f, 1.4f, tz - 1.5f), new Vector3(wx + 6f, 4.2f, tz + 1.5f), accent ? MapMat.Accent : MapMat.Metal, "Wagon", true);
                foreach (float e in new[] { -4.5f, 4.5f })
                    b.Box(new Vector3(wx + e, 0.7f, tz), new Vector3(2f, 1.4f, 2.2f), MapMat.Concrete, "Bogie", false);
            }
        }

        // Quais surélevés avec marquise (toit sur piliers) accessible par une rampe au bout
        float[] quays = { -24f, -8f, 8f, 24f };
        for (int q = 0; q < quays.Length; q++)
        {
            float qz = quays[q];
            b.Box(new Vector3(0f, 0.5f, qz), new Vector3(72f, 1f, 5f), MapMat.Concrete, "Quai");
            b.Box(new Vector3(0f, 5.35f, qz), new Vector3(60f, 0.3f, 6.4f), MapMat.Roof, "Marquise", false);
            for (float px = -24f; px <= 24.1f; px += 12f)
                b.Box(new Vector3(px, 3.1f, qz), new Vector3(0.5f, 4.2f, 0.5f), MapMat.Metal, "Pilier", false);
            // Bancs et kiosques
            b.Box(new Vector3(-18f + q * 3f, 1.45f, qz + 1.4f), new Vector3(3f, 0.9f, 0.9f), MapMat.Wood, "Banc", false);
            b.Box(new Vector3(18f - q * 4f, 2.1f, qz), new Vector3(2.4f, 2.2f, 2.4f), MapMat.Mid, "Kiosque", false);
            bool west = q % 2 == 0;
            b.Ramp(new Vector3(west ? -30.2f : 30.2f, 5.5f, qz), 5.5f, 25f, 2.6f, MapMat.Ramp, west ? 90f : -90f);
            // Barre à glisser au milieu du quai
            b.SlideBar(new Vector3(-3f, 0f, qz - 2.4f), new Vector3(-3f, 0f, qz + 2.4f), 1f, MapMat.Accent);
        }

        // Passerelle au-dessus des voies (on passe en glissade entre elle et les marquises)
        b.MinMax(new Vector3(16.5f, 6.7f, -44f), new Vector3(19.5f, 7f, 44f), MapMat.Plat, "Passerelle");
        b.Ramp(new Vector3(16.3f, 7f, 42.5f), 7f, 28f, 2.6f, MapMat.Ramp, 90f);
        b.Ramp(new Vector3(16.3f, 7f, -42.5f), 7f, 28f, 2.6f, MapMat.Ramp, 90f);

        // Bâtiment voyageurs à l'ouest : portes, trous à glisser, toit par une rampe au nord
        Vector3 h = new Vector3(-48f, 0f, 0f);
        const float hx = 4f, hz = 20f, hh = 6f;
        b.Wall(h + new Vector3(hx, 0f, -hz), h + new Vector3(hx, 0f, hz), hh, 0.6f, MapMat.Tall, (0.2f, 2.6f, Gap.Door), (0.42f, 2.4f, Gap.Crawl), (0.62f, 2.6f, Gap.Door), (0.85f, 2.4f, Gap.Crawl));
        b.Wall(h + new Vector3(-hx, 0f, -hz), h + new Vector3(-hx, 0f, hz), hh, 0.6f, MapMat.Tall, (0.5f, 2.6f, Gap.Door));
        b.Wall(h + new Vector3(-hx, 0f, -hz), h + new Vector3(hx, 0f, -hz), hh, 0.6f, MapMat.Tall, (0.5f, 2.4f, Gap.Door));
        b.Wall(h + new Vector3(-hx, 0f, hz), h + new Vector3(hx, 0f, hz), hh, 0.6f, MapMat.Tall);
        b.Box(h + new Vector3(0f, hh + 0.2f, 0f), new Vector3(hx * 2f + 0.6f, 0.4f, hz * 2f + 0.6f), MapMat.Roof, "Toit de la gare", false);
        b.Ramp(new Vector3(h.x, hh + 0.4f, hz + 0.35f), hh + 0.4f, 26f, 3f, MapMat.Ramp, 180f);
        b.Box(h + new Vector3(0f, 0.45f, -8f), new Vector3(1.6f, 0.9f, 4f), MapMat.Wood, "Banc", false);
        b.Box(h + new Vector3(0f, 0.45f, 8f), new Vector3(1.6f, 0.9f, 4f), MapMat.Wood, "Banc", false);

        // Conteneurs et caisses sur le parvis est
        b.Box(new Vector3(48f, 1.3f, -44f), new Vector3(6f, 2.6f, 2.6f), MapMat.Accent, "Conteneur");
        b.Box(new Vector3(48f, 1.3f, 44f), new Vector3(6f, 2.6f, 2.6f), MapMat.Metal, "Conteneur");
        b.Box(new Vector3(-50f, 0.45f, -44f), new Vector3(2f, 0.9f, 2f), MapMat.Low, "Caisse");
        b.Box(new Vector3(-50f, 0.45f, 44f), new Vector3(2f, 0.9f, 2f), MapMat.Low, "Caisse");

        StationGameplay(b, half, tracks, quays);

        // Départs sur le parvis est, face à la gare
        foreach (float sx in new[] { 42f, 48f })
            foreach (float sz in new[] { -27f, -20f, -11f, -4f, 4f, 11f, 20f })
                b.Spawn(sx, sz);
        b.info.spawnYaw = -90f;
    }

    // ================================================================ 6. Parcours : l'Usine (facile)

    static void CourseFactory(Builder b)
    {
        const float half = 108f;
        const float oz = -93f;
        b.Floor(half, MapMat.Void);
        b.info.parkour = true;
        b.info.killY = 2f;
        void P(float x0, float x1, float z0, float z1, float top, MapMat m, string name = "Plateforme") => b.Solid(x0, x1, z0 + oz, z1 + oz, top, m, name);
        Vector3 At(float x, float y, float z) => new Vector3(x, y, z + oz);

        // Départ
        P(-6f, 6f, -10f, 6f, 6f, MapMat.Concrete, "Départ");
        b.StartGrid(0f, -4f + oz, 6f, 0f);

        // 1. Sauts entre plots
        P(-2f, 2f, 9.5f, 13.5f, 6f, MapMat.Plat);
        P(-2f, 2f, 17f, 20.5f, 6f, MapMat.Plat);
        P(-2f, 2f, 24f, 27.5f, 6f, MapMat.Plat);

        // 2. Quai avec un trou à glisser
        P(-2f, 2f, 31f, 44f, 6f, MapMat.Concrete, "Quai");
        b.Box(At(0f, (7.4f + 10f) / 2f, 35f), new Vector3(4f, 2.6f, 1f), MapMat.Accent, "Trou à glisser", false); // 1,4 m : on passe accroupi, pas debout
        b.Checkpoint(At(0f, 6f, 39f), 0f, 4f);

        // 3. Mur à escalader (4,5 m) puis 4. course sur le mur au-dessus du vide (14 m)
        P(-3f, 1.4f, 44f, 50f, 10.5f, MapMat.Tall, "Mur à escalader");
        P(0.2f, 1.4f, 50f, 54f, 10.5f, MapMat.Accent, "Piste");
        b.MinMax(At(1.4f, 0f, 48f), At(2f, 16f, 72f), MapMat.Wall, "Mur de course", true);
        P(-3f, 1.4f, 68f, 78f, 10f, MapMat.Concrete);
        b.Checkpoint(At(-0.8f, 10f, 73f), 0f, 4.4f);

        // 5. Grande pente à dévaler en glissade, puis un long saut (8 m)
        b.Plank(At(-0.8f, 10f, 78f), At(-0.8f, 6f, 89f), 5.5f, MapMat.Ramp, "Grande pente", true);
        P(-4.5f, 3f, 97f, 106f, 4f, MapMat.Plat);
        b.Checkpoint(At(-0.8f, 4f, 101f), 0f, 6.4f);

        // 6. Marches de 2 m (rebords) jusqu'à l'entrée de la cheminée
        P(-2f, 2f, 106f, 110f, 6f, MapMat.Mid);
        P(-2f, 2f, 110f, 114f, 8f, MapMat.Mid);
        b.Checkpoint(At(0f, 8f, 111.2f), 0f, 4f);
        P(-1.7f, -0.5f, 114f, 120f, 10f, MapMat.Accent, "Piste");

        // 7. Cheminée : course murale à gauche, saut mural vers la droite, sans sol
        b.MinMax(At(-2.3f, 0f, 116f), At(-1.7f, 18f, 150f), MapMat.Wall, "Mur de course", true);
        b.MinMax(At(1.7f, 0f, 116f), At(2.3f, 18f, 150f), MapMat.Wall, "Mur de course", true);
        P(-1.7f, 1.7f, 148f, 160f, 9.5f, MapMat.Concrete);
        b.Checkpoint(At(0f, 9.5f, 154f), 0f, 3.4f);

        // 8. Poutre d'équilibre, trou à glisser et barre
        b.Plank(At(0f, 9.5f, 160f), At(0f, 9.5f, 174f), 1.1f, MapMat.Wood, "Poutre");
        P(-3f, 3f, 174f, 186f, 9.5f, MapMat.Concrete);
        b.Box(At(0f, (10.9f + 13f) / 2f, 178.5f), new Vector3(6f, 2.1f, 1f), MapMat.Accent, "Trou à glisser", false);
        b.SlideBar(At(-3f, 0f, 182.5f), At(3f, 0f, 182.5f), 9.5f, MapMat.Accent, 1.4f);

        // 9. Tour d'arrivée (dernier mur à escalader)
        P(-3f, 3f, 186f, 196f, 14f, MapMat.Tall, "Tour d'arrivée");
        b.Checkpoint(At(0f, 14f, 191f), 0f, 6f, true);
    }

    // ================================================================ 7. Parcours : le Ciel (difficile)

    static void CourseSky(Builder b)
    {
        const float half = 80f;
        const float ox = -67f, oz = -48f;
        b.Floor(half, MapMat.Void);
        b.info.parkour = true;
        b.info.killY = 4f;
        void P(float x0, float x1, float z0, float z1, float top, MapMat m, string name = "Plateforme") => b.Solid(x0 + ox, x1 + ox, z0 + oz, z1 + oz, top, m, name);
        Vector3 At(float x, float y, float z) => new Vector3(x + ox, y, z + oz);

        // Départ
        P(-6f, 6f, -10f, 4f, 14f, MapMat.Concrete, "Départ");
        b.StartGrid(ox, -3f + oz, 14f, 0f);

        // 1. Piliers à 4,5 m d'écart, qui montent et descendent (sprint pour celui qui monte)
        P(-1.5f, 1.5f, 8.5f, 12f, 14f, MapMat.Plat, "Pilier");
        P(-1.5f, 1.5f, 16.5f, 20f, 15f, MapMat.Plat, "Pilier");
        P(-1.5f, 1.5f, 24.5f, 28f, 14f, MapMat.Plat, "Pilier");
        P(-1.5f, 1.5f, 32.5f, 36f, 13f, MapMat.Plat, "Pilier");
        P(-3f, 1.3f, 40.5f, 48f, 13f, MapMat.Concrete);
        b.Checkpoint(At(-0.85f, 13f, 43f), 0f, 4.3f);

        // 2. Deux courses murales enchaînées : mur à droite (9 m de vide), palier, mur à gauche (12 m)
        b.MinMax(At(1.3f, 0f, 46f), At(1.9f, 18f, 57f), MapMat.Wall, "Mur de course", true);
        P(-1.3f, 1.3f, 57f, 64f, 12.5f, MapMat.Accent, "Palier");
        b.MinMax(At(-1.9f, 0f, 60f), At(-1.3f, 18f, 80f), MapMat.Wall, "Mur de course", true);
        P(-1.3f, 3f, 76f, 86f, 12f, MapMat.Concrete);
        b.Checkpoint(At(0.85f, 12f, 81.5f), 0f, 4.3f);

        // 3. Deux murs à escalader de 4,5 m, puis le virage
        P(-1.3f, 3f, 86f, 92f, 16.5f, MapMat.Tall, "Mur à escalader");
        P(-1.3f, 9f, 92f, 106f, 21f, MapMat.Tall, "Mur à escalader");
        b.Checkpoint(At(5f, 21f, 102f), 90f, 7.6f);

        // 4. Pente à dévaler en glissade sous deux linteaux, puis un saut de 7 m
        b.Plank(At(9f, 21f, 102f), At(25f, 15f, 102f), 5f, MapMat.Ramp, "Grande pente", true);
        foreach (float lx in new[] { 14f, 20f })
        {
            float surf = 21f - 6f * (lx - 9f) / 16f;
            float bottom = surf + 1.7f; // assez haut pour passer accroupi, trop bas debout
            b.Box(At(lx, (bottom + surf + 3.5f) / 2f, 102f), new Vector3(0.8f, surf + 3.5f - bottom, 5f), MapMat.Accent, "Trou à glisser", false);
        }
        P(32f, 44f, 98f, 106f, 12.5f, MapMat.Plat);
        b.Checkpoint(At(36f, 12.5f, 102f), 90f, 7.6f);

        // 5. Course sur le mur au-dessus du vide, puis saut mural vers la plateforme d'en face
        b.MinMax(At(40f, 0f, 106f), At(66f, 22f, 106.6f), MapMat.Wall, "Mur de course", true);
        P(54f, 70f, 88f, 103f, 10.5f, MapMat.Concrete);
        b.Checkpoint(At(62f, 10.5f, 95.5f), 90f, 14.6f);

        // 6. Piliers en zigzag
        P(73.5f, 77f, 93.25f, 96.75f, 10.5f, MapMat.Plat, "Pilier");
        P(80f, 83.5f, 91.75f, 95.25f, 11.5f, MapMat.Plat, "Pilier");
        P(86.5f, 90f, 93.25f, 96.75f, 10.5f, MapMat.Plat, "Pilier");
        P(93f, 96.5f, 91.75f, 95.25f, 9.5f, MapMat.Plat, "Pilier");
        P(99.5f, 107.5f, 88f, 100f, 9.5f, MapMat.Concrete);
        b.Checkpoint(At(102.5f, 9.5f, 94.5f), 90f, 11.6f);

        // 7. Cheminée qui monte (+2 m) : sauts muraux d'un mur à l'autre
        b.MinMax(At(105.5f, 0f, 92.3f), At(135.5f, 20f, 92.9f), MapMat.Wall, "Mur de course", true);
        b.MinMax(At(105.5f, 0f, 96.1f), At(135.5f, 20f, 96.7f), MapMat.Wall, "Mur de course", true);
        P(135.5f, 145.5f, 90f, 99f, 11.5f, MapMat.Tall, "Tour d'arrivée");
        b.Checkpoint(At(140.5f, 11.5f, 94.5f), 90f, 8.6f, true);
    }
}
