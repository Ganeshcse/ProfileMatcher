using System.Text.Json;
using ProfileMatcher.Core.Configuration;
using ProfileMatcher.Core.Matching;
using ProfileMatcher.Core.Models;
using ProfileMatcher.Core.Ocr;
using ProfileMatcher.Core.Services;
using ProfileMatcher.Core.Storage;
using Serilog;

namespace ProfileMatcher.Tests;

public class DuplicateDetectorTests
{
    private static readonly ILogger Log = new LoggerConfiguration().CreateLogger();

    private static StoredProfile Stored(string name, string dob = "NA", string phone = "NA", string? hash = null,
        ProfileCategory cat = ProfileCategory.Matching, DateTime? processed = null) => new()
    {
        JsonPath = $"{name}.json",
        SubFolder = "19.12.2026",
        Profile = new GroomProfile
        {
            FullName = name, DateOfBirth = dob, ContactNumbers = new List<string> { phone }, SourceFileHash = hash,
            Category = cat, ProcessedOn = processed ?? DateTime.Now,
        },
    };

    private static GroomProfile Incoming(string name, string dob = "NA", string phone = "NA") =>
        new() { FullName = name, DateOfBirth = dob, ContactNumbers = new List<string> { phone } };

    private static DuplicateDetector Detector(params StoredProfile[] existing) => DuplicateDetector.Build(existing, Log);

    [Fact]
    public void An_identical_file_is_found_by_its_hash()
    {
        var d = Detector(Stored("Ravi Teja", hash: "ABC123"));
        Assert.NotNull(d.FindByHash("abc123"));
        Assert.Null(d.FindByHash("OTHER"));
    }

    [Theory]
    [InlineData("Ravi Teja", "12-05-1992", "9000000001")]            // same details
    [InlineData("Ravi Teja", "12/05/1992", "9999999999")]            // name + dob, other phone, other separators
    [InlineData("Ravi Teja", "NA", "9000000001")]                    // name + phone only
    [InlineData("Teja Ravi", "12.05.1992", "NA")]                    // surname first
    [InlineData("Chi. R. Ravi Teja", "12-05-92", "NA")]              // title, initial, two-digit year
    [InlineData("Ravi Tejaa", "12-05-1992", "NA")]                   // one-letter OCR slip is tolerated for longer words? (Tejaa -> teja)
    public void The_same_person_is_found_from_two_agreeing_details(string name, string dob, string phone)
    {
        var d = Detector(Stored("Ravi Teja", "12-05-1992", "9000000001"));
        Assert.NotNull(d.FindByIdentity(Incoming(name, dob, phone)));
    }

    [Theory]
    [InlineData("Ravi Teja", "NA", "NA")]                            // name alone
    [InlineData("Other Person", "12-05-1992", "NA")]                 // dob alone
    [InlineData("Other Person", "NA", "9000000001")]                 // phone alone (e.g. a brother sharing the father's number)
    [InlineData("Other Person", "12-05-1992", "9000000001")]         // twin: same dob and phone but a different name
    [InlineData("Ravi Teja", "13-05-1992", "9111111111")]            // same name, different dob and phone
    public void One_shared_detail_is_not_enough(string name, string dob, string phone)
    {
        var d = Detector(Stored("Ravi Teja", "12-05-1992", "9000000001"));
        Assert.Null(d.FindByIdentity(Incoming(name, dob, phone)));
    }

    [Fact]
    public void When_no_name_can_be_read_date_of_birth_and_phone_together_still_match()
    {
        var d = Detector(Stored("Ravi Teja", "12-05-1992", "9000000001"));
        Assert.NotNull(d.FindByIdentity(Incoming("NA", "12-05-1992", "9000000001")));
        Assert.Null(d.FindByIdentity(Incoming("NA", "12-05-1992", "NA")));
    }

    [Fact]
    public void The_oldest_matching_profile_is_the_original()
    {
        var older = Stored("Ravi Teja", "12-05-1992", processed: new DateTime(2026, 12, 1));
        var newer = Stored("Ravi Teja", "12-05-1992", processed: new DateTime(2026, 12, 10));
        var m = Detector(newer, older).FindByIdentity(Incoming("Ravi Teja", "12-05-1992"));
        Assert.Same(older, m!.Original);
    }

    [Fact]
    public void A_profile_already_in_the_duplicate_folder_is_never_the_original()
    {
        var d = Detector(Stored("Ravi Teja", "12-05-1992", hash: "H", cat: ProfileCategory.Duplicate));
        Assert.Null(d.FindByIdentity(Incoming("Ravi Teja", "12-05-1992")));
        Assert.Null(d.FindByHash("H"));
    }

    [Fact]
    public void A_profile_filed_during_the_run_is_added_for_the_next_file()
    {
        var d = Detector();
        Assert.Null(d.FindByIdentity(Incoming("Ravi Teja", "12-05-1992")));
        d.Add(Stored("Ravi Teja", "12-05-1992"));
        Assert.NotNull(d.FindByIdentity(Incoming("Ravi Teja", "12-05-1992")));
    }
}

public sealed class DuplicateStorageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pm-dup-" + Guid.NewGuid().ToString("N"));
    private readonly PathSettings _paths;
    private readonly ProfileStore _store;
    private readonly FollowUpStore _followUps;

    public DuplicateStorageTests()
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
        _followUps = new FollowUpStore(_paths.FollowUpFile);
        _store = new ProfileStore(_paths, _followUps, new LoggerConfiguration().CreateLogger());
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private StoredProfile SaveOne(string name, ProfileCategory cat)
    {
        var src = Path.Combine(_paths.InputFolder, name + ".jpg");
        File.WriteAllText(src, "image " + name);
        return _store.Save(new GroomProfile { FullName = name }, src, cat);
    }

    [Fact]
    public void Marking_by_hand_moves_the_profile_and_leaves_the_original_link_blank()
    {
        var s = SaveOne("Ravi Teja", ProfileCategory.Matching);
        s.Profile.Notes = "keep me";
        _store.Move(s, ProfileCategory.Duplicate);

        var date = DateTime.Now.ToString("dd.MM.yyyy");
        Assert.Equal(Path.Combine(_paths.DuplicateFolder, date, "Ravi Teja.json"), s.JsonPath);
        Assert.True(File.Exists(s.SourcePath));
        Assert.Empty(Directory.GetFiles(_paths.MatchingFolder, "*", SearchOption.AllDirectories));

        var loaded = _store.LoadAll().Single();
        Assert.Equal(ProfileCategory.Duplicate, loaded.Profile.Category);
        Assert.True(loaded.Profile.DuplicateOf!.MarkedManually);
        Assert.Null(loaded.Profile.DuplicateOf.OriginalProfileId);
        Assert.Equal("", loaded.Profile.DuplicateOf.OriginalJsonPath);
        Assert.Equal(ProfileCategory.Matching, loaded.Profile.DuplicateOf.PreviousCategory);
        Assert.Equal("keep me", loaded.Profile.Notes);
        Assert.Contains(loaded.Profile.History, h => h.Action.Contains("original profile not linked"));
    }

    [Fact]
    public void Moving_a_duplicate_back_clears_the_duplicate_mark()
    {
        var s = SaveOne("Ravi Teja", ProfileCategory.Matching);
        _store.Move(s, ProfileCategory.Duplicate);
        _store.Move(s, ProfileCategory.PartialMatching);

        var loaded = _store.LoadAll().Single();
        Assert.Equal(ProfileCategory.PartialMatching, loaded.Profile.Category);
        Assert.Null(loaded.Profile.DuplicateOf);
    }

    [Fact]
    public void A_duplicate_keeps_pointing_at_its_original_when_the_original_moves()
    {
        var original = SaveOne("Ravi Teja", ProfileCategory.Matching);
        var dup = SaveOne("Ravi Teja copy", ProfileCategory.Matching);
        _store.Move(dup, ProfileCategory.Duplicate, new DuplicateInfo
        {
            OriginalProfileId = original.Profile.ProfileId,
            OriginalProfileName = original.Profile.FullName,
            OriginalJsonPath = original.JsonPath,
            OriginalLocation = "Matching \\ x",
            Reason = "test",
        });

        _store.Move(original, ProfileCategory.NonMatching);

        var reloadedDup = _store.LoadAll().Single(p => p.Profile.Category == ProfileCategory.Duplicate);
        var reloadedOriginal = _store.LoadAll().Single(p => p.Profile.Category == ProfileCategory.NonMatching);
        Assert.Equal(reloadedOriginal.JsonPath, reloadedDup.Profile.DuplicateOf!.OriginalJsonPath);
        Assert.StartsWith("Non-Matching", reloadedDup.Profile.DuplicateOf.OriginalLocation);
        Assert.Equal(original.Profile.ProfileId, reloadedDup.Profile.DuplicateOf.OriginalProfileId);
    }

    [Fact]
    public void Duplicate_is_listed_with_its_date_sub_folder()
    {
        SaveOne("Ravi Teja", ProfileCategory.Duplicate);
        Assert.Equal(new[] { DateTime.Now.ToString("dd.MM.yyyy") }, _store.ListSubFolders(ProfileCategory.Duplicate));
    }
}

/// <summary>A whole run over text profiles, so no OCR is needed.</summary>
public sealed class DuplicateRunTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pm-run-" + Guid.NewGuid().ToString("N"));
    private readonly PathSettings _paths;
    private readonly ProfileStore _store;
    private readonly ProcessingService _processing;
    private readonly ProfileMatcherEngine _engine;

    public DuplicateRunTests()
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

        var bride = new BrideProfile { FullName = "Bride", Gothram = "Chaturbila", Star = "Sathabisham", Address = "Anakapalli Dist" };
        bride.Location = LocationService.ResolveBride(bride.Address);
        _engine = new ProfileMatcherEngine(bride, new[] { "Rohini", "Makha" }, new MatchingCriteriaFile());
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private string Write(string name, string text, DateTime written)
    {
        var path = Path.Combine(_paths.InputFolder, name);
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, written);
        return path;
    }

    private const string Ravi = "Name : Ravi Teja\nGender : Male\nDate of Birth : 12-05-1992\nStar : Rohini\nGothram : Kashyapa\nSalary : 30 LPA\nAddress : Hyderabad\nContact : 9000000001";

    [Fact]
    public void Repeats_in_the_input_folder_are_linked_to_the_oldest_copy_and_moved_to_DuplicateProfiles()
    {
        var t = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        Write("a-first.txt", Ravi, t);
        // same person, different words and different bytes
        Write("b-second.txt", "Name : Teja Ravi\nDate of Birth : 12.05.1992\nStar : Rohini\nGothram : Kashyapa\nSalary : 30 LPA\nContact : 9000000001", t.AddHours(1));
        // identical bytes under another name
        Write("c-third.txt", Ravi, t.AddHours(2));
        // a different person who happens to share the phone number
        Write("d-brother.txt", "Name : Ravi Kiran\nGender : Male\nDate of Birth : 01-01-1995\nStar : Rohini\nGothram : Kashyapa\nSalary : 30 LPA\nContact : 9000000001", t.AddHours(3));

        var summary = _processing.ProcessInputFolder(_engine);

        Assert.Equal(2, summary.Duplicate);
        Assert.Equal(0, summary.Failed);
        var all = _store.LoadAll();
        var original = all.Single(p => p.Profile.OriginalFileName == "a-first.txt");
        Assert.NotEqual(ProfileCategory.Duplicate, original.Profile.Category);

        var dups = all.Where(p => p.Profile.Category == ProfileCategory.Duplicate).ToList();
        Assert.Equal(2, dups.Count);
        Assert.All(dups, d =>
        {
            Assert.Equal(original.Profile.ProfileId, d.Profile.DuplicateOf!.OriginalProfileId);
            Assert.Equal(original.JsonPath, d.Profile.DuplicateOf.OriginalJsonPath);
            Assert.False(d.Profile.DuplicateOf.MarkedManually);
            Assert.False(string.IsNullOrWhiteSpace(d.Profile.DuplicateOf.Reason));
            Assert.StartsWith(_paths.DuplicateFolder, d.JsonPath);
            Assert.True(File.Exists(d.SourcePath));
        });
        Assert.Contains(dups, d => d.Profile.DuplicateOf!.Reason.Contains("identical"));
        Assert.Contains(dups, d => d.Profile.DuplicateOf!.Reason.Contains("Same name and date of birth"));

        // the person who only shares a phone number is a separate profile
        Assert.Contains(all, p => p.Profile.FullName == "Ravi Kiran" && p.Profile.Category != ProfileCategory.Duplicate);
        Assert.Empty(Directory.GetFiles(_paths.InputFolder));
    }

    [Fact]
    public void A_profile_that_is_already_filed_is_recognised_on_a_later_run()
    {
        var t = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        Write("first.txt", Ravi, t);
        _processing.ProcessInputFolder(_engine);

        Write("again.txt", Ravi, t.AddDays(5));
        var second = _processing.ProcessInputFolder(_engine);

        Assert.Equal(1, second.Duplicate);
        var all = _store.LoadAll();
        Assert.Equal(1, all.Count(p => p.Profile.Category != ProfileCategory.Duplicate));
        var dup = all.Single(p => p.Profile.Category == ProfileCategory.Duplicate);
        Assert.Equal("Ravi Teja", dup.Profile.DuplicateOf!.OriginalProfileName);
        Assert.Equal("Ravi Teja", dup.Profile.FullName);
        Assert.Equal("again.txt", dup.Profile.OriginalFileName);
    }

    [Fact]
    public void The_older_file_is_processed_first_whatever_its_name()
    {
        var t = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        Write("a-newer-name-first.txt", Ravi, t.AddDays(1));
        Write("z-older.txt", Ravi, t);

        _processing.ProcessInputFolder(_engine);

        var original = _store.LoadAll().Single(p => p.Profile.Category != ProfileCategory.Duplicate);
        Assert.Equal("z-older.txt", original.Profile.OriginalFileName);
    }
}
