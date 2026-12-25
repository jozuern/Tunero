using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Findings;
using Optimizer.Core.History;

namespace Optimizer.App.Tests;

/// <summary>The words for the last visit, in both languages, and where each line leads.</summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class VisitTextTests : IDisposable
{
    private readonly string _language = Loc.Instance.Language;
    private static readonly DateTimeOffset Now = new(new DateTime(2026, 12, 23, 18, 0, 0));

    public void Dispose() => Loc.Instance.SetLanguage(_language);

    private static readonly Finding LowSpace = new()
    {
        Id = "F17.lowDiskSpace", InstanceKey = @"C:\", Subject = @"C:\", Kind = FindingKind.Finding, Status = FindingStatus.Problem,
        Params = new Dictionary<string, string> { ["volume"] = @"C:\" },
    };

    private static IReadOnlyList<VisitRow> Rows(IReadOnlyList<Finding> findings, bool shown, params VisitLine[] lines) =>
        VisitText.Rows(new VisitComparison(Now.AddDays(-20), lines), findings, _ => shown);

    private static VisitRow Row(VisitLine line) => Assert.Single(Rows([], true, line));

    [Theory]
    [InlineData("en", 0, "today at 4:06 PM")]
    [InlineData("en", 1, "yesterday at 4:06 PM")]
    [InlineData("en", 20, "on December 3 at 4:06 PM")]
    [InlineData("en", 365, "on December 23, 2025 at 4:06 PM")]
    [InlineData("de", 0, "heute um 4:06 PM")]
    [InlineData("de", 1, "gestern um 4:06 PM")]
    [InlineData("de", 20, "am 3. Dezember um 4:06 PM")]
    [InlineData("de", 365, "am 23. Dezember 2025 um 4:06 PM")]
    public void TheDayOfAScan(string language, int daysAgo, string expected)
    {
        Loc.Instance.SetLanguage(language);
        Assert.Equal(expected, VisitText.When(new DateTime(2026, 12, 23, 16, 6, 0).AddDays(-daysAgo), Now.LocalDateTime));
    }

    /// <summary>Just after midnight the scan of ten minutes ago was yesterday.</summary>
    [Fact]
    public void ADayEndsAtMidnight()
    {
        Loc.Instance.SetLanguage("en");
        Assert.Equal("yesterday", VisitText.Day(new DateTime(2026, 12, 22, 23, 55, 0), new DateTime(2026, 12, 23, 0, 5, 0)));
    }

    [Fact]
    public void EveryKindOfLineHasItsWords()
    {
        foreach (var language in new[] { "en", "de" })
        {
            Loc.Instance.SetLanguage(language);
            foreach (var kind in Enum.GetValues<VisitChange>())
            {
                var line = new VisitLine(kind) { Finding = @"F17.lowDiskSpace#C:\", Name = "Device", From = "from1", To = "to2", FromValue = 70L << 30, ToValue = 32L << 30, Names = ["Program"] };
                var row = Assert.Single(Rows([LowSpace], true, line));
                Assert.DoesNotContain("Since_", row.Text, StringComparison.Ordinal);
                Assert.DoesNotContain("{", row.Text, StringComparison.Ordinal);
                Assert.Equal(FindingItemViewModel.KeyOf(LowSpace), row.FindingKey);
            }
        }
    }

    [Fact]
    public void TheFactsStandInTheSentence()
    {
        Loc.Instance.SetLanguage("en");
        Assert.Equal("The BIOS changed from 3024 to 3205, and the memory now runs at 4800 instead of 6000 MT/s. A BIOS update can turn XMP or EXPO off.",
            Row(new VisitLine(VisitChange.BiosAndMemory) { From = "3024", To = "3205", FromValue = 6000, ToValue = 4800 }).Text);
        Assert.Equal("C: has 38 GB less free space; 32 GB are still free.", Row(new VisitLine(VisitChange.LessFreeSpace) { Name = @"C:\", FromValue = 70L << 30, ToValue = 32L << 30 }).Text);
        Assert.Equal("New program at sign-in: Discord", Row(new VisitLine(VisitChange.NewStartup) { Names = ["Discord"] }).Text);
        Assert.Equal("New program at sign-in: Mozilla-Firefox", Row(new VisitLine(VisitChange.NewStartup) { Names = ["Mozilla-Firefox-308046B0AF4A39CB"] }).Text);
        Assert.Equal("New programs at sign-in: A, B, C, D and 2 more", Row(new VisitLine(VisitChange.NewStartup) { Names = ["A", "B", "C", "D", "E", "F"] }).Text);
        Assert.Equal("New display: LG, runs at 60 of 165 Hz.", Row(new VisitLine(VisitChange.NewDisplay) { Name = "LG", FromValue = 60, ToValue = 165 }).Text);
        Assert.Equal("New display: LG, runs at 165 Hz.", Row(new VisitLine(VisitChange.NewDisplay) { Name = "LG", FromValue = 165 }).Text);
    }

    [Fact]
    public void ALineLeadsToItsResultOrAPage()
    {
        Assert.Equal((null, Page.Startup, false), Where(Row(new VisitLine(VisitChange.NewStartup) { Names = ["Discord"] })));
        Assert.Equal((null, Page.Storage, false), Where(Row(new VisitLine(VisitChange.LessFreeSpace) { Name = @"C:\", FromValue = 2, ToValue = 1 })));
        Assert.Equal((null, Page.Hardware, false), Where(Row(new VisitLine(VisitChange.GraphicsDriver) { Name = "x", From = "1", To = "2" })));
        var problem = Assert.Single(Rows([LowSpace], true, new VisitLine(VisitChange.NewProblem) { Finding = @"F17.lowDiskSpace#C:\" }));
        Assert.Equal((FindingItemViewModel.KeyOf(LowSpace), null, true), Where(problem));
        Assert.EndsWith(new FindingItemViewModel(LowSpace, Loc.Instance.Language).Title, problem.Text, StringComparison.Ordinal);

        static (string?, Page?, bool) Where(VisitRow r) => (r.FindingKey, r.Page, r.IsWarning);
    }

    /// <summary>
    /// A result the user ignores, or the profile leaves out, is no news: its line goes and does not take one of the six
    /// places. A fact stays, and opens a page then.
    /// </summary>
    [Fact]
    public void AHiddenResultHasNoLine()
    {
        const string key = @"F17.lowDiskSpace#C:\";
        var rows = Rows([LowSpace], false, new VisitLine(VisitChange.NewProblem) { Finding = key }, new VisitLine(VisitChange.MemorySlower) { Finding = key, FromValue = 6000, ToValue = 4800 });
        Assert.Equal((null, Page.Hardware), (Assert.Single(rows).FindingKey, rows[0].Page));
    }

    [Fact]
    public void SixLinesAreTheMost() =>
        Assert.Equal(VisitText.MaxRows, Rows([], true, Enumerable.Range(0, 9).Select(i => new VisitLine(VisitChange.GraphicsDriver) { Name = $"{i}", From = "1", To = "2" }).ToArray()).Count);

    /// <summary>The notice about a Windows update stays away while the lines name it, so its line does not give its place to another one.</summary>
    [Fact]
    public void TheWindowsUpdateIsAmongTheSix()
    {
        Loc.Instance.SetLanguage("en");
        var lines = Enumerable.Range(0, 7).Select(i => new VisitLine(VisitChange.GraphicsDriver) { Name = $"{i}", From = "1", To = "2" })
            .Append(new VisitLine(VisitChange.Windows) { From = "26200.7171", To = "26300.1" }).ToArray();
        var rows = Rows([], true, lines);
        Assert.Equal(VisitText.MaxRows, rows.Count);
        // The most important of the others stay, in their order.
        Assert.Contains("4", rows[4].Text, StringComparison.Ordinal);
        Assert.Equal("Windows: now 26300.1, before 26200.7171.", rows[^1].Text);
    }

    /// <summary>
    /// After a Windows update one line says what is different since: counted, first when something is, and "since", never "by".
    /// A Windows that was set back is no update.
    /// </summary>
    [Fact]
    public void AWindowsUpdateIsOneReport()
    {
        Loc.Instance.SetLanguage("en");
        var since = new VisitComparison(Now, [new VisitLine(VisitChange.NewStartup) { Names = ["Discord", "OneDrive"] }, new VisitLine(VisitChange.Windows) { From = "26200.7171", To = "26300.1" }]);
        IReadOnlyList<VisitRow> Report(int settings, int apps, int startup, int kept) => VisitText.Rows(since, [], _ => true, new UpdateReport(settings, apps, startup, kept));

        var changed = Report(2, 1, 2, 0);
        Assert.Equal("Windows was updated from 26200.7171 to 26300.1. Changed since then: settings 2, apps that came back 1, new startup entries 2.", changed[0].Text);
        Assert.Equal((Page.Changes, true), (changed[0].Page, changed[0].IsWarning));
        Assert.Equal((Page.Debloat, false), (Report(0, 1, 0, 0)[0].Page, Report(0, 1, 0, 0)[0].IsWarning));

        // The update reset nothing: the line keeps its place at the end and says how many changes are in place (somebody may have turned back another one).
        Assert.Equal("Windows was updated from 26200.7171 to 26300.1. The update reset none of your changes. In place: 7.", Report(0, 0, 0, 7)[^1].Text);
        Assert.Equal("Windows was updated from 26200.7171 to 26300.1.", Report(0, 0, 0, 0)[^1].Text);

        var back = new VisitComparison(Now, [new VisitLine(VisitChange.Windows) { From = "26300.1", To = "26200.7171" }]);
        Assert.Equal("Windows: now 26200.7171, before 26300.1.", Assert.Single(VisitText.Rows(back, [], _ => true, new UpdateReport(2, 0, 0, 0))).Text);
    }

    private static ReapplyRecord Again(string tweak) => new() { Tweak = tweak };

    [Theory]
    [InlineData("en", 1, 0, "Windows was updated to 26300.9711. It had reset one change, and Tunero applied it again on December 14: a0.")]
    [InlineData("en", 2, 0, "Windows was updated to 26300.9711. It had reset 2 changes, and Tunero applied them again on December 14: a0; a1.")]
    [InlineData("en", 6, 1, "Windows was updated to 26300.9711. It had reset 6 changes, and Tunero applied them again on December 14: a0; a1; a2; a3 and 2 more. Tunero could not apply these again: f0.")]
    [InlineData("en", 0, 1, "Windows was updated to 26300.9711. Tunero tried on December 14 to apply again what the update had reset, and could not: f0.")]
    [InlineData("de", 2, 0, "Windows wurde auf 26300.9711 aktualisiert. Das Update hatte 2 Änderungen zurückgesetzt, und Tunero hat sie am 14. Dezember erneut angewendet: a0; a1.")]
    public void WhatTheTaskDid(string language, int applied, int failed, string expected)
    {
        Loc.Instance.SetLanguage(language);
        var notice = new ReapplyNotice(new DateTimeOffset(new DateTime(2026, 12, 14, 8, 2, 0)), "26300.9711",
            Enumerable.Range(0, applied).Select(i => Again($"a{i}")).ToList(), Enumerable.Range(0, failed).Select(i => Again($"f{i}")).ToList());
        Assert.Equal(expected, VisitText.Reapplied(notice, Now, r => r.Tweak));
    }

    [Fact]
    public void WhyAnIgnoredResultIsBack()
    {
        Loc.Instance.SetLanguage("en");
        Assert.Equal("Shown again: it got worse since you ignored it on December 3.", VisitText.ShownAgain(Now.AddDays(-20), Now));
        Assert.Equal("Shown again: it got worse since you ignored it.", VisitText.ShownAgain(null, Now));
        var row = new FindingItemViewModel(LowSpace, "en") { ShownAgainText = VisitText.ShownAgain(null, Now) };
        // Spoken with the row, not only written under it.
        Assert.EndsWith(". Shown again: it got worse since you ignored it.", row.SpokenText, StringComparison.Ordinal);
        Assert.DoesNotContain("Shown again", new FindingItemViewModel(LowSpace, "en").SpokenText, StringComparison.Ordinal);
    }
}
