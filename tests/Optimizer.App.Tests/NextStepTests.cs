using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.Tests;
using Optimizer.Core.Tools;

namespace Optimizer.App.Tests;

/// <summary>
/// Where the button of a result leads (the guide's next step on this PC), the list for one visit to the BIOS and the
/// restart into it. Nothing opens and nothing restarts: links, programs, the clipboard and the process runner are fakes.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class NextStepTests : IDisposable
{
    private readonly WindowFixture _window = new();
    private readonly string _language = Loc.Instance.Language;

    private MainViewModel Vm => _window.Vm;

    public void Dispose()
    {
        Loc.Instance.SetLanguage(_language);
        _window.Dispose();
    }

    private static CatalogData C => CatalogData.Current;

    private static readonly StepFacts Everything = new(p => new ProgramStart($@"C:\Program Files\{p}.exe"), CanOpenBios: true);

    private static Finding Result(string id, string? variant = null, FindingStatus status = FindingStatus.Problem, params (string, string)[] values) =>
        new() { Id = id, Kind = FindingKinds.FromId(id), Status = status, Variant = variant, Impact = 2, Params = values.ToDictionary(v => v.Item1, v => v.Item2) };

    /// <summary>A result this guide entry is for.</summary>
    private static Finding Result(GuideEntry e, FindingStatus status = FindingStatus.Problem, params (string, string)[] values) =>
        Result(e.Id, e.Variant, status, e.When is { } when ? [.. values, (when, "yes")] : values);

    /// <summary>
    /// The rule of the page: every problem has one next step to click, also on a PC without the makers' programs, without a
    /// support page and with an old BIOS. Where there is nothing to open, the steps are shown.
    /// </summary>
    [Fact]
    public void EveryProblemHasAButton()
    {
        foreach (var facts in new[] { StepFacts.None, Everything })
        foreach (var e in C.Guide.Entries)
        {
            var next = NextStepButton.For(Result(e), C, facts);
            Assert.True(next?.RowText is { Length: > 0 }, $"{e.Id} {e.Variant}: no button");
            Assert.True(next.Kind is StepKind.Steps or StepKind.Bios || next.PaneText is { Length: > 0 }, $"{e.Id} {e.Variant}: the details have no button for {next.Kind}");
        }
        // A check without a guide line, too.
        Assert.Equal(StepKind.Steps, NextStepButton.For(Result("F0.none"), C, Everything)!.Kind);
    }

    /// <summary>A note is only worth a look: it has a button when there is a place to go, and none that merely repeats the click on its row.</summary>
    [Fact]
    public void ANoteHasAButtonOnlyWhenItLeadsSomewhere()
    {
        foreach (var e in C.Guide.Entries)
            Assert.True(NextStepButton.For(Result(e, FindingStatus.Info), C, Everything) is null or { Kind: not StepKind.Steps }, $"{e.Id} {e.Variant}");
        Assert.Null(NextStepButton.For(Result("A.virtualization", "off", FindingStatus.Info), C, Everything)!.RowText);
        Assert.Null(NextStepButton.For(Result("A.xmp", null, FindingStatus.Ok), C, Everything));
        Assert.Null(NextStepButton.For(Result("A.xmp", null, FindingStatus.Unknown), C, Everything));
    }

    /// <summary>The texts fit the row's narrow column in both languages: a longer one would be cut off.</summary>
    [Fact]
    public void TheRowsTextsAreShort()
    {
        foreach (var lang in DocStore.Languages)
        {
            Loc.Instance.SetLanguage(lang);
            foreach (var e in C.Guide.Entries)
            {
                var next = NextStepButton.For(Result(e, FindingStatus.Problem, ("supportUrl", "https://www.asus.com/support/"), ("vendorUrl", "https://www.nvidia.com/en-us/drivers/")), C, Everything)!;
                Assert.InRange(next.RowText!.Length, 3, 15);
                Assert.InRange((next.PaneText ?? "").Length, 0, 30);
            }
        }
    }

    /// <summary>The key of a tab in the guide data is a string of that tab, as in the search: another one would open whichever tab was used last.</summary>
    [Fact]
    public void ATabOfTheGuideIsATabOfItsPage()
    {
        var withTab = C.Guide.Entries.Where(e => e.Next?.Tab is not null).ToList();
        Assert.NotEmpty(withTab);
        foreach (var e in withTab)
        {
            Assert.NotEqual(e.Next!.Tab, Loc.Instance[e.Next.Tab!]);
            Assert.NotNull(PageRegistry.Named(e.Next.Page!)!.Tabs!.TabOf(e.Next.Tab!));
        }
    }

    [Fact]
    public void AProgramThatIsNotInstalledLeavesTheSteps()
    {
        var entry = C.Guide.Entries.First(e => e.Next?.Program == GuideProgram.Nvidia);
        Assert.Equal(StepKind.Program, NextStepButton.For(Result(entry), C, Everything)!.Kind);
        Assert.Equal(StepKind.Steps, NextStepButton.For(Result(entry), C, StepFacts.None)!.Kind);
    }

    /// <summary>An address that came with a result is opened only on a host the catalog names, and only over https.</summary>
    [Theory]
    [InlineData("https://www.asus.com/supportonly/x/helpdesk_bios/", true)]
    [InlineData("http://www.asus.com/support/", false)]
    [InlineData("https://www.asus.com.example.net/support/", false)]
    [InlineData("https://example.net/", false)]
    [InlineData("ms-settings:about", false)]
    [InlineData(@"C:\Windows\System32\notepad.exe", false)]
    [InlineData("", false)]
    public void OnlyAddressesOfTheCatalogOpen(string address, bool opens)
    {
        var url = NextStepButton.Address("supportUrl", Result("A.biosAge", null, FindingStatus.Problem, ("supportUrl", address)), C);
        Assert.Equal(opens ? address : null, url);
    }

    /// <summary>Every web address and every Settings page of the guide can be opened as it is written.</summary>
    [Fact]
    public void EveryAddressOfTheGuideIsOneTheButtonTakes()
    {
        foreach (var e in C.Guide.Entries.Where(e => e.Next?.Settings is not null || e.Next?.Link?.StartsWith("http", StringComparison.Ordinal) == true))
            Assert.True(NextStepButton.For(Result(e), C, StepFacts.None)!.Kind is StepKind.Settings or StepKind.Link, $"{e.Id} {e.Variant}");
    }

    private static HardwareProfile Board(HardwareProfile p, bool uefi = true) => p with
    {
        Firmware = TestData.Firmware() with { BoardManufacturer = "ASUSTeK COMPUTER INC.", BoardProduct = "ROG STRIX X870E-E GAMING WIFI", IsUefi = uefi },
        Memory = new(16L << 30, [new(16L << 30, 4800, 4800, "F5-6000J3038F16G", "G.Skill", "DIMM_A2", "BANK 0", 34, 8)]),
        Cpu = TestData.Cpu9700K() with { Name = "AMD Ryzen 7 9800X3D 8-Core Processor", Vendor = Vendor.Amd, Socket = "AM5" },
    };

    private Task Scan(params Finding[] findings)
    {
        _window.Scan.Findings = _ => findings;
        return Vm.ScanAsync();
    }

    private FindingItemViewModel Row(string id) => Vm.Findings.Concat(Vm.AdvisorItems).Single(f => f.Finding.Id == id);

    [Fact]
    public void ASettingsButtonOpensWindowsSettings() => SingleThread.Run(async () =>
    {
        var entry = C.Guide.Entries.First(e => e.Next?.Settings is not null && FindingKinds.FromId(e.Id) is FindingKind.Finding or FindingKind.Advisor);
        await Vm.RunRowActionCommand.ExecuteAsync(new FindingItemViewModel(Result(entry), "en"));
        Assert.Equal([entry.Next!.Settings!], _window.Links);
    });

    /// <summary>The tab the result is about, not the one used last.</summary>
    [Fact]
    public void APageOpensAtItsTab() => SingleThread.Run(async () =>
    {
        Vm.ToolsTab = 2;
        await Vm.RunActionCommand.ExecuteAsync(new FindingItemViewModel(Result("P.rescue", null, FindingStatus.Info), "en"));
        Assert.Equal((Page.Tools, ToolsViewModel.TabFixes), (Vm.CurrentPage, Vm.ToolsTab));
        Vm.DebloatTab = 0;
        await Vm.RunActionCommand.ExecuteAsync(new FindingItemViewModel(Result("P.remoteTools", null, FindingStatus.Info), "en"));
        Assert.Equal((Page.Debloat, 1), (Vm.CurrentPage, Vm.DebloatTab));
    });

    /// <summary>"Show steps" opens the details at the steps, once; a later look at the same result starts at the top.</summary>
    [Fact]
    public void ShowStepsOpensTheDetailsAtTheSteps() => SingleThread.Run(async () =>
    {
        await Scan(Result("A.xmp"));
        var row = Row("A.xmp");
        var asked = 0;
        Vm.StepsWanted += (_, _) => asked++;
        Assert.Equal(Loc.Instance["Step_ShowSteps"], row.RowActionText);
        await Vm.RunRowActionCommand.ExecuteAsync(row);
        Assert.Same(row, Vm.SelectedItem);
        Assert.Equal(1, asked);
        Assert.True(Vm.TakeStepsWanted(row));
        Assert.False(Vm.TakeStepsWanted(row));
        Assert.Empty(_window.Links);
    });

    /// <summary>
    /// The page of every result with steps has one of the headings the window scrolls to. Many steps depend on a value the
    /// check passes to its page, so each page is drawn with all of its values and without any.
    /// </summary>
    [Fact]
    public void TheStepsHaveAHeadingToOpenAt()
    {
        var problems = new List<string>();
        foreach (var lang in DocStore.Languages)
        foreach (var e in C.Guide.Entries)
        {
            var page = DocStore.GetOrEnglish(e.Id, lang)!;
            var all = System.Text.RegularExpressions.Regex.Matches(page.Raw, @"::: if (\w+)").Select(m => (m.Groups[1].Value, "yes")).Distinct().Where(v => v.Value != e.When).ToArray();
            var shown = from status in new[] { FindingStatus.Problem, FindingStatus.Info }
                        from values in new[] { all, [] }
                        select DocStore.RenderFinding(page, Result(e, status, values), Labels.Current);
            if (!shown.Any(text => DocHeadings.Steps(lang).Any(h => text.Contains($"## {h}", StringComparison.Ordinal)))) problems.Add($"{lang} {e.Id} {e.Variant}");
        }
        Assert.Empty(problems);
    }

    /// <summary>A button that only leads somewhere works while a change runs; a fix waits.</summary>
    [Fact]
    public void AWayOutWaitsForNoChange() => SingleThread.Run(async () =>
    {
        await Scan(Result("A.xmp"));
        ChangeGate.Instance.Busy = true;
        try
        {
            Assert.True(Vm.RunRowActionCommand.CanExecute(Row("A.xmp")));
            Assert.False(Vm.RunRowActionCommand.CanExecute(null));
        }
        finally
        {
            ChangeGate.Instance.Busy = false;
        }
    });

    // One visit to the BIOS

    [Fact]
    public void TheOverviewListsWhatTheResultsNeedInTheBios() => SingleThread.Run(async () =>
    {
        _window.Scan.Hardware = p => Board(p);
        await Scan(Result("A.xmp"), Result("A.rebar", "off"));
        Assert.Equal(Loc.Instance.Format("Bios_Title", 2), Vm.BiosVisit!.Title);
        Assert.Equal(2, Vm.BiosVisit.Rows.Count);
        Assert.All(Vm.BiosVisit.Rows, r => Assert.NotNull(r.Path ?? r.Value));
        Assert.True(Vm.BiosVisit.CanRestart);
        Vm.CopyBiosListCommand.Execute(null);
        Assert.Equal([Vm.BiosVisit.Text], _window.Copied);
        Assert.Equal(Loc.Instance["Bios_Copied"], Vm.ResultText);
        // The row leads to the steps, the details to the BIOS.
        Assert.Equal((Loc.Instance["Step_ShowSteps"], Loc.Instance["Step_Bios"]), (Row("A.xmp").RowActionText, Row("A.xmp").ActionText));
        await Scan();
        Assert.Null(Vm.BiosVisit);
    });

    /// <summary>The restart into the BIOS as the fake process runner would get it.</summary>
    private static string Restart => QuickFixes.All.Single(f => f.Id == QuickFixes.BiosRestart).Steps.Single() is var step ? $"{step.File} {step.Arguments}" : "";

    [Fact]
    public void TheRestartIntoTheBiosAsksFirst() => SingleThread.Run(async () =>
    {
        _window.Scan.Hardware = p => Board(p);
        await Scan(Result("A.xmp"));
        var processes = _window.App.Pc.Processes;
        _window.App.Dialogs.Answer = false;
        await Vm.RestartIntoBiosCommand.ExecuteAsync(null);
        Assert.DoesNotContain(Restart, processes.Calls);
        _window.App.Dialogs.Answer = true;
        await Vm.RunActionCommand.ExecuteAsync(Row("A.xmp"));
        Assert.Equal(2, _window.App.Dialogs.Asked.Count);
        Assert.Single(processes.Calls, Restart);
    });

    /// <summary>A board Windows cannot ask: its own words, and the key that opens the BIOS at the start.</summary>
    [Fact]
    public void ABoardThatRefusesNamesTheKey() => SingleThread.Run(async () =>
    {
        _window.Scan.Hardware = p => Board(p);
        await Scan(Result("A.xmp"));
        _window.App.Pc.Processes.Handler = (file, arguments) => $"{file} {arguments}" == Restart ? (203, "The system could not find the environment option that was entered.(203)") : null;
        await Vm.RestartIntoBiosCommand.ExecuteAsync(null);
        Assert.Contains("(203)", Vm.ResultText, StringComparison.Ordinal);
        Assert.NotEmpty(Vm.Tools.Bios.OpenKey);
        Assert.Contains(Vm.Tools.Bios.OpenKey, Vm.ResultText, StringComparison.Ordinal);
    });

    /// <summary>A PC that starts in the old BIOS mode cannot be asked from Windows: no button for it anywhere.</summary>
    [Fact]
    public void WithoutUefiThereIsNoRestartIntoTheBios() => SingleThread.Run(async () =>
    {
        _window.Scan.Hardware = p => Board(p, uefi: false);
        await Scan(Result("A.xmp"));
        Assert.False(Vm.BiosVisit!.CanRestart);
        Assert.Null(Row("A.xmp").ActionText);
        Assert.DoesNotContain(Vm.Tools.QuickRepairRows, r => r.Fix.Id == QuickFixes.BiosRestart);
        _window.Scan.Hardware = p => Board(p);
        await Scan(Result("A.xmp"));
        Assert.Contains(Vm.Tools.QuickRepairRows, r => r.Fix.Id == QuickFixes.BiosRestart);
    });

    // The makers' programs

    [Fact]
    public void AProgramIsFoundOnlyWhereItsSetupPutsIt()
    {
        const string files = @"C:\Program Files";
        ProgramStart? Find(GuideProgram p, string[] there, string? steam = null, bool store = false) =>
            GuidePrograms.Find(p, files, f => there.Contains(f), (_, _) => steam, _ => store);
        const string app = files + @"\NVIDIA Corporation\NVIDIA App\CEF\NVIDIA App.exe", panel = files + @"\NVIDIA Corporation\Control Panel Client\nvcplui.exe";
        Assert.Equal(app, Find(GuideProgram.Nvidia, [app, panel])!.File);
        Assert.Equal(panel, Find(GuideProgram.Nvidia, [panel])!.File);
        Assert.EndsWith("explorer.exe", Find(GuideProgram.Nvidia, [], store: true)!.File, StringComparison.OrdinalIgnoreCase);
        Assert.Null(Find(GuideProgram.Nvidia, []));
        Assert.Null(Find(GuideProgram.AmdSoftware, [app]));
        Assert.Equal(@"D:\Steam\steam.exe", Find(GuideProgram.Steam, [@"D:\Steam\steam.exe"], @"D:\Steam")!.File);
        Assert.Null(Find(GuideProgram.Steam, [@"D:\Steam\steam.exe"], "Steam"));
        Assert.Null(Find(GuideProgram.Steam, [], @"D:\Steam"));
    }
}
