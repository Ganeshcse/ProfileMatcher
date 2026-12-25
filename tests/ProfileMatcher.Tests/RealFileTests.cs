using System.Text.Json;
using ProfileMatcher.Core.Configuration;
using ProfileMatcher.Core.Matching;
using ProfileMatcher.Core.Models;
using ProfileMatcher.Core.Ocr;
using ProfileMatcher.Core.Parsing;
using ProfileMatcher.Core.Services;
using Serilog;
using Xunit.Abstractions;

namespace ProfileMatcher.Tests;

/// <summary>Reads the real sample files (read-only: nothing is moved). Skipped when Tesseract or the files are missing.</summary>
public class RealFileTests
{
    private readonly ITestOutputHelper _out;
    public RealFileTests(ITestOutputHelper output) => _out = output;

    private static AppSettings Settings => new();

    private static DocumentTextExtractor Extractor()
    {
        var log = new LoggerConfiguration().CreateLogger();
        return new DocumentTextExtractor(Settings.Ocr, new OcrPipeline(Settings.Ocr, log), log);
    }

    private bool CanRun() => File.Exists(Settings.Ocr.TesseractPath) && File.Exists(Settings.Paths.BrideProfileFile);

    [Fact]
    public void Bride_profile_image_is_read()
    {
        if (!CanRun()) return;
        var text = Extractor().Extract(Settings.Paths.BrideProfileFile);
        _out.WriteLine(text.Method + "\n" + text.Text);
        var bride = ProfileBuilder.BuildBride(FieldExtractor.Extract(text.Text), Settings.Paths.BrideProfileFile);
        _out.WriteLine(JsonSerializer.Serialize(bride, AppSettings.JsonOptions));

        Assert.Equal("Poosarla Sri Lakshmi", bride.FullName);
        Assert.Equal("Shatabhisha", StarNormalizer.Normalize(bride.Star));
        Assert.True(TextUtil.SameGothram("Chaturbila", bride.Gothram), bride.Gothram);
        Assert.True(TextUtil.SameGothram("Midhunakula", bride.MaternalGothram), bride.MaternalGothram);
        Assert.Equal(3_600_000m, bride.SalaryDetails.MinAmount);
        Assert.Equal("Anakapalli", bride.Location.District);
        Assert.Contains("9297109296", bride.ContactNumbers);
    }

    [Fact]
    public void Sample_groom_files_are_read_and_classified()
    {
        if (!CanRun() || !Directory.Exists(Settings.Paths.InputFolder)) return;
        var files = Directory.GetFiles(Settings.Paths.InputFolder).Where(DocumentTextExtractor.IsSupported).ToList();
        if (files.Count == 0) return;

        var ex = Extractor();
        var brideText = ex.Extract(Settings.Paths.BrideProfileFile);
        var bride = ProfileBuilder.BuildBride(FieldExtractor.Extract(brideText.Text), Settings.Paths.BrideProfileFile);
        var stars = JsonSerializer.Deserialize<MatchingStarFile>(File.ReadAllText(Settings.Paths.MatchingStarFile), AppSettings.JsonOptions)!.Items;
        var criteria = JsonSerializer.Deserialize<MatchingCriteriaFile>(File.ReadAllText(Settings.Paths.MatchingCriteriaFile), AppSettings.JsonOptions)!;
        var engine = new ProfileMatcherEngine(bride, stars, criteria);

        foreach (var f in files)
        {
            var t = ex.Extract(f);
            var g = ProfileBuilder.BuildGroom(FieldExtractor.Extract(t.Text), Path.GetFileName(f), t.Method);
            g.Match = engine.Evaluate(g);
            _out.WriteLine("=================== " + Path.GetFileName(f) + " [" + t.Method + "]");
            _out.WriteLine(t.Text);
            _out.WriteLine("-------------------");
            _out.WriteLine(JsonSerializer.Serialize(g, AppSettings.JsonOptions));
        }
    }
}
