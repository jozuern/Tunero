using Optimizer.Core.Logging;
using Optimizer.Core.Reports;

namespace Optimizer.Core.Tests;

/// <summary>Error reports leave out who the user is and fit into a GitHub issue link.</summary>
public class CrashReportTests
{
    [Fact]
    public void ReportNamesNoUserOrComputer()
    {
        var text = @"at Foo in C:\Users\Joshua Zürn\AppData\Local\x.cs, file D:\Games\joshua\save, host DESKTOP-ABC123";
        var clean = CrashReport.Sanitize(text, "Joshua", "DESKTOP-ABC123");
        Assert.Contains(@"%USERPROFILE%\AppData\Local\x.cs", clean);
        Assert.DoesNotContain("joshua", clean, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DESKTOP-ABC123", clean);
        Assert.Contains("<pc>", clean);
        // A registry error names the account's hive by its SID.
        Assert.Equal(@"HKU\<sid>\Software", CrashReport.Sanitize(@"HKU\S-1-5-21-1111111111-2222222222-3333333333-1001\Software", null, null));
        // A Microsoft Entra account: its SID encodes the account's object ID.
        Assert.Equal("User hive <sid> is not loaded.", CrashReport.Sanitize("User hive S-1-12-1-1111111111-2222222222-3333333333-4444444444 is not loaded.", null, null));
        Assert.Equal("S-1-5-18", CrashReport.Sanitize("S-1-5-18", null, null)); // the same on every PC
    }

    /// <summary>1.8.5 left folders and quoted names in its reports: 2.0 must not put such a text into a public form.</summary>
    [Fact]
    public void OnlyAReportOfThisVersionIsOfferedAndEveryOneIsRemoved()
    {
        var file = Path.Combine(Directory.CreateTempSubdirectory("tunero-crash").FullName, "last-error.txt");
        try
        {
            var own = CrashReport.Describe(new InvalidOperationException("no"), "2.0.0", "26300.1", DateTimeOffset.Now);
            foreach (var (text, offered) in new[] { (own, own), (own.Replace("2.0.0", "1.8.5", StringComparison.Ordinal), null), (own.Replace("2.0.0", "2.0.01", StringComparison.Ordinal), null), ("", null) })
            {
                File.WriteAllText(file, text);
                Assert.Equal(offered, CrashReport.Take(file, "2.0.0"));
                Assert.False(File.Exists(file));
            }
            Assert.Null(CrashReport.Take(file, "2.0.0"));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
        }
    }

    [Fact]
    public void ShortNamesAreNotReplacedEverywhere()
    {
        // A two-letter account name would turn every "Al" in a stack trace into <user>.
        Assert.Equal("Alias", CrashReport.Sanitize("Alias", "Al", "PC"));
    }

    [Fact]
    public void NamesAreReplacedOnlyAsWholeWords()
    {
        // An account called "Tim" or "User" leaves type names and the placeholder readable.
        Assert.Equal("System.TimeoutException in Runtime", CrashReport.Sanitize("System.TimeoutException in Runtime", "Tim", null));
        Assert.Equal(@"D:\Data\<user>\x", CrashReport.Sanitize(@"D:\Data\Tim\x", "Tim", null));
        Assert.Equal(@"%USERPROFILE%\AppData, UserControl, <user>", CrashReport.Sanitize(@"C:\Users\User\AppData, UserControl, user", "User", null));
        Assert.Equal("int.MaxValue at <pc>.local", CrashReport.Sanitize("int.MaxValue at MAX.local", null, "Max"));
    }

    [Fact]
    public void DescribeIncludesInnerErrors()
    {
        Exception error;
        try
        {
            throw new InvalidOperationException("outer", new IOException("inner"));
        }
        catch (Exception ex)
        {
            error = ex;
        }
        var report = CrashReport.Describe(error, "1.2.3", "26100.1", new DateTimeOffset(2026, 10, 12, 18, 0, 0, TimeSpan.Zero));
        Assert.StartsWith("Tunero 1.2.3, Windows 26100.1, 2026-10-12 18:00:00", report);
        Assert.Contains("System.InvalidOperationException: outer", report);
        Assert.Contains("System.IO.IOException: inner", report);
    }

    private static string Described(Exception error, params string[] names) =>
        CrashReport.Describe(error, "1.2.3", "26100.1", new DateTimeOffset(2026, 10, 12, 18, 0, 0, TimeSpan.Zero), new ReportCleaner(names));

    /// <summary>This text becomes public: it is cleaned like the reports the user copies.</summary>
    [Theory]
    [InlineData(@"cannot open D:\Anna Müller\Steuer\x.pdf")]
    [InlineData(@"cannot open \\nas\Anna\Steuer")]
    [InlineData("cannot open C:/Users/Anna/Steuer/x.pdf")]
    [InlineData(@"cannot open 'C:\Users\Sean O'Neil\Documents\Anna\Steuer.pdf'")]
    [InlineData(@"cannot open HKU\S-1-5-21-1111111111-2222222222-3333333333-1001\Software")]
    [InlineData("cannot open the share of anna on DESKTOP-ABC123 (proxy.firma.local:8080)")]
    public void AReportNamesNoFolderAndNoName(string message)
    {
        var text = Described(new IOException("outer", new IOException(message)), "Anna", "DESKTOP-ABC123");
        Assert.Contains("System.IO.IOException: cannot open", text);
        foreach (var part in (string[])["Anna", "Steuer", "nas\\", "O'Neil", "S-1-5-21", "DESKTOP", "firma"]) Assert.DoesNotContain(part, text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>What says where it happened stays: the methods with their lines, those of the libraries too, without the folder of the source file.</summary>
    [Fact]
    public void AReportNamesTheProgramLinesWithoutTheirFolder()
    {
        var text = Described(Assert.ThrowsAny<Exception>(() => new LibreHardwareMonitor.Hardware.Computer().Accept(null)));
        Assert.Contains("LibreHardwareMonitor.Hardware.Computer.Accept(", text);
        Assert.Contains($"Optimizer.Core.Tests.{nameof(CrashReportTests)}.", text);
        Assert.Matches(@"CrashReportTests\.\S*\(\):line \d+", text);
        Assert.DoesNotContain(".cs", text);
    }

    [Fact]
    public void IssueLinkIsFilledAndShortened()
    {
        var url = CrashReport.IssueUrl("jozuern/Tunero", "1.2.3", "26100.1", "It stopped", new string('x', 10_000));
        Assert.StartsWith("https://github.com/jozuern/Tunero/issues/new?template=bug_report.yml", url);
        Assert.Contains("&version=1.2.3", url);
        Assert.Contains("&what=It%20stopped", url);
        Assert.True(url.Length < 4_200, $"link has {url.Length} characters");
        Assert.Contains(Uri.EscapeDataString("(shortened)"), url);
    }

    /// <summary>
    /// GitHub's bar with "Create" lies over the lower half of the form, and the error stood in its last field: the form looked as
    /// if only the first sentence had arrived. So that sentence says where the error is, in the form's own words, and the field
    /// comes right after it.
    /// </summary>
    [Fact]
    public void TheFormShowsWhereTheErrorIs()
    {
        var form = File.ReadAllLines(Path.Combine(RepoPaths.Root, ".github", "ISSUE_TEMPLATE", "bug_report.yml"));
        string[] ids = [.. form.Select(l => l.Trim()).Where(l => l.StartsWith("id: ", StringComparison.Ordinal)).Select(l => l[4..])];
        Assert.Equal("log", ids[Array.IndexOf(ids, "what") + 1]);
        var label = form.SkipWhile(l => l.Trim() != "id: log").First(l => l.Trim().StartsWith("label: ", StringComparison.Ordinal)).Trim()[7..];
        foreach (var file in (string[])["Strings.resx", "Strings.de.resx"])
        {
            var said = System.Xml.Linq.XDocument.Load(Path.Combine(RepoPaths.App, "Resources", file)).Descendants("data").Single(d => (string?)d.Attribute("name") == "Crash_What").Value;
            Assert.Contains($"\"{label}\"", said);
        }
    }
}
