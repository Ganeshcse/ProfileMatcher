using ProfileMatcher.Core.Matching;
using ProfileMatcher.Core.Models;
using ProfileMatcher.Core.Parsing;
using ProfileMatcher.Core.Storage;

namespace ProfileMatcher.Tests;

public class MatcherTests
{
    private static readonly string[] Stars = { "Bharani", "Rohini", "Mrugasira", "Makha", "Chittha", "Visakha", "Anuradha", "Moola", "Purvashada", "Dhanista", "Uttarabadhra" };

    private static ProfileMatcherEngine Engine()
    {
        var bride = new BrideProfile
        {
            FullName = "Poosarla Sri Lakshmi", Gothram = "Chaturbila", MaternalGothram = "Midhunakula", Star = "Sathabisham",
            Address = "CHODAVARAM-531036 Anakapalli Dist. Nr. Visakhapatnam",
        };
        bride.Location = LocationService.ResolveBride(bride.Address);
        return new ProfileMatcherEngine(bride, Stars, new MatchingCriteriaFile());
    }

    private static GroomProfile Groom(string star, string gothram, string salary, string address = "Hyderabad", string maternal = "NA", string gender = "Male")
    {
        var g = new GroomProfile { FullName = "T", Gender = gender, Star = star, Gothram = gothram, MaternalGothram = maternal, Salary = salary, Address = address };
        g.SalaryDetails = SalaryParser.Parse(salary);
        return g;
    }

    [Fact]
    public void All_criteria_met_is_Matching() =>
        Assert.Equal(ProfileCategory.Matching, Engine().Evaluate(Groom("Rohini", "Santhikula", "20Lpa")).Category);

    [Fact]
    public void Salary_exactly_at_the_minimum_passes() =>
        Assert.Equal(CriterionStatus.Pass, Engine().Evaluate(Groom("Rohini", "Santhikula", "20 LPA")).Criteria.Single(c => c.Name == "Salary").Status);

    [Fact]
    public void Same_gothram_fails_even_when_star_and_salary_pass()
    {
        var r = Engine().Evaluate(Groom("Rohini", "Chaturbila", "30 LPA"));
        Assert.Equal(CriterionStatus.Fail, r.Criteria.Single(c => c.Name == "Gothram").Status);
        Assert.Equal(ProfileCategory.NonMatching, r.Category);
        Assert.Equal(ProfileGroups.Gothrams, ProfileGroups.For(r.Category, new GroomProfile { Match = r }));
    }

    [Fact]
    public void Same_maternal_gothram_is_allowed()
    {
        var r = Engine().Evaluate(Groom("Rohini", "Santhikula", "30 LPA", maternal: "Midhunakula"));
        Assert.Equal(ProfileCategory.Matching, r.Category);
        Assert.Contains("allowed", r.Criteria.Single(c => c.Name == "Gothram").Detail);
    }

    [Fact]
    public void Nothing_met_is_NonMatching() =>
        Assert.Equal(ProfileCategory.NonMatching, Engine().Evaluate(Groom("Sathabisham", "Chaturbila", "10 LPA")).Category);

    [Theory]
    [InlineData("USD 120000")]
    [InlineData("AED 30,000 per month")]
    public void Dollar_and_dirham_salaries_are_not_compared(string salary)
    {
        var r = Engine().Evaluate(Groom("Rohini", "Santhikula", salary));
        Assert.Equal(CriterionStatus.Skipped, r.Criteria.Single(c => c.Name == "Salary").Status);
        Assert.Equal(ProfileCategory.Matching, r.Category);
    }

    [Fact]
    public void Monthly_salary_uses_the_monthly_minimum()
    {
        Assert.Equal(CriterionStatus.Pass, Engine().Evaluate(Groom("Rohini", "Santhikula", "Rs. 1,20,000 per month")).Criteria.Single(c => c.Name == "Salary").Status);
        Assert.Equal(CriterionStatus.Fail, Engine().Evaluate(Groom("Rohini", "Santhikula", "Rs. 1,00,000 per month")).Criteria.Single(c => c.Name == "Salary").Status);
    }

    [Fact]
    public void Unreadable_fields_go_to_Partial_for_review()
    {
        var r = Engine().Evaluate(Groom("Rohini", "Santhikula", "NA"));
        Assert.Equal(ProfileCategory.PartialMatching, r.Category);
        Assert.True(r.NeedsReview);
    }

    [Fact]
    public void Location_sets_priority_only()
    {
        var near = Engine().Evaluate(Groom("Rohini", "Santhikula", "30 LPA", "Srikakulam"));
        var far = Engine().Evaluate(Groom("Rohini", "Santhikula", "30 LPA", "Chennai"));
        Assert.Equal("Near", near.Location.Priority);
        Assert.Equal("Far", far.Location.Priority);
        Assert.Equal(ProfileCategory.Matching, far.Category);
    }

    [Fact]
    public void District_is_found_from_address_text()
    {
        Assert.Equal("Anakapalli", LocationService.FindDistrict("CHODAVARAM-531036 Anakapalli Dist. Nr. Visakhapatnam"));
        Assert.Equal("Bapatla", LocationService.FindDistrict("Valaparla (Near by Chilakaluripeta), Bapatla -dist, Andhra Pradesh"));
        Assert.Equal("Hyderabad", LocationService.FindDistrict("Ameenpur plots, Miyapur, Hyderabad - 500049"));
    }

    [Fact]
    public void A_female_profile_is_Incompatible_even_when_everything_else_matches()
    {
        var r = Engine().Evaluate(Groom("Rohini", "Santhikula", "30 LPA", gender: "Female"));
        Assert.Equal(ProfileCategory.Incompatible, r.Category);
        Assert.Equal(CriterionStatus.Fail, r.Criteria.Single(c => c.Name == "Gender").Status);
        Assert.Equal(ProfileGroups.Gender, ProfileGroups.For(r.Category, new GroomProfile { Match = r }));
        Assert.Contains(r.Remarks, m => m.Contains("only Male"));
        Assert.False(r.NeedsReview);
    }

    [Fact]
    public void A_female_profile_with_unreadable_fields_is_still_Incompatible()
    {
        var r = Engine().Evaluate(Groom("NA", "NA", "NA", gender: "Female"));
        Assert.Equal(ProfileCategory.Incompatible, r.Category);
        Assert.False(r.NeedsReview);
    }

    [Fact]
    public void A_male_profile_passes_the_gender_check()
    {
        var r = Engine().Evaluate(Groom("Rohini", "Santhikula", "30 LPA"));
        Assert.Equal(CriterionStatus.Pass, r.Criteria.Single(c => c.Name == "Gender").Status);
        Assert.Equal(ProfileCategory.Matching, r.Category);
    }

    [Fact]
    public void A_profile_without_a_gender_line_is_not_held_back_but_is_flagged()
    {
        var r = Engine().Evaluate(Groom("Rohini", "Santhikula", "30 LPA", gender: "NA"));
        Assert.Equal(CriterionStatus.Skipped, r.Criteria.Single(c => c.Name == "Gender").Status);
        Assert.Equal(ProfileCategory.Matching, r.Category);
        Assert.Contains(r.Remarks, m => m.Contains("Gender not found"));
    }

    [Fact]
    public void The_gender_check_can_be_switched_off()
    {
        var criteria = new MatchingCriteriaFile();
        criteria.MatchingCriteria.Gender.GroomMustBe = "";
        var bride = new BrideProfile { Gothram = "Chaturbila" };
        var engine = new ProfileMatcherEngine(bride, Stars, criteria);
        Assert.Equal(ProfileCategory.Matching, engine.Evaluate(Groom("Rohini", "Santhikula", "30 LPA", gender: "Female")).Category);
    }

    [Fact]
    public void A_failing_salary_alone_is_Non_Matching_in_the_Salary_group()
    {
        var r = Engine().Evaluate(Groom("Rohini", "Santhikula", "10 LPA"));
        Assert.Equal(ProfileCategory.NonMatching, r.Category);
        Assert.Equal(ProfileGroups.Salary, ProfileGroups.For(r.Category, new GroomProfile { Match = r }));
    }

    [Fact]
    public void Gothram_comes_before_salary_when_both_fail()
    {
        var r = Engine().Evaluate(Groom("Rohini", "Chaturbila", "10 LPA"));
        Assert.Equal(ProfileCategory.NonMatching, r.Category);
        Assert.Equal(ProfileGroups.Gothrams, ProfileGroups.For(r.Category, new GroomProfile { Match = r }));
    }

    [Fact]
    public void A_star_that_does_not_match_is_only_Partial_when_gothram_and_salary_pass()
    {
        var r = Engine().Evaluate(Groom("Sathabisham", "Santhikula", "30 LPA"));
        Assert.Equal(ProfileCategory.PartialMatching, r.Category);
    }

    [Fact]
    public void An_unreadable_gothram_with_a_failing_salary_is_still_Non_Matching_for_salary()
    {
        var r = Engine().Evaluate(Groom("Rohini", "NA", "10 LPA"));
        Assert.Equal(ProfileCategory.NonMatching, r.Category);
    }

    [Fact]
    public void Profiles_that_are_moved_by_hand_have_no_reason_and_go_to_Other()
    {
        Assert.Equal(ProfileGroups.Other, ProfileGroups.For(ProfileCategory.NonMatching, new GroomProfile()));
        Assert.Equal(ProfileGroups.Other, ProfileGroups.For(ProfileCategory.Incompatible, new GroomProfile()));
        Assert.Equal("", ProfileGroups.For(ProfileCategory.Matching, new GroomProfile()));
        Assert.Equal("", ProfileGroups.For(ProfileCategory.NeedsReview, new GroomProfile()));
    }

    [Fact]
    public void Age_comes_before_gender_when_both_fail()
    {
        var bride = new BrideProfile { DateOfBirth = "07-04-1994", Gothram = "Chaturbila" };
        var g = Groom("Rohini", "Santhikula", "30 LPA", gender: "Female");
        g.DateOfBirth = "01-01-1996";
        var r = new ProfileMatcherEngine(bride, Stars, new MatchingCriteriaFile()).Evaluate(g);
        Assert.Equal(ProfileCategory.Incompatible, r.Category);
        Assert.Equal(ProfileGroups.Age, ProfileGroups.For(r.Category, new GroomProfile { Match = r }));
    }
}
