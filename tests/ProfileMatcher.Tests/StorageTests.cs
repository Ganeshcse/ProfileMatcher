using ProfileMatcher.Core.Configuration;
using ProfileMatcher.Core.Models;
using ProfileMatcher.Core.Storage;
using Serilog;

namespace ProfileMatcher.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pm-tests-" + Guid.NewGuid().ToString("N"));
    private readonly PathSettings _paths;
    private readonly FollowUpStore _followUps;
    private readonly ProfileStore _store;

    public StorageTests()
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

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private StoredProfile SaveOne(string name, ProfileCategory cat)
    {
        var src = Path.Combine(_paths.InputFolder, name + ".jpg");
        File.WriteAllText(src, "image");
        return _store.Save(new GroomProfile { FullName = name }, src, cat);
    }

    [Fact]
    public void Profile_is_saved_under_a_date_folder_and_the_original_is_moved()
    {
        var s = SaveOne("Ravi Kumar", ProfileCategory.Matching);
        var dateFolder = DateTime.Now.ToString("dd.MM.yyyy");

        Assert.Equal(Path.Combine(_paths.MatchingFolder, dateFolder, "Ravi Kumar.json"), s.JsonPath);
        Assert.True(File.Exists(s.SourcePath));
        Assert.False(File.Exists(Path.Combine(_paths.InputFolder, "Ravi Kumar.jpg")));
    }

    [Fact]
    public void Moving_keeps_notes_updates_followup_links_and_leaves_nothing_behind()
    {
        var s = SaveOne("Ravi Kumar", ProfileCategory.NonMatching);
        s.Profile.Notes = "Called the father, call back on Sunday";
        _store.Save(s);
        _followUps.Add(s.Profile, s.JsonPath, DateTime.Today.AddDays(2), "call back");
        var oldJson = s.JsonPath;

        _store.Move(s, ProfileCategory.Matching);

        Assert.False(File.Exists(oldJson));
        Assert.StartsWith(_paths.MatchingFolder, s.JsonPath);
        Assert.True(File.Exists(s.SourcePath));
        Assert.Equal(s.JsonPath, _followUps.LoadAll().Single().ProfileJsonPath);

        var reloaded = _store.LoadAll().Single();
        Assert.Equal(ProfileCategory.Matching, reloaded.Profile.Category);
        Assert.Equal("Called the father, call back on Sunday", reloaded.Profile.Notes);
        Assert.Contains(reloaded.Profile.History, h => h.Action.Contains("Moved from Non-Matching to Matching"));
    }

    [Fact]
    public void A_profile_can_move_between_any_two_folders()
    {
        var s = SaveOne("Ravi Kumar", ProfileCategory.Matching);
        _store.Move(s, ProfileCategory.PartialMatching);
        _store.Move(s, ProfileCategory.NonMatching);
        _store.Move(s, ProfileCategory.Matching);
        Assert.Single(_store.LoadAll());
        Assert.StartsWith(_paths.MatchingFolder, s.JsonPath);
    }

    [Fact]
    public void Two_grooms_with_the_same_name_do_not_overwrite_each_other()
    {
        SaveOne("Ravi Kumar", ProfileCategory.Matching);
        SaveOne("Ravi Kumar", ProfileCategory.Matching);
        Assert.Equal(2, _store.LoadAll().Count);
    }

    [Fact]
    public void Followups_can_be_marked_done_and_listed_when_due()
    {
        var s = SaveOne("Ravi Kumar", ProfileCategory.Matching);
        var f = _followUps.Add(s.Profile, s.JsonPath, DateTime.Today.AddDays(-1), "overdue");
        _followUps.Add(s.Profile, s.JsonPath, DateTime.Today.AddDays(5), "later");
        Assert.Single(_followUps.Due(DateTime.Today));
        _followUps.SetDone(f.Id, true);
        Assert.Empty(_followUps.Due(DateTime.Today));
    }

    [Fact]
    public void Sub_folder_is_tracked_and_listed()
    {
        var s = SaveOne("Ravi Kumar", ProfileCategory.PartialMatching);
        var date = DateTime.Now.ToString("dd.MM.yyyy");
        Assert.Equal(date, s.SubFolder);
        Assert.Equal(new[] { date }, _store.ListSubFolders(ProfileCategory.PartialMatching));
        Assert.Empty(_store.ListSubFolders(ProfileCategory.Matching));
        Assert.Equal(date, _store.LoadAll().Single().SubFolder);

        // An older date folder shows up too, and a moved profile reports its new sub-folder.
        Directory.CreateDirectory(Path.Combine(_paths.PartialMatchingFolder, "01.01.2026"));
        Assert.Equal(2, _store.ListSubFolders(ProfileCategory.PartialMatching).Count);
        _store.Move(s, ProfileCategory.Matching);
        Assert.Equal(date, s.SubFolder);
    }

    [Fact]
    public void Profiles_keep_the_order_in_which_they_were_processed()
    {
        var a = SaveOne("Zed", ProfileCategory.Matching);
        Thread.Sleep(20);
        var b = SaveOne("Alpha", ProfileCategory.NonMatching);
        Thread.Sleep(20);
        var c = SaveOne("Mid", ProfileCategory.PartialMatching);
        var order = _store.LoadAll().OrderBy(p => p.Profile.ProcessedOn).Select(p => p.Profile.FullName).ToArray();
        Assert.Equal(new[] { "Zed", "Alpha", "Mid" }, order);
    }
}
