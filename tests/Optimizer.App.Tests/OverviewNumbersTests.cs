using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// The numbers of the Overview on the sample PCs of the expected plans, in every profile they offer and in both views: the
/// sentence, the list under it, the bars, the filters and the badge in the navigation all say the same. Each of them used to
/// count for itself, and "3 problems" stood over a list of five.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class OverviewNumbersTests : IDisposable
{
    private readonly string _language = Loc.Instance.Language;

    public void Dispose() => Loc.Instance.SetLanguage(_language);

    public static TheoryData<string> Pcs => new(SamplePcs.All.Keys);

    [Theory]
    [MemberData(nameof(Pcs))]
    public void EveryPlaceSaysTheSameNumbers(string name) => SingleThread.Run(async () =>
    {
        using var window = new WindowFixture();
        var pc = SamplePcs.All[name];
        SamplePcs.Arrange(window.App.Pc, pc);
        var results = new ScanService(CatalogData.Current, window.App.Pc.Registry, window.App.Pc.Bcd.CurrentValues, today: () => SamplePcs.Today).Evaluate(pc);
        window.Scan.Hardware = _ => pc;
        window.Scan.Findings = _ => results;
        window.Scan.FindingFacts = false;
        window.Scan.BaseFacts = FactsBuilder.Build(pc, results, CatalogData.Current, window.App.Pc.Registry);
        window.Scan.Detect = facts => window.App.Services.Engine.DetectAll(TweakCatalog.Current.Visible, facts);
        var vm = window.Vm;
        await vm.ScanAsync();
        Assert.NotEmpty(vm.ProfileOptions);

        var changing = 0;
        ProfileOption? withProblems = null;
        foreach (var profile in vm.ProfileOptions.ToList())
        {
            vm.SelectedProfile = profile;
            await window.Settled();
            foreach (var full in new[] { true, false })
            {
                vm.ShowFullViewForSession(full);
                await window.Settled();
                Agree(vm, $"{name}, {profile.Id}, {(full ? "full" : "simple")}");
            }
            if (vm.Numbers.Todo.Count > 0) changing++;
            if (vm.Numbers.Problems.Count > 0) withProblems ??= profile;
        }
        // A PC with something to do in every profile, or the comparison would be one of zeros.
        Assert.Equal(vm.ProfileOptions.Count, changing);

        // An ignored problem leaves every place at once.
        Assert.NotNull(withProblems);
        vm.SelectedProfile = vm.ProfileOptions.Single(p => p.Id == withProblems.Id);
        await window.Settled();
        var before = vm.Numbers;
        await vm.IgnoreCommand.ExecuteAsync(vm.Findings.First(f => f.Finding.Key == before.Problems[0].Key));
        await window.Settled();
        Assert.Equal(before.Problems.Count - 1, vm.Numbers.Problems.Count);
        Agree(vm, $"{name}, one ignored");
    });

    private static void Agree(MainViewModel vm, string where)
    {
        var n = vm.Numbers;
        if (vm.TodosMoreText is not null) vm.ToggleTodosCommand.Execute(null);

        // The sentence is the sum of the list under it, and the badge says the same number.
        Assert.Equal(MainViewModel.VerdictText(n), vm.Verdict);
        Assert.Equal(n.Todo.Count, vm.Todos.Count);
        var needing = vm.Todos.Count(r => !r.IsSettings);
        Assert.Equal(needing, n.NeedsYou);
        Assert.Equal(needing > 0 ? $"{needing}" : null, vm.OverviewBadge);
        var text = $"{vm.Verdict} {vm.VerdictLine}";
        if (needing > 1) Assert.StartsWith($"{needing} ", vm.Verdict, StringComparison.Ordinal);
        if (vm.Recommendations.Count > 1) Assert.Contains($" {vm.Recommendations.Count} ", text, StringComparison.Ordinal);
        Assert.Equal(needing > 0, vm.VerdictTone == Views.Tone.Caution);

        // The button is there where Tunero can do something, and only there.
        Assert.Equal(vm.Recommendations.Count > 0, vm.PrimaryText is not null);
        Assert.Equal(vm.Recommendations.Count + vm.RecommendationsExcluded.Count > 0, vm.SettingsRow() is not null);
        if (vm.Recommendations.Count > 1) Assert.StartsWith($"{vm.Recommendations.Count} ", vm.SettingsRow()!.Title, StringComparison.Ordinal);

        // Every row has its words, one of its own name.
        Assert.All(vm.Todos, r => Assert.False(string.IsNullOrWhiteSpace(r.Title) || string.IsNullOrWhiteSpace(r.Text), $"{where}: {r.Key}"));
        Assert.Equal(vm.Todos.Count, vm.Todos.Select(r => r.Key).Distinct().Count());

        // Every problem is solved by a line of the list or has a row, never both and never missing.
        var solved = n.Settings.SelectMany(n.SolvedBy).ToHashSet();
        foreach (var f in n.Problems)
        {
            var rows = vm.Todos.Count(r => r.Result?.Finding.Key == f.Key);
            var shares = n.Todo.Any(e => e.Item is { } item && e.Problem != f && item.Solves(f));
            Assert.True(rows == (solved.Contains(f) || shares ? 0 : 1), $"{where}: {f.Key} has {rows} rows");
        }
        // By importance: a row never weighs more than the one above it, unless that one is critical.
        Assert.All(n.Todo.Zip(n.Todo.Skip(1)), p => Assert.True(p.First.Problem?.Critical == true || p.First.Weight >= p.Second.Weight, where));

        // The bars and the filters next to them: one bar per check, each check under exactly one filter, which shows as many as it says.
        Assert.Equal(n.Checks, vm.CheckBars.Count);
        Assert.Equal(vm.CheckBars.Count, vm.CheckBars.Select(b => b.Finding.Key).Distinct().Count());
        Assert.Equal(MainViewModel.ChecksLine(n), vm.ChecksText);
        Assert.Contains($"{n.Passed.Count} ", vm.ChecksText, StringComparison.Ordinal);
        var start = vm.CheckFilter.Key;
        foreach (var chip in vm.CheckFilter.All.Where(c => c.IsShown))
        {
            vm.CheckFilter.Selected = chip;
            if (vm.ChecksMoreText is not null) vm.ToggleAllChecksCommand.Execute(null);
            Assert.Equal(chip.Count, vm.Checks.Count);
            Assert.Equal(chip.Count, chip.Key == "all" ? n.Checks : n.Of(Enum.Parse<CheckResult>(chip.Key)).Count);
        }
        vm.CheckFilter.Key = start;
        Assert.Equal(n.Problems.Concat(n.Notes).Concat(n.Reading).Concat(n.Unread).Select(f => f.Key).Order(), vm.Findings.Select(r => r.Finding.Key).Order());
    }

    private static Finding Result(string id, FindingStatus status = FindingStatus.Problem, int impact = 2) =>
        new() { Id = id, Kind = FindingKinds.FromId(id), Status = status, Impact = impact };

    /// <summary>A change that solves two problems takes care of both, and none of the three is counted twice.</summary>
    [Fact]
    public void AChangeForTwoProblemsCountsForBoth()
    {
        var fix = TweakCatalog.Current.Visible.First(t => t.Fixes.Count == 0);
        var problems = new[] { Result("F1.one") with { Fix = fix }, Result("F2.two") with { Fix = fix } };
        var numbers = new OverviewNumbers(problems, new RecommendationPlan([new RecommendedItem(fix, null, problems[0], 2)], []), [], _ => true);
        Assert.Equal((0, 1, 1), (numbers.NeedsYou, numbers.Settings.Count, numbers.Todo.Count));
        Assert.Equal(problems, numbers.SolvedBy(numbers.Settings[0]));

        // Left out of the ones applied together, it is one thing to look at and not two.
        numbers = new OverviewNumbers(problems, new RecommendationPlan([], [new RecommendedItem(fix, null, problems[0], 2)]), [], _ => true);
        Assert.Equal((1, 0, 0), (numbers.NeedsYou, numbers.OwnSteps.Count, numbers.UpToYou.Count));
        Assert.Equal(TodoKind.Decision, Assert.Single(numbers.Todo).Kind);
    }

    /// <summary>A crash comes before a lost frame of the same rating, a critical result before everything, and a missing protection stands in the middle.</summary>
    [Fact]
    public void TheMostImportantProblemIsFirst()
    {
        var problems = new[]
        {
            Result("F2.small", impact: 1), Result("F3.frames", impact: 4), Result("P.secureBoot") with { Impact = null },
            Result("F4.crash", impact: 4) with { Effects = [Effect.Stability] }, Result("F5.critical", impact: 2) with { Critical = true },
        };
        var numbers = new OverviewNumbers(problems, new RecommendationPlan([], []), [], _ => false);
        Assert.Equal(["F5.critical", "F4.crash", "F3.frames", "P.secureBoot", "F2.small"], numbers.Problems.Select(f => f.Id));
    }

    /// <summary>
    /// What the user does and what Tunero can improve stand in one list: a crash comes before the settings, the settings before a
    /// step that brings little, and of two alike the step that only the user can do is first.
    /// </summary>
    [Theory]
    [InlineData(4, "F4.crash", "settings", "F2.small")]
    [InlineData(1, "F4.crash", "F2.small", "settings")]
    public void OneListByImportance(int settings, params string[] expected)
    {
        var problems = new[] { Result("F2.small", impact: 1), Result("F4.crash", impact: 4) with { Effects = [Effect.Stability] } };
        var item = new RecommendedItem(TweakCatalog.Current.Visible.First(t => t.Fixes.Count == 0), null, null, settings);
        var numbers = new OverviewNumbers(problems, new RecommendationPlan([item], []), [], _ => false);
        Assert.Equal(expected, numbers.Todo.Select(e => e.Problem?.Id ?? "settings"));
        Assert.Equal(2, numbers.NeedsYou);
    }

    /// <summary>A setting that is only up to the user asks for nothing: it stands last and does not count as something that needs them.</summary>
    [Fact]
    public void WhatIsUpToTheUserNeedsNobody()
    {
        var item = new RecommendedItem(TweakCatalog.Current.Visible.First(t => t.Fixes.Count == 0), null, null, 4);
        var numbers = new OverviewNumbers([Result("F2.small", impact: 0)], new RecommendationPlan([], [item]), [], _ => false);
        Assert.Equal([TodoKind.OwnStep, TodoKind.Settings], numbers.Todo.Select(e => e.Kind));
        Assert.Equal((1, 1, 0), (numbers.NeedsYou, numbers.UpToYou.Count, numbers.Settings.Count));
    }

    /// <summary>Game access has its own place and a check that is not for this hardware checked nothing: neither counts.</summary>
    [Fact]
    public void WhatCountsAsACheck()
    {
        var guide = CatalogData.Current.Guide;
        Assert.Null(CheckResults.Of(Result("G.access"), guide));
        Assert.Null(CheckResults.Of(Result("F17.lowDiskSpace", FindingStatus.Unsupported), guide));
        Assert.Equal(CheckResult.Problem, CheckResults.Of(Result("F17.lowDiskSpace"), guide));
        Assert.Equal(CheckResult.Unread, CheckResults.Of(Result("F17.lowDiskSpace", FindingStatus.Unknown), guide));
        Assert.Equal(CheckResult.Reading, CheckResults.Of(Result("F17.lowDiskSpace", FindingStatus.Unknown) with { StillReading = true }, guide));
        Assert.Equal(CheckResult.Passed, CheckResults.Of(Result("F17.lowDiskSpace", FindingStatus.Ok), guide));
        Assert.Equal(CheckResult.Note, CheckResults.Of(Result("F16.startupPrograms", FindingStatus.Info), guide));
        // Its page says that there is nothing to do.
        Assert.Equal(CheckResult.Passed, CheckResults.Of(Result("A.xmp", FindingStatus.Info) with { Variant = "fourDimms" }, guide));
    }

    /// <summary>
    /// A drive that has not answered counts under a name of its own, everywhere: "could not be read" is not known yet, and
    /// "nothing to do" neither.
    /// </summary>
    [Theory]
    [InlineData("en", "Not read yet", "1 of 2 checks are fine, 1 not read yet.", "Nothing to do so far.")]
    [InlineData("de", "Noch nicht gelesen", "1 von 2 Prüfungen sind in Ordnung, 1 noch nicht gelesen.", "Bisher ist nichts zu tun.")]
    public void WhatIsStillBeingReadIsNotUnread(string language, string chip, string line, string verdict) => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage(language);
        using var window = new WindowFixture();
        window.Scan.Findings = _ => [Result("F17.lowDiskSpace", FindingStatus.Unknown) with { StillReading = true }, Result("F9.powerSaver", FindingStatus.Ok)];
        await window.Vm.ScanAsync();
        var vm = window.Vm;
        Agree(vm, language);
        Assert.Equal((1, 0), (vm.Numbers.Reading.Count, vm.Numbers.Unread.Count));
        Assert.Equal(["all", nameof(CheckResult.Reading), nameof(CheckResult.Passed)], vm.CheckFilter.All.Where(c => c.IsShown).Select(c => c.Key));
        Assert.Equal(chip, vm.CheckFilter[nameof(CheckResult.Reading)].Name);
        Assert.Equal((line, verdict, Views.Tone.Neutral), (vm.ChecksText, vm.Verdict, vm.VerdictTone));
    });
}
