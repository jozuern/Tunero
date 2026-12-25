using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Findings;

namespace Optimizer.App.Tests;

/// <summary>The checks write dates one way for every language and for reports; the window shows them as Windows does for this user.</summary>
[Collection(nameof(ChangeGateCollection))]
public sealed partial class DateTextTests : IDisposable
{
    private readonly CultureInfo _before = DateText.Region;

    public void Dispose()
    {
        DateText.Region = _before;
        Loc.Instance.SetLanguage("en");
    }

    [Theory]
    [InlineData("de-DE", "Letzte Abschaltung: 2026-12-22 15:37.", "Letzte Abschaltung: 22.12.2026 15:37.")]
    [InlineData("de-DE", "BIOS F21 (2026-03-12)", "BIOS F21 (12.03.2026)")]
    [InlineData("en-GB", "since 2026-03-12, again on 2026-03-14", "since 12/03/2026, again on 14/03/2026")]
    public void DatesAreInTheUsersFormat(string culture, string text, string expected)
    {
        DateText.Region = CultureInfo.GetCultureInfo(culture);
        Assert.Equal(expected, DateText.Regional(text));
    }

    [Theory]
    [InlineData("https://example.com/2026-10-12-news")]
    [InlineData("https://example.com/?date=2026-10-12")]
    [InlineData("release-2026-10-12")]
    [InlineData("tunero-2026-10-12.zip")]
    [InlineData("2026-13-45")]
    [InlineData("12026-10-123")]
    public void AddressesAndNamesStay(string text)
    {
        DateText.Region = CultureInfo.GetCultureInfo("de-DE");
        Assert.Equal(text, DateText.Regional(text));
    }

    [Fact]
    public async Task AResultShowsItsDatesThatWayAndKeepsThemForAReport()
    {
        DateText.Region = CultureInfo.GetCultureInfo("de-DE");
        var finding = new Finding
        {
            // Documents are kept per result: a subject of its own keeps this one apart from those of other tests.
            Id = "A.unexpectedRestarts", Subject = nameof(DateTextTests), Kind = FindingKind.Advisor, Status = FindingStatus.Info,
            Facts = [new Fact("fact.lastUnexpected", "2026-12-22 15:37")],
        };
        Assert.Contains("22.12.2026 15:37", await new FindingItemViewModel(finding, "de").MarkdownAsync());
        Assert.Contains("2026-12-22 15:37", finding.ForReport().Facts.Single().Value);
    }

    /// <summary>The English app on a German or British PC: the words are English, the date is the one the reader knows.</summary>
    [Theory]
    [InlineData("en", "de-DE", "25.12.2026 16:06", "on December 3 at 16:06")]
    [InlineData("en", "en-GB", "25/12/2026 16:06", "on December 3 at 16:06")]
    [InlineData("de", "de-DE", "25.12.2026 16:06", "am 3. Dezember um 16:06")]
    public void TheFormatFollowsTheRegionAndTheWordsTheLanguage(string language, string region, string date, string day)
    {
        Loc.Instance.SetLanguage(language);
        DateText.Region = CultureInfo.GetCultureInfo(region);
        Assert.Equal(date, DateText.DateAndClock(new DateTime(2026, 12, 25, 16, 6, 0)));
        Assert.Equal(day, VisitText.When(new DateTime(2026, 12, 3, 16, 6, 0), new DateTime(2026, 12, 25, 12, 0, 0)));
    }

    [Fact]
    public void AnAmericanClockHasTwelveHoursEverywhere()
    {
        DateText.Region = CultureInfo.GetCultureInfo("en-US");
        var evening = new DateTime(2026, 12, 25, 23, 25, 0);
        Assert.Matches(@"^today at 11:25\sPM$", VisitText.When(evening, evening));
        Assert.Matches(@"^12/25/2026 11:25\sPM$", DateText.DateAndClock(evening));
    }

    /// <summary>
    /// "12/23/2026 7:20 PM" in the benchmark under "23.12.2026 18:00" in the card above it: a text that formats the date itself
    /// ("{0:g}") follows the app's language.
    /// </summary>
    [Theory]
    [InlineData("Strings.resx")]
    [InlineData("Strings.de.resx")]
    public void NoTextFormatsADate(string file)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(root!.FullName, "src", "Optimizer.App"))) root = root.Parent;
        var own = File.ReadLines(Path.Combine(root.FullName, "src", "Optimizer.App", "Resources", file)).Where(l => TextFormat().IsMatch(l)).Select(l => l.Trim()).ToList();
        Assert.True(own.Count == 0, "Pass DateText.Date or DateAndClock instead:\n" + string.Join("\n", own));
    }

    [GeneratedRegex(@"\{\d+:[dDfFgGtT]\}")]
    private static partial Regex TextFormat();

    /// <summary>One place writes them: a format of its own would follow the app's language or a fixed clock again.</summary>
    [Fact]
    public void NoOtherCodeOfTheWindowFormatsADate()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(root!.FullName, "src", "Optimizer.App"))) root = root.Parent;
        var app = Path.Combine(root.FullName, "src", "Optimizer.App");
        var own = Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(@"\obj\", StringComparison.Ordinal) && !f.Contains(@"\bin\", StringComparison.Ordinal) && Path.GetFileName(f) != "DateText.cs")
            .SelectMany(f => File.ReadLines(f).Select((line, i) => (f, i, line)))
            .Where(l => OwnFormat().IsMatch(l.line))
            .Select(l => $"{Path.GetFileName(l.f)}:{l.i + 1} {l.line.Trim()}").ToList();
        Assert.True(own.Count == 0, "Use DateText (Date, Clock, DateAndClock):\n" + string.Join("\n", own));
    }

    [GeneratedRegex(@"\.ToString\(""(d|D|g|G|t|T|f|F|HH:mm(:ss)?)""")]
    private static partial Regex OwnFormat();
}
