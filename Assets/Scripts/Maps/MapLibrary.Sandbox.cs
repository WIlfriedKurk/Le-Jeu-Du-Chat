using UnityEngine;

/// <summary>Le bac à sable : un grand terrain libre avec un coin pour chaque mouvement.</summary>
public static partial class MapLibrary
{
    // ================================================================ 13. Bac à sable

    static void Sandbox(Builder b)
    {
        const float half = 64f;
        b.Floor(half, MapMat.Floor);
        b.Borders(half, 16f, MapMat.Border);

        void Tip(float x0, float x1, float z0, float z1, string text) =>
            b.info.tips.Add((new Bounds(new Vector3((x0 + x1) / 2f, 6f, (z0 + z1) / 2f), new Vector3(x1 - x0, 14f, z1 - z0)), text));

        // ---- Nord : rampes de saut de plus en plus hautes, chacune avec sa plaque d'accélération
        float[] rises = { 2f, 3.5f, 5f };
        for (int i = 0; i < 3; i++)
        {
            float x = -18f + i * 18f;
            b.Ramp(new Vector3(x, rises[i], 30f + i * 2f), rises[i], 20f + i * 3f, 4f, MapMat.Ramp, 0f);
            b.BoostPad(new Vector3(x, 0f, 14f), 0f, 18f + i * 3f);
        }
        Tip(-30f, 30f, 12f, 62f, "RAMPES : prends la plaque d'accélération, puis saute en haut de la rampe pour voler loin.");

        // ---- Est : rails de grind (bas, entre deux tours, en descente)
        b.Rail(new Vector3(18f, 1.1f, -6f), new Vector3(58f, 1.1f, -6f));
        b.Solid(20f, 26f, -24f, -18f, 5f, MapMat.Tall, "Tour de grind");
        b.Solid(52f, 58f, -24f, -18f, 5f, MapMat.Tall, "Tour de grind");
        b.Ramp(new Vector3(23f, 5f, -24f), 5f, 26f, 4f, MapMat.Ramp, 0f);
        b.Rail(new Vector3(26.2f, 5.25f, -21f), new Vector3(51.8f, 5.25f, -21f), false);
        b.Rail(new Vector3(55f, 5.25f, -24.2f), new Vector3(55f, 1.1f, -44f));
        b.Rail(new Vector3(36f, 1.1f, -32f), new Vector3(46f, 1.1f, -40f));
        Tip(16f, 62f, -46f, 2f, "GRIND : saute sur une barre pour glisser dessus. Saute pour en descendre.");

        // ---- Ouest : escalade (blocs de 1 à 7 m) et cheminée pour les sauts muraux
        float[] heights = { 1f, 2f, 3f, 4f, 5.5f, 7f };
        for (int i = 0; i < heights.Length; i++)
        {
            float z = -26f + i * 4.5f; // marches collées : on monte de bloc en bloc jusqu'à 7 m
            b.Solid(-30f, -24f, z, z + 4.5f, heights[i], i % 2 == 0 ? MapMat.Mid : MapMat.Tall, "Bloc d'escalade");
        }
        b.MinMax(new Vector3(-46.6f, 0f, -10f), new Vector3(-46f, 18f, 18f), MapMat.Wall, "Mur de course", true);
        b.MinMax(new Vector3(-42f, 0f, -10f), new Vector3(-41.4f, 18f, 18f), MapMat.Wall, "Mur de course", true);
        b.MinMax(new Vector3(-58f, 0f, 24f), new Vector3(-34f, 14f, 24.6f), MapMat.Wall, "Mur de course", true);
        Tip(-62f, -20f, -30f, 30f, "ESCALADE : saute face à un bloc pour monter. Entre les deux murs, cours dessus et saute de l'un à l'autre.");

        // ---- Sud-ouest : patinoire de glace avec des plots
        b.Solid(-40f, -8f, -60f, -34f, 0.3f, MapMat.Ice, "Glace");
        foreach (var p in new[] { new Vector2(-30f, -44f), new Vector2(-20f, -52f), new Vector2(-16f, -40f) })
            b.Solid(p.x - 1f, p.x + 1f, p.y - 1f, p.y + 1f, 1.3f, MapMat.Low, "Plot");
        b.BoostPad(new Vector3(-24f, 0.3f, -36.5f), 180f, 18f);
        Tip(-42f, -6f, -62f, -32f, "GLACE : ça glisse ! Tu gardes ta vitesse mais tu tournes difficilement.");

        // ---- Sud-est : tremplins en escalier jusqu'à 12 m, puis un toboggan pour redescendre
        b.JumpPad(new Vector3(10f, 0f, -52f), 4f, 90f, 5f);
        b.Solid(13f, 21f, -56f, -48f, 4f, MapMat.Plat, "Plateforme");
        b.JumpPad(new Vector3(19.3f, 4f, -52f), 4f, 90f, 5f);
        b.Solid(22f, 30f, -56f, -48f, 8f, MapMat.Plat, "Plateforme");
        b.JumpPad(new Vector3(28.3f, 8f, -52f), 4f, 90f, 5f);
        b.Solid(31f, 39f, -56f, -48f, 12f, MapMat.Tall, "Plateforme haute");
        b.Plank(new Vector3(39f, 12f, -52f), new Vector3(60f, 0f, -52f), 4f, MapMat.Ramp, "Toboggan", true);
        Tip(4f, 62f, -62f, -46f, "TREMPLINS : marche dessus pour être projeté en l'air. Monte jusqu'en haut, puis glisse sur le toboggan.");

        // ---- Centre sud : mur à trous (glissade), barres basses, portes
        b.Wall(new Vector3(-12f, 0f, -16f), new Vector3(12f, 0f, -16f), 3.2f, 1f, MapMat.Wall,
            (0.2f, 3f, Gap.Crawl), (0.5f, 3f, Gap.Door), (0.8f, 3f, Gap.Crawl));
        b.SlideBar(new Vector3(-8f, 0f, -24f), new Vector3(-2f, 0f, -24f), 0f, MapMat.Accent);
        b.SlideBar(new Vector3(2f, 0f, -24f), new Vector3(8f, 0f, -24f), 0f, MapMat.Accent);
        Tip(-14f, 14f, -28f, -13f, "GLISSADE : cours puis glisse pour passer sous les barres et dans les trous.");

        // Départ au centre, face au nord
        b.SpawnRing(6f, 14);
    }
}
