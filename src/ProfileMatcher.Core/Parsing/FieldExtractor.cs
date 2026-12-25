using System.Text;
using System.Text.RegularExpressions;

using ProfileMatcher.Core.Models;

namespace ProfileMatcher.Core.Parsing;

/// <summary>Canonical keys for the fields the application understands.</summary>
public static class F
{
    public const string Name = "Name";
    public const string FatherName = "FatherName";
    public const string MotherName = "MotherName";
    public const string Dob = "Dob";
    public const string Tob = "Tob";
    public const string Pob = "Pob";
    public const string Star = "Star";
    public const string Rasi = "Rasi";
    public const string Gothram = "Gothram";
    public const string MaternalGothram = "MaternalGothram";
    public const string Salary = "Salary";
    public const string Occupation = "Occupation";
    public const string JobDetails = "JobDetails";
    public const string Expectations = "Expectations";
    public const string References = "References";
    public const string Address = "Address";
    public const string Contact = "Contact";
    public const string Qualification = "Qualification";

    // Not modelled as dedicated properties; copied into OtherDetails under the display name below.
    public const string Height = "Height";
    public const string Complexion = "Complexion";
    public const string FatherOccupation = "FatherOccupation";
    public const string MotherOccupation = "MotherOccupation";
    public const string Siblings = "Siblings";
    public const string Caste = "Caste";
    public const string Religion = "Religion";
    public const string MaritalStatus = "MaritalStatus";
    public const string Gender = "Gender";
    public const string Property = "Property";
    public const string Landline = "Landline";
    public const string Email = "Email";

    public static readonly Dictionary<string, string> ExtraDisplayNames = new()
    {
        [Height] = "Height",
        [Complexion] = "Complexion",
        [FatherOccupation] = "Father's Occupation",
        [MotherOccupation] = "Mother's Occupation",
        [Siblings] = "Siblings",
        [Caste] = "Caste",
        [Religion] = "Religion",
        [MaritalStatus] = "Marital Status",
        [Property] = "Property",
        [Landline] = "Landline",
        [Email] = "Email",
    };
}

public sealed class ExtractedFields
{
    /// <summary>Fields recognised by label, keyed by <see cref="F"/> constants.</summary>
    public Dictionary<string, string> Fields { get; } = new();

    /// <summary>"Label : value" lines whose label is not one of the known ones.</summary>
    public Dictionary<string, string> Other { get; } = new();

    public List<string> PhoneNumbers { get; } = new();

    /// <summary>Number of lines that started with a recognised label. Used to judge OCR quality.</summary>
    public int LabelScore { get; set; }

    public string Get(string key) => Fields.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v : Models.Na.Value;
}

/// <summary>
/// Extracts "Label : value" pairs from free text produced by OCR, PDF, text or Word files.
/// Tolerates OCR damage such as a colon read as '$', '3' or '4', trailing garbage tokens and wrapped values.
/// </summary>
public static class FieldExtractor
{
    private static readonly (string Key, string[] Aliases)[] LabelTable =
    {
        (F.Name, new[] { "name", "full name", "candidate name", "groom name", "boy name", "boys name", "name of the boy", "name of the candidate", "bride name", "brides name", "name of the bride", "girl name", "girls name", "name of the girl", "పేరు" }),
        (F.FatherName, new[] { "father name", "fathers name", "name of father", "name of the father", "తండ్రి పేరు" }),
        (F.MotherName, new[] { "mother name", "mothers name", "name of mother", "name of the mother", "తల్లి పేరు" }),
        (F.FatherOccupation, new[] { "father occupation", "fathers occupation", "father profession", "fathers profession", "father job" }),
        (F.MotherOccupation, new[] { "mother occupation", "mothers occupation", "mother profession", "mothers profession" }),
        (F.Dob, new[] { "date of birth", "dob", "birth date", "born on", "పుట్టిన తేదీ" }),
        (F.Tob, new[] { "time of birth", "birth time", "tob" }),
        (F.Pob, new[] { "place of birth", "birth place", "pob" }),
        (F.Star, new[] { "star", "nakshatra", "nakshatram", "nakshatha", "nakshathra", "janma nakshatra", "janma star", "janma nakshatram", "నక్షత్రం" }),
        (F.Rasi, new[] { "rasi", "raasi", "rashi", "zodiac", "moon sign", "రాశి" }),
        (F.MaternalGothram, new[] { "maternal gothram", "maternal gotra", "maternal gotram", "maternal gothra", "maternal uncle gothram", "maternal uncle gotra", "maternal uncles gothram", "maternal uncles gotra",
            "uncles gothram", "uncle gothram", "uncles gotra", "uncle gotra", "uncles gotram", "menamama gothram", "menamamma gothram", "menamama gotram", "menamamma gotram", "menamama gotra", "menamamma gotra",
            "menamama", "menamamma", "mamayya gothram", "uncles", "uncle", "maternal", "మేనమామ గోత్రం" }),
        (F.Gothram, new[] { "gothram", "gotram", "gotra", "gothra", "paternal gothram", "paternal gotram", "paternal gotra", "paternal gothra", "gotralu", "gotrams", "swagothram", "swa gothram", "sva gothram", "swagotram", "swagotra", "swa gotram", "swa gotra", "self gothram", "own gothram", "గోత్రం", "స్వగోత్రం" }),
        (F.Salary, new[] { "salary", "package", "annual income", "annual salary", "annual package", "monthly salary", "monthly income", "income", "ctc", "salary per annum", "remuneration", "earnings", "జీతం" }),
        (F.Occupation, new[] { "occupation", "profession", "designation", "job/occupation", "job / occupation", "employment", "working as", "present occupation", "వృత్తి" }),
        (F.JobDetails, new[] { "job details", "job", "organization name", "organisation name", "organization", "organisation", "company name", "company", "employer", "working at", "working in", "place of work", "work location", "job location", "workplace" }),
        (F.Expectations, new[] { "expectations", "expectation", "partner expectations", "partner preference", "partner preferences", "preferences", "looking for", "expecting", "expectations from partner" }),
        (F.References, new[] { "references", "reference", "reference no", "reference details" }),
        (F.Address, new[] { "residential address", "permanent address", "present address", "contact address", "current address", "address", "residential", "residence", "native place", "native", "resident of", "residing at", "current location" }),
        (F.Contact, new[] { "groom contact no", "groom contact number", "groom contact", "groom mobile no", "groom mobile", "groom phone", "contact numbers", "contact number", "contact nos", "contact no", "contact", "phone numbers", "phone nos", "phone no", "phone", "mobile number", "mobile no", "mobile", "cell", "whatsapp", "whatsapp no", "ph no" }),
        (F.Qualification, new[] { "highest education", "educational qualification", "qualification", "education", "studies", "విద్య" }),
        (F.Height, new[] { "height" }),
        (F.Complexion, new[] { "complexion", "colour", "color" }),
        (F.Siblings, new[] { "siblings", "sibling", "total brothers", "total sisters" }),
        (F.Caste, new[] { "sub caste", "subcaste", "caste", "community" }),
        (F.Religion, new[] { "religion" }),
        (F.MaritalStatus, new[] { "marital status" }),
        (F.Gender, new[] { "gender", "sex" }),
        (F.Property, new[] { "property", "assets" }),
        (F.Landline, new[] { "t no", "tno", "landline", "telephone", "tel no" }),
        (F.Email, new[] { "email id", "email", "e-mail", "mail id" }),
    };

    /// <summary>Fields whose value may continue on the following unlabeled lines.</summary>
    private static readonly HashSet<string> MultiLine = new()
    {
        F.Address, F.References, F.Contact, F.Occupation, F.JobDetails, F.Expectations, F.Siblings, F.Property,
    };

    /// <summary>Fields where trailing OCR garbage tokens (e.g. "ae", "Pe", "=") are trimmed.</summary>
    private static readonly HashSet<string> CleanTrailing = new()
    {
        F.Name, F.FatherName, F.MotherName, F.Star, F.Rasi, F.Gothram, F.MaternalGothram,
    };

    /// <summary>Fields whose value is text, so a stray digit in front of it is OCR noise rather than data.</summary>
    private static readonly HashSet<string> TextKeys = new()
    {
        F.Name, F.FatherName, F.MotherName, F.Star, F.Rasi, F.Gothram, F.MaternalGothram, F.Occupation, F.JobDetails,
        F.Qualification, F.Pob, F.Caste, F.Religion, F.Complexion, F.MaritalStatus, F.Gender,
    };

    private static readonly (string Alias, string Key)[] SortedAliases = LabelTable
        .SelectMany(t => t.Aliases.Select(a => (Alias: a, t.Key)))
        .OrderByDescending(x => x.Alias.Length)
        .ToArray();

    private static readonly Regex HeadingRegex = new(
        @"^\W*(personal|family|contact|professional|education|educational|other|horoscope|astro|astrological|birth|additional|basic|religious|physical)\s+(details|profile|information|info|particulars)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex GenericLabelRegex = new(
        @"^\s*(?<label>[A-Za-z][A-Za-z .'/()&-]{1,30}?)\s*:\s*(?<value>\S.*)$",
        RegexOptions.Compiled);

    private static readonly Regex PhoneRegex = new(
        @"(?<![\d])(?:\+?91[\s-]?)?(?<n>[6-9]\d{9})(?!\d)", RegexOptions.Compiled);

    private static readonly Regex SplitPhoneRegex = new(
        @"(?<![\d])(?<a>[6-9]\d{4})[\s-](?<b>\d{5})(?!\d)", RegexOptions.Compiled);

    private static readonly HashSet<string> ShortWordsToKeep = new(StringComparer.OrdinalIgnoreCase)
    {
        "in", "at", "of", "to", "am", "pm", "pa", "cm", "ft", "rd", "st", "nd", "th", "mr", "dr", "sri", "sr", "jr", "by", "on", "no", "nr", "or", "as", "up", "ms", "ex", "ac", "cr",
    };

    public static ExtractedFields Extract(string text)
    {
        var result = new ExtractedFields();
        var lines = text.Replace("\r", "").Split('\n');

        string? section = null;
        string? lastKey = null;           // last labelled field, for continuation lines
        string? lastFamilyKey = null;     // FatherName / MotherName, for the "Occupation" that follows
        var nameContinuationUsed = false;

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
                continue;

            if (HeadingRegex.IsMatch(line))
            {
                var m = Regex.Match(line, @"^\W*(?<s>[A-Za-z]+)");
                section = m.Groups["s"].Value.ToLowerInvariant();
                lastKey = null;
                continue;
            }

            if (TryMatchLabel(line, out var key, out var value, out var asciiLabel))
            {
                result.LabelScore++;

                // The "Occupation" under Father's Name / Mother's Name belongs to the parent.
                if (key is F.Occupation or F.JobDetails && section == "family" && lastFamilyKey is not null)
                    key = lastFamilyKey == F.FatherName ? F.FatherOccupation : F.MotherOccupation;
                else if (key is F.Occupation && section == "family")
                    key = F.FatherOccupation;

                if (key is F.FatherName or F.MotherName)
                    lastFamilyKey = key;

                // "Bride Name" / "Girl's Name" tell us this is a girl's profile even without a Gender line.
                if (key == F.Name && !result.Fields.ContainsKey(F.Gender))
                {
                    var head = line.TrimStart().ToLowerInvariant();
                    if (head.StartsWith("bride") || head.StartsWith("name of the bride") || head.StartsWith("girl") || head.StartsWith("name of the girl"))
                        result.Fields[F.Gender] = "Female";
                }

                value = TrimGarbage(StripNoise(value, asciiLabel));

                nameContinuationUsed = false;
                Store(result, key, value);
                lastKey = key;
                continue;
            }

            // "Label : value" with a label we do not know: keep it, the requirement asks for other details too.
            var g = GenericLabelRegex.Match(line);
            if (g.Success && LooksLikeLabel(g.Groups["label"].Value) && Regex.Matches(g.Groups["value"].Value, @"[\p{L}\d]").Count >= 2)
            {
                // A stray single letter in front ("Z Email ID") is scan noise.
                var label = Regex.Replace(g.Groups["label"].Value.Trim(), @"^(?:[A-Za-z]\s+)+(?=\S{2,})", "");
                label = Regex.Replace(label, @"\s+", " ");
                var value2 = TrimGarbage(StripNoise(g.Groups["value"].Value.Trim(), true));
                if (!result.Other.ContainsKey(label))
                    result.Other[label] = value2;
                lastKey = null;
                continue;
            }

            // Unlabeled line: continuation of a wrapped value.
            if (lastKey is null)
                continue;

            if ((lastKey is F.Name or F.FatherName) && !nameContinuationUsed)
            {
                // A long name wrapped onto the next line, e.g. "Venkata Ayyappa" / "Palakurthi | garbage".
                // A line with digits ("Date of Birt 29 July 1994") is the next field with a damaged label, not part of the name.
                var extra = line.Any(char.IsDigit) ? "" : LeadingCapitalisedWords(line);
                nameContinuationUsed = true;
                if (extra.Length > 0)
                    result.Fields[lastKey] = result.Fields[lastKey] + " " + extra;
                lastKey = null;
                continue;
            }

            if (MultiLine.Contains(lastKey) && Regex.Matches(line, @"[\p{L}\d]").Count >= 3)
            {
                line = TrimGarbage(StripNoise(line, true)).Trim(',', ' ');
                if (Regex.Matches(line, @"[\p{L}\d]").Count < 3)
                    continue;
                var existing = result.Fields.TryGetValue(lastKey, out var cur) ? cur : "";
                result.Fields[lastKey] = existing.Length == 0 ? line : existing.TrimEnd(',', ' ', ';') + (lastKey == F.Address ? ", " : "; ") + line;
            }
        }

        foreach (var m in SplitPhoneRegex.Matches(text).Cast<Match>())
            AddPhone(result, m.Groups["a"].Value + m.Groups["b"].Value);
        foreach (var m in PhoneRegex.Matches(text).Cast<Match>())
            AddPhone(result, m.Groups["n"].Value);

        return result;
    }

    /// <summary>Number of lines that start with a known label. Cheap quality score for OCR output.</summary>
    public static int ScoreLabels(string text)
    {
        var score = 0;
        foreach (var line in text.Replace("\r", "").Split('\n'))
        {
            if (TryMatchLabel(line.Trim(), out _, out _, out _))
                score++;
        }
        return score;
    }

    public static List<string> FindPhones(string text)
    {
        var tmp = new ExtractedFields();
        foreach (var m in SplitPhoneRegex.Matches(text).Cast<Match>())
            AddPhone(tmp, m.Groups["a"].Value + m.Groups["b"].Value);
        foreach (var m in PhoneRegex.Matches(text).Cast<Match>())
            AddPhone(tmp, m.Groups["n"].Value);
        return tmp.PhoneNumbers;
    }

    private static void AddPhone(ExtractedFields r, string number)
    {
        if (!r.PhoneNumbers.Contains(number))
            r.PhoneNumbers.Add(number);
    }

    private static void Store(ExtractedFields r, string key, string value)
    {
        if (!r.Fields.TryGetValue(key, out var existing) || string.IsNullOrWhiteSpace(existing))
        {
            r.Fields[key] = value;
            return;
        }

        if (value.Length == 0)
            return;

        // A second "Gothram" line (e.g. "Uncle's Gothram" read without its prefix) is the maternal gothram.
        if (key == F.Gothram && !r.Fields.ContainsKey(F.MaternalGothram) && !value.Equals(existing, StringComparison.OrdinalIgnoreCase))
        {
            r.Fields[F.MaternalGothram] = value;
            return;
        }

        // Same key twice: join multi-line style fields (Residential + Address), otherwise keep the first.
        if (MultiLine.Contains(key))
            r.Fields[key] = existing.TrimEnd(',', ' ', ';') + (key == F.Address ? ", " : "; ") + value;
        else
            r.Other[$"{key} (2)"] = value;
    }

    private static bool LooksLikeLabel(string label) =>
        label.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 4 && !Regex.IsMatch(label, @"\d");

    /// <summary>
    /// Matches the start of a line against the alias table. When the picture has a photo or a pattern next to the text, the
    /// line starts with a few scan-noise tokens ("య నా. Name : Sainath"); up to four of those are skipped.
    /// </summary>
    private static bool TryMatchLabel(string line, out string key, out string value, out bool asciiLabel)
    {
        if (TryMatchLabelAt(line, out key, out value, out asciiLabel))
            return true;

        var tokens = Regex.Matches(line, @"\S+");
        for (var t = 1; t <= Math.Min(4, tokens.Count - 1); t++)
        {
            var skipped = tokens[t - 1].Value;
            var noise = skipped.Any(c => c >= 0x0C00 && c <= 0x0C7F) || skipped.Count(char.IsLetterOrDigit) <= 3;
            if (!noise)
                break;
            if (TryMatchLabelAt(line.Substring(tokens[t].Index), out key, out value, out asciiLabel))
                return true;
        }

        key = "";
        value = "";
        asciiLabel = true;
        return false;
    }

    /// <summary>Matches the start of a line against the alias table, ignoring case, apostrophes and dots.</summary>
    private static bool TryMatchLabelAt(string line, out string key, out string value, out bool asciiLabel)
    {
        key = "";
        value = "";
        asciiLabel = true;

        // Build a comparison view of the line without apostrophes/dots, remembering original positions.
        var chars = new List<(char C, int Idx)>(line.Length);
        var lastWasSpace = true; // skips leading spaces and bullet characters
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch is '\'' or '’' or '‘' or '`' or '.')
                continue;
            if (char.IsWhiteSpace(ch))
            {
                if (!lastWasSpace)
                    chars.Add((' ', i));
                lastWasSpace = true;
                continue;
            }
            if (chars.Count == 0 && !char.IsLetter(ch))
                continue; // leading bullets / punctuation
            chars.Add((char.ToLowerInvariant(ch), i));
            lastWasSpace = false;
        }

        foreach (var (alias, k) in SortedAliases)
        {
            if (chars.Count < alias.Length)
                continue;

            var ok = true;
            for (var i = 0; i < alias.Length; i++)
            {
                if (chars[i].C != char.ToLowerInvariant(alias[i]))
                {
                    ok = false;
                    break;
                }
            }
            if (!ok)
                continue;

            // The alias must end at a word boundary.
            if (chars.Count > alias.Length)
            {
                var next = chars[alias.Length].C;
                if (char.IsLetter(next) && alias[^1] < 128)
                    continue;
            }

            var end = chars[alias.Length - 1].Idx + 1;
            var rest = line.Substring(end);
            var sep = Regex.Match(rest, @"^[.\s]*(?<sep>[:;=|>$\-–—])?\s*");
            var v = rest.Substring(sep.Length);
            // "Package $150K": here the '$' is a dollar sign, not a colon read wrongly.
            if (k == F.Salary && sep.Groups["sep"].Value == "$" && v.Length > 0 && char.IsDigit(v[0]))
                v = "$" + v;
            if (!sep.Groups["sep"].Success)
            {
                // OCR often reads ':' as '3' or '4'.
                // Digits are legitimate at the start of numeric fields, so only strip where the field is text,
                // or where a date/time follows ("Date of Birth 4 07-04-1994").
                var stray = Regex.Match(v, @"^[2-4]\s+(?=\S)");
                if (stray.Success && (TextKeys.Contains(k) || Regex.IsMatch(v.Substring(stray.Length), @"^\d{1,2}[-/.:]\d{1,2}")))
                    v = v.Substring(stray.Length);
            }

            key = k;
            asciiLabel = alias.All(c => c < 128);
            value = v.Trim();
            return true;
        }

        return TryMatchFuzzyLabel(line, chars, out key, out value, out asciiLabel);
    }

    /// <summary>
    /// A long label with one wrong, missing or extra letter ("Date of Birt", "Time of Girth") still counts as the label,
    /// as long as it is followed by a space or separator.
    /// </summary>
    private static bool TryMatchFuzzyLabel(string line, List<(char C, int Idx)> chars, out string key, out string value, out bool asciiLabel)
    {
        key = "";
        value = "";
        asciiLabel = true;

        foreach (var (alias, k) in SortedAliases)
        {
            if (alias.Length < 9 || alias.Any(c => c >= 128))
                continue;

            for (var len = alias.Length - 1; len <= alias.Length + 1; len++)
            {
                if (chars.Count < len)
                    continue;
                if (chars.Count > len && char.IsLetter(chars[len].C))
                    continue;

                var prefix = new string(chars.Take(len).Select(c => c.C).ToArray());
                if (prefix[..3] != alias[..3] || EditDistance(prefix, alias) > 1)
                    continue;

                var rest = line.Substring(chars[len - 1].Idx + 1);
                var sep = Regex.Match(rest, @"^[.\s]*(?<sep>[:;=|>$\-–—])?\s*");
                key = k;
                value = rest.Substring(sep.Length).Trim();
                return true;
            }
        }
        return false;
    }

    private static int EditDistance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
            for (var j = 1; j <= b.Length; j++)
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
        return d[a.Length, b.Length];
    }

    /// <summary>
    /// On an English-labelled line, Telugu-script fragments next to English words are background text read as noise.
    /// A value that is entirely Telugu is kept.
    /// </summary>
    private static string StripNoise(string value, bool asciiLabel)
    {
        if (!asciiLabel)
            return value;
        var tokens = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var kept = tokens.Where(t => !t.Any(c => c >= 0x0C00 && c <= 0x0C7F)).ToArray();
        return kept.Length == 0 ? value : string.Join(" ", kept);
    }

    /// <summary>
    /// Cuts a value at the first scan-noise token ("ae", "|", "{", stray Telugu), keeping at least the first word.
    /// Everything after noise on the same line is background text read as characters.
    /// </summary>
    private static string TrimGarbage(string value)
    {
        var tokens = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var kept = new List<string>();
        for (var i = 0; i < tokens.Length; i++)
        {
            if (i > 0 && IsGarbage(tokens[i]))
                break;
            kept.Add(tokens[i]);
        }
        return string.Join(" ", kept).Trim(' ', '|', '=', ',', ';', '~', '-', '—');
    }

    private const string NoiseSymbols = "|=_~[]{}\\<>!©«»‘’“”*^`¢¥£§¶•°";

    private static bool IsGarbage(string token)
    {
        var core = token.Trim(',', '.', ')', '(', ':', ';');
        if (core.Length == 0)
            return token.All(c => c == '.'); // a lone "." is a speck; other punctuation is trimmed at the ends later

        if (token.All(c => NoiseSymbols.Contains(c)))
            return true;

        var letters = core.Count(char.IsLetterOrDigit);
        if (letters == 0)
            return false; // "&", "-", "/" are real

        if (ShortWordsToKeep.Contains(core))
            return false;

        // Short fragments ("ae", "Pe", "a") are scan noise; a lone capital is a real initial; digits are data.
        var isInitial = Regex.IsMatch(core, @"^[A-Z]{1,2}$"); // "K", "EY", "HP"
        if (letters <= 2 && !isInitial && !core.Any(char.IsDigit))
            return true;

        // Telugu background text read as odd fragments.
        return core.Any(c => c >= 0x0C00 && c <= 0x0C7F) && letters <= 4;
    }

    private static string LeadingCapitalisedWords(string line)
    {
        var words = new List<string>();
        foreach (var token in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Regex.IsMatch(token, @"^[A-Z][A-Za-z.]{2,}$"))
                words.Add(token);
            else
                break;
        }
        return string.Join(" ", words);
    }
}
