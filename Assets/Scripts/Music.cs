using UnityEngine;

/// <summary>
/// Musique de fond composée par le code (pas de fichier audio) : basse, arpèges, grosse caisse et charleston,
/// une boucle de 8 mesures en la mineur.
/// </summary>
public static class Music
{
    static AudioSource source;
    static float volume = 0.3f;

    public static float Volume
    {
        get => volume;
        set
        {
            volume = Mathf.Clamp01(value);
            if (source) source.volume = volume;
        }
    }

    /// <summary>Lance la musique (une seule fois, elle tourne en boucle).</summary>
    public static void Ensure()
    {
        if (source != null || Application.isBatchMode) return;
        var go = new GameObject("Musique");
        Object.DontDestroyOnLoad(go);
        source = go.AddComponent<AudioSource>();
        source.clip = Build();
        source.loop = true;
        source.spatialBlend = 0f;
        source.volume = volume;
        source.Play();
    }

    static float Freq(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);

    static AudioClip Build()
    {
        const int rate = 22050;
        const float bpm = 124f;
        float beat = 60f / bpm;
        const int beats = 32;
        int n = Mathf.CeilToInt(rate * beat * beats);
        var d = new float[n];
        // La mineur, Fa, Do, Sol : deux mesures chacun
        int[][] chords = { new[] { 57, 60, 64 }, new[] { 53, 57, 60 }, new[] { 48, 52, 55 }, new[] { 55, 59, 62 } };
        var rnd = new System.Random(7);

        void Add(float start, float length, System.Func<float, float> wave)
        {
            int s0 = Mathf.FloorToInt(start * rate);
            int len = Mathf.CeilToInt(length * rate);
            for (int i = 0; i < len; i++)
            {
                int k = (s0 + i) % n; // la fin déborde sur le début : boucle sans coupure
                d[k] += wave(i / (float)rate);
            }
        }

        for (int b = 0; b < beats; b++)
        {
            float t0 = b * beat;
            var chord = chords[(b / 8) % 4];

            // Grosse caisse sur chaque temps
            Add(t0, 0.18f, t =>
            {
                float f = Mathf.Lerp(110f, 45f, Mathf.Clamp01(t / 0.12f));
                return Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 18f) * 0.55f;
            });

            // Charleston sur les contretemps
            Add(t0 + beat / 2f, 0.04f, t => (float)(rnd.NextDouble() * 2 - 1) * Mathf.Exp(-t * 90f) * 0.12f);

            // Basse en croches (fondamentale, une octave en dessous)
            for (int e = 0; e < 2; e++)
            {
                float f = Freq(chord[0] - 12);
                Add(t0 + e * beat / 2f, beat / 2f, t =>
                {
                    float ph = (f * t) % 1f;
                    return (ph < 0.3f ? 1f : -1f) * Mathf.Exp(-t * 5f) * 0.13f;
                });
            }

            // Arpèges en doubles croches
            for (int s = 0; s < 4; s++)
            {
                int note = chord[(b * 4 + s) % 3] + 12;
                float f = Freq(note);
                Add(t0 + s * beat / 4f, beat / 4f, t =>
                {
                    float ph = (f * t) % 1f;
                    float tri = 4f * Mathf.Abs(ph - 0.5f) - 1f;
                    return tri * Mathf.Exp(-t * 9f) * 0.08f;
                });
            }
        }

        for (int i = 0; i < n; i++) d[i] = (float)System.Math.Tanh(d[i] * 1.3f) * 0.8f;
        var clip = AudioClip.Create("Musique", n, 1, rate, false);
        clip.SetData(d, 0);
        return clip;
    }
}
