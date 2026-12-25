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
/// The numbers of the Overview on the sample PCs of the expected plans, in every profile they offer: the sentence, the
/// bars, the counts, the lists, the badge in the navigation and the readiness score all say the same. Each of them used to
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
            Agree(vm, $"{name}, {profile.Id}");
            if (vm.Numbers.Improvements > 0) changing++;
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
        var lines = vm.Recommendations.Count + vm.RecommendationsExcluded.Count;

        // The sentence and the badge.
        Assert.Equal(MainViewModel.VerdictText(n), vm.Verdict);
        Assert.Equal(n.Improvements > 0 ? n.Improvements.ToString() : null, vm.OverviewBadge);
        if (n.Improvements > 1) Assert.StartsWith($"{n.Improvements} ", vm.Verdict, StringComparison.Ordinal);
        Assert.Equal(MainViewModel.VerdictParts(n), vm.VerdictSum);
        Assert.True(n.Applicable <= n.Improvements, where);
        Assert.Equal(n.Applicable == 0, vm.Recommendations.Count == 0);

        // The bars and the counts next to them: one bar per check, each check in exactly one count.
        Assert.Equal(n.Checks, vm.CheckBars.Count);
        foreach (var chip in vm.Chips)
        {
            Assert.Equal(chip.Count, vm.CheckBars.Count(b => b.Result == chip.Result));
            Assert.Equal(chip.Count, n.Of(chip.Result).Count);
        }
        Assert.Equal(vm.CheckBars.Count, vm.CheckBars.Select(b => b.Finding.Key).Distinct().Count());

        // The lists: every problem is solved by a line of the checklist or stands under the user's own steps, never both and
        // never missing; a line that solves no problem is a recommended change.
        Assert.Equal(n.OwnSteps.Select(f => f.Key), vm.OwnSteps.Select(r => r.Finding.Key));
        var plan = vm.Recommendations.Concat(vm.RecommendationsExcluded).ToList();
        var titles = n.Problems.Except(n.OwnSteps).Select(f => FindingItemViewModel.TitleOf(f, Loc.Instance.Language)).ToList();
        Assert.All(titles, t => Assert.Contains(plan, l => l.Reason.Contains(t, StringComparison.Ordinal) || l.Solves?.Contains(t, StringComparison.Ordinal) == true));
        Assert.True(n.Problems.Count - n.OwnSteps.Count + n.Recommended >= lines, where);
        Assert.Equal(n.Against, vm.AgainstProfile.Count);
        Assert.Equal(n.Notes.Take(3).Select(f => f.Key), vm.Notes.Select(r => r.Finding.Key));
        Assert.Equal(n.Unread.Select(f => f.Key), vm.Unread.Select(r => r.Finding.Key));
        Assert.Equal(n.Problems.Concat(n.Notes).Concat(n.Reading).Concat(n.Unread).Select(f => f.Key).Order(), vm.Findings.Select(r => r.Finding.Key).Order());

        // A chosen count shows as many results as it says.
        foreach (var chip in vm.Chips.Where(c => c.HasAny))
        {
            vm.ShownResult = chip.Result;
            Assert.Equal(chip.Count, vm.Filtered.Count);
            Assert.Contains($"{chip.Count}", vm.ShownResultText, StringComparison.Ordinal);
        }
        vm.ShownResult = null;

        // The score: what its explanation takes off leads to the number.
        Assert.Equal(Math.Max(0, 100 - n.Deductions.Sum(d => d.Points)), vm.Score);
        Assert.Contains($"{vm.Score}", vm.ReadinessLine, StringComparison.Ordinal);
        Assert.All(n.Deductions, d => Assert.Contains(d.Finding, n.Problems));
        Assert.All(n.Deductions, d => Assert.Contains(FindingItemViewModel.TitleOf(d.Finding, Loc.Instance.Language), vm.ScoreHint, StringComparison.Ordinal));
    }

    private static Finding Result(string id, FindingStatus status = FindingStatus.Problem, int impact = 2) =>
        new() { Id = id, Kind = FindingKinds.FromId(id), Status = status, Impact = impact };

    private static OverviewNumbers Numbers(int own = 0, int plan = 0, int blocked = 0)
    {
        RecommendedItem Item(int i) => new(TweakCatalog.Current.Visible.Where(t => t.Fixes.Count == 0).ElementAt(i), null, null, 1);
        return new OverviewNumbers([.. Enumerable.Range(0, own).Select(i => Result("F17.lowDiskSpace") with { InstanceKey = $"{i}" })],
            new RecommendationPlan([.. Enumerable.Range(0, plan).Select(Item)], [.. Enumerable.Range(plan, blocked).Select(Item)]), [], _ => false);
    }

    /// <summary>One sentence for every mix of what Tunero can do and what is left to the user, with a word of its own for one.</summary>
    [Theory]
    [InlineData(0, 0, 0, "Nothing to improve right now.")]
    [InlineData(0, 1, 0, "One thing to improve. Tunero can do it now.")]
    [InlineData(1, 0, 0, "One thing to improve. You do it yourself, with a guide.")]
    [InlineData(0, 0, 1, "One thing to improve. The list below says what it needs.")]
    [InlineData(5, 3, 0, "8 things to improve. Tunero can do 3 of them now.")]
    [InlineData(2, 1, 1, "4 things to improve. Tunero can do one of them now.")]
    [InlineData(0, 4, 0, "4 things to improve. Tunero can do all of them now.")]
    [InlineData(3, 0, 0, "3 things to improve. You do them yourself, with a guide for each.")]
    [InlineData(1, 0, 1, "2 things to improve. The lists below say what each one needs.")]
    public void TheSentenceSaysWhoDoesWhat(int own, int plan, int blocked, string expected)
    {
        Loc.Instance.SetLanguage("en");
        Assert.Equal(expected, MainViewModel.VerdictText(Numbers(own, plan, blocked)));
        Loc.Instance.SetLanguage("de");
        var german = MainViewModel.VerdictText(Numbers(own, plan, blocked));
        Assert.NotEqual(expected, german);
        Assert.DoesNotContain("{", german, StringComparison.Ordinal);
    }

    /// <summary>With problems the profile leaves out, "nothing to improve" is only true for the profile, and the sentence says that.</summary>
    [Theory]
    [InlineData("en", "Nothing to improve for this profile.")]
    [InlineData("de", "Für dieses Profil gibt es gerade nichts zu verbessern.")]
    public void NothingToImproveSaysWhatItCovers(string lang, string expected)
    {
        Loc.Instance.SetLanguage(lang);
        var none = new RecommendationPlan([], []);
        Assert.Equal(expected, MainViewModel.VerdictText(new OverviewNumbers([], none, [], _ => false, hidden: 1)));
        Assert.Equal(Loc.Instance["Dash_VerdictNone"], MainViewModel.VerdictText(new OverviewNumbers([], none, [], _ => false)));
        // Still reading: nothing is said about the end result yet.
        var reading = Result("F20.vrr", FindingStatus.Unknown) with { StillReading = true };
        Assert.Equal(Loc.Instance["Dash_VerdictNoneYet"], MainViewModel.VerdictText(new OverviewNumbers([reading], none, [], _ => false, hidden: 1)));
    }

    /// <summary>
    /// "8 things to improve" stood over "Problems: 3" and looked like a wrong sum: the line under it names the parts, and is
    /// missing where the sentence counts problems only.
    /// </summary>
    [Theory]
    [InlineData(5, 3, "Problems: 5. Recommended settings: 3.")]
    [InlineData(0, 2, "Recommended settings: 2.")]
    [InlineData(4, 0, null)]
    [InlineData(0, 0, null)]
    public void TheLineUnderTheSentenceNamesItsParts(int own, int plan, string? expected)
    {
        Loc.Instance.SetLanguage("en");
        Assert.Equal(expected, MainViewModel.VerdictParts(Numbers(own, plan)));
        Loc.Instance.SetLanguage("de");
        Assert.Equal(expected is null, MainViewModel.VerdictParts(Numbers(own, plan)) is not { } german || german == expected);
    }

    /// <summary>A change that solves two problems takes care of both, and none of the three is counted twice.</summary>
    [Fact]
    public void AChangeForTwoProblemsCountsForBoth()
    {
        var fix = TweakCatalog.Current.Visible.First(t => t.Fixes.Count == 0);
        var problems = new[] { Result("F1.one") with { Fix = fix }, Result("F2.two") with { Fix = fix } };
        var numbers = new OverviewNumbers(problems, new RecommendationPlan([new RecommendedItem(fix, null, problems[0], 2)], []), [], _ => true);
        Assert.Equal((2, 2, 0), (numbers.Improvements, numbers.Applicable, numbers.Recommended));
        Assert.Empty(numbers.OwnSteps);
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
        // Protection has no part in the score.
        Assert.DoesNotContain(numbers.Deductions, d => d.Finding.Kind == FindingKind.Protection);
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
    /// "nothing to improve" neither.
    /// </summary>
    [Theory]
    [InlineData("en", "Still being read: 1", "Still being read and not counted yet: ", "Could not be read", "Nothing to improve so far. ")]
    [InlineData("de", "Wird noch gelesen: 1", "Wird noch gelesen und deshalb noch nicht gezählt: ", "Nicht lesbar", "Bisher gibt es nichts zu verbessern. ")]
    public void WhatIsStillBeingReadIsNotUnread(string language, string chip, string score, string unread, string verdict) => SingleThread.Run(async () =>
    {
        Loc.Instance.SetLanguage(language);
        using var window = new WindowFixture();
        window.Scan.Findings = _ => [Result("F17.lowDiskSpace", FindingStatus.Unknown) with { StillReading = true }, Result("F9.powerSaver", FindingStatus.Ok)];
        await window.Vm.ScanAsync();
        var vm = window.Vm;
        Agree(vm, language);
        Assert.Equal((1, 0), (vm.Numbers.Reading.Count, vm.Numbers.Unread.Count));
        Assert.Equal(chip, vm.Chips.Single(c => c.Result == CheckResult.Reading).Text);
        Assert.Contains(score, vm.ScoreHint, StringComparison.Ordinal);
        Assert.DoesNotContain(unread, vm.ScoreHint, StringComparison.Ordinal);
        Assert.StartsWith(verdict, vm.Verdict, StringComparison.Ordinal);
        Assert.Empty(vm.Unread);
    });

    /// <summary>Behind the info button: every deduction, one point with its own word, and what could not be read.</summary>
    [Fact]
    public void TheScoreExplainsItself()
    {
        Loc.Instance.SetLanguage("en");
        var numbers = new OverviewNumbers([Result("A.xmp", impact: 4), Result("F17.lowDiskSpace", impact: 1), Result("F20.vrr", FindingStatus.Unknown)], new RecommendationPlan([], []), [], _ => false);
        var text = MainViewModel.ScoreHintText(numbers, "FPS", "en");
        Assert.Contains(": 12 points off", text, StringComparison.Ordinal);
        Assert.Contains(": 1 point off", text, StringComparison.Ordinal);
        Assert.Contains("Could not be read and does not count: ", text, StringComparison.Ordinal);
        Assert.StartsWith("Nothing takes points off right now.", MainViewModel.ScoreHintText(OverviewNumbers.None, "FPS", "en"), StringComparison.Ordinal);
    }
}
