namespace ProfileMatcher.Core.Models;

public enum ProfileCategory
{
    Matching,
    PartialMatching,
    NonMatching,
    /// <summary>The same profile was received before. Kept in the DuplicateProfiles folder.</summary>
    Duplicate,
    /// <summary>Age (date of birth) or gender rule not met. Kept in the Incompatible folder.</summary>
    Incompatible,
    /// <summary>A file that could not be read into a profile. Kept in the NeedsReview folder until the user decides.</summary>
    NeedsReview,
    /// <summary>A picture of the groom only, with no bio-data. Kept in the Photos folder.</summary>
    Photos,
}

public enum CriterionStatus
{
    Pass,
    Fail,
    Unknown,
    Skipped,
}

public static class ProfileCategoryExtensions
{
    public static string Display(this ProfileCategory c) => c switch
    {
        ProfileCategory.Matching => "Matching",
        ProfileCategory.PartialMatching => "Partial-Matching",
        ProfileCategory.NonMatching => "Non-Matching",
        ProfileCategory.Duplicate => "Duplicate",
        ProfileCategory.Incompatible => "Incompatible",
        ProfileCategory.NeedsReview => "Needs Review",
        ProfileCategory.Photos => "Photos",
        _ => c.ToString(),
    };
}

public sealed class SalaryInfo
{
    public string Raw { get; set; } = Na.Value;
    /// <summary>INR, USD, AED, other ISO-like code, or NA.</summary>
    public string Currency { get; set; } = Na.Value;
    public decimal? MinAmount { get; set; }
    public decimal? MaxAmount { get; set; }
    /// <summary>Annual, Monthly or NA.</summary>
    public string Period { get; set; } = Na.Value;
    /// <summary>Set when the period or unit had to be guessed.</summary>
    public string? Assumption { get; set; }
}

public sealed class LocationInfo
{
    public string Text { get; set; } = Na.Value;
    public string District { get; set; } = Na.Value;
    public double? DistanceKm { get; set; }
    /// <summary>Near, Far or Unknown.</summary>
    public string Priority { get; set; } = "Unknown";
}

public sealed class CriterionResult
{
    public string Name { get; set; } = "";
    public CriterionStatus Status { get; set; }
    public string Detail { get; set; } = "";
}

public sealed class MatchResult
{
    public ProfileCategory Category { get; set; }
    public List<CriterionResult> Criteria { get; set; } = new();
    public LocationInfo Location { get; set; } = new();
    public bool NeedsReview { get; set; }
    public List<string> Remarks { get; set; } = new();
    public DateTime EvaluatedOn { get; set; } = DateTime.Now;
}

public static class Na
{
    public const string Value = "NA";
    public static bool IsNa(string? s) => string.IsNullOrWhiteSpace(s) || s.Trim().Equals(Value, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Fields common to bride and groom profiles. Missing values are "NA".</summary>
public class PersonDetails
{
    public string FullName { get; set; } = Na.Value;
    /// <summary>Male, Female or NA.</summary>
    public string Gender { get; set; } = Na.Value;
    public string FathersName { get; set; } = Na.Value;
    public string MothersName { get; set; } = Na.Value;
    public string DateOfBirth { get; set; } = Na.Value;
    public string TimeOfBirth { get; set; } = Na.Value;
    public string PlaceOfBirth { get; set; } = Na.Value;
    public string Star { get; set; } = Na.Value;
    public string Raasi { get; set; } = Na.Value;
    public string Gothram { get; set; } = Na.Value;
    public string MaternalGothram { get; set; } = Na.Value;
    public string Salary { get; set; } = Na.Value;
    public SalaryInfo SalaryDetails { get; set; } = new();
    public string Qualification { get; set; } = Na.Value;
    public string Occupation { get; set; } = Na.Value;
    public string JobDetails { get; set; } = Na.Value;
    public string Address { get; set; } = Na.Value;
    public string ContactDetails { get; set; } = Na.Value;
    public List<string> ContactNumbers { get; set; } = new() { Na.Value };
    /// <summary>Everything else that was found on the profile, e.g. height, complexion, siblings.</summary>
    public Dictionary<string, string> OtherDetails { get; set; } = new();
    public string SourceFile { get; set; } = Na.Value;
}

public sealed class BrideProfile : PersonDetails
{
    public LocationInfo Location { get; set; } = new();
    public DateTime ReadOnUtc { get; set; }
}

public sealed class HistoryEntry
{
    public DateTime On { get; set; } = DateTime.Now;
    public string Action { get; set; } = "";
}

/// <summary>Where a duplicate profile came from. The original link is blank when the user marked the profile by hand.</summary>
public sealed class DuplicateInfo
{
    public bool MarkedManually { get; set; }
    public Guid? OriginalProfileId { get; set; }
    public string OriginalProfileName { get; set; } = "";
    /// <summary>Path of the original profile json when it was linked. Blank when not linked. The id is used to find it again after it moves.</summary>
    public string OriginalJsonPath { get; set; } = "";
    /// <summary>Folder of the original when it was linked, e.g. "Matching \ 19.12.2026".</summary>
    public string OriginalLocation { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTime MarkedOn { get; set; } = DateTime.Now;
    /// <summary>The folder a manually marked profile was in before.</summary>
    public ProfileCategory? PreviousCategory { get; set; }
}

public sealed class GroomProfile : PersonDetails
{
    public Guid ProfileId { get; set; } = Guid.NewGuid();
    public string Expectations { get; set; } = Na.Value;
    public string References { get; set; } = Na.Value;

    /// <summary>Name of the original file stored next to this json.</summary>
    public string StoredFileName { get; set; } = Na.Value;
    public string OriginalFileName { get; set; } = Na.Value;
    public string ExtractionMethod { get; set; } = Na.Value;
    /// <summary>SHA-256 of the original file. Used to recognise the same file when it arrives again.</summary>
    public string? SourceFileHash { get; set; }
    /// <summary>Set when the profile is a duplicate; null otherwise.</summary>
    public DuplicateInfo? DuplicateOf { get; set; }

    /// <summary>For a file in NeedsReview: a short reason group (see ReviewKinds), used by the filter. Empty otherwise.</summary>
    public string ReviewKind { get; set; } = "";
    /// <summary>For a file in NeedsReview: why the file could not be turned into a profile.</summary>
    public string ReviewReason { get; set; } = "";
    public DateTime ProcessedOn { get; set; } = DateTime.Now;

    public MatchResult Match { get; set; } = new();
    /// <summary>Current folder category. Changes when the user moves the profile.</summary>
    public ProfileCategory Category { get; set; }
    public bool ManuallyClassified { get; set; }

    public string Notes { get; set; } = "";
    public List<HistoryEntry> History { get; set; } = new();
}

/// <summary>The reason groups of a file that was sent to NeedsReview.</summary>
public static class ReviewKinds
{
    public const string NoDetails = "No details found";
    public const string Unreadable = "Unreadable file";
    public const string Unsupported = "Unsupported file type";
    public const string ReadError = "Read error";
}

public sealed class FollowUp
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProfileId { get; set; }
    public string ProfileName { get; set; } = "";
    /// <summary>Full path of the groom profile json. Updated when the profile moves folders.</summary>
    public string ProfileJsonPath { get; set; } = "";
    public DateTime Date { get; set; }
    public string Note { get; set; } = "";
    public bool Done { get; set; }
    public DateTime CreatedOn { get; set; } = DateTime.Now;
}

public sealed class MatchingStarFile
{
    public List<string> Items { get; set; } = new();
}
