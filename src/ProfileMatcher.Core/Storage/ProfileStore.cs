using System.Text;
using System.Text.Json;
using ProfileMatcher.Core.Configuration;
using ProfileMatcher.Core.Models;
using Serilog;

namespace ProfileMatcher.Core.Storage;

/// <summary>A groom profile together with where it currently lives on disk.</summary>
public sealed class StoredProfile
{
    public required GroomProfile Profile { get; init; }
    public required string JsonPath { get; set; }

    /// <summary>Date folder under the category folder that holds the profile, e.g. "19.12.2026".</summary>
    public string SubFolder { get; set; } = "";

    /// <summary>Group folder inside the date folder (Age, Gender, Gothrams, Salary, Other), or "" when the profile is not grouped.</summary>
    public string Group { get; set; } = "";

    /// <summary>Full path of the original image/pdf/text file stored next to the json, or null if it is missing.</summary>
    public string? SourcePath =>
        Na.IsNa(Profile.StoredFileName) ? null : Path.Combine(Path.GetDirectoryName(JsonPath)!, Profile.StoredFileName);
}

/// <summary>
/// Saves groom profiles as json plus the original file under Matching / Partial-Matching / Non-Matching,
/// in a sub-folder named with the current date (DD.MM.YYYY), and moves them between folders.
/// </summary>
public sealed class ProfileStore
{
    public const string DateFolderFormat = "dd.MM.yyyy";

    private readonly PathSettings _paths;
    private readonly FollowUpStore _followUps;
    private readonly ILogger _log;

    public ProfileStore(PathSettings paths, FollowUpStore followUps, ILogger log)
    {
        _paths = paths;
        _followUps = followUps;
        _log = log;
    }

    public string RootFor(ProfileCategory category) => category switch
    {
        ProfileCategory.Matching => _paths.MatchingFolder,
        ProfileCategory.PartialMatching => _paths.PartialMatchingFolder,
        ProfileCategory.Duplicate => _paths.DuplicateFolder,
        ProfileCategory.Incompatible => _paths.IncompatibleFolder,
        ProfileCategory.NeedsReview => _paths.NeedsReviewFolder,
        ProfileCategory.Photos => _paths.PhotosFolder,
        _ => _paths.NonMatchingFolder,
    };

    private string DirectoryFor(ProfileCategory category, GroomProfile profile)
    {
        var dir = Path.Combine(RootFor(category), DateTime.Now.ToString(DateFolderFormat));
        var group = ProfileGroups.For(category, profile);
        return group.Length == 0 ? dir : Path.Combine(dir, group);
    }

    /// <summary>Splits "19.12.2026\Age" (the folder of a profile relative to its category folder) into date and group.</summary>
    private static (string Date, string Group) SplitRelative(string relative)
    {
        var parts = relative.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? ("", "") : (parts[0], parts.Length > 1 ? string.Join("\\", parts.Skip(1)) : "");
    }

    public StoredProfile Save(GroomProfile profile, string sourceFilePath, ProfileCategory category)
    {
        profile.Category = category;
        var dir = DirectoryFor(category, profile);
        Directory.CreateDirectory(dir);

        var baseName = SafeFileName(Na.IsNa(profile.FullName) ? Path.GetFileNameWithoutExtension(sourceFilePath) : profile.FullName);
        var jsonPath = UniquePath(dir, baseName, ".json");
        var sourceTarget = UniquePath(dir, Path.GetFileNameWithoutExtension(sourceFilePath), Path.GetExtension(sourceFilePath));

        profile.StoredFileName = Path.GetFileName(sourceTarget);
        profile.History.Add(new HistoryEntry { Action = $"Processed and placed in {category.Display()}" });

        WriteJson(jsonPath, profile);
        try
        {
            File.Move(sourceFilePath, sourceTarget);
        }
        catch
        {
            // Do not leave a json behind for a file that is still in the input folder.
            try { File.Delete(jsonPath); } catch { /* best effort */ }
            throw;
        }

        var (date, group) = SplitRelative(Path.GetRelativePath(RootFor(category), dir));
        return new StoredProfile { Profile = profile, JsonPath = jsonPath, SubFolder = date, Group = group };
    }

    /// <summary>Sub-folder names that exist on disk for a category (they are named with the processing date).</summary>
    public List<string> ListSubFolders(ProfileCategory category)
    {
        var root = RootFor(category);
        if (!Directory.Exists(root))
            return new List<string>();
        return Directory.EnumerateDirectories(root).Select(d => Path.GetFileName(d)!).ToList();
    }

    public List<StoredProfile> LoadAll()
    {
        var list = new List<StoredProfile>();
        foreach (var category in Enum.GetValues<ProfileCategory>())
        {
            var root = RootFor(category);
            if (!Directory.Exists(root))
                continue;

            foreach (var file in Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories))
            {
                try
                {
                    var profile = JsonSerializer.Deserialize<GroomProfile>(File.ReadAllText(file, Encoding.UTF8), AppSettings.JsonOptions);
                    if (profile is null || profile.ProfileId == Guid.Empty)
                        continue;

                    // The folder is the truth: if a file was moved by hand, follow it.
                    if (profile.Category != category)
                        profile.Category = category;

                    var (date, group) = SplitRelative(Path.GetRelativePath(root, Path.GetDirectoryName(file)!));
                    list.Add(new StoredProfile { Profile = profile, JsonPath = file, SubFolder = date, Group = group });
                }
                catch (Exception ex)
                {
                    _log.Error("File: {File} | Groom: Unknown | Stage: Load saved profile | Error: {Error}", file, ex.Message);
                }
            }
        }
        return list;
    }

    public void Save(StoredProfile stored) => WriteJson(stored.JsonPath, stored.Profile);

    /// <summary>
    /// Moves the json and the original file to another category folder (today's date sub-folder).
    /// Nothing is deleted; notes are kept and follow-up links are updated.
    /// </summary>
    /// <param name="duplicate">Only used when the target is Duplicate. Leave null for "marked by hand": the original link stays blank.</param>
    public void Move(StoredProfile stored, ProfileCategory target, DuplicateInfo? duplicate = null)
    {
        var profile = stored.Profile;
        if (profile.Category == target)
            return;

        var oldJson = stored.JsonPath;
        var oldSource = stored.SourcePath;

        // The group folder (Age, Gothrams, ...) depends on the profile's own match result, not on where it came from.
        var dir = DirectoryFor(target, profile);
        Directory.CreateDirectory(dir);

        var newJson = UniquePath(dir, Path.GetFileNameWithoutExtension(oldJson), ".json");
        string? newSource = null;
        if (oldSource is not null && File.Exists(oldSource))
            newSource = UniquePath(dir, Path.GetFileNameWithoutExtension(oldSource), Path.GetExtension(oldSource));

        var from = profile.Category;
        var previousDuplicate = profile.DuplicateOf;
        profile.Category = target;
        profile.ManuallyClassified = true;
        if (newSource is not null)
            profile.StoredFileName = Path.GetFileName(newSource);

        var action = $"Moved from {from.Display()} to {target.Display()}";
        if (target == ProfileCategory.Duplicate)
        {
            profile.DuplicateOf = duplicate ?? new DuplicateInfo
            {
                MarkedManually = true,
                Reason = "Marked as duplicate by the user. The original profile is not linked.",
                PreviousCategory = from,
            };
            action = profile.DuplicateOf.OriginalProfileId is null
                ? $"Marked as duplicate (moved from {from.Display()}); original profile not linked"
                : $"Marked as duplicate of {profile.DuplicateOf.OriginalProfileName} (moved from {from.Display()})";
        }
        else if (from == ProfileCategory.Duplicate)
        {
            profile.DuplicateOf = null;
            action = $"No longer a duplicate; moved to {target.Display()}";
        }
        profile.History.Add(new HistoryEntry { Action = action });

        try
        {
            if (newSource is not null)
                File.Move(oldSource!, newSource);
            WriteJson(newJson, profile);
            File.Delete(oldJson);
        }
        catch
        {
            // Roll back the move of the original file so json and file stay together.
            if (newSource is not null && File.Exists(newSource) && !File.Exists(oldSource!))
                File.Move(newSource, oldSource!);
            profile.Category = from;
            profile.DuplicateOf = previousDuplicate;
            if (oldSource is not null)
                profile.StoredFileName = Path.GetFileName(oldSource);
            throw;
        }

        var (newDate, newGroup) = SplitRelative(Path.GetRelativePath(RootFor(target), dir));
        stored.JsonPath = newJson;
        stored.SubFolder = newDate;
        stored.Group = newGroup;
        _followUps.UpdateProfilePath(profile.ProfileId, newJson);
        UpdateDuplicateLinks(profile.ProfileId, newJson, $"{target.Display()} \\ {stored.SubFolder}");
        TryRemoveEmptyFolders(Path.GetDirectoryName(oldJson)!, RootFor(from));
        _log.Information("Moved profile {Name} from {From} to {To}", profile.FullName, from.Display(), target.Display());
    }

    /// <summary>When an original profile moves, the duplicates that point to it get its new path.</summary>
    private void UpdateDuplicateLinks(Guid originalId, string newJsonPath, string location)
    {
        var root = RootFor(ProfileCategory.Duplicate);
        if (!Directory.Exists(root))
            return;

        var idText = originalId.ToString();
        foreach (var file in Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories))
        {
            try
            {
                var text = File.ReadAllText(file, Encoding.UTF8);
                if (!text.Contains(idText, StringComparison.OrdinalIgnoreCase))
                    continue;
                var dup = JsonSerializer.Deserialize<GroomProfile>(text, AppSettings.JsonOptions);
                if (dup?.DuplicateOf?.OriginalProfileId != originalId)
                    continue;
                dup.DuplicateOf.OriginalJsonPath = newJsonPath;
                dup.DuplicateOf.OriginalLocation = location;
                WriteJson(file, dup);
            }
            catch (Exception ex)
            {
                _log.Warning("File: {File:l} | Groom: Unknown | Stage: Update duplicate link | Error: {Error:l}", file, ex.Message);
            }
        }
    }

    private static void WriteJson(string path, GroomProfile profile) =>
        File.WriteAllText(path, JsonSerializer.Serialize(profile, AppSettings.JsonOptions), new UTF8Encoding(false));

    /// <summary>Removes the (group and) date folder a profile left, when nothing else is in it. The category folder itself stays.</summary>
    private static void TryRemoveEmptyFolders(string dir, string root)
    {
        try
        {
            var rootFull = Path.GetFullPath(root).TrimEnd('\\', '/');
            while (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any() &&
                   Path.GetFullPath(dir).TrimEnd('\\', '/').StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                Directory.Delete(dir);
                dir = Path.GetDirectoryName(dir.TrimEnd('\\', '/'))!;
            }
        }
        catch { /* leaving an empty folder is harmless */ }
    }

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder();
        foreach (var ch in name.Trim())
            sb.Append(invalid.Contains(ch) ? '_' : ch);
        var s = sb.ToString().Trim(' ', '.');
        return s.Length == 0 ? "profile" : s;
    }

    private static string UniquePath(string dir, string baseName, string extension)
    {
        var path = Path.Combine(dir, baseName + extension);
        var n = 2;
        while (File.Exists(path))
            path = Path.Combine(dir, $"{baseName} ({n++}){extension}");
        return path;
    }
}
