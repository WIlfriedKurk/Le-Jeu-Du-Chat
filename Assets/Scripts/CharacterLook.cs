using UnityEngine;

/// <summary>
/// Apparence d'un personnage : couleur, yeux, oreilles, main (forme et couleur) et panneau à texte.
/// Le texte du panneau est transmis à part (TagRunner.signText).
/// </summary>
[System.Serializable]
public struct CharacterLook
{
    public int color;
    public int eyes;
    public int eyeColor;
    public bool ears;
    public int hand;
    public int handColor;
    public bool sign;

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

    /// <summary>Tout tient dans un entier pour les préférences et le réseau.</summary>
    public int Pack() =>
        (color & 31) | ((eyes & 7) << 5) | ((eyeColor & 7) << 8) | ((ears ? 1 : 0) << 11) |
        ((hand & 7) << 12) | ((handColor & 7) << 15) | ((sign ? 1 : 0) << 18);

    public static CharacterLook Unpack(int v) => new CharacterLook
    {
        color = v & 31,
        eyes = (v >> 5) & 7,
        eyeColor = (v >> 8) & 7,
        ears = ((v >> 11) & 1) == 1,
        hand = (v >> 12) & 7,
        handColor = (v >> 15) & 7,
        sign = ((v >> 18) & 1) == 1,
    };

    public static CharacterLook Default(int color) => new CharacterLook { color = color, ears = true };

    public static CharacterLook RandomFor(int color, System.Random rnd) => new CharacterLook
    {
        color = color,
        eyes = rnd.Next(EyeStyles.Length),
        eyeColor = rnd.Next(EyeColors.Length),
        ears = rnd.Next(3) != 0,
        hand = rnd.Next(HandStyles.Length),
        handColor = rnd.Next(HandColorValues.Length),
        sign = rnd.Next(5) < 2,
    };

    public static string CleanSign(string s)
    {
        s = (s ?? "").Trim();
        if (s.Length > 14) s = s.Substring(0, 14);
        return s;
    }
}
