using System.Text.Json;
using ProfileMatcher.Core.Configuration;
using ProfileMatcher.Core.Matching;
using ProfileMatcher.Core.Models;
using ProfileMatcher.Core.Parsing;
using ProfileMatcher.Core.Storage;
using Serilog;

namespace ProfileMatcher.Core.Services;

public sealed class FileOutcome
{
    public string FileName { get; init; } = "";
    public string GroomName { get; init; } = "Unknown";
    public ProfileCategory? Category { get; init; }
    /// <summary>Set when the file could not be filed at all and stays in the input folder (for example a locked file or a missing OCR program).</summary>
    public string? Error { get; init; }
    public bool NeedsReview { get; init; }
    /// <summary>For a file moved to NeedsReview: the reason group (see ReviewKinds).</summary>
    public string? ReviewKind { get; init; }
    /// <summary>For a file moved to NeedsReview: why it could not be read.</summary>
    public string? ReviewReason { get; init; }
    /// <summary>Name of the original profile when the file was a duplicate and could be linked.</summary>
    public string? DuplicateOf { get; init; }
}

public sealed class ProcessingSummary
{
    public List<FileOutcome> Files { get; } = new();
    public int Matching => Files.Count(f => f.Category == ProfileCategory.Matching);
    public int Partial => Files.Count(f => f.Category == ProfileCategory.PartialMatching);
    public int NonMatching => Files.Count(f => f.Category == ProfileCategory.NonMatching);
    public int Duplicate => Files.Count(f => f.Category == ProfileCategory.Duplicate);
    public int Incompatible => Files.Count(f => f.Category == ProfileCategory.Incompatible);
    public int NeedsReview => Files.Count(f => f.Category == ProfileCategory.NeedsReview);
    public int Photos => Files.Count(f => f.Category == ProfileCategory.Photos);
    /// <summary>Files that could not even be moved and are still in the input folder.</summary>
    public int Failed => Files.Count(f => f.Error is not null);
}

/// <summary>Reads every file in the input folder, parses it, compares it with the bride and files it.</summary>
public sealed class ProcessingService
{
    private static readonly HashSet<string> IgnoredNames = new(StringComparer.OrdinalIgnoreCase) { "desktop.ini", "thumbs.db", ".ds_store" };

    private readonly PathSettings _paths;
    private readonly DocumentTextExtractor _extractor;
    private readonly ProfileStore _store;
    private readonly ILogger _log;

    public ProcessingService(PathSettings paths, DocumentTextExtractor extractor, ProfileStore store, ILogger log)
    {
        _paths = paths;
        _extractor = extractor;
        _store = store;
        _log = log;
    }

    public ProcessingSummary ProcessInputFolder(ProfileMatcherEngine engine, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var summary = new ProcessingSummary();

        // Oldest file first, so when the same profile is in the folder twice the earlier one becomes the original.
        var files = Directory.EnumerateFiles(_paths.InputFolder, "*", SearchOption.AllDirectories)
            .Where(f => !IgnoredNames.Contains(Path.GetFileName(f)) && !Path.GetFileName(f).StartsWith("~$"))
            .OrderBy(SafeWriteTime)
            .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        _log.Information("Processing {Count} file(s) from {Folder}", files.Count, _paths.InputFolder);

        // Everything already filed (Matching, Partial-Matching, Non-Matching) is what a new file is compared with.
        // Profiles filed during this run are added as we go, so a repeat inside the same folder is caught too.
        var detector = DuplicateDetector.Build(_store.LoadAll(), _log);

        var index = 0;
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            index++;
            progress?.Report($"({index}/{files.Count}) {Path.GetFileName(file)}");
            summary.Files.Add(ProcessFile(file, engine, detector));
        }

        _log.Information("Done: {Matching} matching, {Partial} partial, {Non} non-matching, {Incompatible} incompatible, {Duplicate} duplicate, " +
                         "{Photos} photo(s), {Review} needs review, {Failed} left in the input folder",
            summary.Matching, summary.Partial, summary.NonMatching, summary.Incompatible, summary.Duplicate,
            summary.Photos, summary.NeedsReview, summary.Failed);
        return summary;
    }

    private static DateTime SafeWriteTime(string path)
    {
        try { return File.GetLastWriteTimeUtc(path); }
        catch { return DateTime.MaxValue; }
    }

    private FileOutcome ProcessFile(string file, ProfileMatcherEngine engine, DuplicateDetector detector)
    {
        var fileName = Path.GetFileName(file);
        var groomName = "Unknown";
        var stage = "Check file";
        string? hash = null;

        try
        {
            // Same file received again: no need to read it at all (whatever its type).
            stage = "Check for duplicate (file content)";
            hash = FileHasher.Sha256(file);
            var sameFile = detector.FindByHash(hash);
            if (sameFile is not null)
                return FileAsDuplicate(file, fileName, sameFile, hash, parsed: null);

            stage = "Check file type";
            if (!DocumentTextExtractor.IsSupported(file))
                return FileAsNeedsReview(file, fileName, hash, detector, ReviewKinds.Unsupported,
                    $"File type '{Path.GetExtension(file)}' is not supported.", stage);

            stage = "Read content";
            ExtractedText text;
            try
            {
                text = _extractor.Extract(file);
            }
            catch (NotSupportedException ex)
            {
                return FileAsNeedsReview(file, fileName, hash, detector, ReviewKinds.Unsupported, ex.Message, stage);
            }
            catch (InvalidDataException ex)
            {
                return FileAsNeedsReview(file, fileName, hash, detector, ReviewKinds.Unreadable, ex.Message, stage);
            }
            catch (Exception ex) when (!IsSetupProblem(ex) && ex is not IOException)
            {
                // Something about this file (not about the computer) made reading fail, e.g. a corrupt PDF.
                _log.Error(ex, "File: {File:l} | Groom: {Groom:l} | Stage: {Stage:l} | Error: {Error:l}", fileName, groomName, stage, ex.Message);
                return FileAsNeedsReview(file, fileName, hash, detector, ReviewKinds.ReadError, ex.Message, stage, alreadyLogged: true);
            }

            stage = "Parse details";
            var fields = FieldExtractor.Extract(text.Text);
            var groom = ProfileBuilder.BuildGroom(fields, fileName, text.Method);
            groomName = groom.FullName;

            // Nothing usable came out: no name, and none of the details the rules need. Labels alone ("Name :", with no value) do not count.
            var nothingUseful = Na.IsNa(groom.FullName) && Na.IsNa(groom.DateOfBirth) && Na.IsNa(groom.Star) &&
                                Na.IsNa(groom.Gothram) && Na.IsNa(groom.Salary);
            if (nothingUseful)
            {
                var isImage = DocumentTextExtractor.ImageExtensions.Contains(Path.GetExtension(file));
                if (isImage && text.LooksLikePhoto)
                    return FileAsPhoto(file, fileName, hash, detector, text.ReadableWords ?? 0);

                return FileAsNeedsReview(file, fileName, hash, detector, ReviewKinds.NoDetails,
                    fields.LabelScore == 0
                        ? "No profile details could be recognised in the file (no field labels found)."
                        : "Field labels were found, but no name, date of birth, star, gothram or salary could be read.", stage);
            }

            LogMissingFields(fileName, groom);
            groom.SourceFileHash = hash;

            stage = "Compare with bride";
            groom.Match = engine.Evaluate(groom);

            // Same person in a different picture or document.
            stage = "Check for duplicate (profile details)";
            var samePerson = detector.FindByIdentity(groom);
            if (samePerson is not null)
                return FileAsDuplicate(file, fileName, samePerson, hash, groom);

            stage = "Save and move";
            var stored = _store.Save(groom, file, groom.Match.Category);
            detector.Add(stored);

            _log.Information("File: {File:l} | Groom: {Groom:l} | Result: {Category:l}{Review:l} | Saved: {Json:l}",
                fileName, groom.FullName, groom.Match.Category.Display(), groom.Match.NeedsReview ? " (needs review)" : "", stored.JsonPath);

            return new FileOutcome
            {
                FileName = fileName,
                GroomName = groom.FullName,
                Category = groom.Match.Category,
                NeedsReview = groom.Match.NeedsReview,
            };
        }
        catch (Exception ex)
        {
            // The file could not be filed at all (locked, missing OCR program, disk problem): it stays where it is.
            _log.Error(ex, "File: {File:l} | Groom: {Groom:l} | Stage: {Stage:l} | Error: {Error:l}", fileName, groomName, stage, ex.Message);
            return new FileOutcome { FileName = fileName, GroomName = groomName, Error = $"{stage}: {ex.Message}" };
        }
    }

    /// <summary>The OCR program is missing or broken: every file would fail the same way, so none should be moved to NeedsReview.</summary>
    private static bool IsSetupProblem(Exception ex) =>
        ex is FileNotFoundException f && f.Message.Contains("Tesseract", StringComparison.OrdinalIgnoreCase);

    /// <summary>Files a picture of the groom with no bio-data into the Photos folder.</summary>
    private FileOutcome FileAsPhoto(string file, string fileName, string hash, DuplicateDetector detector, int readableWords)
    {
        var profile = StubProfile(fileName, hash, "Photo only (no bio-data found in the picture)");
        profile.Match.Remarks.Add($"Only a photo was found: no field labels and only {readableWords} readable word(s) in the picture.");

        var stored = _store.Save(profile, file, ProfileCategory.Photos);
        detector.Add(stored);
        _log.Information("File: {File:l} | Groom: NA | Result: Photos (no bio-data found) | Saved: {Json:l}", fileName, stored.JsonPath);
        return new FileOutcome { FileName = fileName, GroomName = profile.FullName, Category = ProfileCategory.Photos };
    }

    /// <summary>Moves a file that could not be turned into a profile to the NeedsReview folder, with the reason.</summary>
    private FileOutcome FileAsNeedsReview(string file, string fileName, string hash, DuplicateDetector detector, string kind, string reason, string stage,
        bool alreadyLogged = false)
    {
        var profile = StubProfile(fileName, hash, "Not read (needs a manual look)");
        profile.ReviewKind = kind;
        profile.ReviewReason = reason;
        profile.Match.NeedsReview = true;
        profile.Match.Remarks.Add($"{kind}: {reason}");

        var stored = _store.Save(profile, file, ProfileCategory.NeedsReview);
        detector.Add(stored);

        if (!alreadyLogged)
            _log.Warning("File: {File:l} | Groom: NA | Stage: {Stage:l} | Result: Needs Review ({Kind:l}) | Reason: {Reason:l} | Saved: {Json:l}",
                fileName, stage, kind, reason, stored.JsonPath);
        return new FileOutcome
        {
            FileName = fileName, GroomName = profile.FullName, Category = ProfileCategory.NeedsReview,
            NeedsReview = true, ReviewKind = kind, ReviewReason = reason,
        };
    }

    private static GroomProfile StubProfile(string fileName, string hash, string method) => new()
    {
        OriginalFileName = fileName,
        SourceFile = fileName,
        ExtractionMethod = method,
        SourceFileHash = hash,
    };

    /// <summary>
    /// Files a repeat into the DuplicateProfiles folder with a link to the original that was found first.
    /// An identical file is not read again, so its details are copied from the original.
    /// </summary>
    private FileOutcome FileAsDuplicate(string file, string fileName, DuplicateMatch match, string hash, GroomProfile? parsed)
    {
        var original = match.Original;
        var profile = parsed ?? CloneForDuplicate(original.Profile);

        profile.SourceFileHash = hash;
        profile.OriginalFileName = fileName;
        profile.SourceFile = fileName;
        if (parsed is null)
            profile.ExtractionMethod = "Identical file (details copied from the original; file not read again)";

        var location = $"{original.Profile.Category.Display()} \\ {original.SubFolder}";
        profile.DuplicateOf = new DuplicateInfo
        {
            MarkedManually = false,
            OriginalProfileId = original.Profile.ProfileId,
            OriginalProfileName = original.Profile.FullName,
            OriginalJsonPath = original.JsonPath,
            OriginalLocation = location,
            Reason = match.Reason,
            MarkedOn = DateTime.Now,
        };
        profile.Match.Remarks.Insert(0, $"Duplicate of {original.Profile.FullName} ({location}). {match.Reason}");

        var stored = _store.Save(profile, file, ProfileCategory.Duplicate);

        _log.Information("File: {File:l} | Groom: {Groom:l} | Result: Duplicate of {Original:l} | Saved: {Json:l}",
            fileName, profile.FullName, original.Profile.FullName, stored.JsonPath);
        _log.Information("File: {File:l} | Groom: {Groom:l} | Why it is a duplicate: {Reason:l} | Original: {OriginalJson:l}",
            fileName, profile.FullName, match.Reason, original.JsonPath);

        return new FileOutcome
        {
            FileName = fileName,
            GroomName = profile.FullName,
            Category = ProfileCategory.Duplicate,
            DuplicateOf = original.Profile.FullName,
        };
    }

    private static GroomProfile CloneForDuplicate(GroomProfile original)
    {
        var json = JsonSerializer.Serialize(original, AppSettings.JsonOptions);
        var copy = JsonSerializer.Deserialize<GroomProfile>(json, AppSettings.JsonOptions)!;
        copy.ProfileId = Guid.NewGuid();
        copy.Notes = "";
        copy.History = new List<HistoryEntry>();
        copy.DuplicateOf = null;
        copy.ManuallyClassified = false;
        copy.ProcessedOn = DateTime.Now;
        copy.StoredFileName = Na.Value;
        return copy;
    }

    private void LogMissingFields(string fileName, GroomProfile g)
    {
        var missing = new List<string>();
        if (Na.IsNa(g.FullName)) missing.Add("Name");
        if (Na.IsNa(g.FathersName)) missing.Add("Father's name");
        if (g.ContactNumbers.All(Na.IsNa)) missing.Add("Contact number");
        if (Na.IsNa(g.Address)) missing.Add("Address");
        if (Na.IsNa(g.Star)) missing.Add("Star");
        if (Na.IsNa(g.Gothram)) missing.Add("Gothram");
        if (Na.IsNa(g.Salary)) missing.Add("Salary");

        if (missing.Count > 0)
            _log.Warning("File: {File:l} | Groom: {Groom:l} | Stage: Parse details | Not found in the profile (saved as NA): {Missing:l}",
                fileName, g.FullName, string.Join(", ", missing));
    }
}
