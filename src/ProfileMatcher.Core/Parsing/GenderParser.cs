using System.Text.RegularExpressions;
using ProfileMatcher.Core.Models;

namespace ProfileMatcher.Core.Parsing;

public static class GenderParser
{
    /// <summary>Returns "Male", "Female" or "NA". "Female" is checked first because it contains "male".</summary>
    public static string Normalize(string? raw)
    {
        if (Na.IsNa(raw))
            return Na.Value;

        var t = raw!.ToLowerInvariant();
        if (Regex.IsMatch(t, @"\b(female|woman|girl|lady|bride|f)\b") || t.Contains("స్త్రీ") || t.Contains("అమ్మాయి"))
            return "Female";
        if (Regex.IsMatch(t, @"\b(male|man|boy|groom|gents|m)\b") || t.Contains("పురుష") || t.Contains("అబ్బాయి"))
            return "Male";
        return Na.Value;
    }
}
