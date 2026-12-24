using System.Globalization;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Findings;

namespace Optimizer.App.Tests;

/// <summary>The checks write dates one way for every language and for reports; the window shows them as Windows does for this user.</summary>
public sealed class DateTextTests : IDisposable
{
    private readonly CultureInfo _before = CultureInfo.CurrentCulture;

    public void Dispose() => CultureInfo.CurrentCulture = _before;

    [Theory]
    [InlineData("de-DE", "Letzte Abschaltung: 2026-12-22 15:37.", "Letzte Abschaltung: 22.12.2026 15:37.")]
    [InlineData("de-DE", "BIOS F21 (2026-03-12)", "BIOS F21 (12.03.2026)")]
    [InlineData("en-GB", "since 2026-03-12, again on 2026-03-14", "since 12/03/2026, again on 14/03/2026")]
    public void DatesAreInTheUsersFormat(string culture, string text, string expected)
    {
        CultureInfo.CurrentCulture = new CultureInfo(culture);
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
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        Assert.Equal(text, DateText.Regional(text));
    }

    [Fact]
    public async Task AResultShowsItsDatesThatWayAndKeepsThemForAReport()
    {
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        var finding = new Finding
        {
            // Documents are kept per result: a subject of its own keeps this one apart from those of other tests.
            Id = "A.unexpectedRestarts", Subject = nameof(DateTextTests), Kind = FindingKind.Advisor, Status = FindingStatus.Info,
            Facts = [new Fact("fact.lastUnexpected", "2026-12-22 15:37")],
        };
        Assert.Contains("22.12.2026 15:37", await new FindingItemViewModel(finding, "de").MarkdownAsync());
        Assert.Contains("2026-12-22 15:37", finding.ForReport().Facts.Single().Value);
    }
}
