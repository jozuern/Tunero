using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Search;
using Optimizer.Core.Tools;

namespace Optimizer.App.Tests;

/// <summary>
/// "Repairs": what each view shows, in which order and in which words. No repair runs here (<see cref="ToolsViewModelTests"/>
/// runs them on the fake process runner).
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class RepairsPageTests : IDisposable
{
    private readonly WindowFixture _window = new();
    private readonly string _language = Loc.Instance.Language;

    private MainViewModel Vm => _window.Vm;
    private ToolsViewModel Tools => Vm.Tools;

    public void Dispose()
    {
        Loc.Instance.SetLanguage(_language);
        _window.Dispose();
    }

    private IEnumerable<RepairRow> All => Tools.QuickRestartRows.Concat(Tools.QuickRepairRows).Concat(Tools.QuickResetRows).Concat(Tools.QuickMenuRows).Concat(Tools.QuickNetworkRows)
        .Append(Tools.SystemFilesRow).Append(Tools.UpdateRepairRow);

    /// <summary>A repair that no group lists would be gone without a word.</summary>
    [Fact]
    public void EveryRepairIsInAGroup() =>
        Assert.Equal(QuickFixes.All.Select(f => "Quick_" + f.Id).Concat(["Quick_Explorer", "Quick_IconCache", "Health_SystemFiles", "Repair_Title"]).Order(), All.Select(r => r.Key).Order());

    /// <summary>In both views and languages every repair says what it helps with, how long it takes and what it does to open programs.</summary>
    [Theory]
    [InlineData("en", false)]
    [InlineData("en", true)]
    [InlineData("de", false)]
    [InlineData("de", true)]
    public void EveryRepairSaysWhatItDoesToOpenPrograms(string language, bool full)
    {
        Loc.Instance.SetLanguage(language);
        Vm.FullView = !full;
        Vm.FullView = full;
        Assert.All(All, r =>
        {
            Assert.All([r.Title, r.Hint, r.EffectText], text =>
            {
                Assert.NotEmpty(text);
                // A key without a text is shown as it is.
                Assert.DoesNotContain("_", text, StringComparison.Ordinal);
            });
            Assert.EndsWith(".", r.EffectText, StringComparison.Ordinal);
        });
        // The everyday words name no command.
        if (!full) Assert.All(All, r => Assert.DoesNotMatch(@"\(\w+( /\w+| [a-z ]+)?\)", r.Title + r.Hint));
    }

    /// <summary>The mildest first: what only starts a part of Windows again.</summary>
    [Fact]
    public void TheMildestRepairsComeFirst()
    {
        Assert.Equal(["Quick_Explorer", "Quick_AudioRestart", "Quick_PrintRestart"], Tools.QuickRestartRows.Take(3).Select(r => r.Key));
        Assert.All(Tools.QuickRestartRows.Concat(Tools.QuickRepairRows), r => Assert.False(r.NeedsRestart || r.RestartsNow || r is QuickFixRow { Fix.Resets: true }, r.Key));
        Assert.All(Tools.QuickResetRows.OfType<QuickFixRow>(), r => Assert.True(r.Fix.Resets, r.Key));
        Assert.All(Tools.QuickMenuRows, r => Assert.True(r.RestartsNow, r.Key));
    }

    /// <summary>The simple view leaves out the repairs that set something back and says how many there are.</summary>
    [Fact]
    public void TheSimpleViewCountsWhatItLeavesOut()
    {
        Vm.FullView = false;
        Assert.False(Tools.ShowsResets);
        Assert.Equal(Loc.Instance.Format("Quick_MoreRepairs", 3), Tools.MoreRepairsText);
        Vm.ShowFullViewCommand.Execute(null);
        Assert.True(Tools.ShowsResets);
        Assert.Null(Tools.MoreRepairsText);
    }

    /// <summary>Whoever is led to one of them, by the search or by a problem's list, sees it also in the simple view.</summary>
    [Fact]
    public void ALinkShowsARepairThatIsLeftOut() => SingleThread.Run(async () =>
    {
        Vm.FullView = false;
        await Vm.ScanCommand.ExecuteAsync(null);
        Vm.OpenSearchResultCommand.Execute(new SearchResultItem(new SearchResult(SearchKind.Tool, "Tools", "Quick_AudioRestart", "", "", 1, null), ""));
        Assert.False(Tools.ShowsResets);
        Vm.OpenSearchResultCommand.Execute(new SearchResultItem(new SearchResult(SearchKind.Tool, "Tools", "Repair_Title", "", "", 1, null), ""));
        Assert.True(Tools.ShowsResets);
        // Another view starts afresh.
        Vm.FullView = true;
        Vm.FullView = false;
        Assert.False(Tools.ShowsResets);
        Vm.OpenSymptoms("updateFails");
        Vm.Symptoms.Guide!.Later!.Steps.Single(s => s.Id == "Repair_Title").Open!.Execute(null);
        Assert.Equal((Page.Tools, true), (Vm.CurrentPage, Tools.ShowsResets));
    });

    /// <summary>The report of a repair stays when the words around it change.</summary>
    [Fact]
    public void AReportStaysWhenTheViewIsSwitched()
    {
        ((QuickFixRow)Tools.QuickRepairRows.Single(r => r.Key == "Quick_DiskScan")).Output = "Windows has scanned the file system and found no problems.";
        Vm.FullView = !Vm.FullView;
        Assert.NotNull(Tools.QuickRepairRows.Single(r => r.Key == "Quick_DiskScan").Output);
    }
}
