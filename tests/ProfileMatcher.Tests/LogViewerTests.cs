using ProfileMatcher.Core.Logging;

namespace ProfileMatcher.Tests;

public class LogViewerTests
{
    private static readonly string[] Sample =
    {
        "2026-12-19 22:46:55.863 [DBG] OCR of a.jpeg with OCR psm=6 found only 0 labels; trying another setting.",
        "2026-12-19 22:46:59.540 [WRN] File: a.jpeg | Groom: NA | Stage: Parse details | Not found in the profile (saved as NA): Name, Star",
        "2026-12-19 22:46:59.541 [ERR] File: a.jpeg | Groom: NA | Stage: Parse details | Error: No profile details could be recognised in the file.",
        "2026-12-19 22:47:01.100 [INF] File: b.jpeg | Groom: Ravi Teja | Result: Matching | Saved: E:\\Matching\\19.12.2026\\Ravi Teja.json",
        "2026-12-19 22:47:02.000 [ERR] Processing failed",
        "System.IO.IOException: The file is in use",
        "   at Foo.Bar() in C:\\x.cs:line 3",
        "2026-12-19 22:47:03.000 [INF] Done: 1 matching",
    };

    [Fact]
    public void Lines_become_entries_with_the_right_level()
    {
        var e = LogFileReader.Parse(Sample);
        Assert.Equal(6, e.Count);
        Assert.Equal(new[] { LogLevelKind.Debug, LogLevelKind.Warning, LogLevelKind.Error, LogLevelKind.Information, LogLevelKind.Error, LogLevelKind.Information },
            e.Select(x => x.Level).ToArray());
        Assert.Equal(new DateTime(2026, 12, 19, 22, 46, 59, 540), e[1].Time);
        Assert.Equal("Warning", e[1].LevelText);
    }

    [Fact]
    public void File_groom_and_stage_are_pulled_out_of_the_message()
    {
        var err = LogFileReader.Parse(Sample)[2];
        Assert.Equal("a.jpeg", err.File);
        Assert.Equal("NA", err.Groom);
        Assert.Equal("Parse details", err.Stage);
        Assert.Equal("No profile details could be recognised in the file.", err.Message);

        var warn = LogFileReader.Parse(Sample)[1];
        Assert.StartsWith("Not found in the profile", warn.Message);

        var info = LogFileReader.Parse(Sample)[3];
        Assert.Equal("Matching", info.Result);
        Assert.Equal("Ravi Teja", info.Groom);
        Assert.StartsWith("Saved: E:", info.Message);
    }

    [Fact]
    public void An_exception_that_follows_an_entry_stays_with_it()
    {
        var e = LogFileReader.Parse(Sample)[4];
        Assert.Equal("Processing failed", e.Message);
        Assert.Contains("IOException", e.Details);
        Assert.Contains("at Foo.Bar", e.FullText);
    }

    [Fact]
    public void Messages_without_the_file_groom_layout_are_kept_whole()
    {
        var e = LogFileReader.Parse(new[] { "2026-12-19 15:22:15.971 [INF] Setup check OK: Tesseract OCR - C:\\Program Files\\Tesseract-OCR\\tesseract.exe" })[0];
        Assert.Equal("", e.File);
        Assert.StartsWith("Setup check OK: Tesseract OCR", e.Message);
    }

    [Fact]
    public void Quoted_values_from_older_logs_are_unquoted()
    {
        var e = LogFileReader.Parse(new[] { "2026-12-19 15:22:15.971 [ERR] File: \"garbage.txt\" | Groom: \"NA\" | Stage: \"Parse details\" | Error: \"bad\"" })[0];
        Assert.Equal("garbage.txt", e.File);
        Assert.Equal("bad", e.Message);
    }

    [Fact]
    public void A_log_file_can_be_read_while_the_application_is_still_writing_to_it()
    {
        var path = Path.Combine(Path.GetTempPath(), "pm-log-" + Guid.NewGuid().ToString("N") + ".log");
        try
        {
            using var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
            using var w = new StreamWriter(writer) { AutoFlush = true };
            w.WriteLine("2026-12-19 22:47:03.000 [INF] first");
            w.WriteLine("2026-12-19 22:47:04.000 [ERR] second");

            var entries = LogFileReader.Read(path);
            Assert.Equal(2, entries.Count);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public void An_empty_file_gives_no_entries() => Assert.Empty(LogFileReader.Parse(Array.Empty<string>()));
}
