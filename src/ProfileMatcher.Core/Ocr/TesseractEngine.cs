using System.Diagnostics;
using System.Text;
using ProfileMatcher.Core.Configuration;

namespace ProfileMatcher.Core.Ocr;

/// <summary>Runs the installed tesseract.exe on a prepared image and returns the recognised text.</summary>
public sealed class TesseractEngine
{
    private readonly OcrSettings _settings;

    public TesseractEngine(OcrSettings settings) => _settings = settings;

    public bool IsInstalled => File.Exists(_settings.TesseractPath);

    public string Recognize(byte[] pngBytes, int pageSegmentationMode) =>
        TsvToText(RecognizeTsv(pngBytes, pageSegmentationMode), _settings.MinWordConfidence);

    /// <summary>Raw TSV output (one row per word, with confidence).</summary>
    /// <param name="singleThread">Use one thread inside Tesseract. Set when several Tesseract runs are started side by side.</param>
    public string RecognizeTsv(byte[] pngBytes, int pageSegmentationMode, bool singleThread = false)
    {
        if (!IsInstalled)
            throw new FileNotFoundException(
                $"Tesseract OCR was not found at '{_settings.TesseractPath}'. Install it (winget install UB-Mannheim.TesseractOCR) " +
                "with the English and Telugu language data, or fix Ocr:TesseractPath in appsettings.json.");

        var tempDir = Path.Combine(Path.GetTempPath(), "ProfileMatcher");
        Directory.CreateDirectory(tempDir);
        var tempFile = Path.Combine(tempDir, Guid.NewGuid().ToString("N") + ".png");

        try
        {
            File.WriteAllBytes(tempFile, pngBytes);

            var psi = new ProcessStartInfo(_settings.TesseractPath)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            if (singleThread)
                psi.Environment["OMP_THREAD_LIMIT"] = "1";
            psi.ArgumentList.Add(tempFile);
            psi.ArgumentList.Add("stdout");
            psi.ArgumentList.Add("-l");
            psi.ArgumentList.Add(_settings.Languages);
            psi.ArgumentList.Add("--psm");
            psi.ArgumentList.Add(pageSegmentationMode.ToString());
            psi.ArgumentList.Add("tsv");

            using var process = Process.Start(psi) ?? throw new InvalidOperationException("Could not start tesseract.exe.");
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(TimeSpan.FromSeconds(_settings.TimeoutSeconds)))
            {
                try { process.Kill(true); } catch { /* already gone */ }
                throw new TimeoutException($"Tesseract did not finish within {_settings.TimeoutSeconds} seconds.");
            }

            var text = stdout.GetAwaiter().GetResult();
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Tesseract failed (exit code {process.ExitCode}): {stderr.GetAwaiter().GetResult().Trim()}");

            return text;
        }
        finally
        {
            try { File.Delete(tempFile); } catch { /* temp clean-up is best effort */ }
        }
    }

    /// <summary>
    /// Rebuilds plain text from Tesseract's TSV output, leaving out words whose confidence is below the threshold.
    /// </summary>
    public static string TsvToText(string tsv, int minConfidence)
    {
        var lines = new List<(string Key, List<string> Words)>();
        string? currentKey = null;

        foreach (var row in tsv.Replace("\r", "").Split('\n'))
        {
            var cols = row.Split('\t');
            // level page block par line word left top width height conf text
            if (cols.Length < 12 || cols[0] != "5")
                continue;
            if (!double.TryParse(cols[10], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var conf))
                continue;

            var word = cols[11].Trim();
            if (word.Length == 0 || conf < minConfidence)
                continue;

            var key = $"{cols[2]}.{cols[3]}.{cols[4]}";
            if (key != currentKey)
            {
                lines.Add((key, new List<string>()));
                currentKey = key;
            }
            lines[^1].Words.Add(word);
        }

        return string.Join("\n", lines.Select(l => string.Join(" ", l.Words)));
    }
}
