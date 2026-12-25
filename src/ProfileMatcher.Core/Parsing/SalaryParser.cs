using System.Globalization;
using System.Text.RegularExpressions;
using ProfileMatcher.Core.Models;

namespace ProfileMatcher.Core.Parsing;

/// <summary>Understands salary text such as "20Lpa", "42-50 Lakhs/Annum", "1,20,000 per month", "USD 120000".</summary>
public static class SalaryParser
{
    private static readonly Regex NumberRegex = new(
        @"(?<num>\d[\d,]*(?:\.\d+)?)\s*(?<unit>lakhs?|lacs?|lpa|l\b|crores?|cr\b|k\b)?",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ExpressionRegex = new(
        @"(?<cur>(?:rs\.?|inr|usd|aed|us\$|₹|\$)\s*)?(?<num>\d[\d,]*(?:\.\d+)?(?:\s*(?:-|–|to)\s*\d[\d,]*(?:\.\d+)?)?)\s*(?<unit>lakhs?|lacs?|lpa|l\b|crores?|cr\b|k\b)?(?:\s*(?:/|per|a)?\s*(?<per>annum|year|yr|month|pa\b|pm\b|p\.a))?",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Cuts the salary expression out of a noisy OCR value ("42-50 Lakhs/Annum j 5 it" becomes "42-50 Lakhs/Annum").
    /// Returns the input unchanged when nothing looks like a salary.
    /// </summary>
    public static string Clean(string? raw)
    {
        if (Na.IsNa(raw))
            return Na.Value;
        var matches = ExpressionRegex.Matches(raw!).Cast<Match>().Where(m => m.Success && m.Groups["num"].Success).ToList();
        // Prefer a match that carries a currency, unit or period; a bare number is the last resort.
        var best = matches.FirstOrDefault(m => m.Groups["cur"].Success || m.Groups["unit"].Success || m.Groups["per"].Success)
                   ?? matches.FirstOrDefault();
        return best is null ? raw!.Trim() : best.Value.Trim();
    }

    public static SalaryInfo Parse(string? raw)
    {
        var info = new SalaryInfo { Raw = string.IsNullOrWhiteSpace(raw) ? Na.Value : raw.Trim() };
        if (Na.IsNa(raw))
            return info;

        var t = raw!.ToLowerInvariant();

        info.Currency = DetectCurrency(t);

        var matches = NumberRegex.Matches(t).Cast<Match>().Where(m => m.Success).ToList();
        if (matches.Count == 0)
        {
            info.Currency = Na.Value;
            return info;
        }

        // Range such as "42-50 Lakhs": the unit of the last number applies to the first one too.
        var first = matches[0];
        var firstUnit = first.Groups["unit"].Value;
        Match? second = null;
        if (matches.Count > 1 && Regex.IsMatch(t.Substring(first.Index + first.Length, matches[1].Index - first.Index - first.Length), @"^\s*(-|–|—|to)\s*$"))
        {
            second = matches[1];
            if (firstUnit.Length == 0)
                firstUnit = second.Groups["unit"].Value;
        }

        var multiplier = UnitMultiplier(firstUnit);
        var min = ParseNumber(first.Groups["num"].Value) * multiplier;
        decimal? max = second is null ? null : ParseNumber(second.Groups["num"].Value) * UnitMultiplier(second.Groups["unit"].Value.Length == 0 ? firstUnit : second.Groups["unit"].Value);

        var explicitPeriod = DetectPeriod(t);
        string period;
        if (explicitPeriod is not null)
        {
            period = explicitPeriod;
        }
        else if (firstUnit.Length > 0)
        {
            period = "Annual";
        }
        else
        {
            // "25,00,000" is an annual figure; "85000" is most likely monthly.
            period = min >= 1_000_000m ? "Annual" : "Monthly";
            info.Assumption = $"No period given; assumed {period.ToLowerInvariant()}.";
        }

        // A small bare number with no unit, e.g. "Package: 25", means lakhs per annum.
        if (firstUnit.Length == 0 && min < 1000m && period == "Annual" && info.Currency == "INR")
        {
            min *= 100_000m;
            if (max is not null) max *= 100_000m;
            info.Assumption = "Small number without unit; assumed lakhs per annum.";
        }

        info.MinAmount = min;
        info.MaxAmount = max;
        info.Period = period;
        return info;
    }

    private static string DetectCurrency(string t)
    {
        if (Regex.IsMatch(t, @"\b(usd|us\s?\$|dollars?)\b|\$")) return "USD";
        if (Regex.IsMatch(t, @"\b(aed|dirhams?)\b")) return "AED";
        var other = Regex.Match(t, @"\b(gbp|eur|cad|aud|sgd|qar|sar|kwd)\b|£|€");
        if (other.Success) return other.Value.ToUpperInvariant();
        return "INR";
    }

    private static string? DetectPeriod(string t)
    {
        if (Regex.IsMatch(t, @"(per\s*month|/\s*month|\bp\.?\s?m\b|monthly|/\s*m\b|a\s*month)"))
            return "Monthly";
        if (Regex.IsMatch(t, @"(per\s*annum|/\s*annum|\bp\.?\s?a\b|\blpa\b|annum|annual|yearly|per\s*year|/\s*year|\bctc\b)"))
            return "Annual";
        return null;
    }

    private static decimal UnitMultiplier(string unit)
    {
        unit = unit.ToLowerInvariant();
        if (unit.StartsWith("lakh") || unit.StartsWith("lac") || unit == "lpa" || unit == "l") return 100_000m;
        if (unit.StartsWith("crore") || unit == "cr") return 10_000_000m;
        if (unit == "k") return 1_000m;
        return 1m;
    }

    private static decimal ParseNumber(string s) =>
        decimal.Parse(s.Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture);
}
