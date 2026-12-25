using ProfileMatcher.Core.Models;
using ProfileMatcher.Core.Parsing;

namespace ProfileMatcher.Core.Matching;

/// <summary>
/// Compares a groom with the bride and decides the folder.
/// Incompatible: the date of birth rule (the groom must be at least the configured number of days older than the bride) or the
///   gender rule (the groom must be Male) is not met. This settles it, whatever else matches.
/// Non-Matching: the gothram rule or the salary rule is not met (a USD/AED salary is not compared).
/// Matching: date of birth, star, gothram and salary all pass or are skipped.
/// Partial-Matching: everything else, including a star that does not match, and profiles whose date of birth, star,
///   gothram or salary could not be read (marked Review).
/// Location only sets a priority; it never changes the folder.
/// </summary>
public sealed class ProfileMatcherEngine
{
    private readonly BrideProfile _bride;
    private readonly IReadOnlyList<string> _matchingStars;
    private readonly MatchingCriteriaFile _criteria;

    public ProfileMatcherEngine(BrideProfile bride, IReadOnlyList<string> matchingStars, MatchingCriteriaFile criteria)
    {
        _bride = bride;
        _matchingStars = matchingStars;
        _criteria = criteria;
    }

    public MatchResult Evaluate(GroomProfile groom)
    {
        var result = new MatchResult { EvaluatedOn = DateTime.Now };

        var dob = EvaluateDateOfBirth(groom);
        var gender = EvaluateGender(groom);
        var star = EvaluateStar(groom);
        var gothram = EvaluateGothram(groom);
        var salary = EvaluateSalary(groom);
        result.Criteria.AddRange(new[] { dob, gender, star, gothram, salary });

        result.Location = LocationService.Resolve(groom.Address, _bride.Location, _criteria.LocationPreference.NearbyDefinition.MaximumDistanceKm);

        var main = new[] { star, gothram, salary };
        var fail = main.Count(c => c.Status == CriterionStatus.Fail);
        var unknown = main.Count(c => c.Status == CriterionStatus.Unknown);

        if (dob.Status == CriterionStatus.Fail || gender.Status == CriterionStatus.Fail)
        {
            // A failed date of birth or gender settles it, whatever else matches.
            result.Category = ProfileCategory.Incompatible;
            foreach (var hard in new[] { dob, gender }.Where(c => c.Status == CriterionStatus.Fail))
                result.Remarks.Add(hard.Detail);
            return Finish(result, groom, main, unknownCount: 0);
        }

        if (gothram.Status == CriterionStatus.Fail || salary.Status == CriterionStatus.Fail)
        {
            // A failed gothram or salary rule is a Non-Matching profile.
            result.Category = ProfileCategory.NonMatching;
            foreach (var rule in new[] { gothram, salary }.Where(c => c.Status == CriterionStatus.Fail))
                result.Remarks.Add(rule.Detail);
            return Finish(result, groom, main, unknownCount: 0);
        }

        // An unreadable date of birth is not a pass, so it keeps the profile out of Matching and asks for a review.
        var dobUnknown = dob.Status == CriterionStatus.Unknown;
        if (dobUnknown)
            unknown++;

        result.Category = fail == 0 && unknown == 0 ? ProfileCategory.Matching : ProfileCategory.PartialMatching;

        return Finish(result, groom, main, unknown);
    }

    private static MatchResult Finish(MatchResult result, GroomProfile groom, CriterionResult[] main, int unknownCount)
    {
        if (unknownCount > 0)
        {
            result.NeedsReview = true;
            var names = string.Join(", ", result.Criteria.Where(c => c.Status == CriterionStatus.Unknown).Select(c => c.Name));
            result.Remarks.Add($"Could not evaluate: {names}. Please review the profile manually.");
        }

        var gender = result.Criteria.First(c => c.Name == "Gender");
        if (gender.Status == CriterionStatus.Skipped && gender.Detail.StartsWith("Gender not found"))
            result.Remarks.Add(gender.Detail);

        if (groom.SalaryDetails.Assumption is not null)
            result.Remarks.Add("Salary: " + groom.SalaryDetails.Assumption);

        if (result.Location.Priority == "Near")
            result.Remarks.Add($"Near the bride's location ({result.Location.District}, about {result.Location.DistanceKm:0} km).");

        return result;
    }

    private CriterionResult EvaluateDateOfBirth(GroomProfile g)
    {
        var r = new CriterionResult { Name = "Date of birth" };
        var minDays = _criteria.MatchingCriteria.DateOfBirth.MinimumDaysOlderThanBride;
        if (minDays is null)
        {
            r.Status = CriterionStatus.Skipped;
            r.Detail = "Date of birth check is switched off in matchingCriteria.json.";
            return r;
        }

        var brideDob = DateParser.TryParseDayFirst(_bride.DateOfBirth);
        if (brideDob is null)
        {
            r.Status = CriterionStatus.Skipped;
            r.Detail = "The bride's date of birth could not be read from Bride_Details.json, so the date of birth check was not done.";
            return r;
        }

        if (Na.IsNa(g.DateOfBirth))
        {
            r.Status = CriterionStatus.Unknown;
            r.Detail = "Date of birth not found in the profile.";
            return r;
        }

        var groomDob = DateParser.TryParseDayFirst(g.DateOfBirth);
        if (groomDob is null)
        {
            r.Status = CriterionStatus.Unknown;
            r.Detail = $"Date of birth '{g.DateOfBirth}' is not a valid date (possible OCR error).";
            return r;
        }

        var latest = brideDob.Value.AddDays(-minDays.Value);
        var ok = groomDob.Value <= latest;
        var days = brideDob.Value.DayNumber - groomDob.Value.DayNumber; // positive = groom is older
        r.Status = ok ? CriterionStatus.Pass : CriterionStatus.Fail;
        r.Detail = ok
            ? $"Groom born {groomDob:dd-MM-yyyy}, {days:N0} day(s) older than the bride ({brideDob:dd-MM-yyyy}); at least {minDays} day(s) are needed."
            : $"Groom born {groomDob:dd-MM-yyyy}, {(days >= 0 ? $"only {days:N0} day(s) older than" : $"{-days:N0} day(s) younger than")} the bride ({brideDob:dd-MM-yyyy}); " +
              $"the groom must be at least {minDays} day(s) older (born on or before {latest:dd-MM-yyyy}).";
        return r;
    }

    private CriterionResult EvaluateGender(GroomProfile g)
    {
        var r = new CriterionResult { Name = "Gender" };
        var required = _criteria.MatchingCriteria.Gender.GroomMustBe?.Trim() ?? "";
        if (required.Length == 0)
        {
            r.Status = CriterionStatus.Skipped;
            r.Detail = "Gender check is switched off in matchingCriteria.json.";
            return r;
        }

        var gender = GenderParser.Normalize(g.Gender);
        if (gender == Na.Value)
        {
            r.Status = CriterionStatus.Skipped;
            r.Detail = $"Gender not found in the profile; treated as {required}. Check the original if unsure.";
            return r;
        }

        var ok = gender.Equals(required, StringComparison.OrdinalIgnoreCase);
        r.Status = ok ? CriterionStatus.Pass : CriterionStatus.Fail;
        r.Detail = ok ? $"Profile is {gender}." : $"Profile is {gender}; only {required} profiles can match.";
        return r;
    }

    private CriterionResult EvaluateStar(GroomProfile g)
    {
        var r = new CriterionResult { Name = "Star" };
        if (!_criteria.MatchingCriteria.GroomStar.MustBeInBrideMatchingStars)
        {
            r.Status = CriterionStatus.Skipped;
            r.Detail = "Star check is switched off in matchingCriteria.json.";
            return r;
        }

        if (Na.IsNa(g.Star))
        {
            r.Status = CriterionStatus.Unknown;
            r.Detail = "Star not found in the profile.";
            return r;
        }

        var canonical = StarNormalizer.Normalize(g.Star);
        if (canonical is null)
        {
            r.Status = CriterionStatus.Unknown;
            r.Detail = $"Star '{g.Star}' was not recognised as a nakshatra (possible OCR error).";
            return r;
        }

        var inList = StarNormalizer.InList(g.Star, _matchingStars);
        r.Status = inList ? CriterionStatus.Pass : CriterionStatus.Fail;
        r.Detail = inList
            ? $"{canonical} is in the bride's matching stars."
            : $"{canonical} is not in the bride's matching stars.";
        return r;
    }

    private CriterionResult EvaluateGothram(GroomProfile g)
    {
        var r = new CriterionResult { Name = "Gothram" };
        var rule = _criteria.MatchingCriteria.Gothram;

        if (Na.IsNa(g.Gothram))
        {
            r.Status = CriterionStatus.Unknown;
            r.Detail = "Gothram / Swagothram not found in the profile.";
            return r;
        }

        if (Na.IsNa(_bride.Gothram))
        {
            r.Status = CriterionStatus.Unknown;
            r.Detail = "The bride's gothram is missing from Bride_Details.json.";
            return r;
        }

        var same = TextUtil.SameGothram(g.Gothram, _bride.Gothram);
        if ((rule.GroomGothramMustDifferFromBride || rule.GroomSwagothramMustDifferFromBride) && same)
        {
            r.Status = CriterionStatus.Fail;
            r.Detail = $"Groom gothram '{g.Gothram}' is the same as the bride's ({_bride.Gothram}).";
            return r;
        }

        r.Status = CriterionStatus.Pass;
        r.Detail = $"Groom gothram '{g.Gothram}' differs from the bride's ({_bride.Gothram}).";

        if (!Na.IsNa(g.MaternalGothram) && !Na.IsNa(_bride.MaternalGothram) &&
            TextUtil.SameGothram(g.MaternalGothram, _bride.MaternalGothram))
        {
            r.Detail += rule.GroomMaternalGothramMayMatchBrideMaternalGothram
                ? " Maternal gothram is the same as the bride's, which is allowed."
                : " Maternal gothram is the same as the bride's.";
        }

        return r;
    }

    private CriterionResult EvaluateSalary(GroomProfile g)
    {
        var r = new CriterionResult { Name = "Salary" };
        var rule = _criteria.MatchingCriteria.Salary;
        var s = g.SalaryDetails;

        if (Na.IsNa(g.Salary) || s.MinAmount is null)
        {
            r.Status = CriterionStatus.Unknown;
            r.Detail = "Salary not found in the profile.";
            return r;
        }

        if (rule.SkipComparisonForCurrencies.Any(c => c.Equals(s.Currency, StringComparison.OrdinalIgnoreCase)))
        {
            r.Status = CriterionStatus.Skipped;
            r.Detail = $"Salary is in {s.Currency} ('{g.Salary}'); not compared.";
            return r;
        }

        if (!s.Currency.Equals(rule.Currency, StringComparison.OrdinalIgnoreCase))
        {
            r.Status = CriterionStatus.Unknown;
            r.Detail = $"Salary currency {s.Currency} is not INR, USD or AED ('{g.Salary}').";
            return r;
        }

        // Annual figures are compared with the annual minimum and monthly figures with the monthly one.
        var annual = s.Period == "Annual";
        var threshold = annual ? rule.MinimumAnnualSalary : rule.MinimumMonthlySalary;
        var pass = s.MinAmount >= threshold;

        var range = s.MaxAmount is null ? $"{s.MinAmount:N0}" : $"{s.MinAmount:N0} - {s.MaxAmount:N0} (lower end used)";
        r.Status = pass ? CriterionStatus.Pass : CriterionStatus.Fail;
        r.Detail = $"{range} {(annual ? "per annum" : "per month")} {(pass ? "meets" : "is below")} the minimum of {threshold:N0}.";
        return r;
    }
}
