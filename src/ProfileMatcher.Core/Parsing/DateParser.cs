using System.Globalization;
using System.Text.RegularExpressions;
using ProfileMatcher.Core.Models;

namespace ProfileMatcher.Core.Parsing;

/// <summary>
/// Reads a date of birth written the Indian way (day first): 07-04-1994, 7/4/94, 07.04.1994,
/// or with the month in words: 29 July 1994, 29th Jul, 1994, July 29, 1994.
/// </summary>
public static class DateParser
{
    private static readonly Regex NumericPattern =
        new(@"(?<d>\d{1,2})\s*[-/.]\s*(?<m>\d{1,2})\s*[-/.]\s*(?<y>\d{4}|\d{2})(?!\d)", RegexOptions.Compiled);

    private static readonly Regex DayMonthNamePattern =
        new(@"(?<![\d])(?<d>\d{1,2})\s*(?:st|nd|rd|th)?[\s,.\-/]*(?<mon>[A-Za-z]{3,9})\.?[\s,.\-/]*(?<y>\d{4}|\d{2})(?!\d)", RegexOptions.Compiled);

    private static readonly Regex MonthNameDayPattern =
        new(@"(?<mon>[A-Za-z]{3,9})\.?\s*(?<d>\d{1,2})\s*(?:st|nd|rd|th)?\s*,?\s*(?<y>\d{4})(?!\d)", RegexOptions.Compiled);

    private static readonly string[] Months =
        { "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec" };

    /// <summary>
    /// Returns null when no real calendar date can be read (for example an OCR slip such as 31-02-1994).
    /// A two-digit year is read as 20yy up to the current year and as 19yy after that.
    /// </summary>
    public static DateOnly? TryParseDayFirst(string? text)
    {
        if (text is null || string.IsNullOrWhiteSpace(text) || Na.IsNa(text))
            return null;

        var m = NumericPattern.Match(text);
        if (m.Success)
            return Build(m.Groups["d"].Value, int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture), m.Groups["y"].Value);

        foreach (var pattern in new[] { DayMonthNamePattern, MonthNameDayPattern })
        {
            foreach (Match n in pattern.Matches(text))
            {
                var month = Array.IndexOf(Months, n.Groups["mon"].Value[..3].ToLowerInvariant()) + 1;
                if (month == 0)
                    continue;
                var date = Build(n.Groups["d"].Value, month, n.Groups["y"].Value);
                if (date is not null)
                    return date;
            }
        }
        return null;
    }

    private static DateOnly? Build(string dayText, int month, string yearText)
    {
        var day = int.Parse(dayText, CultureInfo.InvariantCulture);
        var year = int.Parse(yearText, CultureInfo.InvariantCulture);
        if (yearText.Length == 2)
            year += year <= DateTime.Today.Year % 100 ? 2000 : 1900;

        if (year < 1900 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
            return null;

        return new DateOnly(year, month, day);
    }
}
