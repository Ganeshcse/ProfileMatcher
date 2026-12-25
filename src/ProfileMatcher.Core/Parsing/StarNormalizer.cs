using System.Text.RegularExpressions;

using ProfileMatcher.Core.Models;

namespace ProfileMatcher.Core.Parsing;

/// <summary>Maps the many spellings of the 27 nakshatras (English and Telugu) to one canonical name.</summary>
public static class StarNormalizer
{
    private static readonly (string Canonical, string[] Aliases)[] Table =
    {
        ("Ashwini", new[] { "Ashwini", "Aswini", "Asvini", "Ashvini", "అశ్విని" }),
        ("Bharani", new[] { "Bharani", "Barani", "భరణి" }),
        ("Krittika", new[] { "Krittika", "Kruthika", "Karthika", "Kartika", "Krithika", "కృత్తిక" }),
        ("Rohini", new[] { "Rohini", "రోహిణి" }),
        ("Mrigashira", new[] { "Mrigashira", "Mrugasira", "Mrigasira", "Mrugashira", "Mrigasirsha", "మృగశిర" }),
        ("Ardra", new[] { "Ardra", "Arudra", "Aridra", "ఆర్ద్ర" }),
        ("Punarvasu", new[] { "Punarvasu", "Punarpoosam", "Punarvasuvu", "పునర్వసు" }),
        ("Pushyami", new[] { "Pushyami", "Pushya", "Pushyam", "Pushami", "Pooshyami", "పుష్యమి" }),
        ("Ashlesha", new[] { "Ashlesha", "Aslesha", "Ayilyam", "ఆశ్లేష" }),
        ("Makha", new[] { "Makha", "Magha", "Maga", "Makham", "మఖ" }),
        ("Pubba", new[] { "Pubba", "Purva Phalguni", "Purvaphalguni", "Pubha", "Poorva Phalguni", "Purva Phalguna", "పుబ్బ" }),
        ("Uttara", new[] { "Uttara", "Uttara Phalguni", "Uttaraphalguni", "Uttara Phalguna", "ఉత్తర" }),
        ("Hasta", new[] { "Hasta", "Hastha", "హస్త" }),
        ("Chitta", new[] { "Chitta", "Chittha", "Chitra", "చిత్త" }),
        ("Swati", new[] { "Swati", "Svati", "Swathi", "Swaathi", "స్వాతి" }),
        ("Vishakha", new[] { "Vishakha", "Visakha", "Vishaka", "Visaka", "విశాఖ" }),
        ("Anuradha", new[] { "Anuradha", "Anooradha", "Anuradha", "అనూరాధ" }),
        ("Jyeshtha", new[] { "Jyeshtha", "Jyeshta", "Jyestha", "Jyeshtaa", "Kettai", "జ్యేష్ఠ" }),
        ("Moola", new[] { "Moola", "Mula", "Mool", "Moolam", "మూల" }),
        ("Purvashada", new[] { "Purvashada", "Poorvashada", "Purvashadha", "Purva Ashada", "Purva Shada", "Poorvashadha", "Pooradam", "పూర్వాషాఢ" }),
        ("Uttarashada", new[] { "Uttarashada", "Uttarashadha", "Uttara Ashada", "Uttara Shada", "ఉత్తరాషాఢ" }),
        ("Shravana", new[] { "Shravana", "Sravana", "Sravanam", "Shravanam", "Thiruvonam", "శ్రవణం" }),
        ("Dhanishta", new[] { "Dhanishta", "Dhanista", "Dhanishtha", "Dhanistha", "Dhanishtaa", "ధనిష్ఠ" }),
        ("Shatabhisha", new[] { "Shatabhisha", "Satabhisham", "Sathabisham", "Shatabisha", "Satabhisha", "Shathabhisham", "Shatabhishak", "Satabisha", "శతభిషం" }),
        ("Purvabhadra", new[] { "Purvabhadra", "Poorvabhadra", "Purvabhadrapada", "Purva Bhadra", "Purvaproshthapada", "Purvabadhra", "Purva Bhadrapada", "పూర్వాభాద్ర" }),
        ("Uttarabhadra", new[] { "Uttarabhadra", "Uttarabadhra", "Uttarabhadrapada", "Uttara Bhadra", "Uttaraproshthapada", "Uttara Bhadrapada", "ఉత్తరాభాద్ర" }),
        ("Revati", new[] { "Revati", "Revathi", "రేవతి" }),
    };

    private static readonly Dictionary<string, string> KeyToCanonical = BuildIndex();

    private static Dictionary<string, string> BuildIndex()
    {
        var map = new Dictionary<string, string>();
        foreach (var (canonical, aliases) in Table)
        {
            foreach (var alias in aliases.Append(canonical))
            {
                var key = TextUtil.PhoneticKey(alias);
                if (key.Length == 0)
                    continue;
                if (map.TryGetValue(key, out var existing) && existing != canonical)
                    throw new InvalidOperationException($"Nakshatra alias key clash: '{alias}' ({canonical}) vs {existing}");
                map[key] = canonical;
            }
        }
        return map;
    }

    public static IReadOnlyList<string> CanonicalNames => Table.Select(t => t.Canonical).ToList();

    /// <summary>Returns the canonical nakshatra name, or null when the text cannot be mapped.</summary>
    public static string? Normalize(string? raw)
    {
        if (Na.IsNa(raw))
            return null;

        var text = Clean(raw!);
        if (text.Length == 0)
            return null;

        var words = text.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
        var candidates = new List<string>();
        for (var n = Math.Min(3, words.Length); n >= 1; n--)
            candidates.Add(string.Join(" ", words.Take(n)));

        foreach (var c in candidates)
        {
            if (KeyToCanonical.TryGetValue(TextUtil.PhoneticKey(c), out var exact))
                return exact;
        }

        // Fuzzy: a single-character slip, accepted only when the nearest alias is unique.
        foreach (var c in candidates)
        {
            var key = TextUtil.PhoneticKey(c);
            if (key.Length < 5)
                continue;
            var best = KeyToCanonical
                .Select(kv => (kv.Value, Dist: TextUtil.Levenshtein(key, kv.Key)))
                .Where(x => x.Dist <= 1)
                .GroupBy(x => x.Value)
                .ToList();
            if (best.Count == 1)
                return best[0].Key;
        }

        return null;
    }

    public static bool InList(string? star, IEnumerable<string> matchingStars)
    {
        var s = Normalize(star);
        if (s is null)
            return false;
        return matchingStars.Select(Normalize).Any(m => m == s);
    }

    private static string Clean(string raw)
    {
        var t = Regex.Replace(raw, @"\(.*?\)", " ");
        t = Regex.Replace(t, @"\b\d+\s*(st|nd|rd|th)?\s*(step|pada|padam|paadam|padham|charan\w*|quarter)\b", " ", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"\b(star|nakshatra|nakshatram|nakshatha)\b", " ", RegexOptions.IgnoreCase);
        // Take only the first segment of "Rohini, 2nd step" / "Rohini / Mrigasira".
        t = Regex.Split(t, @"[,;/]")[0];
        t = Regex.Replace(t, @"[\d.]+", " ");
        return Regex.Replace(t, @"\s+", " ").Trim();
    }
}
