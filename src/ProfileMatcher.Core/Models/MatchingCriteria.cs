namespace ProfileMatcher.Core.Models;

/// <summary>Mirrors Bride_Details\matchingCriteria.json.</summary>
public sealed class MatchingCriteriaFile
{
    public CriteriaSection MatchingCriteria { get; set; } = new();
    public LocationPreferenceSection LocationPreference { get; set; } = new();
}

public sealed class CriteriaSection
{
    public DateOfBirthCriterion DateOfBirth { get; set; } = new();
    public GenderCriterion Gender { get; set; } = new();
    public GroomStarCriterion GroomStar { get; set; } = new();
    public GothramCriterion Gothram { get; set; } = new();
    public SalaryCriterion Salary { get; set; } = new();
}

public sealed class DateOfBirthCriterion
{
    /// <summary>
    /// The groom must be at least this many days older than the bride, i.e. born at least this many days before her.
    /// 1 means "born before the bride". Null switches the check off.
    /// </summary>
    public int? MinimumDaysOlderThanBride { get; set; } = 1;
}

public sealed class GenderCriterion
{
    /// <summary>The groom must be this gender. Empty switches the check off.</summary>
    public string GroomMustBe { get; set; } = "Male";
}

public sealed class GroomStarCriterion
{
    public bool MustBeInBrideMatchingStars { get; set; } = true;
}

public sealed class GothramCriterion
{
    public bool GroomGothramMustDifferFromBride { get; set; } = true;
    public bool GroomSwagothramMustDifferFromBride { get; set; } = true;
    public bool GroomMaternalGothramMayMatchBrideMaternalGothram { get; set; } = true;
}

public sealed class SalaryCriterion
{
    public string Currency { get; set; } = "INR";
    public decimal MinimumAnnualSalary { get; set; } = 2_000_000m;
    public decimal MinimumMonthlySalary { get; set; } = 120_000m;
    public List<string> SkipComparisonForCurrencies { get; set; } = new() { "USD", "AED" };
}

public sealed class LocationPreferenceSection
{
    public NearbyDefinition NearbyDefinition { get; set; } = new();
}

public sealed class NearbyDefinition
{
    public double MaximumDistanceKm { get; set; } = 400;
}
