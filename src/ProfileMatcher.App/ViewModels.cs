using System.ComponentModel;
using ProfileMatcher.Core.Models;
using ProfileMatcher.Core.Storage;

namespace ProfileMatcher.App;

public sealed class KeyValueRow
{
    public KeyValueRow(string key, string value) { Key = key; Value = value; }
    public string Key { get; }
    public string Value { get; }
}

public sealed class CriterionRow
{
    public CriterionRow(CriterionResult r)
    {
        Name = r.Name;
        Result = r.Status switch
        {
            CriterionStatus.Pass => "Met",
            CriterionStatus.Fail => "Not met",
            CriterionStatus.Skipped => "Not compared",
            _ => "Unknown",
        };
        Detail = r.Detail;
        Status = r.Status;
    }

    public string Name { get; }
    public string Result { get; }
    public string Detail { get; }
    public CriterionStatus Status { get; }
}

/// <summary>One line in the profile list.</summary>
public sealed class ProfileRow : INotifyPropertyChanged
{
    public ProfileRow(StoredProfile stored) => Stored = stored;

    public StoredProfile Stored { get; }
    public GroomProfile Profile => Stored.Profile;

    /// <summary>The groom's name; for a photo or a file that could not be read, the file name.</summary>
    public string Name => Na.IsNa(Profile.FullName) && Profile.Category is ProfileCategory.Photos or ProfileCategory.NeedsReview
        ? Profile.OriginalFileName
        : Profile.FullName;
    public string Folder => Profile.Category.Display();
    public string Star => Profile.Star;
    public string Gothram => Profile.Gothram;
    public string Salary => Profile.Salary;
    public string Date => Profile.ProcessedOn.ToString("dd.MM.yyyy");
    public string SubFolder => Stored.SubFolder;

    /// <summary>
    /// The reason group: Age / Gender (Incompatible), Gothrams / Salary (Non-Matching), or why a file needs review.
    /// Empty for the other folders.
    /// </summary>
    public string Group => Profile.Category switch
    {
        ProfileCategory.NonMatching or ProfileCategory.Incompatible => string.IsNullOrEmpty(Stored.Group) ? ProfileGroups.Other : Stored.Group,
        ProfileCategory.NeedsReview => string.IsNullOrEmpty(Profile.ReviewKind) ? ProfileGroups.Other : Profile.ReviewKind,
        _ => "",
    };
    public DateTime ProcessedOn => Profile.ProcessedOn;
    public string ProcessedText => Profile.ProcessedOn.ToString("dd.MM.yyyy HH:mm:ss");
    public string Review => Profile.Match.NeedsReview ? "Review" : "";

    /// <summary>For a duplicate: the original's name, or "(not linked)" when it was marked by hand. Empty otherwise.</summary>
    public string DuplicateOf => Profile.DuplicateOf is null
        ? ""
        : Profile.DuplicateOf.OriginalProfileId is null ? "(not linked)" : Profile.DuplicateOf.OriginalProfileName;

    public string Distance => Profile.Match.Location.Priority switch
    {
        "Near" => $"Near ({Profile.Match.Location.DistanceKm:0} km)",
        "Far" => $"Far ({Profile.Match.Location.DistanceKm:0} km)",
        _ => "Unknown",
    };

    /// <summary>Near profiles first, then unknown, then far.</summary>
    public int PriorityRank => Profile.Match.Location.Priority switch { "Near" => 0, "Unknown" => 1, _ => 2 };

    public event PropertyChangedEventHandler? PropertyChanged;
    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}

public sealed class FollowUpRow
{
    public FollowUpRow(FollowUp f, ProfileRow? profile)
    {
        FollowUp = f;
        Profile = profile;
    }

    public FollowUp FollowUp { get; }
    public ProfileRow? Profile { get; }

    public DateTime Date => FollowUp.Date;
    public string DateText => FollowUp.Date.ToString("dd.MM.yyyy");
    public string ProfileName => Profile?.Name ?? FollowUp.ProfileName + " (profile not found)";
    public string Folder => Profile?.Folder ?? "?";
    public string Note => FollowUp.Note;
    public bool Done => FollowUp.Done;
    public bool IsOverdue => !FollowUp.Done && FollowUp.Date.Date < DateTime.Today;
    public bool IsToday => !FollowUp.Done && FollowUp.Date.Date == DateTime.Today;
    public string Status => FollowUp.Done ? "Done" : IsOverdue ? "Overdue" : IsToday ? "Today" : "Upcoming";
}
