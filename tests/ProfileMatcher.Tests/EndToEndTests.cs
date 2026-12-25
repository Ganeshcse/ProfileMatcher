using System.Text.Json;
using ProfileMatcher.Core.Configuration;
using ProfileMatcher.Core.Matching;
using ProfileMatcher.Core.Models;
using ProfileMatcher.Core.Ocr;
using ProfileMatcher.Core.Services;
using ProfileMatcher.Core.Storage;
using Serilog;
using Serilog.Events;
using Xunit.Abstractions;

namespace ProfileMatcher.Tests;

/// <summary>
/// Runs the real pipeline (OCR, parse, compare, file) on temporary copies of the sample profiles.
/// The real folders are never touched. Skipped when Tesseract or the samples are missing.
/// </summary>
public sealed class EndToEndTests : IDisposable
{
    private readonly ITestOutputHelper _out;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pm-e2e-" + Guid.NewGuid().ToString("N"));
    public EndToEndTests(ITestOutputHelper o) => _out = o;
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private sealed class ListSink : Serilog.Core.ILogEventSink
    {
        public List<LogEvent> Events { get; } = new();
        public void Emit(LogEvent e) => Events.Add(e);
    }

    [Fact]
    public void Samples_are_filed_and_bad_files_are_logged_and_left_in_place()
    {
        var real = new AppSettings();
        if (!File.Exists(real.Ocr.TesseractPath) || !Directory.Exists(real.Paths.InputFolder)) return;
        var samples = Directory.GetFiles(real.Paths.InputFolder).Where(f => f.EndsWith(".jpeg") || f.EndsWith(".jpg")).ToList();
        if (samples.Count == 0 || !File.Exists(real.Paths.BrideProfileFile)) return;

        var paths = new PathSettings
        {
            InputFolder = Path.Combine(_root, "in"),
            MatchingFolder = Path.Combine(_root, "Matching"),
            PartialMatchingFolder = Path.Combine(_root, "Partial-Matching"),
            NonMatchingFolder = Path.Combine(_root, "Non-Matching"),
            DuplicateFolder = Path.Combine(_root, "DuplicateProfiles"),
            IncompatibleFolder = Path.Combine(_root, "Incompatible"),
            NeedsReviewFolder = Path.Combine(_root, "NeedsReview"),
            PhotosFolder = Path.Combine(_root, "Photos"),
            FollowUpFile = Path.Combine(_root, "followup.json"),
            BrideProfileFile = real.Paths.BrideProfileFile,
            BrideDetailsJsonFile = Path.Combine(_root, "Bride_Details.json"),
            MatchingStarFile = real.Paths.MatchingStarFile,
            MatchingCriteriaFile = real.Paths.MatchingCriteriaFile,
        };
        Directory.CreateDirectory(paths.InputFolder);
        foreach (var s in samples)
            File.Copy(s, Path.Combine(paths.InputFolder, Path.GetFileName(s)));
        File.WriteAllText(Path.Combine(paths.InputFolder, "garbage.txt"), "nothing useful in here, just words");
        File.WriteAllText(Path.Combine(paths.InputFolder, "old-format.doc"), "legacy");
        File.WriteAllText(Path.Combine(paths.InputFolder, "plain-groom.txt"),
            "Name : Test Groom\nGender : Male\nDate of Birth : 01-01-1990\nFather's Name : Test Father\nStar : Rohini\nGothram : Kashyapa\nSalary : USD 150000\nAddress : Hyderabad\nContact : 9876543210");
        File.WriteAllText(Path.Combine(paths.InputFolder, "female-profile.txt"),
            "Name : Test Girl\nGender : Female\nDate of Birth : 01-01-1990\nFather's Name : Test Father\nStar : Rohini\nGothram : Kashyapa\nSalary : 40 LPA\nAddress : Hyderabad\nContact : 9876543211");

        var sink = new ListSink();
        var log = new LoggerConfiguration().MinimumLevel.Debug().WriteTo.Sink(sink).CreateLogger();
        var extractor = new DocumentTextExtractor(real.Ocr, new OcrPipeline(real.Ocr, log), log);
        var followUps = new FollowUpStore(paths.FollowUpFile);
        var store = new ProfileStore(paths, followUps, log);
        var bride = new BrideService(paths, extractor, log).LoadOrSync();
        var engine = new ProfileMatcherEngine(bride, new BrideService(paths, extractor, log).LoadMatchingStars(),
            new BrideService(paths, extractor, log).LoadCriteria());

        var summary = new ProcessingService(paths, extractor, store, log).ProcessInputFolder(engine);

        foreach (var f in summary.Files)
            _out.WriteLine($"{f.FileName,-52} -> {(f.Category?.Display() ?? "FAILED"),-17} {f.GroomName}  {f.Error}");

        // Every file was filed somewhere. Nothing is left behind: files that cannot be read go to NeedsReview.
        Assert.Equal(samples.Count + 4, summary.Files.Count);
        Assert.Equal(0, summary.Failed);
        Assert.Equal(summary.Files.Count, summary.Files.Count(f => f.Category is not null));

        // Filed under a DD.MM.YYYY sub-folder, json + original together.
        var date = DateTime.Now.ToString("dd.MM.yyyy");
        var matching = Directory.GetFiles(Path.Combine(paths.MatchingFolder, date), "*.json");
        Assert.NotEmpty(matching);
        _out.WriteLine("Matching/" + date + ": " + string.Join(", ", matching.Select(Path.GetFileName)));

        // The USD salary was not compared, so the male text groom is Matching.
        Assert.Contains(summary.Files, f => f.GroomName == "Test Groom" && f.Category == ProfileCategory.Matching);

        // A female profile goes to Incompatible (Gender) even though star, gothram and salary all pass.
        Assert.Contains(summary.Files, f => f.GroomName == "Test Girl" && f.Category == ProfileCategory.Incompatible);
        Assert.True(File.Exists(Directory.GetFiles(Path.Combine(paths.IncompatibleFolder, date, "Gender"), "*.json").Single()));

        // Files that cannot be read are moved to NeedsReview with the reason; the input folder is empty afterwards.
        var garbage = summary.Files.Single(f => f.FileName == "garbage.txt");
        Assert.Equal(ProfileCategory.NeedsReview, garbage.Category);
        Assert.Equal(ReviewKinds.NoDetails, garbage.ReviewKind);
        var oldDoc = summary.Files.Single(f => f.FileName == "old-format.doc");
        Assert.Equal(ProfileCategory.NeedsReview, oldDoc.Category);
        Assert.Equal(ReviewKinds.Unsupported, oldDoc.ReviewKind);
        Assert.Contains(".docx", oldDoc.ReviewReason);
        Assert.True(File.Exists(Path.Combine(paths.NeedsReviewFolder, date, "garbage.txt")));
        Assert.True(File.Exists(Path.Combine(paths.NeedsReviewFolder, date, "old-format.doc")));
        Assert.Empty(Directory.GetFiles(paths.InputFolder));

        // The log names the file and the reason.
        var warnings = sink.Events.Where(e => e.Level == LogEventLevel.Warning).Select(e => e.RenderMessage()).ToList();
        warnings.ForEach(e => _out.WriteLine("WARNING LOG: " + e));
        Assert.Contains(warnings, e => e.Contains("old-format.doc") && e.Contains("Groom:") && e.Contains("Needs Review") && e.Contains(".docx"));
        Assert.Contains(warnings, e => e.Contains("garbage.txt") && e.Contains("Groom:") && e.Contains("Needs Review"));

        // Bride_Details.json was written once and is reusable.
        Assert.True(File.Exists(paths.BrideDetailsJsonFile));
        Assert.Equal("Poosarla Sri Lakshmi", JsonSerializer.Deserialize<BrideProfile>(File.ReadAllText(paths.BrideDetailsJsonFile), AppSettings.JsonOptions)!.FullName);

        // Everything that was filed can be loaded back, each with its sub-folder.
        var loaded = store.LoadAll();
        Assert.Equal(summary.Files.Count - summary.Failed, loaded.Count);
        Assert.All(loaded, p => Assert.Equal(date, p.SubFolder));
    }
}
