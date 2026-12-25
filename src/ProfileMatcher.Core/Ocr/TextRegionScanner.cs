using System.Globalization;
using ProfileMatcher.Core.Configuration;
using Serilog;
using SkiaSharp;

namespace ProfileMatcher.Core.Ocr;

/// <summary>What reading a picture in zoomed pieces found.</summary>
/// <param name="ReadableWords">Clearly readable words (3+ Latin letters, Tesseract confidence 60+) over the whole picture.</param>
/// <param name="Text">The text of the area where those words are, read again at a larger size. Empty when nothing was worth reading.</param>
public sealed record TextScan(int ReadableWords, string Text);

/// <summary>
/// For pictures that gave almost no text when read whole. A plain photo has almost no readable words; a collage with a small
/// bio-data panel has many. The picture is cut into 6 overlapping pieces, each enlarged and read in sparse-text mode.
/// If there is text, the area that holds it is cut out and read again at a larger size.
/// </summary>
public sealed class TextRegionScanner
{
    private const int TileWidth = 1800;
    private const int RegionWidth = 2400;
    private const double MinWordConfidence = 60;

    /// <summary>At least this many readable words are needed before the text area is read again.</summary>
    private const int MinWordsForRegion = 10;

    private readonly TesseractEngine _engine;
    private readonly OcrSettings _settings;
    private readonly ILogger _log;

    public TextRegionScanner(TesseractEngine engine, OcrSettings settings, ILogger log)
    {
        _engine = engine;
        _settings = settings;
        _log = log;
    }

    public TextScan Scan(byte[] imageBytes, string fileLabel)
    {
        using var source = ImagePreprocessor.Decode(imageBytes);

        var cols = source.Width >= source.Height ? 3 : 2;
        var rows = source.Width >= source.Height ? 2 : 3;
        var tileW = (double)source.Width / cols;
        var tileH = (double)source.Height / rows;
        var padX = tileW * 0.1;
        var padY = tileH * 0.1;

        var tiles = new List<SKRectI>();
        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < cols; c++)
            {
                // Each piece overlaps its neighbours by 10% of its width/height on every side, so text on a seam is not cut.
                var left = (int)Math.Max(0, c * tileW - padX);
                var top = (int)Math.Max(0, r * tileH - padY);
                var right = (int)Math.Min(source.Width, left + tileW + 2 * padX);
                var bottom = (int)Math.Min(source.Height, top + tileH + 2 * padY);
                if (right - left > 8 && bottom - top > 8)
                    tiles.Add(new SKRectI(left, top, right, bottom));
            }
        }

        var words = new List<SKRect>();
        var gate = new object();
        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4) };
        Parallel.ForEach(tiles, options, tile =>
        {
            using var subset = new SKBitmap(tile.Width, tile.Height);
            if (!source.ExtractSubset(subset, tile))
                return;

            var scale = TileWidth / (double)tile.Width;
            using var scaled = subset.Resize(new SKImageInfo((int)(tile.Width * scale), (int)(tile.Height * scale)),
                new SKSamplingOptions(SKCubicResampler.Mitchell));
            if (scaled is null)
                return;

            var png = ImagePreprocessor.Prepare(scaled, 1.0, int.MaxValue, invert: false);
            var found = ReadableBoxes(_engine.RecognizeTsv(png, 11, singleThread: true));
            lock (gate)
            {
                foreach (var b in found)
                {
                    // back to the coordinates of the whole picture
                    words.Add(new SKRect((float)(tile.Left + b.Left / scale), (float)(tile.Top + b.Top / scale),
                        (float)(tile.Left + b.Right / scale), (float)(tile.Top + b.Bottom / scale)));
                }
            }
        });

        if (words.Count < MinWordsForRegion)
            return new TextScan(words.Count, "");

        // The area that holds the readable words, with a margin.
        var area = words[0];
        foreach (var w in words)
            area.Union(w);
        var marginX = source.Width * 0.08f;
        var marginY = source.Height * 0.05f;
        var region = new SKRectI(
            (int)Math.Max(0, area.Left - marginX), (int)Math.Max(0, area.Top - marginY),
            (int)Math.Min(source.Width, area.Right + marginX), (int)Math.Min(source.Height, area.Bottom + marginY));
        if (region.Width < 16 || region.Height < 16)
            return new TextScan(words.Count, "");

        using var cut = new SKBitmap(region.Width, region.Height);
        if (!source.ExtractSubset(cut, region))
            return new TextScan(words.Count, "");

        var regionScale = Math.Clamp(RegionWidth / (double)region.Width, 1.0, 4.0);
        using var big = cut.Resize(new SKImageInfo((int)(region.Width * regionScale), (int)(region.Height * regionScale)),
            new SKSamplingOptions(SKCubicResampler.Mitchell));
        if (big is null)
            return new TextScan(words.Count, "");

        var regionPng = ImagePreprocessor.Prepare(big, 1.0, int.MaxValue, invert: false);
        var text = _engine.Recognize(regionPng, _settings.PageSegmentationMode);
        _log.Debug("{File}: {Words} readable word(s); text area {W}x{H} read again.", fileLabel, words.Count, region.Width, region.Height);
        return new TextScan(words.Count, text);
    }

    /// <summary>Boxes of words with 3+ Latin letters and a confidence of 60 or more.</summary>
    internal static List<SKRect> ReadableBoxes(string tsv)
    {
        var boxes = new List<SKRect>();
        foreach (var row in tsv.Replace("\r", "").Split('\n'))
        {
            var cols = row.Split('\t');
            // level page block par line word left top width height conf text
            if (cols.Length < 12 || cols[0] != "5")
                continue;
            if (!double.TryParse(cols[10], NumberStyles.Float, CultureInfo.InvariantCulture, out var conf) || conf < MinWordConfidence)
                continue;

            var word = cols[11].Trim();
            if (word.Count(ch => ch is >= 'A' and <= 'Z' or >= 'a' and <= 'z') < 3 || word.Any(ch => ch is >= '\u0C00' and <= '\u0C7F'))
                continue;

            if (!float.TryParse(cols[6], NumberStyles.Float, CultureInfo.InvariantCulture, out var left) ||
                !float.TryParse(cols[7], NumberStyles.Float, CultureInfo.InvariantCulture, out var top) ||
                !float.TryParse(cols[8], NumberStyles.Float, CultureInfo.InvariantCulture, out var width) ||
                !float.TryParse(cols[9], NumberStyles.Float, CultureInfo.InvariantCulture, out var height))
                continue;

            boxes.Add(new SKRect(left, top, left + width, top + height));
        }
        return boxes;
    }
}
