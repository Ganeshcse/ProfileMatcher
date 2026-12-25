using ProfileMatcher.Core.Models;

namespace ProfileMatcher.Core.Storage;

/// <summary>
/// The sub-folder (inside the date folder) a profile is filed under.
/// Incompatible: Age, Gender. Non-Matching: Gothrams, Salary. Anything that has no clear reason (for example a profile
/// moved there by hand) goes to Other. The other folders are not grouped.
/// </summary>
public static class ProfileGroups
{
    public const string Age = "Age";
    public const string Gender = "Gender";
    public const string Gothrams = "Gothrams";
    public const string Salary = "Salary";
    public const string Other = "Other";

    public static readonly string[] IncompatibleGroups = { Age, Gender, Other };
    public static readonly string[] NonMatchingGroups = { Gothrams, Salary, Other };

    public static bool IsGrouped(ProfileCategory category) =>
        category is ProfileCategory.Incompatible or ProfileCategory.NonMatching;

    /// <summary>Group folder name for a profile in the given category, or "" when the category is not grouped.</summary>
    public static string For(ProfileCategory category, GroomProfile profile)
    {
        bool Failed(string name) => profile.Match.Criteria.Any(c => c.Name == name && c.Status == CriterionStatus.Fail);

        // The order is the order of preference: a profile that fails several rules goes to the first one.
        return category switch
        {
            ProfileCategory.Incompatible => Failed("Date of birth") ? Age : Failed("Gender") ? Gender : Other,
            ProfileCategory.NonMatching => Failed("Gothram") ? Gothrams : Failed("Salary") ? Salary : Other,
            _ => "",
        };
    }
}
