using ProfileMatcher.Core.Models;
using ProfileMatcher.Core.Parsing;

namespace ProfileMatcher.Tests;

public class ParsingTests
{
    [Theory]
    [InlineData("20Lpa", 2_000_000, "Annual")]
    [InlineData("36 Lakhs per annum", 3_600_000, "Annual")]
    [InlineData("42-50 Lakhs/Annum", 4_200_000, "Annual")]
    [InlineData("35 - 40 Lpa", 3_500_000, "Annual")]
    [InlineData("Rs. 1,20,000 per month", 120_000, "Monthly")]
    [InlineData("25,00,000", 2_500_000, "Annual")]
    [InlineData("1.5 lakh per month", 150_000, "Monthly")]
    public void Salary_is_parsed(string raw, decimal min, string period)
    {
        var s = SalaryParser.Parse(raw);
        Assert.Equal("INR", s.Currency);
        Assert.Equal(min, s.MinAmount);
        Assert.Equal(period, s.Period);
    }

    [Theory]
    [InlineData("USD 120000", "USD")]
    [InlineData("AED 25,000 per month", "AED")]
    [InlineData("$ 90,000 per annum", "USD")]
    public void Foreign_currency_is_detected(string raw, string currency) =>
        Assert.Equal(currency, SalaryParser.Parse(raw).Currency);

    [Theory]
    [InlineData("Magha", "Makha")]
    [InlineData("Makha", "Makha")]
    [InlineData("Dhanishta 1st Step", "Dhanishta")]
    [InlineData("Dhanista", "Dhanishta")]
    [InlineData("Sathabisham, 2nd Step", "Shatabhisha")]
    [InlineData("Mrugasira", "Mrigashira")]
    [InlineData("Mrigasira", "Mrigashira")]
    [InlineData("Uttarabadhra", "Uttarabhadra")]
    [InlineData("Uttara Bhadrapada", "Uttarabhadra")]
    [InlineData("Uttarashada", "Uttarashada")]
    [InlineData("Chittha", "Chitta")]
    [InlineData("Visakha", "Vishakha")]
    [InlineData("రోహిణి", "Rohini")]
    public void Star_spellings_map_to_one_name(string raw, string expected) =>
        Assert.Equal(expected, StarNormalizer.Normalize(raw));

    [Fact]
    public void Similar_stars_are_not_confused()
    {
        Assert.NotEqual(StarNormalizer.Normalize("Uttarashada"), StarNormalizer.Normalize("Uttarabhadra"));
        Assert.NotEqual(StarNormalizer.Normalize("Purvashada"), StarNormalizer.Normalize("Purvabhadra"));
        Assert.Null(StarNormalizer.Normalize("Banana"));
    }

    [Fact]
    public void Groom_star_is_checked_against_the_brides_list()
    {
        var list = new[] { "Bharani", "Rohini", "Mrugasira", "Makha", "Chittha", "Visakha", "Anuradha", "Moola", "Purvashada", "Dhanista", "Uttarabadhra" };
        Assert.True(StarNormalizer.InList("Magha", list));
        Assert.True(StarNormalizer.InList("Dhanishta 1st Step", list));
        Assert.False(StarNormalizer.InList("Sathabisham", list));
    }

    [Theory]
    [InlineData("Chaturbila", "Chaturbhila", true)]
    [InlineData("Chaturbila Gothram", "chaturbila", true)]
    [InlineData("Santhikula", "Chaturbila", false)]
    [InlineData("Midhunakula", "Midunakula", true)]
    public void Gothram_comparison_tolerates_spelling(string a, string b, bool same) =>
        Assert.Equal(same, TextUtil.SameGothram(a, b));

    [Fact]
    public void Ocr_text_of_a_groom_image_is_parsed()
    {
        const string text = """
            PERSONAL DETAILS
            Name : Venkata Ayyappa ae
            Palakurthi I | క్రీ
            Gender : Male Pe
            Date of Birth : 25-04-1993 aA eis Fe,
            Time of Birth : 12:00 PM a “a
            Place of Birth : Visakhapatnam “ ey
            Marital Status : Never Married F
            (single) |
            Gotra : Santhikula = = =
            Maternal Gotra : Chandrakula
            Rashi : Vrishabha (Taurus)
            Nakshatra > Rohini
            Occupation : Solution Delivery Lead
            Organization Name : Deloitte
            Income : 20Lpa
            FAMILY DETAILS
            Father's Name : Parameswara Rao Palakurthi
            Occupation : Business
            Mother's Name : Narayanamma Palakurthi
            Occupation : Home Maker
            Address : Door 1-2, Gajuwaka
            Visakhapatnam 530026
            Contact : 9848012345
            """;
        var x = FieldExtractor.Extract(text);
        var g = ProfileBuilder.BuildGroom(x, "a.jpg", "test");

        Assert.Equal("Venkata Ayyappa Palakurthi", g.FullName);
        Assert.Equal("Parameswara Rao Palakurthi", g.FathersName);
        Assert.Equal("Santhikula", g.Gothram);
        Assert.Equal("Chandrakula", g.MaternalGothram);
        Assert.Equal("Rohini", g.Star);
        Assert.Equal("20Lpa", g.Salary);
        Assert.Equal("Solution Delivery Lead", g.Occupation);
        Assert.Equal("Deloitte", g.JobDetails);
        Assert.Equal("Business", g.OtherDetails["Father's Occupation"]);
        Assert.Equal("Home Maker", g.OtherDetails["Mother's Occupation"]);
        Assert.Contains("Visakhapatnam 530026", g.Address);
        Assert.Equal(new[] { "9848012345" }, g.ContactNumbers);
    }

    [Fact]
    public void Missing_fields_are_NA()
    {
        var g = ProfileBuilder.BuildGroom(FieldExtractor.Extract("Name : Ravi Kumar K"), "x.txt", "t");
        Assert.Equal("Ravi Kumar K", g.FullName);
        Assert.Equal(Na.Value, g.Star);
        Assert.Equal(Na.Value, g.Salary);
        Assert.Equal(new[] { Na.Value }, g.ContactNumbers);
    }

    [Theory]
    [InlineData("Male", "Male")]
    [InlineData("male", "Male")]
    [InlineData("M", "Male")]
    [InlineData("Boy", "Male")]
    [InlineData("Female", "Female")]
    [InlineData("FEMALE", "Female")]
    [InlineData("F", "Female")]
    [InlineData("Girl", "Female")]
    [InlineData("స్త్రీ", "Female")]
    [InlineData("పురుషుడు", "Male")]
    [InlineData("NA", "NA")]
    [InlineData("whatever", "NA")]
    public void Gender_is_normalised(string raw, string expected) => Assert.Equal(expected, GenderParser.Normalize(raw));

    [Fact]
    public void Gender_is_read_from_the_profile_text()
    {
        Assert.Equal("Female", ProfileBuilder.BuildGroom(FieldExtractor.Extract("Name : Sita\nGender : Female SY"), "x", "t").Gender);
        Assert.Equal("Male", ProfileBuilder.BuildGroom(FieldExtractor.Extract("Name : Ram\nGender : Male Pe"), "x", "t").Gender);
        Assert.Equal("Female", ProfileBuilder.BuildGroom(FieldExtractor.Extract("Sex : F\nName : Sita"), "x", "t").Gender);
        Assert.Equal("NA", ProfileBuilder.BuildGroom(FieldExtractor.Extract("Name : Ram"), "x", "t").Gender);
    }

    [Fact]
    public void A_Bride_Name_label_marks_the_profile_as_female()
    {
        var g = ProfileBuilder.BuildGroom(FieldExtractor.Extract("Bride Name : Lakshmi\nStar : Rohini"), "x", "t");
        Assert.Equal("Female", g.Gender);
        Assert.Equal("Lakshmi", g.FullName);
    }
}
