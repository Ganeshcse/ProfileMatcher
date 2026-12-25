using System.Text.RegularExpressions;
using ProfileMatcher.Core.Models;
using ProfileMatcher.Core.Parsing;
using ProfileMatcher.Core.Storage;
using Serilog;

namespace ProfileMatcher.Core.Matching;

public sealed record DuplicateMatch(StoredProfile Original, string Reason);

/// <summary>
/// Recognises a profile that has been received before. Two ways:
/// 1. The file is byte-for-byte the same as the original file of a filed profile.
/// 2. The details say it is the same person: two independent details agree (name + date of birth, name + a phone number,
///    or, when a name cannot be read, date of birth + a phone number). One shared detail is never enough, so two brothers
///    who share a father's phone number, or two people with a common name, are not mixed up.
/// When several profiles match, the one processed first (the oldest) is the original.
/// Profiles already in the Duplicate folder are never used as the original.
/// </summary>
public sealed class DuplicateDetector
{
    private static readonly HashSet<string> Honorifics = new(StringComparer.OrdinalIgnoreCase) { "sri", "shri", "smt", "mr", "dr", "chi", "chiranjeevi" };

    private sealed class Entry
    {
        public required StoredProfile Stored { get; init; }
        public string? Hash { get; init; }
        public required List<string> NameKeys { get; init; }
        public string? Dob { get; init; }
        public required HashSet<string> Phones { get; init; }
    }

    private readonly List<Entry> _entries = new();

    public int Count => _entries.Count;

    public static DuplicateDetector Build(IEnumerable<StoredProfile> existing, ILogger log)
    {
        var d = new DuplicateDetector();
        foreach (var s in existing.Where(s => s.Profile.Category != ProfileCategory.Duplicate))
        {
            try { d.Add(s); }
            catch (Exception ex)
            {
                log.Warning("File: {File:l} | Groom: {Groom:l} | Stage: Index for duplicate check | Error: {Error:l}", s.JsonPath, s.Profile.FullName, ex.Message);
            }
        }
        return d;
    }

    /// <summary>Adds a profile so that later files in the same run can be compared with it.</summary>
    public void Add(StoredProfile stored)
    {
        var p = stored.Profile;
        var hash = p.SourceFileHash;
        if (hash is null && stored.SourcePath is { } path && File.Exists(path))
        {
            try { hash = FileHasher.Sha256(path); }
            catch { /* a file we cannot read just cannot be matched by content */ }
        }

        _entries.Add(new Entry
        {
            Stored = stored,
            Hash = hash,
            NameKeys = NameKeysOf(p.FullName),
            Dob = NormalizeDob(p.DateOfBirth),
            Phones = PhonesOf(p),
        });
    }

    public DuplicateMatch? FindByHash(string hash)
    {
        var hit = _entries.Where(e => e.Hash is not null && e.Hash.Equals(hash, StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.Stored.Profile.ProcessedOn).FirstOrDefault();
        return hit is null ? null : new DuplicateMatch(hit.Stored, $"The file is identical to the original file of {Describe(hit.Stored)}.");
    }

    public DuplicateMatch? FindByIdentity(GroomProfile g)
    {
        var names = NameKeysOf(g.FullName);
        var dob = NormalizeDob(g.DateOfBirth);
        var phones = PhonesOf(g);

        DuplicateMatch? best = null;
        DateTime bestTime = DateTime.MaxValue;

        foreach (var e in _entries)
        {
            var reason = Compare(names, dob, phones, e);
            if (reason is null)
                continue;
            if (e.Stored.Profile.ProcessedOn < bestTime)
            {
                bestTime = e.Stored.Profile.ProcessedOn;
                best = new DuplicateMatch(e.Stored, $"{reason} {Describe(e.Stored)}.");
            }
        }
        return best;
    }

    private static string? Compare(List<string> names, string? dob, HashSet<string> phones, Entry e)
    {
        var bothNames = names.Count > 0 && e.NameKeys.Count > 0;
        var nameMatch = bothNames && NamesMatch(names, e.NameKeys);
        var dobMatch = dob is not null && e.Dob is not null && dob == e.Dob;
        var phoneMatch = phones.Overlaps(e.Phones);

        if (nameMatch && dobMatch) return "Same name and date of birth as";
        if (nameMatch && phoneMatch) return "Same name and phone number as";
        // Without a readable name on either side, date of birth plus phone number still identify a person.
        if (!bothNames && dobMatch && phoneMatch) return "Same date of birth and phone number (name not readable) as";
        return null;
    }

    private static string Describe(StoredProfile s) =>
        $"'{s.Profile.FullName}' ({s.Profile.Category.Display()} \\ {s.SubFolder})";

    // ---------------------------------------------------------------- normalising

    /// <summary>Name words without initials and titles, as sound keys ("Chi. P. Venkata Rao" -> venkata, rao).</summary>
    public static List<string> NameKeysOf(string? name)
    {
        if (Na.IsNa(name))
            return new List<string>();

        return Regex.Split(name!, @"[^\p{L}]+")
            .Where(t => t.Length >= 2 && !Honorifics.Contains(t))
            .Select(TextUtil.PhoneticKey)
            .Where(k => k.Length > 0)
            .ToList();
    }

    /// <summary>The words of the shorter name must all appear in the longer one (order does not matter; one-letter OCR slips are allowed).</summary>
    private static bool NamesMatch(List<string> a, List<string> b)
    {
        var (small, large) = a.Count <= b.Count ? (a, b) : (b, a);
        return small.All(s => large.Any(l => l == s || (Math.Min(l.Length, s.Length) >= 6 && TextUtil.Levenshtein(l, s) <= 1)));
    }

    /// <summary>dd-mm-yyyy in any separator, as ddMMyy. The year is compared on its last two digits.</summary>
    public static string? NormalizeDob(string? dob)
    {
        if (Na.IsNa(dob))
            return null;
        var m = Regex.Match(dob!, @"(?<d>\d{1,2})\s*[-/.]\s*(?<m>\d{1,2})\s*[-/.]\s*(?<y>\d{2,4})");
        if (!m.Success)
        {
            // "29 July 1994"
            return Parsing.DateParser.TryParseDayFirst(dob) is { } d ? $"{d.Day:00}{d.Month:00}{d.Year % 100:00}" : null;
        }
        var year = int.Parse(m.Groups["y"].Value) % 100;
        return $"{int.Parse(m.Groups["d"].Value):00}{int.Parse(m.Groups["m"].Value):00}{year:00}";
    }

    private static HashSet<string> PhonesOf(PersonDetails p) =>
        new(p.ContactNumbers.Where(n => !Na.IsNa(n)).Select(n => new string(n.Where(char.IsDigit).ToArray())).Where(n => n.Length >= 10)
            .Select(n => n[^10..]));
}
