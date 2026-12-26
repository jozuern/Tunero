using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Startup;

namespace Optimizer.App.Tests;

/// <summary>
/// The Startup page's tabs without the window or a scan: which entry lands on which tab, the counts in the headers under
/// the search and filters, and the summary for the open tab. The rows are built from hand-made entries with their
/// signatures set; nothing is read from or changed on this PC.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class StartupViewModelTests : IDisposable
{
    private AppFixture? _app;

    /// <summary>The app's services on the fake PC, built only for the tests that open the page.</summary>
    private AppFixture App => _app ??= new AppFixture();

    public void Dispose() => _app?.Dispose();

    private static readonly SignatureInfo Microsoft = new(SignatureStatus.Signed, "Microsoft Windows", Catalog: true, MicrosoftRoot: true);
    private static readonly SignatureInfo Vendor = new(SignatureStatus.Signed, "Valve Corp.", Catalog: false, MicrosoftRoot: false);
    private static readonly SignatureInfo Unsigned = new(SignatureStatus.Unsigned, null, Catalog: false);

    private static StartupEntry Entry(StartupKind kind, string name, bool? enabled = true, bool startsWithWindows = true) =>
        new(kind, name, $@"C:\Programs\{name}.exe", $@"C:\Programs\{name}.exe", $@"HKCU\Test\{kind}", Hive.User, enabled, $"{kind}:{name}")
        {
            StartsWithWindows = startsWithWindows,
            // What the scanner stores for the switch: the approved key, the task's path, the service or the CLSID.
            Target = kind switch
            {
                StartupKind.RunKey => @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run",
                StartupKind.StartupFolder => $@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder|{name}.lnk",
                StartupKind.LogonTask => $@"\Vendor\{name}",
                StartupKind.ShellExtension => "{00000000-0000-0000-0000-000000000001}",
                _ => name.Replace(" ", "", StringComparison.Ordinal),
            },
        };

    private static StartupRow Row(StartupEntry entry, SignatureInfo signature)
    {
        var row = new StartupRow(entry, Loc.Instance.Language, null!, null!);
        row.SetSignature(signature, runsScriptHost: false, Loc.Instance.Language);
        return row;
    }

    /// <summary>
    /// Apps at sign-in: two Run entries (one of Windows, one not signed and turned off), a Startup folder item and a task
    /// at sign-in. Scheduled tasks: a daily task. Services: one of a vendor, one of Windows. Drivers: one. Advanced: an
    /// Explorer extension and a Winsock provider.
    /// </summary>
    private StartupViewModel Page()
    {
        var vm = new StartupViewModel(App.Host, App.Services, App.Runner);
        vm.ShowRows(
        [
            Row(Entry(StartupKind.RunKey, "OneDrive"), Microsoft),
            Row(Entry(StartupKind.RunKey, "Steam", enabled: false), Unsigned),
            Row(Entry(StartupKind.StartupFolder, "Discord"), Vendor),
            Row(Entry(StartupKind.LogonTask, "Vendor Logon Task"), Vendor),
            Row(Entry(StartupKind.LogonTask, "Daily Updater", startsWithWindows: false), Vendor),
            Row(Entry(StartupKind.Service, "Vendor Service"), Vendor),
            Row(Entry(StartupKind.Service, "Windows Service"), Microsoft),
            Row(Entry(StartupKind.Driver, "Vendor Driver", enabled: null), Vendor),
            Row(Entry(StartupKind.ShellExtension, "Archive Menu"), Vendor),
            Row(Entry(StartupKind.WinsockProvider, "Proxy Layer", enabled: null), Unsigned),
        ]);
        return vm;
    }

    private static int[] Counts(StartupViewModel vm) =>
        [.. vm.Tabs.Select(t => int.Parse(t.Header[(t.Header.LastIndexOf('(') + 1)..^1], System.Globalization.CultureInfo.InvariantCulture))];

    [Fact]
    public void EveryKindLandsOnItsTab()
    {
        StartupTab Tab(StartupKind kind, bool startsWithWindows = true) => StartupViewModel.TabOf(Entry(kind, "x", startsWithWindows: startsWithWindows));

        foreach (var kind in new[] { StartupKind.RunKey, StartupKind.StartupFolder, StartupKind.PolicyRun, StartupKind.RunOnce })
            Assert.Equal(StartupTab.SignIn, Tab(kind));
        Assert.Equal(StartupTab.SignIn, Tab(StartupKind.LogonTask));
        Assert.Equal(StartupTab.Tasks, Tab(StartupKind.LogonTask, startsWithWindows: false));
        Assert.Equal(StartupTab.Services, Tab(StartupKind.Service));
        Assert.Equal(StartupTab.Drivers, Tab(StartupKind.Driver));
        // Every other location Autoruns lists is under Advanced.
        var named = new[] { StartupKind.RunKey, StartupKind.StartupFolder, StartupKind.PolicyRun, StartupKind.RunOnce, StartupKind.LogonTask, StartupKind.Service, StartupKind.Driver };
        foreach (var kind in Enum.GetValues<StartupKind>().Except(named))
            Assert.Equal(StartupTab.Advanced, Tab(kind));
    }

    [Fact]
    public void HeadersCountWhatEachTabShowsUnderTheFilters()
    {
        var vm = Page();
        // Show Windows entries is off: OneDrive and the Windows service are left out.
        Assert.Equal([3, 1, 1, 1, 2], Counts(vm));
        Assert.StartsWith(StartupViewModel.TabName(StartupTab.SignIn), vm.Tabs[0].Header, StringComparison.Ordinal);

        vm.ShowMicrosoft = true;
        Assert.Equal([4, 1, 2, 1, 2], Counts(vm));

        vm.OnlyAttention = true;
        Assert.Equal([1, 0, 0, 0, 1], Counts(vm));

        vm.OnlyAttention = false;
        vm.Search = "vendor";
        Assert.Equal([1, 0, 1, 1, 0], Counts(vm));
    }

    [Fact]
    public void TheOpenTabListsOnlyItsEntries()
    {
        var vm = Page();
        // What starts comes first; Steam is off.
        Assert.Equal(["Discord", "Vendor Logon Task", "Steam"], vm.Rows.Select(r => r.Name));
        Assert.False(vm.ShowServicesHint);

        vm.SelectedTab = (int)StartupTab.Tasks;
        Assert.Equal(["Daily Updater"], vm.Rows.Select(r => r.Name));
        Assert.Equal(1, vm.ServicesHintTab);

        vm.SelectedTab = (int)StartupTab.Services;
        Assert.Equal(["Vendor Service"], vm.Rows.Select(r => r.Name));
        Assert.Equal(0, vm.ServicesHintTab);

        vm.SelectedTab = (int)StartupTab.Drivers;
        Assert.Equal(["Vendor Driver"], vm.Rows.Select(r => r.Name));
        Assert.False(vm.ShowServicesHint);
        Assert.False(vm.IsAdvancedTab);
    }

    [Fact]
    public void TheAdvancedTabFiltersByTheKindsFound()
    {
        var vm = Page();
        vm.SelectedTab = (int)StartupTab.Advanced;
        Assert.True(vm.IsAdvancedTab);
        // All, then only the kinds this PC has.
        Assert.Equal(["", nameof(StartupKind.ShellExtension), nameof(StartupKind.WinsockProvider)], vm.AdvancedKinds.Select(k => k.Key).OrderBy(k => k));
        Assert.Equal("", vm.SelectedAdvancedKind?.Key);
        Assert.Equal(2, vm.Rows.Count);

        vm.SelectedAdvancedKind = vm.AdvancedKinds.Single(k => k.Key == nameof(StartupKind.WinsockProvider));
        Assert.Equal(["Proxy Layer"], vm.Rows.Select(r => r.Name));
        // The header counts the whole tab, not the chosen kind.
        Assert.Equal(2, Counts(vm)[(int)StartupTab.Advanced]);

        // The kind stays chosen when the rows are built again (a reload or a language switch).
        vm.ShowRows([Row(Entry(StartupKind.WinsockProvider, "Proxy Layer", enabled: null), Unsigned), Row(Entry(StartupKind.Codec, "Codec"), Vendor)]);
        Assert.Equal(nameof(StartupKind.WinsockProvider), vm.SelectedAdvancedKind?.Key);
        Assert.Equal(["Proxy Layer"], vm.Rows.Select(r => r.Name));
    }

    [Fact]
    public void TheSummarySpeaksForTheOpenTab()
    {
        var vm = Page();
        // Apps at sign-in: four, Steam turned off and not signed, OneDrive hidden as a Windows entry.
        Assert.Equal(StartupViewModel.Summary(StartupTab.SignIn, 4, 1, 1, 1, checking: false), vm.SummaryText);
        // It leads with what the list shows, the number in the tab's header, and names the total only there.
        Assert.Equal(string.Join(" ",
            Loc.Instance.Format("Startup_Showing", 3, 4),
            Loc.Instance.Format("Startup_OffOne", 4),
            Loc.Instance.Format("Startup_AttentionOne", 1)), vm.SummaryText);
        Assert.Equal(3, Counts(vm)[(int)StartupTab.SignIn]);

        vm.SelectedTab = (int)StartupTab.Drivers;
        Assert.Equal(Loc.Instance.Format("Startup_SummaryCount", Loc.Instance.Format("Startup_CountDriversOne", 1)), vm.SummaryText);
    }

    [Fact]
    public void TheSummaryHasOneAndManyFormsAndWaitsForSignatures()
    {
        string Count(string key, int n) => Loc.Instance.Format(key, n);

        Assert.Equal(Loc.Instance.Format("Startup_SummaryCount", Count("Startup_CountServicesOne", 1)),
            StartupViewModel.Summary(StartupTab.Services, 1, 0, 0, 0, checking: false));
        Assert.Equal(Loc.Instance.Format("Startup_SummaryCountOff", Count("Startup_CountServicesOne", 1)),
            StartupViewModel.Summary(StartupTab.Services, 1, 1, 0, 0, checking: false));
        Assert.Equal(string.Join(" ", Loc.Instance.Format("Startup_SummaryCountSomeOff", Count("Startup_CountTasks", 12), 4), Count("Startup_Attention", 2)),
            StartupViewModel.Summary(StartupTab.Tasks, 12, 4, 2, 0, checking: false));
        Assert.Equal(Loc.Instance.Format("Startup_SummaryCount", Count("Startup_CountAdvanced", 0)),
            StartupViewModel.Summary(StartupTab.Advanced, 0, 0, 0, 0, checking: false));
        // With some hidden, the total is said ("Showing 4 of 51."), followed by how many of all of them are off.
        Assert.Equal(string.Join(" ", Loc.Instance.Format("Startup_Showing", 4, 51), Loc.Instance.Format("Startup_Off", 16, 51), Count("Startup_AttentionOne", 1)),
            StartupViewModel.Summary(StartupTab.SignIn, 51, 16, 1, 47, checking: false));
        Assert.Equal(Loc.Instance.Format("Startup_Showing", 4, 51), StartupViewModel.Summary(StartupTab.SignIn, 51, 0, 0, 47, checking: false));
        // While the signatures are checked, what needs attention and what is hidden are not counted yet.
        Assert.Equal(string.Join(" ", Loc.Instance.Format("Startup_SummaryCount", Count("Startup_CountSignIn", 5)), Loc.Instance["Startup_SummaryChecking"]),
            StartupViewModel.Summary(StartupTab.SignIn, 5, 0, 2, 3, checking: true));
    }

    [Fact]
    public void NothingMatchesOnlyWhenTheTabHasEntries()
    {
        var vm = Page();
        vm.Search = "no such entry";
        Assert.True(vm.NoMatch);

        // A tab without entries says so in its summary, not "nothing matches".
        vm.Search = "";
        vm.ShowRows([Row(Entry(StartupKind.RunKey, "Steam"), Vendor)]);
        vm.SelectedTab = (int)StartupTab.Drivers;
        Assert.Empty(vm.Rows);
        Assert.False(vm.NoMatch);
    }

    /// <summary>A search that the filters leave without a match names what they hide on the open tab, and one click shows it.</summary>
    [Fact]
    public void ASearchNamesTheMatchesTheFiltersHide()
    {
        var vm = Page();
        vm.OnlyAttention = true;
        Assert.Null(vm.HiddenMatches);
        vm.Search = "onedrive";
        Assert.True(vm.NoMatch);
        Assert.Equal(Loc.Instance.Format("List_HiddenMatches", 1), vm.HiddenMatches);
        vm.ShowHiddenMatchesCommand.Execute(null);
        Assert.Equal(["OneDrive"], vm.Rows.Select(r => r.Name));
        Assert.Equal((null, "onedrive", (int)StartupTab.SignIn), (vm.HiddenMatches, vm.Search, vm.SelectedTab));
        // A match on another tab is counted in its header.
        vm.ShowMicrosoft = false;
        vm.Search = "windows service";
        Assert.Null(vm.HiddenMatches);
    }

    [Fact]
    public void ASearchResultOpensTheTabOfItsEntry()
    {
        var vm = Page();
        vm.OnlyAttention = true;
        vm.Reveal("Daily Updater");
        Assert.Equal((int)StartupTab.Tasks, vm.SelectedTab);
        Assert.True(vm.ShowMicrosoft);
        Assert.False(vm.OnlyAttention);
        Assert.Equal(["Daily Updater"], vm.Rows.Select(r => r.Name));
    }

    [Fact]
    public void TheSimpleViewNamesTheKindInPlainWords()
    {
        // The Run key is the usual place: "Registry" said nothing in the simple view.
        Assert.Equal("", Row(Entry(StartupKind.RunKey, "Steam"), Unsigned).SimpleKindText);
        Assert.Equal(Loc.Instance["Startup_PlainTask"], Row(Entry(StartupKind.LogonTask, "Updater"), Vendor).SimpleKindText);
        // A tab of one kind does not repeat it on every card.
        Assert.Equal("", Row(Entry(StartupKind.LogonTask, "Updater", startsWithWindows: false), Vendor).SimpleKindText);
        Assert.Equal("", Row(Entry(StartupKind.Service, "Vendor Service"), Vendor).SimpleKindText);
        var winsock = Row(Entry(StartupKind.WinsockProvider, "Proxy Layer", enabled: null), Vendor);
        Assert.Equal(winsock.KindText, winsock.SimpleKindText);
        Assert.StartsWith(winsock.KindText, winsock.MetaText, StringComparison.Ordinal);
    }

    [Fact]
    public void WindowsEntriesWithoutTheirFileAreWindowsEntries()
    {
        var notFound = new SignatureInfo(SignatureStatus.NotFound, null, Catalog: false);
        StartupRow Missing(StartupKind kind, string? target, Hive hive = Hive.Machine, string? command = null)
        {
            var row = new StartupRow(new StartupEntry(kind, "x", command, null, "HKLM", hive, null, $"{kind}:x") { Target = target }, Loc.Instance.Language, null!, null!);
            row.SetSignature(notFound, runsScriptHost: false, Loc.Instance.Language);
            return row;
        }

        Assert.True(Missing(StartupKind.LogonTask, @"\Microsoft\Windows\LanguageComponentsInstaller\ReconcileLanguageResources").IsPlainMicrosoft);
        Assert.True(Missing(StartupKind.KnownDll, "_wowarmhw").IsPlainMicrosoft);
        Assert.True(Missing(StartupKind.ActiveSetup, "{89820200-ECBD-11cf-8B85-00AA005B4383}", command: "U").IsPlainMicrosoft);
        // Another program's missing file still shows: a task outside Windows' folder, an Active Setup stub with a path.
        Assert.False(Missing(StartupKind.LogonTask, @"\Vendor\Updater").IsPlainMicrosoft);
        Assert.False(Missing(StartupKind.ActiveSetup, "{1}", command: @"C:\Program Files\Vendor\setup.exe /user").IsPlainMicrosoft);
        Assert.False(Missing(StartupKind.ActiveSetup, "{1}", Hive.User, command: "U").IsPlainMicrosoft);
        Assert.False(Missing(StartupKind.RunKey, "x").IsPlainMicrosoft);
        // Windows' own shell service object WebCheck without a COM server, recognized by place and CLSID: under another
        // CLSID, in another place or with a server file the name alone does not make it Windows'.
        const string ssodl = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\ShellServiceObjectDelayLoad";
        const string webCheck = "{E6FB5E20-DE35-11CF-9C87-00AA005127ED}";
        StartupRow AddOn(string clsid, string location, string? dll = null)
        {
            var row = new StartupRow(new StartupEntry(StartupKind.ExplorerAddOn, "Shell service object: WebCheck", dll ?? clsid, dll, location, Hive.Machine, null,
                $"exploreraddon:Shell service object:{clsid}"), Loc.Instance.Language, null!, null!);
            row.SetSignature(notFound, runsScriptHost: false, Loc.Instance.Language);
            return row;
        }
        Assert.True(AddOn(webCheck, ssodl).IsPlainMicrosoft);
        Assert.False(AddOn("{11111111-2222-3333-4444-555555555555}", ssodl).IsPlainMicrosoft);
        Assert.False(AddOn(webCheck, @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SharedTaskScheduler").IsPlainMicrosoft);
        Assert.False(AddOn(webCheck, ssodl, @"C:\Users\x\AppData\Local\Temp\webcheck.dll").IsPlainMicrosoft);
        // A Windows file is Microsoft's whichever of Windows' own signers signed it, the HAL publisher too.
        var hal = new SignatureInfo(SignatureStatus.Signed, "Microsoft Windows Hardware Abstraction Layer Publisher", Catalog: false, MicrosoftRoot: true);
        Assert.True(Row(Entry(StartupKind.Driver, "intelpep", enabled: null), hal).IsPlainMicrosoft);
        var whql = new SignatureInfo(SignatureStatus.Signed, "Microsoft Windows Hardware Compatibility Publisher", Catalog: false, MicrosoftRoot: true);
        Assert.False(Row(Entry(StartupKind.Driver, "vendor", enabled: null), whql).IsPlainMicrosoft);
    }

    [Fact]
    public void AServiceHasTheBoxOfServicesAndTasksInsteadOfASwitch()
    {
        var service = OnPage(Entry(StartupKind.Service, "Vendor Service"), Vendor);
        Assert.False(service.CanToggle);
        Assert.Equal((null, null), (service.ReadOnlyState, service.ReadOnlyNote));
        Assert.Equal([ServiceStart.Automatic, ServiceStart.AutomaticDelayed, ServiceStart.Manual, ServiceStart.Disabled], service.Service!.Options.Select(o => o.Start));
        Assert.Equal(ServiceStart.Automatic, service.Service.Selected?.Start);
        var run = OnPage(Entry(StartupKind.RunKey, "Steam"), Vendor);
        Assert.True(run.CanToggle);
        Assert.Null(run.Service);
        // The scan only knows automatic or not; the page reads the exact start type.
        var delayed = new StartupRow(Entry(StartupKind.Service, "Vendor Service"), Loc.Instance.Language, null!, null!) { ServicePage = NoPage.Instance };
        delayed.SetSignature(Vendor, runsScriptHost: false, Loc.Instance.Language, start: ServiceStart.AutomaticDelayed);
        Assert.Equal(ServiceStart.AutomaticDelayed, delayed.Service!.Selected?.Start);
    }

    /// <summary>A row as the page makes it: a service has the box with the start types.</summary>
    private static StartupRow OnPage(StartupEntry entry, SignatureInfo signature, StartupProgram? program = null)
    {
        var row = new StartupRow(entry, Loc.Instance.Language, null!, null!) { ServicePage = NoPage.Instance };
        row.SetSignature(signature, runsScriptHost: false, Loc.Instance.Language, program: program);
        return row;
    }

    private sealed class NoPage : IServiceStartPage
    {
        public static readonly NoPage Instance = new();
        public Task<bool> ChangeStartAsync(ServiceRowVm row, ServiceStart start) => throw new InvalidOperationException("nothing is changed here");
    }

    [Fact]
    public void ATaskOnAppsAtSignInNamesItsTrigger()
    {
        Assert.Equal(Loc.Instance["Startup_PlainTask"], Row(Entry(StartupKind.LogonTask, "Logon"), Vendor).KindText);
        var boot = Row(Entry(StartupKind.LogonTask, "Boot") with { AtBootOnly = true }, Vendor);
        Assert.Equal(Loc.Instance["Startup_PlainTaskAtBoot"], boot.KindText);
        Assert.Equal(Loc.Instance["Startup_PlainTaskAtBoot"], boot.SimpleKindText);
        // On the tab of the other tasks the kind is the technical name.
        Assert.Equal(Labels.Current.Get(Loc.Instance.Language, "startupKind.LogonTask"), Row(Entry(StartupKind.LogonTask, "Daily", startsWithWindows: false), Vendor).KindText);
    }

    [Fact]
    public void TheHintUnderTheListFitsTheTab()
    {
        var vm = Page();
        vm.SelectedTab = (int)StartupTab.Tasks;
        Assert.Equal(Loc.Instance["Startup_TasksHint"], vm.ServicesHintText);
        vm.SelectedTab = (int)StartupTab.Services;
        Assert.Equal(Loc.Instance["Startup_ServicesHint"], vm.ServicesHintText);
    }

    [Fact]
    public void TheExportNamesEverySignature()
    {
        var unsigned = Row(Entry(StartupKind.RunKey, "Steam"), Unsigned);
        // On the card the tag says it; the export has no tags column, so its signature column does.
        Assert.Equal("", unsigned.SignatureText);
        Assert.Equal(Labels.Current.Get(Loc.Instance.Language, "signature.Unsigned"), unsigned.ExportSignatureText);
        Assert.Equal(Labels.Current.Get(Loc.Instance.Language, "signature.Signed"), Row(Entry(StartupKind.RunKey, "Discord"), Vendor).ExportSignatureText);
    }

    /// <summary>A row without a switch still says whether the entry runs, in the switch's words; an entry without a state says nothing.</summary>
    [Fact]
    public void ARowWithoutASwitchShowsItsState()
    {
        StartupRow WindowsTask(bool enabled) => Row(new StartupEntry(StartupKind.LogonTask, @"Microsoft\Windows\TextServicesFramework\MsCtfMonitor", null, null,
            @"\Microsoft\Windows\TextServicesFramework\MsCtfMonitor", Hive.Machine, enabled, "task:x") { Target = @"\Microsoft\Windows\TextServicesFramework\MsCtfMonitor" }, Microsoft);

        var off = WindowsTask(enabled: false);
        Assert.False(off.CanToggle);
        Assert.Equal((Loc.Instance["Startup_Disabled"], Loc.Instance["Startup_ReadOnly"]), (off.ReadOnlyState, off.ReadOnlyNote));
        // One of the protected tasks: the note's tooltip says why, also in Expert mode.
        Assert.StartsWith("Windows itself needs it", off.ReadOnlyTip, StringComparison.Ordinal);
        off.SetExpertMode(true);
        Assert.False(off.CanToggle);
        Assert.Equal(Loc.Instance["Startup_Enabled"], WindowsTask(enabled: true).ReadOnlyState);
        // A Windows service the catalog keeps read-only: the box with its start type, locked.
        var dhcp = OnPage(Entry(StartupKind.Service, "Dhcp"), Microsoft);
        Assert.Equal((false, null, true, ServiceStart.Automatic), (dhcp.CanToggle, dhcp.ReadOnlyState, dhcp.Service!.IsLocked, dhcp.Service.Selected!.Start));
        var driver = Row(Entry(StartupKind.Driver, "Vendor Driver", enabled: null), Vendor);
        Assert.Equal((null, Loc.Instance["Startup_ReadOnly"]), (driver.ReadOnlyState, driver.ReadOnlyNote));
        Assert.Equal(Loc.Instance["Startup_ReadOnlyTip"], driver.ReadOnlyTip);
        // A row with a switch needs neither.
        var steam = Row(Entry(StartupKind.RunKey, "Steam"), Vendor);
        Assert.Equal((true, null, null), (steam.CanToggle, steam.ReadOnlyState, steam.ReadOnlyNote));
    }

    /// <summary>
    /// Removing a program redirect is an Expert change: without Expert mode the row says so instead of showing a switch
    /// that leads to a refusal, and the switch appears once Expert mode is on. A service of another vendor has its box
    /// without Expert mode, as on Services &amp; tasks.
    /// </summary>
    [Fact]
    public void AnExpertSwitchFollowsExpertMode()
    {
        var entry = ProgramRedirect;
        var row = new StartupRow(entry, Loc.Instance.Language, null!, null!);
        row.SetSignature(Vendor, runsScriptHost: false, Loc.Instance.Language);
        Assert.True(row.NeedsExpertMode);
        Assert.Equal((false, Loc.Instance["Startup_NeedsExpert"], Loc.Instance["Startup_Enabled"]), (row.CanToggle, row.ReadOnlyNote, row.ReadOnlyState));
        // The note's tooltip says how the switch appears, not that Tunero never switches the entry.
        Assert.Equal(Loc.Instance["Startup_NeedsExpertTip"], row.ReadOnlyTip);
        row.SetExpertMode(true);
        Assert.Equal((true, null, null), (row.CanToggle, row.ReadOnlyNote, row.ReadOnlyState));
        row.SetExpertMode(false);
        Assert.False(row.CanToggle);
        Assert.True(new StartupRow(entry, Loc.Instance.Language, null!, null!, expertMode: true).CanToggle);

        var service = OnPage(Entry(StartupKind.Service, "Vendor Service"), Vendor);
        Assert.False(service.NeedsExpertMode);
        Assert.False(service.Service!.IsLocked);
    }

    /// <summary>A program redirect (IFEO Debugger value): removing it is an Expert change.</summary>
    private static readonly StartupEntry ProgramRedirect = new(StartupKind.ImageHijack, "taskmgr.exe", @"C:\Tools\procexp64.exe", @"C:\Tools\procexp64.exe",
        @"HKLM\IFEO\taskmgr.exe", Hive.Machine, true, "ifeo:taskmgr.exe")
    {
        Target = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\taskmgr.exe",
        Suspicious = true,
    };

    /// <summary>Expert mode turned on or off in Settings while the page is loaded: its Expert switches follow without a new scan.</summary>
    [Fact]
    public void ThePageFollowsExpertModeInSettings()
    {
        var host = App.Host;
        var vm = new StartupViewModel(host, App.Services, App.Runner);
        vm.ShowRows([Row(ProgramRedirect, Vendor), Row(Entry(StartupKind.RunKey, "Steam"), Vendor)]);
        vm.SelectedTab = (int)StartupTab.Advanced;
        var redirect = Assert.Single(vm.Rows);
        Assert.False(redirect.CanToggle);

        host.ExpertMode = true;
        Assert.Equal((true, null), (redirect.CanToggle, redirect.ReadOnlyNote));
        host.ExpertMode = false;
        Assert.Equal((false, Loc.Instance["Startup_NeedsExpert"]), (redirect.CanToggle, redirect.ReadOnlyNote));

        // Rows built again (a reload or a language switch) follow as well, through the one subscription.
        var again = Row(ProgramRedirect, Vendor);
        vm.ShowRows([again]);
        host.ExpertMode = true;
        Assert.True(again.CanToggle);
    }

    /// <summary>
    /// Tunero's own task is named in words and points to Settings, where it is turned on and off; the search, the export
    /// and the snapshot keep its real name.
    /// </summary>
    [Fact]
    public void TuneroOwnTaskIsNamedAndLinksToSettings()
    {
        var path = Optimizer.Core.Tweaks.ReapplyTask.TaskPath("S-1-5-21-1-2-3-1001");
        var row = Row(new StartupEntry(StartupKind.LogonTask, path.TrimStart('\\'), "\"C:\\Program Files\\Tunero\\Tunero.exe\" --reapply", @"C:\Program Files\Tunero\Tunero.exe",
            path, Hive.Machine, true, $"task:{path}") { Target = path }, Vendor);
        Assert.True(row.IsOwnTask);
        Assert.Equal(Loc.Instance["Startup_OwnTaskName"], row.DisplayName);
        Assert.Equal(path.TrimStart('\\'), row.Name);
        Assert.Equal(row.DisplayName, row.ToString());
        Assert.False(row.CanToggle);
        Assert.Null(row.ReadOnlyNote); // the link to Settings takes its place
        Assert.Equal(Loc.Instance["Startup_Enabled"], row.ReadOnlyState);
        Assert.False(Row(Entry(StartupKind.LogonTask, "Vendor Task"), Vendor).IsOwnTask);
        // Only the prefix and a SID: a task that merely starts the same way keeps its own name.
        foreach (var lookalike in new[] { @"\Tunero\Apply changes again Updater", path + " copy", path + @"\x" })
        {
            var other = Row(new StartupEntry(StartupKind.LogonTask, lookalike.TrimStart('\\'), @"C:\Users\Anna\x.exe", @"C:\Users\Anna\x.exe",
                lookalike, Hive.Machine, true, $"task:{lookalike}") { Target = lookalike }, Vendor);
            Assert.False(other.IsOwnTask, lookalike);
            Assert.Equal(lookalike.TrimStart('\\'), other.DisplayName);
        }

        var vm = new StartupViewModel(App.Host, App.Services, App.Runner);
        vm.ShowRows([row]);
        vm.Search = "Apply changes again S-1-5-21";
        Assert.Single(vm.Rows);
        vm.Search = Loc.Instance["Startup_OwnTaskName"];
        Assert.Single(vm.Rows);
    }

    /// <summary>The tabs whose entries are listed only say why under the card: Advanced what its places are, Drivers why they have no switch.</summary>
    [Fact]
    public void ListedOnlyTabsExplainThemselves()
    {
        var vm = Page();
        Assert.Null(vm.TabHintText);
        vm.SelectedTab = (int)StartupTab.Drivers;
        Assert.Equal(Loc.Instance["Startup_DriversHint"], vm.TabHintText);
        vm.SelectedTab = (int)StartupTab.Advanced;
        Assert.Equal(Loc.Instance["Startup_AdvancedHint"], vm.TabHintText);
        vm.SelectedTab = (int)StartupTab.Services;
        Assert.Null(vm.TabHintText);
    }

    /// <summary>
    /// The simple view's line of a service: its state and publisher, without the internal service name. The state then
    /// starts the line and takes a capital letter.
    /// </summary>
    [Fact]
    public void AServiceLineLeavesItsInternalNameToTheTechnicalView()
    {
        var service = new Optimizer.Core.Services.ServiceRow("TuneroTestVendorUpdater", "Vendor Updater", "Keeps Vendor apps up to date.", ServiceStart.Automatic,
            true, null, @"C:\Program Files\Vendor\updater.exe", null) { Signature = Vendor };
        var row = new ServiceRowVm(service, Loc.Instance.Language, null!);
        var running = Loc.Instance["Svc_Running"];
        Assert.Equal($"{char.ToUpper(running[0], System.Globalization.CultureInfo.CurrentCulture)}{running[1..]}, Valve Corp.", row.SimpleMetaText);
        Assert.True(char.IsUpper(row.SimpleMetaText[0]));
        Assert.Equal($"TuneroTestVendorUpdater, {Loc.Instance["Svc_Running"]}, Valve Corp.", row.MetaText);
    }

    [Theory]
    [InlineData("Bluetooth Support Service: for Bluetooth controllers.", "Bluetooth Support Service", "For Bluetooth controllers.")]
    [InlineData("bluetooth support service: for Bluetooth controllers.", "Bluetooth Support Service", "For Bluetooth controllers.")]
    // Hyphens, spaces and case may differ between the catalog and Windows; other words still count as another name.
    [InlineData("Xbox Live-Authentifizierungs-Manager: für Anmeldungen bei Xbox Live.", "Xbox Live Authentifizierungs-Manager", "Für Anmeldungen bei Xbox Live.")]
    [InlineData("Xbox Live Auth Manager: for Xbox Live sign-ins.", "Xbox Live Auth-Manager", "For Xbox Live sign-ins.")]
    [InlineData("Netzwerkservice: für das Netzwerk.", "Netzwerkdienst", "Netzwerkservice: für das Netzwerk.")]
    [InlineData("Xbox: Live Manager: x.", "Xbox Live Manager", "Xbox: Live Manager: x.")]
    [InlineData("Print Spooler: needed for printing.", "Druckwarteschlange", "Print Spooler: needed for printing.")]
    [InlineData("Bluetooth Support Service", "Bluetooth Support Service", "Bluetooth Support Service")]
    [InlineData(null, "x", null)]
    public void AServiceNoteDoesNotRepeatTheTitle(string? note, string displayName, string? expected) =>
        Assert.Equal(expected, ServiceRowVm.WithoutName(note, displayName));

    /// <summary>
    /// A task's title on the card leaves out the account's SID and the install id at the end of its path; a SID inside the
    /// name, or one followed by more words, stays. The number of a second action stays too.
    /// </summary>
    [Theory]
    [InlineData(@"Mozilla\Firefox Background Update S-1-5-21-2505255757-907330762-3875128203-1000 308046B0AF4A39CB", @"Mozilla\Firefox Background Update")]
    [InlineData(@"Mozilla\Firefox Default Browser Agent 308046B0AF4A39CB", @"Mozilla\Firefox Default Browser Agent")]
    [InlineData("Mozilla-Firefox-308046B0AF4A39CB", "Mozilla-Firefox")]
    [InlineData("308046B0AF4A39CB", "308046B0AF4A39CB")]
    [InlineData(@"OneDrive Reporting Task-S-1-5-21-1-2-3-1001", @"OneDrive Reporting Task-S-1-5-21-1-2-3-1001")]
    [InlineData(@"Vendor\Updater S-1-5-21-1-2-3-1001 (2)", @"Vendor\Updater (2)")]
    [InlineData(@"Vendor\Updater S-1-5-21-1-2-3-1001 copy", @"Vendor\Updater S-1-5-21-1-2-3-1001 copy")]
    [InlineData(@"S-1-5-21-1-2-3-1001", @"S-1-5-21-1-2-3-1001")]
    [InlineData(@"SoftLanding\S-1-5-21-412322921-336073312-1785614208-1000\ActionCenterDeferralTask-{1946c885-144d-45e6-920f-174475f02f22}", @"SoftLanding\ActionCenterDeferralTask")]
    [InlineData(@"NvDriverUpdateCheckDaily_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8} (2)", "NvDriverUpdateCheckDaily (2)")]
    [InlineData(@"Vendor\S-1-5-21-1-2-3-1001", @"Vendor\S-1-5-21-1-2-3-1001")]
    [InlineData(@"Vendor\{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}", @"Vendor\{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}")]
    [InlineData(@"TrafficMonitor\Autorun for Joshua", @"TrafficMonitor\Autorun for Joshua")]
    public void ATaskTitleLeavesOutTheAccountAndInstallId(string name, string expected)
    {
        Assert.Equal(expected, StartupRow.TaskTitle(name));
        var row = Row(new StartupEntry(StartupKind.LogonTask, name, @"C:\Programs\x.exe", @"C:\Programs\x.exe", @"\" + name, Hive.Machine, true, $"task:{name}") { Target = @"\" + name }, Vendor);
        Assert.Equal((expected, name), (row.DisplayName, row.Name));
        // With Technical details the whole path, but no second line that only repeats the title.
        Assert.Equal(expected == name ? null : row.Location, row.LocationShown);
    }

    /// <summary>
    /// A Run value or Startup folder entry takes the program's own name from its file only where it is the entry's name
    /// written another way: a file cannot give itself another program's name, a shared launcher does not rename the entry
    /// and a part of the name does not shorten it.
    /// </summary>
    [Theory]
    [InlineData("electron.app.Twinkle Tray", "Twinkle Tray", "Twinkle Tray")]
    [InlineData("SimplySignDesktop", "SimplySign Desktop", "SimplySign Desktop")]
    [InlineData("electron.app.Tracker.gg", "Tracker.gg", "Tracker.gg")]
    [InlineData("Discord", "Update", null)]
    [InlineData("Logitech Download Assistant", "Download", null)]
    [InlineData("com.squirrel.Teams.Teams", "Microsoft Teams", null)]
    [InlineData("Updater", "Windows Security", null)]
    [InlineData("Steam", "Steam", null)]
    [InlineData("Steam", "  ", null)]
    [InlineData("Steam", null, null)]
    public void AnAppTakesItsOwnNameOnlyWhereTheEntryHoldsIt(string name, string? description, string? expected)
    {
        Assert.Equal(expected, StartupRow.FriendlierName(name, description));
        var row = new StartupRow(Entry(StartupKind.RunKey, name), Loc.Instance.Language, null!, null!);
        row.SetSignature(Vendor, runsScriptHost: false, Loc.Instance.Language, description);
        Assert.Equal((expected ?? name, name), (row.DisplayName, row.Name));
        // With Technical details the registry key, and the value's own name where the title is another one.
        Assert.Equal(expected is null ? row.Location : row.Location + "\\" + name, row.LocationShown);
        // A Startup folder entry names its file.
        var folder = new StartupRow(Entry(StartupKind.StartupFolder, name), Loc.Instance.Language, null!, null!);
        folder.SetSignature(Vendor, runsScriptHost: false, Loc.Instance.Language, description);
        Assert.Equal(expected is null ? folder.Location : System.IO.Path.Combine(folder.Location, name + ".lnk"), folder.LocationShown);
    }

    /// <summary>A browser's entry carries its install id: the title leaves it out, and two installs of one browser keep it to be told apart.</summary>
    [Fact]
    public void AnEntrysTitleLeavesOutTheInstallId()
    {
        const string One = "Mozilla-Firefox-308046B0AF4A39CB", Other = "Mozilla-Firefox-6F193CCC56814779";
        var row = Row(Entry(StartupKind.RunKey, One), Vendor);
        Assert.Equal(("Mozilla-Firefox", One), (row.DisplayName, row.Name));
        Assert.Equal(row.Location + "\\" + One, row.LocationShown);

        Assert.Equal([One, Other], StartupRow.SameTitles([One, Other, "Discord"]).Order());
    }

    /// <summary>The list is in the order of the titles it shows: "Twinkle Tray" stands under T, not under its value's name "electron.app".</summary>
    [Fact]
    public void TheListIsSortedByTheShownName()
    {
        var twinkle = new StartupRow(Entry(StartupKind.RunKey, "electron.app.Twinkle Tray"), Loc.Instance.Language, null!, null!);
        twinkle.SetSignature(Vendor, runsScriptHost: false, Loc.Instance.Language, "Twinkle Tray");
        var vm = new StartupViewModel(App.Host, App.Services, App.Runner);
        vm.ShowRows([Row(Entry(StartupKind.RunKey, "Epic"), Vendor), twinkle, Row(Entry(StartupKind.RunKey, "Discord"), Vendor)]);
        Assert.Equal(["Discord", "Epic", "Twinkle Tray"], vm.Rows.Select(r => r.DisplayName));
    }

    private static StartupProgram Known(StartupAdvice advice, bool signed = true) => new()
    {
        Id = "x", Name = "Steam", Publisher = signed ? "^Valve Corp\\.$" : null, File = "^steam\\.exe$", Advice = advice,
        WhatEn = "Opens the Steam window.", WhatDe = "Öffnet das Steam-Fenster.", OffEn = "Nothing is missing.", OffDe = "Es fehlt nichts.",
    };

    /// <summary>A known program says what it does and what is missing while it is off; the advice has words and a tooltip.</summary>
    [Fact]
    public void AKnownProgramSaysWhatItDoesAndWhetherItCanGo()
    {
        var row = OnPage(Entry(StartupKind.RunKey, "Steam"), Vendor, Known(StartupAdvice.CanBeOff));
        Assert.Equal("Opens the Steam window. " + Loc.Instance.Format("Startup_WhenOff", "Nothing is missing."), row.AboutText);
        Assert.Equal(StartupAdvice.CanBeOff, row.Advice!.Level);
        Assert.NotEqual(row.Advice.Text, row.Advice.Tip);
        Assert.False(row.IsUnknown);
        // RunOnce runs one last step of an installation: what is missing without the program says nothing about it.
        var once = OnPage(Entry(StartupKind.RunOnce, "Steam"), Vendor, Known(StartupAdvice.CanBeOff));
        Assert.Equal(("Opens the Steam window.", null), (once.AboutText, once.Advice));
    }

    /// <summary>A file without a signature can carry any name: the text says so, and no advice stands beside the warning.</summary>
    [Fact]
    public void AnUnsignedKnownProgramHasNoAdvice()
    {
        var row = OnPage(Entry(StartupKind.RunKey, "Steam"), Unsigned, Known(StartupAdvice.CanBeOff, signed: false));
        Assert.StartsWith(Loc.Instance.Format("Startup_IfReally", "Steam", "Opens the Steam window."), row.AboutText, StringComparison.Ordinal);
        Assert.Null(row.Advice);
        Assert.False(row.IsUnknown);
    }

    /// <summary>Unknown programs offer a web search with the file's name and the publisher; Windows' own entries and other places do not.</summary>
    [Fact]
    public void AnUnknownProgramOffersAWebSearch()
    {
        var row = OnPage(Entry(StartupKind.RunKey, "Tool"), Vendor);
        Assert.Equal((true, null), (row.IsUnknown, row.AboutText));
        Assert.Equal("Tool.exe Valve Corp.", row.SearchWords);
        Assert.Contains(row.SearchWords, row.SearchTip, StringComparison.Ordinal);
        Assert.Equal("Tool.exe", OnPage(Entry(StartupKind.RunKey, "Tool"), Unsigned).SearchWords);
        // Not the whole command or folder: they can hold the user's name.
        Assert.DoesNotContain("Programs", row.SearchWords, StringComparison.Ordinal);
        Assert.Equal("https://duckduckgo.com/?q=Tool.exe%20A%26B", StartupEntryActions.SearchAddress("Tool.exe A&B"));

        Assert.False(OnPage(Entry(StartupKind.RunKey, "OneDrive"), Microsoft).IsUnknown);
        Assert.False(OnPage(Entry(StartupKind.Service, "Vendor Service"), Vendor).IsUnknown);
        Assert.False(OnPage(Entry(StartupKind.ShellExtension, "Archive Menu"), Vendor).IsUnknown);
    }

    /// <summary>First what needs attention, then what can be off, your choice, unknown, and last what is better left on.</summary>
    [Fact]
    public void TheListStartsWithWhatCanGo()
    {
        var vm = new StartupViewModel(App.Host, App.Services, App.Runner);
        vm.ShowRows([
            OnPage(Entry(StartupKind.RunKey, "A better on"), Vendor, Known(StartupAdvice.BetterOn)),
            OnPage(Entry(StartupKind.RunKey, "B unknown"), Vendor),
            OnPage(Entry(StartupKind.RunKey, "C choice"), Vendor, Known(StartupAdvice.YourChoice)),
            OnPage(Entry(StartupKind.RunKey, "D can go"), Vendor, Known(StartupAdvice.CanBeOff)),
            OnPage(Entry(StartupKind.RunKey, "E unsigned"), Unsigned),
        ]);
        Assert.Equal(["E unsigned", "D can go", "C choice", "B unknown", "A better on"], vm.Rows.Select(r => r.Name));
        // The search finds what a program does as well.
        vm.Search = "steam window";
        Assert.Equal(["D can go", "C choice", "A better on"], vm.Rows.Select(r => r.Name));
    }

    /// <summary>
    /// The start type chosen in the box of a service: confirmed and saved like on Services &amp; tasks, under the same
    /// change, so either page takes the other's back. The service stays on the tab once it no longer starts with Windows.
    /// </summary>
    [Fact]
    public void TheBoxOfAServiceMakesTheChangeOfServicesAndTasks() => SingleThread.Run(async () =>
    {
        const string name = "TuneroTestVendorUpdater";
        App.Pc.Services.Start[name] = ServiceStart.Automatic;
        RegistryValue.Write(App.Pc.Registry, Hive.Machine, $@"SYSTEM\CurrentControlSet\Services\{name}", "ImagePath", "expandString", @"C:\Program Files\Vendor\updater.exe");
        RegistryValue.Write(App.Pc.Registry, Hive.Machine, $@"SYSTEM\CurrentControlSet\Services\{name}", "Start", "dword", "2");
        RegistryValue.Write(App.Pc.Registry, Hive.Machine, $@"SYSTEM\CurrentControlSet\Services\{name}", "Type", "dword", "16");
        var vm = new StartupViewModel(App.Host, App.Services, App.Runner)
        {
            VerifySignature = _ => Vendor,
            ReadBootTimes = () => BootTimes.NotReadable,
            ReadEntries = scanner => scanner.AnyService(name) is { } entry ? [entry] : [],
        };
        vm.SelectedTab = (int)StartupTab.Services;
        await vm.EnsureLoadedAsync();
        await SingleThread.Until(() => vm.Rows.Any(r => r.Service is not null), "the service's box");

        Assert.True(await vm.ChangeStartAsync(vm.Rows.Single().Service!, ServiceStart.Manual));
        Assert.Equal(ServiceStart.Manual, App.Pc.Services.Start[name]);
        Assert.Equal("Automatic", App.Services.Store.Get(Optimizer.Core.Services.ServiceManager.ChangeId(name))!.Entries.Single().Original.Data);
    });

    /// <summary>
    /// Every tag says what it means in its tooltip, and the line under the summary explains what needs attention means,
    /// only while the open tab has such entries and the signatures are read.
    /// </summary>
    [Fact]
    public void TheAttentionTagsSayWhatTheyMean()
    {
        var row = new StartupRow(Entry(StartupKind.RunKey, "Tool") with { Suspicious = true }, Loc.Instance.Language, null!, null!);
        row.SetSignature(Unsigned, runsScriptHost: true, Loc.Instance.Language);
        Assert.Equal(
            [("Startup_TagUnsigned", "Startup_TagUnsignedTip"), ("Startup_TagScript", "Startup_TagScriptTip"), ("Startup_TagUnusual", "Startup_TagUnusualTip")],
            row.AttentionTags.Select(t => (Key(t.Text), Key(t.Tip))));
        Assert.All(row.AttentionTags, t => Assert.NotEqual(t.Text, t.Tip));
        Assert.Equal(Loc.Instance["Startup_TagBadSignatureTip"], AttentionTag.Of("Startup_TagBadSignature").Tip);

        var vm = Page();
        Assert.True(vm.ShowAttentionHelp); // Steam is not signed
        vm.SelectedTab = (int)StartupTab.Services;
        Assert.False(vm.ShowAttentionHelp);

        static string Key(string text) => new[] { "Startup_TagUnsigned", "Startup_TagUnsignedTip", "Startup_TagScript", "Startup_TagScriptTip", "Startup_TagUnusual", "Startup_TagUnusualTip" }
            .Single(k => Loc.Instance[k] == text);
    }

    /// <summary>A task's trigger in words: at sign-in, at startup only, or on a schedule or event.</summary>
    [Fact]
    public void ATaskNamesItsTrigger()
    {
        StartupRow Task(bool startsWithWindows, bool atBootOnly) =>
            Row(Entry(StartupKind.LogonTask, "T", startsWithWindows: startsWithWindows) with { AtBootOnly = atBootOnly }, Vendor);
        Assert.Equal(Loc.Instance["Task_AtLogon"], Task(true, false).TriggerText);
        Assert.Equal(Loc.Instance["Task_AtBoot"], Task(true, true).TriggerText);
        Assert.Equal(Loc.Instance["Task_Other"], Task(false, false).TriggerText);
        Assert.Equal($"{Loc.Instance["Task_Other"]}, Valve Corp., {Labels.Current.Get(Loc.Instance.Language, "signatureLine.Signed")}", Task(false, false).TriggerMetaText);
        Assert.Equal("", Row(Entry(StartupKind.RunKey, "R"), Vendor).TriggerText);
    }

    /// <summary>
    /// A VirusTotal check takes 15 seconds a file: its results stay when the list is built again (a deleted entry, Refresh,
    /// another language), also while it runs, until the file changes. A result that says nothing about the file is not kept.
    /// </summary>
    [Fact]
    public async Task VirusTotalResultsSurviveANewList()
    {
        var folder = Optimizer.Core.Tests.TestFolders.Create("virustotal");
        try
        {
            string File(string name)
            {
                var path = System.IO.Path.Combine(folder, name);
                System.IO.File.WriteAllText(path, name);
                return path;
            }
            var files = new[] { File("a.exe"), File("b.exe"), File("c.exe") };
            StartupViewModel vm = null!;
            var looked = 0;
            vm = new StartupViewModel(App.Host, App.Services, App.Runner)
            {
                ReadEntries = _ => files.Select(f => Entry(StartupKind.RunKey, System.IO.Path.GetFileName(f)) with { ImagePath = f }),
                LookUpFile = async (path, _) =>
                {
                    // The list is built again while the check runs.
                    if (++looked == 2) await vm.ReloadAsync();
                    return new VirusTotalResult("00", path.EndsWith("c.exe", StringComparison.Ordinal) ? VirusTotalVerdict.RateLimited : VirusTotalVerdict.Malicious, 3, 0, 70);
                },
            };
            App.Host.VirusTotalKey = "key";
            await vm.EnsureLoadedAsync();
            await vm.CheckVirusTotalCommand.ExecuteAsync(null);
            string? Result(string name) => vm.Rows.Single(r => r.Name == name).VirusTotalText;
            var malicious = Labels.Current.Get(Loc.Instance.Language, "vt.Malicious") + " (3/70)";
            Assert.Equal((malicious, malicious), (Result("a.exe"), Result("b.exe")));
            Assert.Equal(Labels.Current.Get(Loc.Instance.Language, "vt.RateLimited"), Result("c.exe"));
            Assert.Equal(Loc.Instance["Vt_Done"], vm.VirusTotalStatus);

            // An update replaced b.exe: the result was about the old file.
            System.IO.File.WriteAllText(files[1], "a newer version");
            await vm.ReloadAsync();
            Assert.Equal((malicious, (string?)null, (string?)null), (Result("a.exe"), Result("b.exe"), Result("c.exe")));
            Assert.NotNull(vm.Rows.Single(r => r.Name == "a.exe").VirusTotalUrl);
        }
        finally
        {
            Optimizer.Core.Tests.TestFolders.Delete(folder);
        }
    }

    /// <summary>A rejected key ends the check, and the status says so: "finished" read as if the files had been looked up.</summary>
    [Fact]
    public async Task ARejectedVirusTotalKeyIsNotAFinishedCheck()
    {
        var folder = Optimizer.Core.Tests.TestFolders.Create("virustotal");
        try
        {
            var file = System.IO.Path.Combine(folder, "a.exe");
            System.IO.File.WriteAllText(file, "x");
            var vm = new StartupViewModel(App.Host, App.Services, App.Runner)
            {
                ReadEntries = _ => [Entry(StartupKind.RunKey, "a") with { ImagePath = file }],
                LookUpFile = (_, _) => Task.FromResult<VirusTotalResult?>(new VirusTotalResult("00", VirusTotalVerdict.InvalidKey, 0, 0, 0)),
            };
            App.Host.VirusTotalKey = "key";
            await vm.EnsureLoadedAsync();
            await vm.CheckVirusTotalCommand.ExecuteAsync(null);
            Assert.Equal(Loc.Instance["Vt_InvalidKey"], vm.VirusTotalStatus);
            Assert.NotEqual("Vt_InvalidKey", vm.VirusTotalStatus);
            Assert.False(vm.IsCheckingVirusTotal);
        }
        finally
        {
            Optimizer.Core.Tests.TestFolders.Delete(folder);
        }
    }

    /// <summary>
    /// The line under a name reads as one sentence: Tunero's own words take a capital letter only where they start it, and
    /// a publisher's name is never changed.
    /// </summary>
    [Fact]
    public void TheLineUnderANameReadsAsOneLine()
    {
        var before = Loc.Instance.Language;
        Loc.Instance.SetLanguage("en");
        try
        {
            StartupRow Of(StartupKind kind, SignatureInfo signature) => Row(Entry(kind, "x"), signature);
            Assert.Equal("Valve Corp., signed", Of(StartupKind.RunKey, Vendor).SimpleMetaText);
            Assert.Equal("Registry Run key, publisher unknown", Of(StartupKind.RunKey, Unsigned).MetaText);
            Assert.Equal("Publisher unknown", Of(StartupKind.RunKey, Unsigned).SimpleMetaText);
            Assert.Equal("voidtools, signed", Of(StartupKind.RunKey, Vendor with { Publisher = "voidtools" }).SimpleMetaText);
            Assert.Equal("Publisher unknown, file not found", Of(StartupKind.Service, new SignatureInfo(SignatureStatus.NotFound, null, Catalog: false)).SimpleMetaText);
            // The export has a column for each: words of their own there.
            Assert.Equal(("Publisher unknown", "Not signed"), (Of(StartupKind.RunKey, Unsigned).PublisherText, Of(StartupKind.RunKey, Unsigned).ExportSignatureText));
        }
        finally
        {
            Loc.Instance.SetLanguage(before);
        }
    }

    /// <summary>
    /// Microsoft signs the drivers other vendors send in: the row says that instead of naming Microsoft's certificate as the
    /// publisher. The export keeps the name, and the search finds it.
    /// </summary>
    [Fact]
    public void MicrosoftsDriverSigningIsNotThePublisher()
    {
        const string certificate = "Microsoft Windows Hardware Compatibility Publisher";
        var row = Row(Entry(StartupKind.Driver, "HWiNFO", enabled: null), new SignatureInfo(SignatureStatus.Signed, certificate, Catalog: false, MicrosoftRoot: true));
        Assert.DoesNotContain(certificate, row.MetaText, StringComparison.Ordinal);
        Assert.Contains(Loc.Instance["Startup_HardwareVendorLine"], row.MetaText, StringComparison.Ordinal);
        Assert.Equal(certificate, row.PublisherText);
        var vm = new StartupViewModel(App.Host, App.Services, App.Runner) { SelectedTab = (int)StartupTab.Drivers };
        vm.ShowRows([row]);
        vm.Search = "Hardware Compatibility";
        Assert.Single(vm.Rows);

        var service = new ServiceRowVm(new Optimizer.Core.Services.ServiceRow("amd3dvcache", "AMD 3D V-Cache", null, ServiceStart.Automatic, true, null, null, null)
            { Signature = new SignatureInfo(SignatureStatus.Signed, certificate, Catalog: false, MicrosoftRoot: true) }, Loc.Instance.Language, null!);
        Assert.EndsWith(Loc.Instance["Startup_HardwareVendorLine"], service.MetaText, StringComparison.Ordinal);
    }

    /// <summary>A task whose program Tunero cannot tell (a COM handler registered in a way it does not know) says so: no file is missing.</summary>
    [Fact]
    public void ATaskWithoutAKnownProgramSaysSo()
    {
        var row = Row(Entry(StartupKind.LogonTask, "Handler", startsWithWindows: false) with { Command = null, ImagePath = null }, new SignatureInfo(SignatureStatus.NotFound, null, Catalog: false));
        Assert.Equal($"{Loc.Instance["Task_Other"]}, {Loc.Instance["Startup_UnknownProgramLine"]}", row.TriggerMetaText);
        Assert.False(row.IsPlainMicrosoft);
    }

    /// <summary>Two tasks whose shortened titles are the same keep their whole names, on both pages that list them.</summary>
    [Fact]
    public async Task TasksWithTheSameShortTitleKeepTheirNames()
    {
        const string a = @"SoftLanding\S-1-5-21-1-2-3-1000\Task-{1946c885-144d-45e6-920f-174475f02f22}", b = @"SoftLanding\S-1-5-21-1-2-3-1001\Task-{1946c885-144d-45e6-920f-174475f02f22}";
        const string c = "NvDriverUpdateCheckDaily_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}";
        foreach (var name in new[] { a, b, c })
            App.Pc.Tasks.Listed.Add(new Optimizer.Core.Actions.ScheduledTaskInfo(@"\" + name, true, null, @"C:\Nowhere\x.exe", null, false, false, null));
        var startup = new StartupViewModel(App.Host, App.Services, App.Runner) { ReadEntries = s => s.ScheduledTasks(), SelectedTab = (int)StartupTab.Tasks };
        await startup.EnsureLoadedAsync();
        Assert.Equal([c[..c.IndexOf('_', StringComparison.Ordinal)], a, b], startup.Rows.Select(r => r.DisplayName));

        var services = new ServicesViewModel(App.Host, App.Services, App.Runner) { ReadServices = () => [], VerifySignature = _ => Vendor };
        await services.EnsureLoadedAsync();
        Assert.Equal([c[..c.IndexOf('_', StringComparison.Ordinal)], a, b], services.Tasks.Select(r => r.DisplayName));
    }

    /// <summary>A codec registered for 64-bit and for 32-bit programs is two rows: their names, and so their buttons, tell them apart.</summary>
    [Fact]
    public async Task TwoCodecsOfTheSameNameSayWhichIsWhich()
    {
        foreach (var node in new[] { "", @"WOW6432Node\" })
            RegistryValue.Write(App.Pc.Registry, Hive.Machine, $@"SOFTWARE\{node}Microsoft\Windows NT\CurrentVersion\Drivers32", "VIDC.RTV1", "string", "rtvcvfw.dll");
        RegistryValue.Write(App.Pc.Registry, Hive.Machine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Drivers32", "VIDC.ONE", "string", "one.dll");
        var vm = new StartupViewModel(App.Host, App.Services, App.Runner) { ReadEntries = s => s.Codecs(), SelectedTab = (int)StartupTab.Advanced, ShowMicrosoft = true };
        await vm.EnsureLoadedAsync();
        Assert.Equal(["VIDC.ONE", Loc.Instance.Format("Startup_Name32", "VIDC.RTV1"), Loc.Instance.Format("Startup_Name64", "VIDC.RTV1")], vm.Rows.Select(r => r.DisplayName).Order(StringComparer.Ordinal));
        Assert.Equal(3, vm.Rows.Select(r => r.MoreOptionsLabel).Distinct().Count());
        Assert.Equal(["VIDC.ONE", "VIDC.RTV1", "VIDC.RTV1"], vm.Rows.Select(r => r.Name).Order(StringComparer.Ordinal));
    }
}
