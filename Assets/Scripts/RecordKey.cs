using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// Clé de transfert : un code court qui contient tes records de parcours et ton personnage.
/// Sur un autre PC, colle la clé : les records meilleurs que ceux du PC sont repris,
/// puis envoyés au classement mondial à la prochaine visite.
/// </summary>
public static class RecordKey
{
    const byte Version = 1;
    /// <summary>Parcours contenus dans la clé (toujours dans cet ordre).</summary>
    static readonly int[] Maps = { 5, 6, 7, 8, 9, 11 };
    const int None = 0xFFFFFF;
    // Alphabet sans I, L, O, U (pas de confusion avec 1 et 0)
    const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    const string Salt = "JeuDuChat-cle-records";

    public struct Content
    {
        public int look;
        public float[] times; // -1 = pas de record, même ordre que Maps
        public int Count { get { int n = 0; foreach (var t in times) if (t > 0f) n++; return n; } }
    }

    /// <summary>La clé de ce PC : records actuels et personnage.</summary>
    public static string Make(int look)
    {
        var data = new List<byte> { Version };
        data.AddRange(BitConverter.GetBytes(look));
        foreach (int m in Maps)
        {
            float best = ParkourRecords.Best(m);
            int cs = best > 0f ? Math.Min((int)Math.Round(best * 100f), None - 1) : None;
            data.Add((byte)(cs >> 16)); data.Add((byte)(cs >> 8)); data.Add((byte)cs);
        }
        uint h = Hash(data);
        data.Add((byte)(h >> 16)); data.Add((byte)(h >> 8)); data.Add((byte)h);
        string s = Encode(data.ToArray());
        var sb = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (i > 0 && i % 6 == 0) sb.Append('-');
            sb.Append(s[i]);
        }
        return sb.ToString();
    }

    /// <summary>Lit une clé collée. Renvoie faux (avec la raison) si elle est fausse ou abîmée.</summary>
    public static bool TryRead(string key, out Content content, out string error)
    {
        content = default;
        error = null;
        var clean = new StringBuilder();
        foreach (char ch in (key ?? "").ToUpperInvariant())
        {
            char c = ch == 'O' ? '0' : ch == 'I' || ch == 'L' ? '1' : ch;
            if (Alphabet.IndexOf(c) >= 0) clean.Append(c);
        }
        int bytes = 1 + 4 + Maps.Length * 3 + 3;
        if (clean.Length != (bytes * 8 + 4) / 5) { error = "Cette clé n'a pas la bonne longueur. Vérifie qu'elle est entière."; return false; }
        var data = Decode(clean.ToString(), bytes);
        if (data[0] != Version) { error = "Cette clé vient d'une autre version du jeu."; return false; }
        uint h = Hash(new List<byte>(data).GetRange(0, bytes - 3));
        if (data[bytes - 3] != (byte)(h >> 16) || data[bytes - 2] != (byte)(h >> 8) || data[bytes - 1] != (byte)h)
        { error = "Cette clé est fausse : une lettre a dû être mal recopiée."; return false; }
        content.look = BitConverter.ToInt32(data, 1);
        content.times = new float[Maps.Length];
        for (int i = 0; i < Maps.Length; i++)
        {
            int o = 5 + i * 3;
            int cs = (data[o] << 16) | (data[o + 1] << 8) | data[o + 2];
            content.times[i] = cs == None ? -1f : cs / 100f;
        }
        return true;
    }

    /// <summary>Reprend les records de la clé meilleurs que ceux de ce PC ; renvoie combien ont changé.</summary>
    public static int Apply(Content c)
    {
        int changed = 0;
        for (int i = 0; i < Maps.Length; i++)
        {
            float t = c.times[i];
            if (t <= 0f) continue;
            float best = ParkourRecords.Best(Maps[i]);
            if (best >= 0f && t >= best - 0.005f) continue;
            ParkourRecords.Import(Maps[i], t);
            OnlineLeaderboard.Invalidate(Maps[i]); // le classement relu enverra le nouveau record
            changed++;
        }
        return changed;
    }

    static uint Hash(List<byte> data)
    {
        uint h = 2166136261;
        foreach (char c in Salt) { h ^= c; h *= 16777619; }
        foreach (byte b in data) { h ^= b; h *= 16777619; }
        return h ^ (h >> 13);
    }

    static string Encode(byte[] data)
    {
        var sb = new StringBuilder();
        int buffer = 0, bits = 0;
        foreach (byte b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5) { sb.Append(Alphabet[(buffer >> (bits - 5)) & 31]); bits -= 5; }
        }
        if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }

    static byte[] Decode(string s, int length)
    {
        var data = new byte[length];
        int buffer = 0, bits = 0, n = 0;
        foreach (char c in s)
        {
            buffer = (buffer << 5) | Alphabet.IndexOf(c);
            bits += 5;
            if (bits >= 8 && n < length) { data[n++] = (byte)(buffer >> (bits - 8)); bits -= 8; }
        }
        return data;
    }
}
