using System.Text.RegularExpressions;
using ProfileMatcher.Core.Matching;
using ProfileMatcher.Core.Models;

namespace ProfileMatcher.Core.Parsing;

/// <summary>Maps extracted fields onto bride and groom profile models. Missing values stay "NA".</summary>
public static class ProfileBuilder
{
    public static GroomProfile BuildGroom(ExtractedFields x, string sourceFileName, string method)
    {
        var g = new GroomProfile
        {
            OriginalFileName = sourceFileName,
            SourceFile = sourceFileName,
            ExtractionMethod = method,
            Expectations = x.Get(F.Expectations),
            References = x.Get(F.References),
        };
        Fill(g, x);
        return g;
    }

    public static BrideProfile BuildBride(ExtractedFields x, string sourceFilePath)
    {
        var b = new BrideProfile { SourceFile = sourceFilePath, ReadOnUtc = DateTime.UtcNow };
        Fill(b, x);
        b.Location = LocationService.ResolveBride(b.Address);
        return b;
    }

    private static void Fill(PersonDetails p, ExtractedFields x)
    {
        p.FullName = CleanText(x.Get(F.Name));
        p.Gender = GenderParser.Normalize(x.Get(F.Gender));
        p.FathersName = CleanText(x.Get(F.FatherName));
        p.MothersName = CleanText(x.Get(F.MotherName));
        p.DateOfBirth = Pick(x.Get(F.Dob), @"\d{1,2}\s*[-/.]\s*\d{1,2}\s*[-/.]\s*\d{2,4}");
        // "29 July 1994": the month is in words, so write it as dd-MM-yyyy like the others.
        if (!Na.IsNa(p.DateOfBirth) && !Regex.IsMatch(p.DateOfBirth, @"^\d{1,2}\s*[-/.]\s*\d{1,2}\s*[-/.]\s*\d{2,4}$") &&
            DateParser.TryParseDayFirst(p.DateOfBirth) is { } written)
            p.DateOfBirth = written.ToString("dd-MM-yyyy");
        p.TimeOfBirth = Pick(x.Get(F.Tob), @"\d{1,2}\s*[:.]\s*\d{2}\s*(?:[AaPp]\.?[Mm]\.?)?");
        p.PlaceOfBirth = x.Get(F.Pob);
        p.Star = x.Get(F.Star);
        p.Raasi = x.Get(F.Rasi);
        p.Gothram = x.Get(F.Gothram);
        p.MaternalGothram = x.Get(F.MaternalGothram);
        p.Salary = SalaryParser.Clean(x.Get(F.Salary));
        p.SalaryDetails = SalaryParser.Parse(p.Salary);
        p.Qualification = x.Get(F.Qualification);
        p.Occupation = x.Get(F.Occupation);
        p.JobDetails = x.Get(F.JobDetails);
        p.Address = x.Get(F.Address);
        p.ContactDetails = x.Get(F.Contact);

        // Numbers from the contact field first; otherwise any number on the page that is not a reference.
        var numbers = ExtractedFields_FindPhones(p.ContactDetails);
        if (numbers.Count == 0)
        {
            var refs = ExtractedFields_FindPhones(x.Get(F.References));
            numbers = x.PhoneNumbers.Where(n => !refs.Contains(n)).ToList();
        }
        p.ContactNumbers = numbers.Count > 0 ? numbers : new List<string> { Na.Value };

        foreach (var (key, display) in F.ExtraDisplayNames)
        {
            var v = x.Get(key);
            if (!Na.IsNa(v))
                p.OtherDetails[display] = v;
        }
        foreach (var (label, value) in x.Other)
            p.OtherDetails.TryAdd(label, value);
    }

    private static List<string> ExtractedFields_FindPhones(string text) =>
        Na.IsNa(text) ? new List<string>() : FieldExtractor.FindPhones(text);

    /// <summary>Keeps just the part of a value that looks like a date or time; the original text if nothing matches.</summary>
    private static string Pick(string value, string pattern)
    {
        if (Na.IsNa(value))
            return Na.Value;
        var m = Regex.Match(value, pattern);
        return m.Success ? Regex.Replace(m.Value.Trim(), @"\s+", " ") : value;
    }

    private static string CleanText(string s) =>
        Na.IsNa(s) ? Na.Value : Regex.Replace(s, @"\s+", " ").Trim(' ', '|', ':', ',', ';');
}
