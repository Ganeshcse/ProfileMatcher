using ProfileMatcher.Core.Configuration;
using ProfileMatcher.Core.Matching;
using ProfileMatcher.Core.Models;
using ProfileMatcher.Core.Ocr;
using ProfileMatcher.Core.Services;
using ProfileMatcher.Core.Storage;
using Serilog;
using SkiaSharp;

namespace ProfileMatcher.Tests;

/// <summary>Needs Review, Photos, Incompatible and the group folders, over real temp folders.</summary>
public sealed class PhotoReviewTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pm-pr-" + Guid.NewGuid().ToString("N"));
    private readonly PathSettings _paths;
    private readonly ProfileStore _store;
    private readonly ProcessingService _processing;
    private readonly ProfileMatcherEngine _engine;
    private static readonly string Today = DateTime.Now.ToString("dd.MM.yyyy");

    public PhotoReviewTests()
    {
        _paths = new PathSettings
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
        };
        Directory.CreateDirectory(_paths.InputFolder);

        var log = new LoggerConfiguration().CreateLogger();
        var ocr = new OcrSettings();
        var extractor = new DocumentTextExtractor(ocr, new OcrPipeline(ocr, log), log);
        _store = new ProfileStore(_paths, new FollowUpStore(_paths.FollowUpFile), log);
        _processing = new ProcessingService(_paths, extractor, _store, log);

        var bride = new BrideProfile { FullName = "Bride", DateOfBirth = "07-04-1994", Gothram = "Chaturbila", Star = "Sathabisham", Address = "Anakapalli Dist" };
        bride.Location = LocationService.ResolveBride(bride.Address);
        _engine = new ProfileMatcherEngine(bride, new[] { "Rohini", "Makha" }, new MatchingCriteriaFile());
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private string Write(string name, string text) { var p = Path.Combine(_paths.InputFolder, name); File.WriteAllText(p, text); return p; }

    private const string Good = "Name : {0}\nGender : {1}\nDate of Birth : {2}\nStar : {3}\nGothram : {4}\nSalary : {5}\nAddress : Hyderabad\nContact : {6}";

    private static string Profile(string name, string gender = "Male", string dob = "01-01-1990", string star = "Rohini",
        string gothram = "Kashyapa", string salary = "30 LPA", string phone = "9000000001") =>
        string.Format(Good, name, gender, dob, star, gothram, salary, phone);

    // ------------------------------------------------------------------ files that cannot be read

    [Fact]
    public void Files_that_cannot_be_read_are_moved_to_NeedsReview_with_the_reason()
    {
        Write("garbage.txt", "nothing useful in here, just words");
        Write("old.doc", "legacy");
        Write("movie.mp4", "not a profile");
        File.WriteAllBytes(Path.Combine(_paths.InputFolder, "broken.jpg"), new byte[] { 1, 2, 3, 4, 5 });

        var summary = _processing.ProcessInputFolder(_engine);

        Assert.Equal(4, summary.NeedsReview);
        Assert.Equal(0, summary.Failed);
        Assert.Empty(Directory.GetFiles(_paths.InputFolder));

        var all = _store.LoadAll();
        Assert.All(all, p =>
        {
            Assert.Equal(ProfileCategory.NeedsReview, p.Profile.Category);
            Assert.Equal(Today, p.SubFolder);
            Assert.True(p.Profile.Match.NeedsReview);
            Assert.False(string.IsNullOrWhiteSpace(p.Profile.ReviewReason));
            Assert.True(File.Exists(p.SourcePath));
            Assert.False(string.IsNullOrEmpty(p.Profile.SourceFileHash));
        });
        string KindOf(string file) => all.Single(p => p.Profile.OriginalFileName == file).Profile.ReviewKind;
        Assert.Equal(ReviewKinds.NoDetails, KindOf("garbage.txt"));
        Assert.Equal(ReviewKinds.Unsupported, KindOf("old.doc"));
        Assert.Equal(ReviewKinds.Unsupported, KindOf("movie.mp4"));
        Assert.True(KindOf("broken.jpg") == ReviewKinds.Unreadable, all.Single(p => p.Profile.OriginalFileName == "broken.jpg").Profile.ReviewReason);
    }

    [Fact]
    public void A_file_in_NeedsReview_can_be_moved_to_any_matching_folder_and_keeps_its_notes()
    {
        Write("garbage.txt", "nothing useful in here, just words");
        _processing.ProcessInputFolder(_engine);
        var stored = _store.LoadAll().Single();
        stored.Profile.Notes = "looked at it";

        _store.Move(stored, ProfileCategory.PartialMatching);

        var moved = _store.LoadAll().Single();
        Assert.Equal(ProfileCategory.PartialMatching, moved.Profile.Category);
        Assert.Equal("looked at it", moved.Profile.Notes);
        Assert.True(File.Exists(moved.SourcePath));
        Assert.Empty(Directory.GetFiles(_paths.NeedsReviewFolder, "*", SearchOption.AllDirectories));
        Assert.False(Directory.Exists(Path.Combine(_paths.NeedsReviewFolder, Today)));
    }

    [Fact]
    public void The_same_unreadable_file_arriving_again_is_a_duplicate()
    {
        Write("garbage.txt", "nothing useful in here, just words");
        _processing.ProcessInputFolder(_engine);
        Write("garbage-again.txt", "nothing useful in here, just words");

        var second = _processing.ProcessInputFolder(_engine);

        Assert.Equal(1, second.Duplicate);
        Assert.Single(_store.LoadAll(), p => p.Profile.Category == ProfileCategory.NeedsReview);
    }

    // ------------------------------------------------------------------ photos

    private string WritePhoto(string name)
    {
        // A plain picture: a gradient with no text at all.
        var path = Path.Combine(_paths.InputFolder, name);
        using var bmp = new SKBitmap(600, 800);
        using (var canvas = new SKCanvas(bmp))
        {
            using var paint = new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(600, 800), new[] { SKColors.SkyBlue, SKColors.SeaGreen }, SKShaderTileMode.Clamp) };
            canvas.DrawRect(0, 0, 600, 800, paint);
            using var face = new SKPaint { Color = SKColors.SandyBrown, IsAntialias = true };
            canvas.DrawCircle(300, 300, 120, face);
        }
        using var data = SKImage.FromBitmap(bmp).Encode(SKEncodedImageFormat.Jpeg, 90);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    [Fact]
    public void A_picture_with_no_text_is_filed_in_Photos()
    {
        if (!File.Exists(new OcrSettings().TesseractPath)) return;
        WritePhoto("groom-photo.jpg");

        var summary = _processing.ProcessInputFolder(_engine);

        Assert.Equal(1, summary.Photos);
        Assert.Equal(0, summary.NeedsReview);
        var photo = _store.LoadAll().Single();
        Assert.Equal(ProfileCategory.Photos, photo.Profile.Category);
        Assert.Equal(Path.Combine(_paths.PhotosFolder, Today), Path.GetDirectoryName(photo.JsonPath));
        Assert.True(File.Exists(photo.SourcePath));
        Assert.Empty(Directory.GetFiles(_paths.InputFolder));
    }

    [Fact]
    public void A_photo_can_be_moved_to_NeedsReview_and_to_the_matching_folders_and_back()
    {
        if (!File.Exists(new OcrSettings().TesseractPath)) return;
        WritePhoto("groom-photo.jpg");
        _processing.ProcessInputFolder(_engine);
        var photo = _store.LoadAll().Single();

        _store.Move(photo, ProfileCategory.NeedsReview);
        Assert.Equal(ProfileCategory.NeedsReview, _store.LoadAll().Single().Profile.Category);
        _store.Move(photo, ProfileCategory.Photos);
        Assert.Equal(ProfileCategory.Photos, _store.LoadAll().Single().Profile.Category);
        _store.Move(photo, ProfileCategory.Matching);
        Assert.Equal(ProfileCategory.Matching, _store.LoadAll().Single().Profile.Category);
    }

    // ------------------------------------------------------------------ Incompatible and the group folders

    [Fact]
    public void Profiles_are_filed_in_group_folders()
    {
        Write("a-age.txt", Profile("Younger Groom", dob: "01-01-1996"));
        Write("b-gender.txt", Profile("Some Girl", gender: "Female", phone: "9000000002"));
        Write("c-both.txt", Profile("Young Girl", gender: "Female", dob: "01-01-1996", phone: "9000000003"));
        Write("d-gothram.txt", Profile("Same Gothram", gothram: "Chaturbila", phone: "9000000004"));
        Write("e-salary.txt", Profile("Low Salary", salary: "10 LPA", phone: "9000000005"));
        Write("f-both.txt", Profile("Both Fail", gothram: "Chaturbila", salary: "10 LPA", phone: "9000000006"));
        Write("g-good.txt", Profile("Good Groom", phone: "9000000007"));

        var summary = _processing.ProcessInputFolder(_engine);
        Assert.Equal(0, summary.Failed);

        string Dir(string root, string group) => Path.Combine(root, Today, group);
        bool In(string dir, string name) => Directory.Exists(dir) && Directory.GetFiles(dir, name + ".json").Length == 1;

        Assert.True(In(Dir(_paths.IncompatibleFolder, "Age"), "Younger Groom"));
        Assert.True(In(Dir(_paths.IncompatibleFolder, "Age"), "Young Girl"));      // age comes before gender
        Assert.True(In(Dir(_paths.IncompatibleFolder, "Gender"), "Some Girl"));
        Assert.True(In(Dir(_paths.NonMatchingFolder, "Gothrams"), "Same Gothram"));
        Assert.True(In(Dir(_paths.NonMatchingFolder, "Salary"), "Low Salary"));
        Assert.True(In(Dir(_paths.NonMatchingFolder, "Gothrams"), "Both Fail"));    // gothram comes before salary
        Assert.True(In(Path.Combine(_paths.MatchingFolder, Today), "Good Groom"));

        var loaded = _store.LoadAll();
        Assert.Equal("Age", loaded.Single(p => p.Profile.FullName == "Younger Groom").Group);
        Assert.Equal(Today, loaded.Single(p => p.Profile.FullName == "Younger Groom").SubFolder);
        Assert.Equal("Salary", loaded.Single(p => p.Profile.FullName == "Low Salary").Group);
        Assert.Equal("", loaded.Single(p => p.Profile.FullName == "Good Groom").Group);
        Assert.Equal(3, summary.Incompatible);
        Assert.Equal(3, summary.NonMatching);
    }

    [Fact]
    public void Moving_a_profile_by_hand_into_a_grouped_folder_files_it_by_its_own_result()
    {
        Write("a.txt", Profile("Low Salary", salary: "10 LPA"));   // Non-Matching \ Salary
        Write("b.txt", Profile("Good Groom", phone: "9000000007")); // Matching
        _processing.ProcessInputFolder(_engine);
        var all = _store.LoadAll();

        // A Non-Matching profile keeps its reason when it is moved to Matching and back.
        var low = all.Single(p => p.Profile.FullName == "Low Salary");
        _store.Move(low, ProfileCategory.Matching);
        Assert.False(Directory.Exists(Path.Combine(_paths.NonMatchingFolder, Today)));
        _store.Move(low, ProfileCategory.NonMatching);
        Assert.Equal("Salary", _store.LoadAll().Single(p => p.Profile.FullName == "Low Salary").Group);

        // A profile that has no failing rule goes to Other.
        var good = all.Single(p => p.Profile.FullName == "Good Groom");
        _store.Move(good, ProfileCategory.NonMatching);
        Assert.Equal("Other", _store.LoadAll().Single(p => p.Profile.FullName == "Good Groom").Group);
        _store.Move(good, ProfileCategory.Incompatible);
        Assert.Equal("Other", _store.LoadAll().Single(p => p.Profile.FullName == "Good Groom").Group);
    }

    [Fact]
    public void An_empty_date_and_group_folder_is_removed_when_the_last_profile_leaves()
    {
        Write("a.txt", Profile("Younger Groom", dob: "01-01-1996"));
        _processing.ProcessInputFolder(_engine);
        var p = _store.LoadAll().Single();
        Assert.True(Directory.Exists(Path.Combine(_paths.IncompatibleFolder, Today, "Age")));

        _store.Move(p, ProfileCategory.Matching);

        Assert.False(Directory.Exists(Path.Combine(_paths.IncompatibleFolder, Today)));
        Assert.True(Directory.Exists(_paths.IncompatibleFolder));   // the category folder stays
    }

    [Fact]
    public void ListSubFolders_gives_date_folders_only()
    {
        Write("a.txt", Profile("Younger Groom", dob: "01-01-1996"));
        _processing.ProcessInputFolder(_engine);
        Assert.Equal(new[] { Today }, _store.ListSubFolders(ProfileCategory.Incompatible));
    }
}
