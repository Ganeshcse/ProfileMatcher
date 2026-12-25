using System.Text.RegularExpressions;

namespace ProfileMatcher.Core.Logging;

public enum LogLevelKind
{
    Debug,
    Information,
    Warning,
    Error,
}

/// <summary>One entry of a log file, with the "File | Groom | Stage" parts of the application's messages pulled apart.</summary>
public sealed class LogEntry
{
    public int Line { get; init; }
    public DateTime Time { get; init; }
    public LogLevelKind Level { get; init; }
    public string LevelText => Level switch
    {
        LogLevelKind.Error => "Error",
        LogLevelKind.Warning => "Warning",
        LogLevelKind.Information => "Info",
        _ => "Debug",
    };

    public string File { get; set; } = "";
    public string Groom { get; set; } = "";
    public string Stage { get; set; } = "";
    public string Result { get; set; } = "";

    /// <summary>The readable part: the error text, what was not found, or where the profile was saved.</summary>
    public string Message { get; set; } = "";

    /// <summary>Continuation lines (for example an exception stack trace).</summary>
    public string Details { get; set; } = "";

    /// <summary>The complete original text of the entry.</summary>
    public string FullText { get; set; } = "";

    public string TimeText => Time == default ? "" : Time.ToString("dd.MM.yyyy HH:mm:ss");
}

public static class LogFileReader
{
    private static readonly Regex Head = new(
        @"^(?<ts>\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}(?:\.\d+)?) \[(?<lvl>[A-Za-z]{3})\] ?(?<msg>.*)$", RegexOptions.Compiled);

    private static readonly Regex KeyValue = new(
        @"^(?<k>File|Groom|Stage|Result|Saved|Error):\s*(?<v>.*)$", RegexOptions.Compiled);

    /// <summary>Reads a log file. The application may still be writing to it, so it is opened for shared reading.</summary>
    public static List<LogEntry> Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line)
            lines.Add(line);
        return Parse(lines);
    }

    public static List<LogEntry> Parse(IEnumerable<string> lines)
    {
        var entries = new List<LogEntry>();
        (int Line, DateTime Time, LogLevelKind Level, string Message, List<string> Extra)? current = null;
        var lineNo = 0;

        void Flush()
        {
            if (current is null) return;
            var c = current.Value;
            var entry = new LogEntry { Line = c.Line, Time = c.Time, Level = c.Level };
            Fill(entry, c.Message);
            entry.Details = string.Join(Environment.NewLine, c.Extra);
            entry.FullText = c.Message + (c.Extra.Count > 0 ? Environment.NewLine + entry.Details : "");
            entries.Add(entry);
            current = null;
        }

        foreach (var line in lines)
        {
            lineNo++;
            var m = Head.Match(line);
            if (m.Success)
            {
                Flush();
                _ = DateTime.TryParse(m.Groups["ts"].Value, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var time);
                current = (lineNo, time, MapLevel(m.Groups["lvl"].Value), m.Groups["msg"].Value, new List<string>());
            }
            else if (current is not null)
            {
                if (line.Length > 0)
                    current.Value.Extra.Add(line);
            }
            else if (line.Trim().Length > 0)
            {
                // Text before the first dated entry.
                current = (lineNo, default, LogLevelKind.Information, line, new List<string>());
            }
        }
        Flush();
        return entries;
    }

    public static LogLevelKind MapLevel(string code) => code.ToUpperInvariant() switch
    {
        "ERR" or "FTL" => LogLevelKind.Error,
        "WRN" => LogLevelKind.Warning,
        "INF" => LogLevelKind.Information,
        _ => LogLevelKind.Debug, // DBG, VRB
    };

    private static void Fill(LogEntry e, string message)
    {
        var rest = new List<string>();
        string error = "", saved = "";

        foreach (var segment in message.Split(" | "))
        {
            var kv = KeyValue.Match(segment.Trim());
            if (!kv.Success)
            {
                rest.Add(segment.Trim());
                continue;
            }

            var value = kv.Groups["v"].Value.Trim().Trim('"');
            switch (kv.Groups["k"].Value)
            {
                case "File": e.File = value; break;
                case "Groom": e.Groom = value; break;
                case "Stage": e.Stage = value; break;
                case "Result": e.Result = value; break;
                case "Saved": saved = value; break;
                case "Error": error = value; break;
            }
        }

        var parts = new List<string>();
        if (error.Length > 0) parts.Add(error);
        parts.AddRange(rest.Where(r => r.Length > 0));
        if (saved.Length > 0) parts.Add("Saved: " + saved);
        e.Message = string.Join(" | ", parts);
    }
}
