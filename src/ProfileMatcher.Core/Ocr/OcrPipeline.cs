using ProfileMatcher.Core.Configuration;
using ProfileMatcher.Core.Parsing;
using Serilog;

namespace ProfileMatcher.Core.Ocr;

/// <summary>
/// Image to text. Always preprocesses first, then runs OCR. When too few field labels are recognised
/// it retries with an inverted image (light text on dark) and a different page-segmentation mode.
/// </summary>
public sealed class OcrPipeline
{
    private readonly OcrSettings _settings;
    private readonly TesseractEngine _engine;
    private readonly ILogger _log;

    public OcrPipeline(OcrSettings settings, ILogger log)
    {
        _settings = settings;
        _engine = new TesseractEngine(settings);
        _log = log;
    }

    public bool IsAvailable => _engine.IsInstalled;

    public OcrResult ReadImage(byte[] imageBytes, string fileLabel)
    {
        var attempts = new List<(bool Invert, int Psm)>
        {
            (false, _settings.PageSegmentationMode),
        };
        if (_settings.TryInvertedFallback)
            attempts.Add((true, _settings.PageSegmentationMode));
        attempts.Add((false, 4));

        OcrResult? best = null;
        int? readableWords = null;
        var scanned = false;
        for (var i = 0; i < attempts.Count; i++)
        {
            var (invert, psm) = attempts[i];
            var prepared = ImagePreprocessor.Prepare(imageBytes, _settings.UpscaleFactor, _settings.MaxImageWidth, invert);
            var text = _engine.Recognize(prepared, psm);
            var score = FieldExtractor.ScoreLabels(text);
            var candidate = new OcrResult(text, score, $"OCR psm={psm}{(invert ? " inverted" : "")}");

            if (best is null || candidate.LabelScore > best.LabelScore ||
                (candidate.LabelScore == best.LabelScore && candidate.Text.Length > best.Text.Length))
                best = candidate;

            if (best.LabelScore >= _settings.MinLabelScore)
                break;

            _log.Debug("OCR of {File} with {Method} found only {Score} labels; trying another setting.", fileLabel, candidate.Method, score);

            // Very little text came out of the whole picture. It is either a plain photo or a collage with a small
            // bio-data panel. Reading the picture in zoomed pieces tells which, and finds the panel.
            if (!scanned && IsSparse(best.Text))
            {
                scanned = true;
                var deep = new TextRegionScanner(_engine, _settings, _log).Scan(imageBytes, fileLabel);
                readableWords = deep.ReadableWords;

                if (deep.ReadableWords < _settings.PhotoMaxReadableWords)
                {
                    // Nothing worth reading: a photo. The other settings would only waste time.
                    _log.Debug("{File}: only {Words} readable word(s) found in the zoomed pieces; treated as a photo.", fileLabel, deep.ReadableWords);
                    break;
                }

                if (deep.Text.Length > 0)
                {
                    var deepScore = FieldExtractor.ScoreLabels(deep.Text);
                    var deepResult = new OcrResult(deep.Text, deepScore, "OCR of the text area, zoomed");
                    if (deepScore > best.LabelScore)
                        best = deepResult;
                    if (best.LabelScore >= _settings.MinLabelScore)
                        break;
                }
            }
        }

        return best! with { ReadableWords = readableWords, LooksLikePhoto = readableWords is { } n && n < _settings.PhotoMaxReadableWords };
    }

    /// <summary>Almost no real words in the text: a photo, or text too small to be read at this size.</summary>
    private static bool IsSparse(string text) =>
        System.Text.RegularExpressions.Regex.Matches(text, @"[A-Za-z]{3,}").Count < 20;
}

/// <param name="ReadableWords">
/// How many clearly readable words the zoomed-in reading found. Only set when the picture had very little text
/// at first; null means that reading was not needed.
/// </param>
/// <param name="LooksLikePhoto">The zoomed-in reading found too few readable words for this to be a bio-data picture.</param>
public sealed record OcrResult(string Text, int LabelScore, string Method, int? ReadableWords = null, bool LooksLikePhoto = false);
