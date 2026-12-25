using System.Text.Json;
using ProfileMatcher.Core.Configuration;
using ProfileMatcher.Core.Matching;
using ProfileMatcher.Core.Models;
using ProfileMatcher.Core.Parsing;

namespace ProfileMatcher.Tests;

public class DateParserTests
{
    [Theory]
    [InlineData("07-04-1994", 1994, 4, 7)]
    [InlineData("7/4/1994", 1994, 4, 7)]
    [InlineData("07.04.1994", 1994, 4, 7)]
    [InlineData("07 - 04 - 1994", 1994, 4, 7)]
    [InlineData("DOB 25-12-92 (Friday)", 1992, 12, 25)]
    [InlineData("01-01-05", 2005, 1, 1)]
    [InlineData("01-01-99", 1999, 1, 1)]
    public void Day_first_dates_are_read(string text, int y, int m, int d) =>
        Assert.Equal(new DateOnly(y, m, d), DateParser.TryParseDayFirst(text));

    [Theory]
    [InlineData("NA")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("31-02-1994")]   // not a real date
    [InlineData("12-13-1994")]   // month 13: day-first only
    [InlineData("1994")]
    [InlineData("07-04-199")]
    public void Anything_else_is_not_a_date(string? text) => Assert.Null(DateParser.TryParseDayFirst(text));
}

public class DateOfBirthCriterionTests
{
    private static readonly string[] Stars = { "Rohini" };

    private static ProfileMatcherEngine Engine(string brideDob = "07-04-1994", int? minDays = 1)
    {
        var bride = new BrideProfile { FullName = "Bride", DateOfBirth = brideDob, Gothram = "Chaturbila", Star = "Sathabisham", Address = "Anakapalli Dist" };
        bride.Location = LocationService.ResolveBride(bride.Address);
        var criteria = new MatchingCriteriaFile();
        criteria.MatchingCriteria.DateOfBirth.MinimumDaysOlderThanBride = minDays;
        return new ProfileMatcherEngine(bride, Stars, criteria);
    }

    private static GroomProfile Groom(string dob, string star = "Rohini", string gothram = "Santhikula", string salary = "30 LPA", string gender = "Male")
    {
        var g = new GroomProfile { FullName = "T", Gender = gender, DateOfBirth = dob, Star = star, Gothram = gothram, Salary = salary, Address = "Hyderabad" };
        g.SalaryDetails = SalaryParser.Parse(salary);
        return g;
    }

    private static CriterionResult Dob(MatchResult r) => r.Criteria.Single(c => c.Name == "Date of birth");

    [Fact]
    public void Date_of_birth_is_the_first_criterion() =>
        Assert.Equal("Date of birth", Engine().Evaluate(Groom("06-04-1994")).Criteria[0].Name);

    [Fact]
    public void One_day_older_than_the_bride_passes_and_the_profile_matches()
    {
        var r = Engine().Evaluate(Groom("06-04-1994"));
        Assert.Equal(CriterionStatus.Pass, Dob(r).Status);
        Assert.Equal(ProfileCategory.Matching, r.Category);
    }

    [Fact]
    public void The_same_day_as_the_bride_fails_and_the_profile_is_Incompatible_whatever_else_matches()
    {
        var r = Engine().Evaluate(Groom("07-04-1994"));
        Assert.Equal(CriterionStatus.Fail, Dob(r).Status);
        Assert.Equal(ProfileCategory.Incompatible, r.Category);
        Assert.False(r.NeedsReview);
        Assert.Contains(r.Remarks, x => x.Contains("on or before 06-04-1994"));
    }

    [Theory]
    [InlineData("08-04-1994")]
    [InlineData("01-01-1996")]
    public void Younger_than_the_bride_is_Incompatible(string dob)
    {
        var r = Engine().Evaluate(Groom(dob));
        Assert.Equal(ProfileCategory.Incompatible, r.Category);
        Assert.Equal(CriterionStatus.Fail, Dob(r).Status);
    }

    [Fact]
    public void Much_older_than_the_bride_passes()
    {
        var r = Engine().Evaluate(Groom("01-01-1985"));
        Assert.Equal(CriterionStatus.Pass, Dob(r).Status);
        Assert.Contains("older than the bride", Dob(r).Detail);
    }

    [Fact]
    public void A_failed_date_of_birth_overrides_unreadable_fields()
    {
        var r = Engine().Evaluate(Groom("01-01-1996", star: "NA", gothram: "NA", salary: "NA"));
        Assert.Equal(ProfileCategory.Incompatible, r.Category);
        Assert.False(r.NeedsReview);
    }

    [Fact]
    public void Date_of_birth_and_gender_both_failing_are_both_reported()
    {
        var r = Engine().Evaluate(Groom("01-01-1996", gender: "Female"));
        Assert.Equal(ProfileCategory.Incompatible, r.Category);
        Assert.Equal(2, r.Remarks.Count(x => x.Contains("bride") || x.Contains("Female")));
    }

    [Theory]
    [InlineData("NA")]
    [InlineData("31-02-1996")]
    public void An_unreadable_date_of_birth_is_Partial_and_marked_for_review(string dob)
    {
        var r = Engine().Evaluate(Groom(dob));
        Assert.Equal(CriterionStatus.Unknown, Dob(r).Status);
        Assert.Equal(ProfileCategory.PartialMatching, r.Category);
        Assert.True(r.NeedsReview);
        Assert.Contains(r.Remarks, x => x.Contains("Date of birth"));
    }

    [Fact]
    public void A_failing_gothram_settles_it_even_when_the_date_of_birth_is_unreadable()
    {
        // gothram and salary fail, so the profile is Non-Matching whether or not the date of birth could be read.
        var r = Engine().Evaluate(Groom("NA", star: "Sathabisham", gothram: "Chaturbila", salary: "10 LPA"));
        Assert.Equal(ProfileCategory.NonMatching, r.Category);
    }

    [Fact]
    public void A_passing_date_of_birth_does_not_save_a_profile_that_fails_everything_else()
    {
        var r = Engine().Evaluate(Groom("01-01-1990", star: "Sathabisham", gothram: "Chaturbila", salary: "10 LPA"));
        Assert.Equal(ProfileCategory.NonMatching, r.Category);
    }

    [Fact]
    public void Without_a_readable_bride_date_of_birth_the_check_is_skipped_not_failed()
    {
        var r = Engine(brideDob: "NA").Evaluate(Groom("01-01-1996"));
        Assert.Equal(CriterionStatus.Skipped, Dob(r).Status);
        Assert.Equal(ProfileCategory.Matching, r.Category);
    }

    [Fact]
    public void The_check_can_be_switched_off()
    {
        var r = Engine(minDays: null).Evaluate(Groom("01-01-1996"));
        Assert.Equal(CriterionStatus.Skipped, Dob(r).Status);
        Assert.Equal(ProfileCategory.Matching, r.Category);
    }

    [Fact]
    public void The_number_of_days_is_configurable()
    {
        Assert.Equal(ProfileCategory.Incompatible, Engine(minDays: 365).Evaluate(Groom("06-04-1994")).Category);
        Assert.Equal(ProfileCategory.Matching, Engine(minDays: 365).Evaluate(Groom("07-04-1993")).Category);
    }

    [Fact]
    public void The_real_criteria_file_asks_for_one_day()
    {
        var path = new AppSettings().Paths.MatchingCriteriaFile;
        if (!File.Exists(path)) return;
        var c = JsonSerializer.Deserialize<MatchingCriteriaFile>(File.ReadAllText(path), AppSettings.JsonOptions)!;
        Assert.Equal(1, c.MatchingCriteria.DateOfBirth.MinimumDaysOlderThanBride);
    }
}
