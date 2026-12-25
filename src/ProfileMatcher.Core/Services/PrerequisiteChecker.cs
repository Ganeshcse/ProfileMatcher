using ProfileMatcher.Core.Configuration;
using ProfileMatcher.Core.Models;
using ProfileMatcher.Core.Ocr;
using ProfileMatcher.Core.Parsing;

namespace ProfileMatcher.Core.Services;

public sealed record CheckResult(string Name, bool Ok, string Message, string? Recommendation = null);

/// <summary>The pre-requisite checks from the requirement: folders, OCR packages and the bride profile.</summary>
public static class PrerequisiteChecker
{
    public static List<CheckResult> Run(AppSettings settings, DocumentTextExtractor extractor)
    {
        var results = new List<CheckResult>();
        var p = settings.Paths;

        // 1 + 2. Locations exist (create when missing) and are accessible.
        foreach (var (name, path, mustExist) in new[]
        {
            ("Bride details folder", p.BrideDetailsFolder, true),
            ("Input groom details folder", p.InputFolder, false),
            ("Matching folder", p.MatchingFolder, false),
            ("Non-Matching folder", p.NonMatchingFolder, false),
            ("Partial-Matching folder", p.PartialMatchingFolder, false),
            ("Duplicate profiles folder", p.DuplicateFolder, false),
            ("Incompatible profiles folder", p.IncompatibleFolder, false),
            ("Needs Review folder", p.NeedsReviewFolder, false),
            ("Photos folder", p.PhotosFolder, false),
        })
        {
            results.Add(CheckFolder(name, path, mustExist));
        }

        // 3. OCR engine and language packs.
        results.AddRange(CheckOcr(settings.Ocr));

        // 4. Bride profile file and the two json files.
        results.Add(CheckFile("Bride profile file", p.BrideProfileFile, new[] { ".pdf", ".jpg", ".jpeg", ".png" }));
        results.Add(CheckFile("Matching stars file", p.MatchingStarFile, new[] { ".json" }));
        results.Add(CheckFile("Matching criteria file", p.MatchingCriteriaFile, new[] { ".json" }));

        return results;
    }

    private static CheckResult CheckFolder(string name, string path, bool mustExist)
    {
        try
        {
            if (!Directory.Exists(path))
            {
                if (mustExist)
                    return new CheckResult(name, false, $"Not found: {path}", "Create the folder and put the bride profile files in it.");
                Directory.CreateDirectory(path);
                return new CheckResult(name, true, $"Created: {path}");
            }

            // Prove the folder is accessible, not just present.
            _ = Directory.EnumerateFileSystemEntries(path).FirstOrDefault();
            return new CheckResult(name, true, path);
        }
        catch (Exception ex)
        {
            return new CheckResult(name, false, $"Not accessible: {path} ({ex.Message})", "Check the path and your permissions, then restart.");
        }
    }

    private static CheckResult CheckFile(string name, string path, string[] extensions)
    {
        if (!File.Exists(path))
            return new CheckResult(name, false, $"Not found: {path}");
        if (!extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            return new CheckResult(name, false, $"Unsupported format: {path}", $"Use one of: {string.Join(", ", extensions)}");
        try
        {
            using var fs = File.OpenRead(path);
            return new CheckResult(name, true, path);
        }
        catch (Exception ex)
        {
            return new CheckResult(name, false, $"Cannot be opened: {path} ({ex.Message})");
        }
    }

    private static IEnumerable<CheckResult> CheckOcr(OcrSettings ocr)
    {
        if (!File.Exists(ocr.TesseractPath))
        {
            yield return new CheckResult("Tesseract OCR", false, $"Not found at {ocr.TesseractPath}",
                "Install it with: winget install UB-Mannheim.TesseractOCR  (then include the English and Telugu language data).");
            yield break;
        }

        yield return new CheckResult("Tesseract OCR", true, ocr.TesseractPath);

        var tessdata = Path.Combine(Path.GetDirectoryName(ocr.TesseractPath)!, "tessdata");
        foreach (var lang in ocr.Languages.Split('+', StringSplitOptions.RemoveEmptyEntries))
        {
            var file = Path.Combine(tessdata, lang + ".traineddata");
            yield return File.Exists(file)
                ? new CheckResult($"OCR language '{lang}'", true, file)
                : new CheckResult($"OCR language '{lang}'", false, $"Missing {file}",
                    $"Download {lang}.traineddata from https://github.com/tesseract-ocr/tessdata_best and copy it to {tessdata}.");
        }
    }
}
