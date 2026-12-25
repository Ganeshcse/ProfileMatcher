using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProfileMatcher.Core.Configuration;

/// <summary>Application settings loaded from appsettings.json.</summary>
public sealed class AppSettings
{
    public PathSettings Paths { get; set; } = new();
    public OcrSettings Ocr { get; set; } = new();

    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static AppSettings Load(string path)
    {
        if (!File.Exists(path))
            return new AppSettings();
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
    }
}

public sealed class PathSettings
{
    private const string Root = @"E:\OneDrive - Philips\Personal\Sis_Profiles_AI";

    public string BrideDetailsFolder { get; set; } = Path.Combine(Root, "Bride_Details");
    public string InputFolder { get; set; } = Path.Combine(Root, "Input_Groom_Details");
    public string MatchingFolder { get; set; } = Path.Combine(Root, "Matching");
    public string NonMatchingFolder { get; set; } = Path.Combine(Root, "Non-Matching");
    public string PartialMatchingFolder { get; set; } = Path.Combine(Root, "Partial-Matching");
    public string DuplicateFolder { get; set; } = Path.Combine(Root, "DuplicateProfiles");
    /// <summary>Profiles whose age (date of birth) or gender rule is not met.</summary>
    public string IncompatibleFolder { get; set; } = Path.Combine(Root, "Incompatible");
    /// <summary>Files that could not be turned into a profile.</summary>
    public string NeedsReviewFolder { get; set; } = Path.Combine(Root, "NeedsReview");
    /// <summary>Pictures of the groom with no bio-data.</summary>
    public string PhotosFolder { get; set; } = Path.Combine(Root, "Photos");

    public string BrideProfileFile { get; set; } = Path.Combine(Root, "Bride_Details", "BrideProfileDetails.jpeg");
    public string MatchingStarFile { get; set; } = Path.Combine(Root, "Bride_Details", "matchingStarDetails.json");
    public string MatchingCriteriaFile { get; set; } = Path.Combine(Root, "Bride_Details", "matchingCriteria.json");
    public string BrideDetailsJsonFile { get; set; } = Path.Combine(Root, "Bride_Details", "Bride_Details.json");
    public string FollowUpFile { get; set; } = Path.Combine(Root, "followup.json");

    /// <summary>Relative paths are resolved against the application folder.</summary>
    public string LogFolder { get; set; } = "logs";
}

public sealed class OcrSettings
{
    public string TesseractPath { get; set; } = @"C:\Program Files\Tesseract-OCR\tesseract.exe";
    public string Languages { get; set; } = "eng+tel";
    public int PageSegmentationMode { get; set; } = 6;
    public double UpscaleFactor { get; set; } = 2.0;
    public int MaxImageWidth { get; set; } = 3200;
    public int TimeoutSeconds { get; set; } = 120;
    public bool TryInvertedFallback { get; set; } = true;

    /// <summary>OCR output with fewer recognised field labels than this is retried with other settings.</summary>
    public int MinLabelScore { get; set; } = 4;

    public int PdfRenderDpi { get; set; } = 200;

    /// <summary>Words Tesseract is less sure about than this (0-100) are dropped. Kept low on purpose: real values next to noise often score 20-45.</summary>
    public int MinWordConfidence { get; set; } = 15;

    /// <summary>
    /// An image with no field labels and fewer clearly readable words than this (found by reading it in zoomed pieces)
    /// is taken to be a photo without bio-data.
    /// </summary>
    public int PhotoMaxReadableWords { get; set; } = 10;
}
