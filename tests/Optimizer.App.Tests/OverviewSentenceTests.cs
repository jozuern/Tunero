using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Actions;
using Optimizer.Core.Findings;
using Optimizer.Core.Platform;
using Optimizer.Core.Profiles;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// The sentence at the top of the Overview, with its line and its button: what needs the user, what Tunero can improve, nothing,
/// a scan that failed and one that runs. "2 things to improve. You do them yourself" beside "100 / 100" confused every tester.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class OverviewSentenceTests : IDisposable
{
    private const string Mouse = "input.mouseAccelOff", GameMode = "gpu.gameMode";

    private readonly string _language = Loc.Instance.Language;

    public OverviewSentenceTests() => Loc.Instance.SetLanguage("en");

    public void Dispose() => Loc.Instance.SetLanguage(_language);

    private static Finding Result(string id, FindingStatus status = FindingStatus.Problem, int impact = 2) =>
        new() { Id = id, Kind = FindingKinds.FromId(id), Status = status, Impact = impact };

    private static OverviewNumbers Numbers(int own = 0, int plan = 0, int upToYou = 0, bool reading = false, int hidden = 0, bool unread = false)
    {
        RecommendedItem Item(int i) => new(TweakCatalog.Current.Visible.Where(t => t.Fixes.Count == 0).ElementAt(i), null, null, 1);
        List<Finding> results = [.. Enumerable.Range(0, own).Select(i => Result("F17.lowDiskSpace") with { InstanceKey = $"{i}" })];
        if (reading) results.Add(Result("F20.vrr", FindingStatus.Unknown) with { StillReading = true });
        if (unread) results.Add(Result("F20.vrr", FindingStatus.Unknown));
        return new OverviewNumbers(results, new RecommendationPlan([.. Enumerable.Range(0, plan).Select(Item)], [.. Enumerable.Range(plan, upToYou).Select(Item)]), [], _ => false, hidden);
    }

    private const string Undo = " You can undo each of them.", Shown = "You see every change before it is made, and you can undo it.";

    [Theory]
    [InlineData(2, 3, 0, "2 things need you. The rest is fine.", "Tunero can also improve 3 settings for you now." + Undo)]
    [InlineData(1, 1, 0, "One thing needs you. The rest is fine.", "Tunero can also improve one setting for you now. You can undo it.")]
    [InlineData(3, 0, 0, "3 things need you. The rest is fine.", "The list below says what to do.")]
    [InlineData(1, 0, 2, "One thing needs you. The rest is fine.", "The list below says what to do.")]
    [InlineData(0, 4, 0, "Your PC is fine. Tunero can improve 4 settings.", Shown)]
    [InlineData(0, 1, 3, "Your PC is fine. Tunero can improve one setting.", Shown)]
    [InlineData(0, 0, 2, "Your PC is fine. 2 settings are up to you.", "What to know first is in the list below.")]
    [InlineData(0, 0, 1, "Your PC is fine. One setting is up to you.", "What to know first is in the list below.")]
    [InlineData(0, 0, 0, "Your PC is fine. Nothing to do.", null)]
    public void TheSentenceSaysWhatTheListHas(int own, int plan, int upToYou, string sentence, string? line)
    {
        var numbers = Numbers(own, plan, upToYou);
        Assert.Equal((sentence, line), (MainViewModel.VerdictText(numbers), MainViewModel.VerdictContext(numbers)));
        Loc.Instance.SetLanguage("de");
        var german = (Sentence: MainViewModel.VerdictText(numbers), Line: MainViewModel.VerdictContext(numbers));
        Assert.NotEqual(sentence, german.Sentence);
        Assert.Equal(line is null, german.Line is null);
        Assert.DoesNotContain("{", german.Sentence + german.Line, StringComparison.Ordinal);
    }

    /// <summary>While a part of the PC still answers, neither "the rest is fine" nor "nothing to do" is known.</summary>
    [Theory]
    [InlineData(2, 0, 0, "2 things need you so far.")]
    [InlineData(1, 0, 0, "One thing needs you so far.")]
    [InlineData(0, 3, 0, "So far Tunero can improve 3 settings.")]
    [InlineData(0, 1, 0, "So far Tunero can improve one setting.")]
    [InlineData(0, 0, 2, "Nothing needs you so far. 2 settings are up to you.")]
    [InlineData(0, 0, 1, "Nothing needs you so far. One setting is up to you.")]
    [InlineData(0, 0, 0, "Nothing to do so far.")]
    public void WhileAPartIsReadNothingIsFinal(int own, int plan, int upToYou, string expected)
    {
        var numbers = Numbers(own, plan, upToYou, reading: true);
        Assert.Equal(expected, MainViewModel.VerdictText(numbers));
        Assert.DoesNotContain("fine", expected, StringComparison.Ordinal);
        Loc.Instance.SetLanguage("de");
        Assert.NotEqual(expected, MainViewModel.VerdictText(numbers));
    }

    /// <summary>A check without a result: "the rest is fine" stood over "1 not readable", and nobody knows that.</summary>
    [Theory]
    [InlineData(2, 0, 0, "2 things need you.")]
    [InlineData(1, 3, 0, "One thing needs you.")]
    [InlineData(0, 3, 0, "Tunero can improve 3 settings.")]
    [InlineData(0, 1, 0, "Tunero can improve one setting.")]
    [InlineData(0, 0, 2, "Nothing needs you. 2 settings are up to you.")]
    [InlineData(0, 0, 1, "Nothing needs you. One setting is up to you.")]
    [InlineData(0, 0, 0, "Tunero found nothing that needs doing.")]
    public void WithACheckThatHasNoResultNobodySaysThatTheRestIsFine(int own, int plan, int upToYou, string expected)
    {
        var numbers = Numbers(own, plan, upToYou, unread: true);
        Assert.Equal(expected, MainViewModel.VerdictText(numbers));
        Loc.Instance.SetLanguage("de");
        Assert.DoesNotContain("in Ordnung", MainViewModel.VerdictText(numbers), StringComparison.Ordinal);
        Assert.NotEqual(expected, MainViewModel.VerdictText(numbers));
    }

    /// <summary>With problems that matter only for another use, "nothing to do" is true for this one, and the sentence says that.</summary>
    [Fact]
    public void NothingToDoSaysWhatItCovers()
    {
        Assert.Equal("Your PC is fine for this use. Nothing to do.", MainViewModel.VerdictText(Numbers(hidden: 1)));
        Assert.Equal("Nothing to do so far.", MainViewModel.VerdictText(Numbers(reading: true, hidden: 1)));
    }

    /// <summary>One PC through all of it: the scan runs, fails, finds something, and in the end there is nothing left to do.</summary>
    [Fact]
    public void TheCardFollowsTheScan() => SingleThread.Run(async () =>
    {
        using var window = new WindowFixture(Mouse, GameMode);
        var (vm, scan) = (window.Vm, window.Scan);
        foreach (var name in new[] { "AutoGameModeEnabled", "AllowAutoGameMode" })
            RegistryValue.Write(window.App.Pc.Registry, Hive.User, @"Software\Microsoft\GameBar", name, "dword", "0");
        var detect = scan.Detect!;
        scan.Fails = run => run == 1;
        scan.Findings = run => run == 2 ? [Result("A.xmp", impact: 4)] : [Result("A.xmp", FindingStatus.Ok)];
        scan.Detect = facts => detect(facts).Select(s => scan.Runs < 4 ? s : s with { Recommended = false }).ToList();

        // Nothing is known yet: no color, no button, and no empty lists.
        Assert.Equal((Loc.Instance["Dash_VerdictPending"], Tone.Neutral, null), (vm.VerdictShown, vm.VerdictTone, vm.PrimaryText));
        Assert.False(vm.ShowsLists);
        await vm.ScanAsync();
        Assert.Equal(("The scan could not finish.", Tone.Caution, "Scan again"), (vm.VerdictShown, vm.VerdictTone, vm.PrimaryText));
        Assert.Equal((Loc.Instance["Scan_Failed"], false), (vm.VerdictLine, vm.ShowsLists));

        await vm.TakePrimaryCommand.ExecuteAsync(null);
        Assert.Equal(("One thing needs you. The rest is fine.", Tone.Caution, "Improve 2 settings"), (vm.VerdictShown, vm.VerdictTone, vm.PrimaryText));
        Assert.Equal((true, "1"), (vm.ShowsLists, vm.OverviewBadge));

        await vm.ScanAsync();
        Assert.Equal(("Your PC is fine. Tunero can improve 2 settings.", Tone.Success, "Improve 2 settings", null), (vm.VerdictShown, vm.VerdictTone, vm.PrimaryText, vm.OverviewBadge));

        await vm.ScanAsync();
        Assert.Equal(("Your PC is fine. Nothing to do.", Tone.Success, null, null), (vm.VerdictShown, vm.VerdictTone, vm.PrimaryText, vm.OverviewBadge));
        // Nothing else to say: when that was found out.
        Assert.Equal(vm.LastScanText, vm.VerdictLine);
        Assert.NotEqual("", vm.LastScanText);
        Assert.Empty(vm.Todos);
    });
}
