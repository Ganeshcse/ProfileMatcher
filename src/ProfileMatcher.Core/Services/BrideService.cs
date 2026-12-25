using System.Text;
using System.Text.Json;
using ProfileMatcher.Core.Configuration;
using ProfileMatcher.Core.Models;
using ProfileMatcher.Core.Parsing;
using Serilog;

namespace ProfileMatcher.Core.Services;

/// <summary>Reads the bride profile once and keeps it in Bride_Details.json so it need not be OCR'd every time.</summary>
public sealed class BrideService
{
    private readonly PathSettings _paths;
    private readonly DocumentTextExtractor _extractor;
    private readonly ILogger _log;

    public BrideService(PathSettings paths, DocumentTextExtractor extractor, ILogger log)
    {
        _paths = paths;
        _extractor = extractor;
        _log = log;
    }

    /// <summary>Uses Bride_Details.json when it is newer than the profile file; otherwise reads the profile again.</summary>
    public BrideProfile LoadOrSync()
    {
        var json = _paths.BrideDetailsJsonFile;
        if (File.Exists(json) && File.Exists(_paths.BrideProfileFile) &&
            File.GetLastWriteTimeUtc(json) >= File.GetLastWriteTimeUtc(_paths.BrideProfileFile))
        {
            try
            {
                var cached = JsonSerializer.Deserialize<BrideProfile>(File.ReadAllText(json, Encoding.UTF8), AppSettings.JsonOptions);
                if (cached is not null && !Na.IsNa(cached.Star))
                {
                    _log.Information("Loaded bride details from {File}", json);
                    return cached;
                }
            }
            catch (Exception ex)
            {
                _log.Warning("Bride_Details.json could not be read ({Error}); reading the profile again.", ex.Message);
            }
        }

        return Sync();
    }

    /// <summary>Re-reads the bride profile file and rewrites Bride_Details.json.</summary>
    public BrideProfile Sync()
    {
        var file = _paths.BrideProfileFile;
        if (!File.Exists(file))
            throw new FileNotFoundException($"Bride profile file not found: {file}");

        var text = _extractor.Extract(file);
        var fields = FieldExtractor.Extract(text.Text);
        var bride = ProfileBuilder.BuildBride(fields, file);

        Directory.CreateDirectory(Path.GetDirectoryName(_paths.BrideDetailsJsonFile)!);
        File.WriteAllText(_paths.BrideDetailsJsonFile, JsonSerializer.Serialize(bride, AppSettings.JsonOptions), new UTF8Encoding(false));
        _log.Information("Bride profile read from {File} ({Method}) and saved to {Json}", file, text.Method, _paths.BrideDetailsJsonFile);

        foreach (var w in Validate(bride))
            _log.Warning("Bride profile: {Warning}", w);

        return bride;
    }

    /// <summary>Problems that would make matching unreliable.</summary>
    public static List<string> Validate(BrideProfile b)
    {
        var w = new List<string>();
        if (Na.IsNa(b.FullName)) w.Add("Name could not be read.");
        if (Na.IsNa(b.Gothram)) w.Add("Gothram could not be read; the gothram check cannot run.");
        if (Na.IsNa(b.Star)) w.Add("Star could not be read.");
        if (Parsing.DateParser.TryParseDayFirst(b.DateOfBirth) is null) w.Add("Date of birth could not be read; the date of birth check cannot run.");
        if (Na.IsNa(b.Address) || Na.IsNa(b.Location.District)) w.Add("Bride's district could not be found in the address; location priority cannot be set.");
        return w;
    }

    public List<string> LoadMatchingStars()
    {
        var file = _paths.MatchingStarFile;
        if (!File.Exists(file))
            throw new FileNotFoundException($"Matching star file not found: {file}");
        var data = JsonSerializer.Deserialize<MatchingStarFile>(File.ReadAllText(file, Encoding.UTF8), AppSettings.JsonOptions);
        return data?.Items ?? new List<string>();
    }

    public MatchingCriteriaFile LoadCriteria()
    {
        var file = _paths.MatchingCriteriaFile;
        if (!File.Exists(file))
            throw new FileNotFoundException($"Matching criteria file not found: {file}");
        return JsonSerializer.Deserialize<MatchingCriteriaFile>(File.ReadAllText(file, Encoding.UTF8), AppSettings.JsonOptions)
               ?? new MatchingCriteriaFile();
    }
}
