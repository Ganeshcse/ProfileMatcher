using System.Text;

namespace ProfileMatcher.Core.Parsing;

public static class TextUtil
{
    /// <summary>
    /// Reduces a Telugu-English transliterated word to a rough phonetic key so that spelling variants
    /// (Dhanishta / Dhanista, Magha / Makha, Mrigasira / Mrugasira) produce the same key.
    /// </summary>
    public static string PhoneticKey(string? s)
    {
        if (string.IsNullOrWhiteSpace(s))
            return "";

        var sb = new StringBuilder();
        foreach (var ch in s.ToLowerInvariant())
        {
            if (char.IsLetter(ch))
                sb.Append(ch);
        }

        var t = sb.ToString();
        // Telugu / non-ASCII text is compared as-is.
        if (t.Any(c => c > 127))
            return t;

        t = t.Replace("sh", "s").Replace("th", "t").Replace("dh", "d").Replace("bh", "b")
             .Replace("kh", "k").Replace("gh", "g").Replace("ph", "p").Replace("jh", "j")
             .Replace("ch", "c").Replace("h", "")
             .Replace("w", "v").Replace("z", "s").Replace("q", "k")
             .Replace("ee", "i").Replace("oo", "u").Replace("aa", "a").Replace("ii", "i").Replace("uu", "u")
             .Replace("ru", "ri");

        // Collapse doubled consonants (Chitta -> Chita, Pubba -> Puba).
        var outSb = new StringBuilder();
        foreach (var ch in t)
        {
            if (outSb.Length > 0 && outSb[^1] == ch)
                continue;
            outSb.Append(ch);
        }

        return outSb.ToString();
    }

    public static int Levenshtein(string a, string b)
    {
        if (a == b) return 0;
        if (a.Length == 0) return b.Length;
        if (b.Length == 0) return a.Length;

        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) prev[j] = j;

        for (var i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }
            (prev, cur) = (cur, prev);
        }

        return prev[b.Length];
    }

    /// <summary>Lower-cases and removes "gothram/gotra" words so only the name remains.</summary>
    public static string CleanGothram(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "";
        var t = System.Text.RegularExpressions.Regex.Replace(raw, @"\b(swa|sva)?\s*(gothram|gotram|gotra|gothra|gotrah)\b", " ",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        t = System.Text.RegularExpressions.Regex.Replace(t, @"\(.*?\)", " ");
        return t.Trim(' ', ',', '.', '-', ':');
    }

    public static bool SameGothram(string? a, string? b)
    {
        var ka = PhoneticKey(CleanGothram(a));
        var kb = PhoneticKey(CleanGothram(b));
        if (ka.Length == 0 || kb.Length == 0)
            return false;
        if (ka == kb)
            return true;
        // One-letter OCR slip on longer names (Chaturbila / Chaturbilla).
        return Math.Min(ka.Length, kb.Length) >= 6 && Levenshtein(ka, kb) <= 1;
    }
}
