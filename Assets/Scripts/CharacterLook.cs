using UnityEngine;

/// <summary>
/// Apparence d'un personnage : couleur, silhouette, motif, yeux, bouche, oreilles, chapeau, accessoire,
/// main (forme et couleur, aussi celle des accessoires) et panneau à texte.
/// Le texte du panneau est transmis à part (TagRunner.signText).
/// </summary>
[System.Serializable]
public struct CharacterLook
{
    public int color;
    public int eyes;
    public int eyeColor;
    public int earStyle; // 0 = aucune, 1 = chat (ancien « oreilles : oui »)
    public int hand;
    public int handColor;
    public bool sign;
    public int shape;
    public int hat;
    public int mouth;
    public int accessory;
    public int pattern;

    public static readonly string[] Shapes = { "Fève", "Boule", "Grand", "Poire" };
    public static readonly string[] ShapeIds = { "feve", "boule", "grand", "poire" };
    public static readonly string[] Patterns = { "Uni", "Ventre clair", "Rayures", "Taches" };
    public static readonly string[] EarStyles = { "Aucune", "Chat", "Ours", "Lapin", "Antennes", "Cornes" };
    public static readonly string[] Hats = { "Aucun", "Casquette", "Haut-de-forme", "Bonnet", "Couronne", "Hélice", "Paille", "Auréole" };
    public static readonly string[] Mouths = { "Aucune", "Sourire", "Moustaches", "Dents" };
    public static readonly string[] Accessories = { "Aucun", "Écharpe", "Lunettes", "Nœud papillon" };

    public int Shape => Mathf.Abs(shape) % Shapes.Length;
    public int PatternIndex => Mathf.Abs(pattern) % Patterns.Length;
    public int EarIndex => Mathf.Abs(earStyle) % EarStyles.Length;
    public int HatIndex => Mathf.Abs(hat) % Hats.Length;
    public int MouthIndex => Mathf.Abs(mouth) % Mouths.Length;
    public int AccessoryIndex => Mathf.Abs(accessory) % Accessories.Length;

    public static readonly string[] EyeStyles = { "Ronds", "Grands", "Mi-clos", "Fâchés", "Points", "Cyclope" };

    public static readonly Color[] EyeColors =
    {
        new Color(0.06f, 0.06f, 0.08f),
        new Color(0.15f, 0.45f, 0.95f),
        new Color(0.2f, 0.7f, 0.3f),
        new Color(0.45f, 0.28f, 0.12f),
        new Color(0.85f, 0.15f, 0.15f),
        new Color(0.55f, 0.25f, 0.85f),
    };

    public static readonly string[] EyeColorNames = { "Noir", "Bleu", "Vert", "Marron", "Rouge", "Violet" };

    public static readonly string[] HandStyles = { "Gant", "Patte de chat", "Gant de boxe", "Main à doigts" };

    public static readonly string[] HandColorNames = { "Blanc", "Noir", "Comme le corps", "Rouge", "Jaune", "Bleu" };

    static readonly Color[] HandColorValues =
    {
        new Color(0.97f, 0.97f, 0.97f),
        new Color(0.1f, 0.1f, 0.1f),
        Color.clear, // couleur du corps
        new Color(0.9f, 0.15f, 0.12f),
        new Color(1f, 0.85f, 0.2f),
        new Color(0.2f, 0.45f, 0.95f),
    };

    public static readonly string[] BotSigns = { "Miaou !", "Attrape-moi", "Trop lent", "Pas moi !", "Chat va ?", "Je fuis", "Boum ?" };

    public Color BodyColor => RunnerFactory.Palette[Mathf.Abs(color) % RunnerFactory.Palette.Length];
    public Color PupilColor => EyeColors[Mathf.Abs(eyeColor) % EyeColors.Length];
    public int EyeStyle => Mathf.Abs(eyes) % EyeStyles.Length;
    public int HandStyle => Mathf.Abs(hand) % HandStyles.Length;
    public int HandColorIndex => Mathf.Abs(handColor) % HandColorValues.Length;

    public Color HandColor
    {
        get
        {
            var c = HandColorValues[HandColorIndex];
            return c.a < 0.5f ? BodyColor : c;
        }
    }

    public static Color HandSwatch(int i)
    {
        var c = HandColorValues[i];
        return c.a < 0.5f ? new Color(0.75f, 0.75f, 0.75f) : c;
    }

    /// <summary>
    /// Tout tient dans un entier pour les préférences, le réseau et la clé de transfert.
    /// Bits 0-18 comme avant (le bit 11 est le bas du style d'oreilles : les anciennes apparences restent valables),
    /// 19-20 haut du style d'oreilles, 21-22 silhouette, 23-25 chapeau, 26-27 bouche, 28-29 accessoire, 30-31 motif.
    /// </summary>
    public int Pack() =>
        (color & 31) | ((eyes & 7) << 5) | ((eyeColor & 7) << 8) | ((earStyle & 1) << 11) |
        ((hand & 7) << 12) | ((handColor & 7) << 15) | ((sign ? 1 : 0) << 18) | (((earStyle >> 1) & 3) << 19) |
        ((shape & 3) << 21) | ((hat & 7) << 23) | ((mouth & 3) << 26) | ((accessory & 3) << 28) | ((pattern & 3) << 30);

    public static CharacterLook Unpack(int v) => new CharacterLook
    {
        color = v & 31,
        eyes = (v >> 5) & 7,
        eyeColor = (v >> 8) & 7,
        earStyle = ((v >> 11) & 1) | (((v >> 19) & 3) << 1),
        hand = (v >> 12) & 7,
        handColor = (v >> 15) & 7,
        sign = ((v >> 18) & 1) == 1,
        shape = (v >> 21) & 3,
        hat = (v >> 23) & 7,
        mouth = (v >> 26) & 3,
        accessory = (v >> 28) & 3,
        pattern = (v >> 30) & 3,
    };

    public static CharacterLook Default(int color) => new CharacterLook { color = color, earStyle = 1, mouth = 1 };

    public static CharacterLook RandomFor(int color, System.Random rnd) => new CharacterLook
    {
        color = color,
        eyes = rnd.Next(EyeStyles.Length),
        eyeColor = rnd.Next(EyeColors.Length),
        earStyle = rnd.Next(3) == 0 ? 1 : rnd.Next(EarStyles.Length),
        shape = rnd.Next(2) == 0 ? 0 : rnd.Next(Shapes.Length),
        hat = rnd.Next(3) == 0 ? 0 : rnd.Next(Hats.Length),
        mouth = rnd.Next(Mouths.Length),
        accessory = rnd.Next(2) == 0 ? 0 : rnd.Next(Accessories.Length),
        pattern = rnd.Next(2) == 0 ? 0 : rnd.Next(Patterns.Length),
        hand = rnd.Next(HandStyles.Length),
        handColor = rnd.Next(HandColorValues.Length),
        sign = rnd.Next(5) < 2,
    };

    /// <summary>Accessoires (chapeau, écharpe…) : couleur de la main, ou du corps si la main est « comme le corps ».</summary>
    public Color AccentColor => HandColor;

    public static string CleanSign(string s)
    {
        s = (s ?? "").Trim();
        if (s.Length > 14) s = s.Substring(0, 14);
        return s;
    }
}
