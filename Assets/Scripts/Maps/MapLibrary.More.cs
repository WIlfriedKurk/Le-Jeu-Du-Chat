using UnityEngine;

/// <summary>Le Parc (carte de chat) et la Grande Traversée (long parcours).</summary>
public static partial class MapLibrary
{
    // ================================================================ 11. Le Parc (chat)

    static void Park(Builder b)
    {
        const float half = 56f;
        b.Floor(half, MapMat.Floor);
        b.Borders(half, 12f, MapMat.Border); // assez haut : on ne sort pas en grimpant depuis une haie

        // Skatepark au centre : un bloc avec une barre de grind sur chaque bord et une rampe de chaque côté
        b.Box(new Vector3(0f, 0.6f, 0f), new Vector3(10f, 1.2f, 10f), MapMat.Plat, "Bloc de skate");
        b.Rail(new Vector3(-4.6f, 1.35f, -4.6f), new Vector3(4.6f, 1.35f, -4.6f), false);
        b.Rail(new Vector3(-4.6f, 1.35f, 4.6f), new Vector3(4.6f, 1.35f, 4.6f), false);
        b.Rail(new Vector3(-4.6f, 1.35f, -4.6f), new Vector3(-4.6f, 1.35f, 4.6f), false);
        b.Rail(new Vector3(4.6f, 1.35f, -4.6f), new Vector3(4.6f, 1.35f, 4.6f), false);

        // Quatre rampes de saut sur les axes, avec une plaque d'accélération devant
        foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
        {
            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            b.Ramp(dir * 22f + Vector3.up * 2f, 2f, 22f, 3f, MapMat.Ramp, yaw);
            b.BoostPad(dir * 14.5f, yaw, 18f);
        }

        // Arbres : tronc et feuillage sur lequel on monte par un tremplin
        Vector3[] trees = { new Vector3(38f, 0f, 12f), new Vector3(38f, 0f, -12f), new Vector3(-38f, 0f, 12f), new Vector3(-38f, 0f, -12f),
                            new Vector3(12f, 0f, 38f), new Vector3(-12f, 0f, 38f), new Vector3(12f, 0f, -38f), new Vector3(-12f, 0f, -38f) };
        foreach (var t in trees)
        {
            b.Box(t + Vector3.up * 2.25f, new Vector3(0.9f, 4.5f, 0.9f), MapMat.Wood, "Tronc");
            b.Box(t + Vector3.up * 5.2f, new Vector3(6f, 1.4f, 6f), MapMat.Wall, "Feuillage", false);
            // Tremplin côté centre du parc, qui pousse vers l'arbre
            Vector3 toCenter = Mathf.Abs(t.x) > Mathf.Abs(t.z) ? new Vector3(-Mathf.Sign(t.x), 0f, 0f) : new Vector3(0f, 0f, -Mathf.Sign(t.z));
            float yaw = Mathf.Atan2(-toCenter.x, -toCenter.z) * Mathf.Rad2Deg;
            b.JumpPad(t + toCenter * 3.6f, 5.9f, yaw, 2f);
        }

        // Kiosque à musique : piliers, toit plat, rampe d'accès
        Vector3 k = new Vector3(-36f, 0f, -28f);
        foreach (var off in new[] { new Vector3(-3.6f, 0f, -3.6f), new Vector3(3.6f, 0f, -3.6f), new Vector3(-3.6f, 0f, 3.6f), new Vector3(3.6f, 0f, 3.6f) })
            b.Box(k + off + Vector3.up * 2f, new Vector3(0.6f, 4f, 0.6f), MapMat.Concrete, "Pilier");
        b.Box(k + Vector3.up * 4.2f, new Vector3(8.4f, 0.4f, 8.4f), MapMat.Roof, "Toit du kiosque");
        b.Ramp(new Vector3(k.x + 4.4f, 4.4f, k.z), 4.4f, 26f, 2.6f, MapMat.Ramp, -90f);

        // Haies basses (à franchir), longue barre le long de l'allée, barre en diagonale
        b.Wall(new Vector3(20f, 0f, -46f), new Vector3(44f, 0f, -46f), 1.6f, 1f, MapMat.Low);
        b.Wall(new Vector3(-44f, 0f, 46f), new Vector3(-20f, 0f, 46f), 1.6f, 1f, MapMat.Low);
        b.Rail(new Vector3(-30f, 1.1f, 50f), new Vector3(30f, 1.1f, 50f));
        b.Rail(new Vector3(42f, 1.1f, -20f), new Vector3(22f, 1.1f, -40f));

        // Tunnels de jeux pour enfants (à passer en glissade) et barres à glisser
        foreach (var c in new[] { new Vector3(24f, 0f, 24f), new Vector3(-24f, 0f, -14f) })
        {
            b.Box(new Vector3(c.x - 1.6f, 1.2f, c.z), new Vector3(0.6f, 2.4f, 5f), MapMat.Accent, "Tunnel");
            b.Box(new Vector3(c.x + 1.6f, 1.2f, c.z), new Vector3(0.6f, 2.4f, 5f), MapMat.Accent, "Tunnel");
            b.Box(new Vector3(c.x, 1.9f, c.z), new Vector3(2.6f, 1f, 5f), MapMat.Accent, "Tunnel");
        }
        b.SlideBar(new Vector3(16f, 0f, 8f), new Vector3(16f, 0f, 12f), 0f, MapMat.Accent);
        b.SlideBar(new Vector3(-16f, 0f, -12f), new Vector3(-16f, 0f, -8f), 0f, MapMat.Accent);

        // Bancs
        foreach (var c in new[] { new Vector3(28f, 0f, 40f), new Vector3(-28f, 0f, -42f), new Vector3(44f, 0f, 30f), new Vector3(-46f, 0f, 22f) })
            b.Box(c + Vector3.up * 0.45f, new Vector3(3f, 0.9f, 1f), MapMat.Wood, "Banc");

        b.SpawnRing(11f, 14);
    }

    // ================================================================ 12. Parcours : la Grande Traversée (long)

    static void CourseLong(Builder b)
    {
        const float half = 156f;
        const float oz = -138f;
        b.Floor(half, MapMat.Void);
        b.info.parkour = true;
        b.info.killY = 2.5f;
        void P(float x0, float x1, float z0, float z1, float top, MapMat m, string name = "Plateforme") => b.Solid(x0, x1, z0 + oz, z1 + oz, top, m, name);
        Vector3 At(float x, float y, float z) => new Vector3(x, y, z + oz);

        // 1. Départ et plots
        P(-6f, 6f, -14f, 0f, 10f, MapMat.Concrete, "Départ");
        b.StartGrid(0f, -8f + oz, 10f, 0f);
        P(-2f, 2f, 3.5f, 7f, 10f, MapMat.Plat);
        P(-2f, 2f, 10.5f, 14f, 10f, MapMat.Plat);
        P(-2f, 2f, 17.5f, 21f, 10f, MapMat.Plat);

        // 2. Quai avec un linteau à glisser, mur à escalader, course sur le mur
        P(-3f, 3f, 24.5f, 38f, 10f, MapMat.Concrete, "Quai");
        b.Checkpoint(At(0f, 10f, 26.5f), 0f, 6f);
        b.Box(At(0f, (11.4f + 14f) / 2f, 30f), new Vector3(6f, 2.6f, 0.8f), MapMat.Accent, "Trou à glisser", false);
        P(-3f, 1.4f, 38f, 44f, 14.5f, MapMat.Tall, "Mur à escalader");
        P(0.2f, 1.4f, 44f, 48f, 14.5f, MapMat.Accent, "Piste");
        b.MinMax(At(1.4f, 0f, 42f), At(2f, 20f, 64f), MapMat.Wall, "Mur de course", true);
        P(-3f, 1.4f, 62f, 72f, 14f, MapMat.Concrete);
        b.Checkpoint(At(-0.8f, 14f, 67f), 0f, 4.4f);

        // 3. Grande pente en glissade et long saut
        b.Plank(At(-0.8f, 14f, 72f), At(-0.8f, 10f, 83f), 5.5f, MapMat.Ramp, "Grande pente", true);
        P(-4.5f, 3f, 91f, 103f, 8f, MapMat.Plat);
        b.Checkpoint(At(-0.8f, 8f, 93f), 0f, 7.4f);

        // 4. Grind en descente au-dessus du vide
        b.Rail(At(0f, 9.1f, 100f), At(0f, 7.6f, 126f), false);
        P(-3f, 3f, 128f, 137f, 6.5f, MapMat.Concrete);
        b.Checkpoint(At(0f, 6.5f, 130f), 0f, 6f);

        // 5. Tremplin vers une plateforme 6,5 m plus haut
        b.JumpPad(At(0f, 6.5f, 134f), 6.5f, 0f, 0f, 16f);
        P(-3f, 3f, 142f, 150f, 13f, MapMat.Tall, "Plateforme haute");
        b.Checkpoint(At(0f, 13f, 145f), 0f, 6f);

        // 6. Piste de glace : slalom, accélération, saut de 12 m
        P(-3f, 3f, 150f, 172f, 13f, MapMat.Ice, "Glace");
        P(-3f, -1f, 156f, 158f, 14.5f, MapMat.Low, "Bloc de glace");
        P(1f, 3f, 162f, 164f, 14.5f, MapMat.Low, "Bloc de glace");
        b.BoostPad(At(0f, 13f, 169f), 0f, 20f);
        P(-3f, 3f, 184f, 196f, 12.5f, MapMat.Plat);
        b.Checkpoint(At(0f, 12.5f, 187f), 0f, 6f);

        // 7. Cheminée : course murale et saut mural (24 m sans sol)
        P(-1.7f, -0.5f, 196f, 200f, 12.5f, MapMat.Accent, "Piste");
        b.MinMax(At(-2.3f, 0f, 194f), At(-1.7f, 20f, 226f), MapMat.Wall, "Mur de course", true);
        b.MinMax(At(1.7f, 0f, 194f), At(2.3f, 20f, 226f), MapMat.Wall, "Mur de course", true);
        P(-1.7f, 1.7f, 224f, 234f, 12f, MapMat.Concrete);
        b.Checkpoint(At(0f, 12f, 229f), 0f, 3.4f);

        // 8. Piliers qui montent et descendent
        P(-2.75f, 0.75f, 237.5f, 241f, 12f, MapMat.Plat, "Pilier");
        P(-0.75f, 2.75f, 244.5f, 248f, 13f, MapMat.Plat, "Pilier");
        P(-2.75f, 0.75f, 251.5f, 255f, 12f, MapMat.Plat, "Pilier");
        P(-0.75f, 2.75f, 258.5f, 262f, 11f, MapMat.Plat, "Pilier");
        P(-3f, 3f, 265.5f, 280f, 11f, MapMat.Concrete);
        b.Checkpoint(At(0f, 11f, 268f), 0f, 6f);

        // 9. Tour d'arrivée à escalader
        P(-3f, 3f, 280f, 290f, 15.5f, MapMat.Tall, "Tour d'arrivée");
        b.Checkpoint(At(0f, 15.5f, 285f), 0f, 6f, true);
    }
}
