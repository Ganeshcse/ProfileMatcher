using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using PDFtoImage;
using ProfileMatcher.Core.Configuration;
using ProfileMatcher.Core.Ocr;
using ProfileMatcher.Core.Parsing;
using Serilog;
using SkiaSharp;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace ProfileMatcher.Core.Services;

public sealed record ExtractedText(string Text, string Method, int? ReadableWords = null, bool LooksLikePhoto = false);

/// <summary>Turns any supported profile file (image, pdf, txt, docx) into plain text.</summary>
public sealed class DocumentTextExtractor
{
    public static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic",
    };

    private readonly OcrSettings _settings;
    private readonly OcrPipeline _ocr;
    private readonly ILogger _log;

    public DocumentTextExtractor(OcrSettings settings, OcrPipeline ocr, ILogger log)
    {
        _settings = settings;
        _ocr = ocr;
        _log = log;
    }

    public static bool IsSupported(string path)
    {
        var ext = Path.GetExtension(path);
        return ImageExtensions.Contains(ext) || ext.Equals(".pdf", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".txt", StringComparison.OrdinalIgnoreCase) || ext.Equals(".docx", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".doc", StringComparison.OrdinalIgnoreCase);
    }

    public ExtractedText Extract(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        var label = Path.GetFileName(path);

        if (ImageExtensions.Contains(ext))
        {
            var r = _ocr.ReadImage(File.ReadAllBytes(path), label);
            return new ExtractedText(r.Text, r.Method, r.ReadableWords, r.LooksLikePhoto);
        }

        return ext switch
        {
            ".pdf" => ExtractPdf(path, label),
            ".txt" => new ExtractedText(File.ReadAllText(path, Encoding.UTF8), "Text file"),
            ".docx" => new ExtractedText(ExtractDocx(path), "Word document"),
            ".doc" => throw new NotSupportedException("Legacy .doc files are not supported. Open the file in Word and save it as .docx or .pdf."),
            _ => throw new NotSupportedException($"File type '{ext}' is not supported."),
        };
    }

    private ExtractedText ExtractPdf(string path, string label)
    {
        // 1. Text layer (fast, exact). Scanned PDFs have none, and some Telugu PDFs have a garbled one.
        var textLayer = "";
        try
        {
            using var doc = PdfDocument.Open(path);
            var sb = new StringBuilder();
            foreach (var page in doc.GetPages())
            {
                string pageText;
                try { pageText = ContentOrderTextExtractor.GetText(page); }
                catch { pageText = page.Text; }
                sb.AppendLine(pageText);
            }
            textLayer = sb.ToString();
        }
        catch (Exception ex)
        {
            _log.Warning("PDF text layer of {File} could not be read ({Error}); falling back to OCR.", label, ex.Message);
        }

        var layerScore = FieldExtractor.ScoreLabels(textLayer);
        if (layerScore >= _settings.MinLabelScore)
            return new ExtractedText(textLayer, "PDF text");

        // 2. Render each page to an image and OCR it.
        using var stream = File.OpenRead(path);
        var pageCount = Conversion.GetPageCount(stream);
        var all = new StringBuilder();
        var methods = new HashSet<string>();
        for (var i = 0; i < pageCount; i++)
        {
            stream.Position = 0;
            using var bitmap = Conversion.ToImage(stream, i, leaveOpen: true, options: new RenderOptions(Dpi: _settings.PdfRenderDpi));
            using var img = SKImage.FromBitmap(bitmap);
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            var r = _ocr.ReadImage(data.ToArray(), $"{label} (page {i + 1})");
            all.AppendLine(r.Text);
            methods.Add(r.Method);
        }

        var ocrText = all.ToString();
        var ocrScore = FieldExtractor.ScoreLabels(ocrText);
        if (ocrScore > layerScore || textLayer.Trim().Length == 0)
            return new ExtractedText(ocrText, "PDF scanned, " + string.Join("/", methods));

        return new ExtractedText(textLayer, "PDF text");
    }

    private static string ExtractDocx(string path)
    {
        using var doc = WordprocessingDocument.Open(path, false);
        var body = doc.MainDocumentPart?.Document?.Body
            ?? throw new InvalidDataException("The Word document has no body.");

        var sb = new StringBuilder();
        foreach (var element in body.Elements())
        {
            switch (element)
            {
                case Paragraph p:
                    sb.AppendLine(p.InnerText);
                    break;
                case Table table:
                    foreach (var row in table.Elements<TableRow>())
                    {
                        var cells = row.Elements<TableCell>().Select(c => c.InnerText.Trim()).ToList();
                        if (cells.Count >= 2 && cells.Count % 2 == 0)
                        {
                            for (var i = 0; i < cells.Count; i += 2)
                                sb.AppendLine($"{cells[i]} : {cells[i + 1]}");
                        }
                        else
                        {
                            sb.AppendLine(string.Join(" : ", cells));
                        }
                    }
                    break;
            }
        }
        return sb.ToString();
    }
}
