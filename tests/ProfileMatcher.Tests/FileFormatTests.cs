using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using ProfileMatcher.Core.Configuration;
using ProfileMatcher.Core.Models;
using ProfileMatcher.Core.Ocr;
using ProfileMatcher.Core.Parsing;
using ProfileMatcher.Core.Services;
using Serilog;
using UglyToad.PdfPig.Writer;
using static UglyToad.PdfPig.Writer.PdfPageBuilder;

namespace ProfileMatcher.Tests;

/// <summary>Word and PDF inputs, built on the fly.</summary>
public sealed class FileFormatTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pm-fmt-" + Guid.NewGuid().ToString("N"));
    public FileFormatTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static DocumentTextExtractor Extractor()
    {
        var s = new OcrSettings();
        var log = new LoggerConfiguration().CreateLogger();
        return new DocumentTextExtractor(s, new OcrPipeline(s, log), log);
    }

    [Fact]
    public void Docx_with_a_table_is_read()
    {
        var path = Path.Combine(_dir, "groom.docx");
        using (var doc = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            var table = new Table();
            foreach (var (k, v) in new[] { ("Name", "Ravi Teja"), ("Father's Name", "Rama Rao"), ("Nakshatra", "Magha"), ("Gotra", "Kashyapa"),
                                           ("Salary", "1,50,000 per month"), ("Contact No", "9123456780"), ("Address", "Rajahmundry, East Godavari Dist") })
            {
                var row = new TableRow();
                row.Append(new TableCell(new Paragraph(new Run(new Text(k)))), new TableCell(new Paragraph(new Run(new Text(v)))));
                table.Append(row);
            }
            main.Document = new Document(new Body(new Paragraph(new Run(new Text("BIO-DATA"))), table));
            main.Document.Save();
        }

        var text = Extractor().Extract(path);
        var g = ProfileBuilder.BuildGroom(FieldExtractor.Extract(text.Text), "groom.docx", text.Method);
        Assert.Equal("Ravi Teja", g.FullName);
        Assert.Equal("Rama Rao", g.FathersName);
        Assert.Equal("Magha", g.Star);
        Assert.Equal("Kashyapa", g.Gothram);
        Assert.Equal("Monthly", g.SalaryDetails.Period);
        Assert.Equal(new[] { "9123456780" }, g.ContactNumbers);
    }

    [Fact]
    public void Pdf_with_a_text_layer_is_read_without_ocr()
    {
        var path = Path.Combine(_dir, "groom.pdf");
        var b = new PdfDocumentBuilder();
        var page = b.AddPage(595, 842);
        var font = b.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica);
        var y = 780;
        foreach (var line in new[] { "Name : Anil Kumar", "Father's Name : Suresh", "Star : Rohini", "Gothram : Vasishta", "Income : 25 LPA", "Address : Vizag", "Contact : 9000000001" })
        {
            page.AddText(line, 12, new UglyToad.PdfPig.Core.PdfPoint(50, y), font);
            y -= 20;
        }
        File.WriteAllBytes(path, b.Build());

        var text = Extractor().Extract(path);
        Assert.Equal("PDF text", text.Method);
        var g = ProfileBuilder.BuildGroom(FieldExtractor.Extract(text.Text), "groom.pdf", text.Method);
        Assert.Equal("Anil Kumar", g.FullName);
        Assert.Equal("Rohini", g.Star);
        Assert.Equal("25 LPA", g.Salary);
    }
}
