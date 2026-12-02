using UnityEngine;

/// <summary>Sons générés par le code (pas besoin de fichiers audio).</summary>
public static class Sfx
{
    static AudioClip clap, whoosh, boom, step, beep, land, chime, record, boost, grind;

    public static AudioClip Clap => clap != null ? clap : (clap = Noise("Claque", 0.14f, 42f, 1f, 0f));
    public static AudioClip Whoosh => whoosh != null ? whoosh : (whoosh = Noise("Souffle", 0.2f, 12f, 1.2f, 0.88f));
    public static AudioClip Boom => boom != null ? boom : (boom = Noise("Boum", 0.9f, 5f, 1.6f, 0.93f));
    public static AudioClip Step => step != null ? step : (step = Noise("Pas", 0.05f, 70f, 0.5f, 0.6f));
    public static AudioClip Land => land != null ? land : (land = Noise("Atterrissage", 0.12f, 30f, 0.9f, 0.8f));
    public static AudioClip Beep => beep != null ? beep : (beep = Tone("Bip", 0.07f, 1320f, 0.5f));
    public static AudioClip Chime => chime != null ? chime : (chime = Arpeggio("Carillon", new[] { 784f, 988f, 1175f }, 0.09f, 0.45f));
    public static AudioClip Record => record != null ? record : (record = Arpeggio("Record", new[] { 523f, 659f, 784f, 1047f, 1319f }, 0.1f, 0.5f));
    public static AudioClip Boost => boost != null ? boost : (boost = Sweep("Accélération", 0.35f, 220f, 900f, 0.4f));
    public static AudioClip Grind => grind != null ? grind : (grind = Noise("Grind", 0.08f, 8f, 0.35f, 0.2f));

    /// <summary>Petite mélodie de notes enchaînées.</summary>
    static AudioClip Arpeggio(string name, float[] notes, float noteLen, float gain)
    {
        const int rate = 44100;
        int per = Mathf.CeilToInt(rate * noteLen);
        int tail = rate / 4;
        var data = new float[per * notes.Length + tail];
        for (int k = 0; k < notes.Length; k++)
        {
            for (int i = 0; i < per + tail && k * per + i < data.Length; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Clamp01(t / 0.004f) * Mathf.Exp(-t * 7f);
                data[k * per + i] += Mathf.Sin(2f * Mathf.PI * notes[k] * t) * env * gain * 0.6f;
            }
        }
        var clip = AudioClip.Create(name, data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    /// <summary>Son qui monte (accélération).</summary>
    static AudioClip Sweep(string name, float length, float f0, float f1, float gain)
    {
        const int rate = 44100;
        int n = Mathf.CeilToInt(rate * length);
        var data = new float[n];
        float phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            phase += 2f * Mathf.PI * Mathf.Lerp(f0, f1, t * t) / rate;
            float env = Mathf.Clamp01(t * 20f) * (1f - t);
            data[i] = (Mathf.Sin(phase) > 0f ? 1f : -1f) * env * gain * 0.35f;
        }
        var clip = AudioClip.Create(name, n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static AudioClip Noise(string name, float length, float decay, float gain, float smooth)
    {
        const int rate = 44100;
        int n = Mathf.CeilToInt(rate * length);
        var data = new float[n];
        var rnd = new System.Random(name.Length * 7919);
        float prev = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float attack = Mathf.Clamp01(t / 0.003f);
            float env = attack * Mathf.Exp(-t * decay);
            float noise = (float)(rnd.NextDouble() * 2.0 - 1.0);
            prev = Mathf.Lerp(noise, prev, smooth);
            data[i] = Mathf.Clamp(prev * env * gain, -1f, 1f);
        }
        var clip = AudioClip.Create(name, n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static AudioClip Tone(string name, float length, float freq, float gain)
    {
        const int rate = 44100;
        int n = Mathf.CeilToInt(rate * length);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float env = Mathf.Clamp01(t / 0.004f) * Mathf.Clamp01((length - t) / 0.01f);
            data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * gain;
        }
        var clip = AudioClip.Create(name, n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
