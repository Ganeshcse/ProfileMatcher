using ProfileMatcher.Core.Parsing;

namespace ProfileMatcher.Tests;

public class LabelToleranceTests
{
    [Fact]
    public void A_label_with_one_wrong_letter_is_still_the_label()
    {
        var f = FieldExtractor.Extract("Name Gunturu Supt\nDate of Birt 29 July 1994\nTime of Girth 12:50 pm\nNakshatra Poorvashada");
        Assert.Equal("Gunturu Supt", f.Get(F.Name));
        Assert.Contains("29 July 1994", f.Get(F.Dob));
        Assert.Equal("Poorvashada", f.Get(F.Star));
    }

    [Fact]
    public void Noise_in_front_of_a_label_is_skipped()
    {
        var f = FieldExtractor.Extract("య నా. Name : Sainath Chidura\nae? (1 న్‌ Gotralu : 1. Mandakula\nDOB : 05-04-1991");
        Assert.Equal("Sainath Chidura", f.Get(F.Name));
        Assert.Contains("Mandakula", f.Get(F.Gothram));
        Assert.Equal(3, f.LabelScore);
    }

    [Fact]
    public void Paternal_gotram_is_the_gothram()
    {
        var f = FieldExtractor.Extract("Paternal Gotram Punagasia\nMaternal Gotram Rentasia");
        Assert.Equal("Punagasia", f.Get(F.Gothram));
        Assert.Equal("Rentasia", f.Get(F.MaternalGothram));
    }

    [Theory]
    [InlineData("29 July 1994", 1994, 7, 29)]
    [InlineData("29th Jul, 1994", 1994, 7, 29)]
    [InlineData("July 29, 1994", 1994, 7, 29)]
    [InlineData("17 JAN 1997 (10:55 PM)", 1997, 1, 17)]
    [InlineData("3-Aug-95", 1995, 8, 3)]
    public void Dates_with_the_month_in_words_are_read(string text, int y, int m, int d) =>
        Assert.Equal(new DateOnly(y, m, d), DateParser.TryParseDayFirst(text));

    [Fact]
    public void A_date_with_the_month_in_words_is_stored_like_the_others()
    {
        var g = ProfileBuilder.BuildGroom(FieldExtractor.Extract("Name : A B\nDate of Birth : 29 July 1994"), "x.txt", "t");
        Assert.Equal("29-07-1994", g.DateOfBirth);
    }
}

public class LabelRegressionTests2
{
    [Fact]
    public void A_dollar_sign_in_front_of_a_salary_is_kept()
    {
        var f = FieldExtractor.Extract("Package $150K & Resides in Own House");
        Assert.StartsWith("$150K", f.Get(F.Salary));
        Assert.Equal("USD", SalaryParser.Parse(SalaryParser.Clean(f.Get(F.Salary))).Currency);
    }

    [Fact]
    public void A_damaged_label_line_with_digits_is_not_added_to_the_name()
    {
        var f = FieldExtractor.Extract("Name Gunturu Supt\nDate of Burtt 29 July 1908\nNakshatra Poorvashada");
        Assert.Equal("Gunturu Supt", f.Get(F.Name));
    }
}
