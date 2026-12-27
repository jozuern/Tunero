using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Startup;
using static Optimizer.App.Tests.StartTestRows;

namespace Optimizer.App.Tests;

/// <summary>
/// The Startup page without the window or a scan: which entry lands in which table, what a row says about its entry, and the
/// list of the simple view. The rows are built from hand-made entries with their signatures set; nothing is read from or
/// changed on this PC. What every table does with its rows is in <see cref="StartTableTests"/>.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class StartupViewModelTests : IDisposable
{
    private AppFixture? _app;

    /// <summary>The app's services on the fake PC, built only for the tests that open the page.</summary>
    private AppFixture App => _app ??= new AppFixture();

    public void Dispose() => _app?.Dispose();

    /// <summary>
    /// Programs: two Run entries (one of Windows, one not signed and turned off), a Startup folder item and a task at sign-in.
    /// Drivers: one. Other places: an Explorer extension and a Winsock provider. The daily task and the services are listed on
    /// the page Services; here they only count for the snapshot and the export.
    /// </summary>
    private StartupViewModel Page()
    {
        var vm = new StartupViewModel(App.Host, App.Services, App.Runner);
        vm.ShowRows(
        [
            Row(Entry(StartupKind.RunKey, "SecurityHealth") with { ImagePath = @"C:\Windows\System32\SecurityHealthSystray.exe" }, OfWindows),
            Row(Entry(StartupKind.RunKey, "Steam", enabled: false), Unsigned),
            Row(Entry(StartupKind.StartupFolder, "Discord"), Vendor),
            Row(Entry(StartupKind.LogonTask, "Vendor Logon Task"), Vendor),
            Row(Entry(StartupKind.LogonTask, "Daily Updater", startsWithWindows: false), Vendor),
            Row(Entry(StartupKind.Service, "Vendor Service"), Vendor),
            Row(Entry(StartupKind.Driver, "Vendor Driver", enabled: null), Vendor),
            Row(Entry(StartupKind.ShellExtension, "Archive Menu"), Vendor),
            Row(Entry(StartupKind.WinsockProvider, "Proxy Layer", enabled: null), Unsigned),
        ]);
        return vm;
    }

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
    public void EachTableListsItsEntries()
    {
        var vm = Page();
        // What belongs to Windows itself stands in a group of its own, closed at first.
        Assert.Equal([$"[{Loc.Instance["Start_GroupPrograms"]}]", "Discord", "Steam", "Vendor Logon Task", $"[{Loc.Instance["Start_GroupWindows"]}]"], vm.Programs.Listed());
        Assert.Equal(["Vendor Driver"], vm.Drivers.Listed());
        Assert.Equal(["Archive Menu", "Proxy Layer"], vm.Places.Listed());

        // The menu "More" works on the table that is open; the boot times have none.
        Assert.Same(vm.Programs, vm.OpenTable);
        vm.SelectedTab = (int)StartupTab.Drivers;
        Assert.Same(vm.Drivers, vm.OpenTable);
        vm.SelectedTab = (int)StartupTab.BootTimes;
        Assert.Null(vm.OpenTable);
    }

    /// <summary>
    /// The simple view lists the programs without what belongs to Windows, what starts first, and says how much more the full
    /// view has. A program without a known maker gets a line that explains it.
    /// </summary>
    [Fact]
    public void TheSimpleViewListsThePrograms()
    {
        var vm = Page();
        string[] Shown() => [.. vm.SimpleRows.Cast<StartLine>().Select(l => l.Name)];
        Assert.Equal(["Discord", "Vendor Logon Task", "Steam"], Shown());
        Assert.True(vm.HasUnknownMaker);
        Assert.Equal(Loc.Instance.Format("Start_MoreInFull", 6), vm.MoreText);
        Assert.Equal((false, false), (vm.NoProgramFound, vm.SimpleEmpty));
        // In words that need no explanation of what a signature is.
        Assert.Equal([Loc.Instance["Start_MakerUnknown"]], vm.Programs.Named("Steam").PlainTags.Select(t => t.Text));
        Assert.Empty(vm.Programs.Named("Discord").PlainTags);

        vm.Programs.Search = "disc";
        Assert.Equal(["Discord"], Shown());
        vm.Programs.Search = "no such entry";
        Assert.Equal((true, false), (vm.NoProgramFound, vm.SimpleEmpty));
        // One of Windows' own only by its whole name: the search over all pages leads to it.
        vm.Programs.Search = "SecurityHealth";
        Assert.Equal(["SecurityHealth"], Shown());

        // A filter or an order of the full view does not take programs from the simple one.
        vm.Programs.Search = "";
        vm.Programs.Chips.Key = StartTable.Off;
        vm.Programs.Sort.By(nameof(StartColumn.Name), largestFirst: true);
        Assert.Equal(["Discord", "Vendor Logon Task", "Steam"], Shown());

        vm.ShowRows([Row(Entry(StartupKind.Driver, "Vendor Driver", enabled: null), Vendor)]);
        Assert.Equal((false, true, false), (vm.NoProgramFound, vm.SimpleEmpty, vm.HasUnknownMaker));
    }

    [Fact]
    public void TheOtherPlacesAreFilteredByTheKindsFound()
    {
        var vm = Page();
        Assert.Equal((false, false, true), (vm.Programs.HasKinds, vm.Drivers.HasKinds, vm.Places.HasKinds));
        // All, then only the kinds this PC has.
        Assert.Equal(["", nameof(StartupKind.ShellExtension), nameof(StartupKind.WinsockProvider)], vm.Places.Kinds.Select(k => k.Key).OrderBy(k => k));
        Assert.Equal("", vm.Places.SelectedKind?.Key);

        vm.Places.SelectedKind = vm.Places.Kinds.Single(k => k.Key == nameof(StartupKind.WinsockProvider));
        Assert.Equal(["Proxy Layer"], vm.Places.Listed());

        // The kind stays chosen when the rows are built again (a reload or a language switch).
        vm.ShowRows([Row(Entry(StartupKind.WinsockProvider, "Proxy Layer", enabled: null), Unsigned), Row(Entry(StartupKind.Codec, "Codec"), Vendor)]);
        Assert.Equal(nameof(StartupKind.WinsockProvider), vm.Places.SelectedKind?.Key);
        Assert.Equal(["Proxy Layer"], vm.Places.Listed());
    }

    [Fact]
    public void NothingMatchesOnlyWhenTheTableHasEntries()
    {
        var vm = Page();
        vm.Programs.Search = "no such entry";
        Assert.Equal((true, false), (vm.Programs.NoMatch, vm.Programs.IsEmpty));

        // A table without entries says that, not "nothing matches".
        vm.Programs.Search = "";
        vm.ShowRows([Row(Entry(StartupKind.RunKey, "Steam"), Vendor)]);
        Assert.Empty(vm.Drivers.Rows);
        Assert.Equal((false, true), (vm.Drivers.NoMatch, vm.Drivers.IsEmpty));
    }

    /// <summary>
    /// A search goes through the whole table, Windows' own entries included; beside a filter that leaves nothing one click
    /// shows everything again.
    /// </summary>
    [Fact]
    public void ASearchFindsWindowsOwnEntriesToo()
    {
        var table = Page().Programs;
        table.Search = "securityhealth";
        Assert.Equal(["SecurityHealth"], table.Listed());
        table.Chips.Key = StartTable.Off;
        Assert.True(table.NoMatch);
        Assert.Equal(0, table.Numbers()[StartTable.Off]);
        table.ShowAllCommand.Execute(null);
        Assert.Equal((false, "", StartTable.All), (table.NoMatch, table.Search, table.Chips.Key));
        Assert.Equal(3, table.Names().Length);
    }

    [Fact]
    public void ASearchResultOpensTheTableOfItsEntry()
    {
        var vm = Page();
        vm.Places.Chips.Key = StartTable.Unsigned;
        vm.Places.Sort.By(nameof(StartColumn.Name), largestFirst: true);
        vm.Places.SelectedKind = vm.Places.Kinds.Single(k => k.Key == nameof(StartupKind.WinsockProvider));
        vm.Reveal("Archive Menu");
        Assert.Equal((int)StartupTab.Advanced, vm.SelectedTab);
        Assert.Equal(["Archive Menu"], vm.Places.Listed());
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
    public void TheExportNamesEverySignature()
    {
        Assert.Equal(Labels.Current.Get(Loc.Instance.Language, "signature.Unsigned"), Row(Entry(StartupKind.RunKey, "Steam"), Unsigned).ExportSignatureText);
        Assert.Equal(Labels.Current.Get(Loc.Instance.Language, "signature.Signed"), Row(Entry(StartupKind.RunKey, "Discord"), Vendor).ExportSignatureText);
    }

    /// <summary>A row without a switch still says whether the entry runs, in the switch's words, and why it stays; an entry without a state says nothing.</summary>
    [Fact]
    public void ARowWithoutASwitchShowsItsState()
    {
        StartupRow WindowsTask(bool enabled) => Row(new StartupEntry(StartupKind.LogonTask, @"Microsoft\Windows\TextServicesFramework\MsCtfMonitor", null, null,
            @"\Microsoft\Windows\TextServicesFramework\MsCtfMonitor", Hive.Machine, enabled, "task:x") { Target = @"\Microsoft\Windows\TextServicesFramework\MsCtfMonitor" }, OfWindows);

        var off = WindowsTask(enabled: false);
        Assert.False(off.CanToggle);
        Assert.Equal(Loc.Instance["Startup_Disabled"], off.ReadOnlyState);
        // One of the protected tasks: it says why, also in Expert mode.
        Assert.StartsWith("Windows itself needs it", off.LockReason, StringComparison.Ordinal);
        off.SetExpertMode(true);
        Assert.False(off.CanToggle);
        Assert.StartsWith("Windows itself needs it", off.LockReason, StringComparison.Ordinal);
        Assert.Equal(Loc.Instance["Startup_Enabled"], WindowsTask(enabled: true).ReadOnlyState);
        // A driver has no switch at all: the line over the table says so once, not every row.
        var driver = Row(Entry(StartupKind.Driver, "Vendor Driver", enabled: null), Vendor);
        Assert.Equal((null, null), (driver.ReadOnlyState, driver.LockReason));
        // A row with a switch needs neither.
        var steam = Row(Entry(StartupKind.RunKey, "Steam"), Vendor);
        Assert.Equal((true, null, null), (steam.CanToggle, steam.ReadOnlyState, steam.LockReason));
    }

    /// <summary>
    /// Removing a program redirect is an Expert change: without Expert mode the row says so instead of showing a switch
    /// that leads to a refusal, and the switch appears once Expert mode is on.
    /// </summary>
    [Fact]
    public void AnExpertSwitchFollowsExpertMode()
    {
        var entry = ProgramRedirect;
        var row = Row(entry, Vendor);
        Assert.True(row.NeedsExpertMode);
        // It says how the switch appears, not that Tunero never switches the entry.
        Assert.Equal((false, Loc.Instance["Startup_NeedsExpertTip"], Loc.Instance["Startup_Enabled"]), (row.CanToggle, row.LockReason, row.ReadOnlyState));
        row.SetExpertMode(true);
        Assert.Equal((true, null, null), (row.CanToggle, row.LockReason, row.ReadOnlyState));
        row.SetExpertMode(false);
        Assert.False(row.CanToggle);
        Assert.True(new StartupRow(entry, Loc.Instance.Language, null!, null!, expertMode: true).CanToggle);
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
        var redirect = Assert.Single(vm.Places.Lines);
        Assert.Null(redirect.Switch);
        Assert.Equal((Loc.Instance["Startup_Enabled"], true), (redirect.FixedState, redirect.IsLocked));

        host.ExpertMode = true;
        Assert.Equal((true, null, false), (redirect.Switch is not null, redirect.FixedState, redirect.IsLocked));
        host.ExpertMode = false;
        Assert.Equal((true, true), (redirect.Switch is null, redirect.IsLocked));

        // Rows built again (a reload or a language switch) follow as well, through the one subscription.
        vm.ShowRows([Row(ProgramRedirect, Vendor)]);
        host.ExpertMode = true;
        Assert.NotNull(Assert.Single(vm.Places.Lines).Switch);
    }

    /// <summary>
    /// Tunero's own task is named in words and leads to Settings, where it is turned on and off; the search, the export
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
        Assert.Equal(Loc.Instance["Startup_OwnTaskTip"], row.LockReason);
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

        var opened = 0;
        var vm = new StartupViewModel(App.Host, App.Services, App.Runner) { OpenSettings = () => opened++ };
        vm.ShowRows([row]);
        vm.Programs.Search = "Apply changes again S-1-5-21";
        Assert.Single(vm.Programs.Rows);
        vm.Programs.Search = Loc.Instance["Startup_OwnTaskName"];
        var line = Assert.IsType<StartLine>(Assert.Single(vm.Programs.Rows));
        // The first thing its menu and its details offer is the way there; a task of others has no such link.
        Assert.Equal((Loc.Instance["Startup_OwnTaskLink"], Loc.Instance["Startup_OwnTaskTip"]), (line.Actions[0].Text, line.Actions[0].Tip));
        line.Actions[0].Command.Execute(line.Actions[0].Parameter);
        Assert.Equal(1, opened);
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
    [InlineData(@"OneDrive Reporting Task-S-1-5-21-1-2-3-1001", "OneDrive Reporting Task")]
    [InlineData(@"Vendor\Sync_S-1-5-21-1-2-3-1001", @"Vendor\Sync")]
    [InlineData("MicrosoftEdgeUpdateTaskMachineCore{7937F8DE-14CE-4C1E-978F-A95730469F86}", "MicrosoftEdgeUpdateTaskMachineCore")]
    [InlineData("GoogleUpdaterTaskSystem148.0.7730.0{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8} (2)", "GoogleUpdaterTaskSystem148.0.7730.0 (2)")]
    [InlineData("{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}", "{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}")]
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
        Assert.Equal(expected, TaskTitles.Of(name));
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

        var titles = TaskTitles.ForList([One, Other, "Discord"], new Dictionary<string, string>());
        Assert.Equal([One, Other, "Discord"], new[] { One, Other, "Discord" }.Select(n => titles[n]));
    }

    /// <summary>The same task of two accounts is told apart by the account's name, as people know it, not by its SID. The one of an account that is gone stays without; two of those keep their SIDs.</summary>
    [Fact]
    public async Task TheSameTaskOfTwoAccountsNamesTheAccount()
    {
        const string Task = "OneDrive Startup Task-S-1-5-21-1-2-3-", Other = "OneDrive Reporting Task-S-1-5-21-1-2-3-";
        foreach (var name in new[] { Task + "1001", Task + "1002", Task + "1003", "Alone-S-1-5-21-1-2-3-1001" })
            App.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\" + name, true, null, @"C:\Nowhere\x.exe", null, true, false, null));
        foreach (var name in new[] { Other + "1001", Other + "1002" })
            App.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\" + name, true, null, @"C:\Nowhere\x.exe", null, false, false, null));
        var asked = new List<string>();
        string? NameOf(string sid)
        {
            lock (asked) asked.Add(sid);
            return sid[^4..] switch { "1001" => @"PC\Anna", "1002" => @"PC\Ben", _ => null };
        }

        var startup = new StartupViewModel(App.Host, App.Services, App.Runner)
        {
            ReadEntries = s => s.ScheduledTasks(), VerifySignature = _ => Vendor, ReadBootTimes = () => BootTimes.NotReadable, AccountName = NameOf,
        };
        await startup.EnsureLoadedAsync();
        Assert.Equal(["Alone", "OneDrive Startup Task", "OneDrive Startup Task (Anna)", "OneDrive Startup Task (Ben)"], startup.Programs.Lines.Select(l => l.Name).Order(StringComparer.Ordinal));
        // The search shows the title, and opens the row by the whole name.
        Assert.Equal(Task + "1001", startup.Programs.Named("OneDrive Startup Task (Anna)").Entry!.Name);
        var hit = App.Services.Search.Search("startup task anna")[0];
        Assert.Equal(("OneDrive Startup Task (Anna)", Task + "1001"), (hit.Title, hit.ItemId));
        Assert.Equal(3, asked.Count);

        var gone = TaskTitles.ForList([Task + "1001", Task + "1003", Task + "1004"], TaskTitles.Accounts([Task + "1001", Task + "1003", Task + "1004"], NameOf));
        Assert.Equal(["OneDrive Startup Task (Anna)", Task + "1003", Task + "1004"], new[] { "1001", "1003", "1004" }.Select(id => gone[Task + id]));

        var services = new ServicesViewModel(App.Host, App.Services, App.Runner) { ReadServices = () => [], VerifySignature = _ => Vendor, AccountName = NameOf };
        await services.EnsureLoadedAsync();
        Assert.Superset(new HashSet<string> { "Alone", "OneDrive Reporting Task (Anna)", "OneDrive Reporting Task (Ben)" }, services.TaskTable.Lines.Select(l => l.Name).ToHashSet());
    }

    /// <summary>
    /// A task at sign-in that starts a program Tunero knows carries that program's name, in both views. Where another entry has
    /// that name already, or two tasks would get the same one, they keep the names of the tasks.
    /// </summary>
    [Fact]
    public async Task ATaskAtSignInIsNamedAfterItsProgram()
    {
        const string Edge = "MicrosoftEdgeUpdateTaskMachineCore{7937F8DE-14CE-4C1E-978F-A95730469F86}", OneDrive = "OneDrive Startup Task-S-1-5-21-1-2-3-1001";
        App.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\" + Edge, true, null, @"C:\Programs\MicrosoftEdgeUpdate.exe", null, true, false, null));
        App.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\" + OneDrive, true, null, @"C:\Programs\OneDriveLauncher.exe", null, true, false, null));
        var others = new List<StartupEntry>();
        var signature = new SignatureInfo(SignatureStatus.Signed, "Microsoft Corporation", Catalog: false, MicrosoftRoot: true);
        async Task<StartupViewModel> Page()
        {
            var page = new StartupViewModel(App.Host, App.Services, App.Runner)
            {
                ReadEntries = s => [.. s.ScheduledTasks(), .. others], VerifySignature = _ => signature, ReadBootTimes = () => BootTimes.NotReadable, AccountName = _ => null,
            };
            await page.EnsureLoadedAsync();
            return page;
        }

        var page = await Page();
        Assert.Equal(["Microsoft Edge Update", "OneDrive"], page.Programs.Lines.Select(l => l.Name).Order(StringComparer.Ordinal));
        var edge = page.Programs.Named("Microsoft Edge Update").Entry!;
        Assert.Equal((Edge, @"\" + Edge), (edge.Name, edge.LocationShown));
        // After a new read the names are there at once, before the signatures are checked again.
        await page.ReloadCommand.ExecuteAsync(null);
        Assert.Equal(["Microsoft Edge Update", "OneDrive"], page.Programs.Lines.Select(l => l.Name).Order(StringComparer.Ordinal));

        others.Add(new StartupEntry(StartupKind.RunKey, "OneDrive", @"C:\Programs\OneDrive.exe", @"C:\Programs\OneDrive.exe", @"HKCU\Run", Hive.User, true, "run:OneDrive"));
        Assert.Equal(["Microsoft Edge Update", "OneDrive", "OneDrive Startup Task"], (await Page()).Programs.Lines.Select(l => l.Name).Order(StringComparer.Ordinal));

        // Signed by somebody else it is not that program.
        others.Clear();
        signature = Vendor;
        Assert.Equal(["MicrosoftEdgeUpdateTaskMachineCore", "OneDrive Startup Task"], (await Page()).Programs.Lines.Select(l => l.Name).Order(StringComparer.Ordinal));
    }

    /// <summary>The list is in the order of the titles it shows: "Twinkle Tray" stands under T, not under its value's name "electron.app".</summary>
    [Fact]
    public void TheListIsSortedByTheShownName()
    {
        var twinkle = new StartupRow(Entry(StartupKind.RunKey, "electron.app.Twinkle Tray"), Loc.Instance.Language, null!, null!);
        twinkle.SetSignature(Vendor, runsScriptHost: false, Loc.Instance.Language, "Twinkle Tray");
        var vm = new StartupViewModel(App.Host, App.Services, App.Runner);
        vm.ShowRows([Row(Entry(StartupKind.RunKey, "Epic"), Vendor), twinkle, Row(Entry(StartupKind.RunKey, "Discord"), Vendor)]);
        Assert.Equal(["Discord", "Epic", "Twinkle Tray"], vm.Programs.Listed());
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
        var row = Row(Entry(StartupKind.RunKey, "Steam"), Vendor, Known(StartupAdvice.CanBeOff));
        Assert.Equal("Opens the Steam window. " + Loc.Instance.Format("Startup_WhenOff", "Nothing is missing."), row.AboutText);
        Assert.Equal(StartupAdvice.CanBeOff, row.Advice!.Level);
        Assert.NotEqual(row.Advice.Text, row.Advice.Tip);
        Assert.False(row.IsUnknown);
        // RunOnce runs one last step of an installation: what is missing without the program says nothing about it.
        var once = Row(Entry(StartupKind.RunOnce, "Steam"), Vendor, Known(StartupAdvice.CanBeOff));
        Assert.Equal(("Opens the Steam window.", null), (once.AboutText, once.Advice));
    }

    /// <summary>A file without a signature can carry any name: the text says so, and no advice stands beside the warning.</summary>
    [Fact]
    public void AnUnsignedKnownProgramHasNoAdvice()
    {
        var row = Row(Entry(StartupKind.RunKey, "Steam"), Unsigned, Known(StartupAdvice.CanBeOff, signed: false));
        Assert.StartsWith(Loc.Instance.Format("Startup_IfReally", "Steam", "Opens the Steam window."), row.AboutText, StringComparison.Ordinal);
        Assert.Null(row.Advice);
        Assert.False(row.IsUnknown);
    }

    /// <summary>Unknown programs offer a web search with the file's name and the publisher; Windows' own entries and other places do not.</summary>
    [Fact]
    public void AnUnknownProgramOffersAWebSearch()
    {
        var row = Row(Entry(StartupKind.RunKey, "Tool"), Vendor);
        Assert.Equal((true, null), (row.IsUnknown, row.AboutText));
        Assert.Equal("Tool.exe Valve Corp.", row.SearchWords);
        Assert.Contains(row.SearchWords, row.SearchTip, StringComparison.Ordinal);
        Assert.Equal("Tool.exe", Row(Entry(StartupKind.RunKey, "Tool"), Unsigned).SearchWords);
        // Not the whole command or folder: they can hold the user's name.
        Assert.DoesNotContain("Programs", row.SearchWords, StringComparison.Ordinal);
        Assert.Equal("https://duckduckgo.com/?q=Tool.exe%20A%26B", StartTable.SearchAddress("Tool.exe A&B"));

        Assert.False(Row(Entry(StartupKind.RunKey, "OneDrive"), OfWindows).IsUnknown);
        Assert.False(Row(Entry(StartupKind.Service, "Vendor Service"), Vendor).IsUnknown);
        Assert.False(Row(Entry(StartupKind.ShellExtension, "Archive Menu"), Vendor).IsUnknown);
    }

    /// <summary>What a program does is found by the search, too.</summary>
    [Fact]
    public void TheSearchFindsWhatAProgramDoes()
    {
        var vm = new StartupViewModel(App.Host, App.Services, App.Runner);
        vm.ShowRows([
            Row(Entry(StartupKind.RunKey, "A better on"), Vendor, Known(StartupAdvice.BetterOn)),
            Row(Entry(StartupKind.RunKey, "B unknown"), Vendor),
            Row(Entry(StartupKind.RunKey, "D can go"), Vendor, Known(StartupAdvice.CanBeOff)),
        ]);
        vm.Programs.Search = "steam window";
        Assert.Equal(["A better on", "D can go"], vm.Programs.Listed());
    }

    /// <summary>Every tag says what it means in its tooltip, and the details of the row say it in full.</summary>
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
        Assert.All(row.AttentionTags, t => Assert.Contains($"{t.Text}: {t.Tip}", ((IStartRow)row).Explanation));

        static string Key(string text) => new[] { "Startup_TagUnsigned", "Startup_TagUnsignedTip", "Startup_TagScript", "Startup_TagScriptTip", "Startup_TagUnusual", "Startup_TagUnusualTip" }
            .Single(k => Loc.Instance[k] == text);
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
            var looked = 0;
            var vm = new StartupViewModel(App.Host, App.Services, App.Runner)
            {
                ReadEntries = _ => files.Select(f => Entry(StartupKind.RunKey, System.IO.Path.GetFileName(f)) with { ImagePath = f }),
            };
            vm.VirusTotal.LookUpFile = async (path, _) =>
            {
                // The list is built again while the check runs.
                if (++looked == 2) await vm.ReloadAsync();
                return new VirusTotalResult("00", path.EndsWith("c.exe", StringComparison.Ordinal) ? VirusTotalVerdict.RateLimited : VirusTotalVerdict.Malicious, 3, 0, 70);
            };
            App.Host.VirusTotalKey = "key";
            await vm.EnsureLoadedAsync();
            await vm.Programs.LookUpAllCommand.ExecuteAsync(null);
            string? Result(string name) => vm.Programs.Named(name).VirusTotal;
            var malicious = Labels.Current.Get(Loc.Instance.Language, "vt.Malicious") + " (3/70)";
            Assert.Equal((malicious, malicious), (Result("a.exe"), Result("b.exe")));
            Assert.Equal(Labels.Current.Get(Loc.Instance.Language, "vt.RateLimited"), Result("c.exe"));
            Assert.Equal(Loc.Instance["Vt_Done"], vm.VirusTotal.Status);
            Assert.True(vm.Programs.HasVirusTotal);

            // An update replaced b.exe: the result was about the old file.
            System.IO.File.WriteAllText(files[1], "a newer version");
            await vm.ReloadAsync();
            Assert.Equal((malicious, (string?)null, (string?)null), (Result("a.exe"), Result("b.exe"), Result("c.exe")));
            Assert.NotNull(vm.Programs.Named("a.exe").ReportUrl);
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
            };
            vm.VirusTotal.LookUpFile = (_, _) => Task.FromResult<VirusTotalResult?>(new VirusTotalResult("00", VirusTotalVerdict.InvalidKey, 0, 0, 0));
            App.Host.VirusTotalKey = "key";
            await vm.EnsureLoadedAsync();
            await vm.Programs.LookUpAllCommand.ExecuteAsync(null);
            Assert.Equal(Loc.Instance["Vt_InvalidKey"], vm.VirusTotal.Status);
            Assert.NotEqual("Vt_InvalidKey", vm.VirusTotal.Status);
            Assert.False(vm.VirusTotal.IsChecking);
        }
        finally
        {
            Optimizer.Core.Tests.TestFolders.Delete(folder);
        }
    }

    /// <summary>
    /// The line of a search result reads as one sentence: Tunero's own words take a capital letter only where they start it,
    /// and what is not known is left out.
    /// </summary>
    [Fact]
    public void TheLineOfASearchResultReadsAsOneLine()
    {
        var before = Loc.Instance.Language;
        Loc.Instance.SetLanguage("en");
        try
        {
            StartupRow Of(StartupKind kind, SignatureInfo signature) => Row(Entry(kind, "x"), signature);
            Assert.Equal("Registry Run key, voidtools, signed", Of(StartupKind.RunKey, Vendor with { Publisher = "voidtools" }).MetaText);
            Assert.Equal("Registry Run key, publisher unknown", Of(StartupKind.RunKey, Unsigned).MetaText);
            Assert.Equal("Service, publisher unknown, file not found", Of(StartupKind.Service, new SignatureInfo(SignatureStatus.NotFound, null, Catalog: false)).MetaText);
            Assert.Equal("Registry Run key", new StartupRow(Entry(StartupKind.RunKey, "x"), "en", null!, null!).MetaText);
            // The export has a column for each: words of their own there.
            Assert.Equal(("Publisher unknown", "Not signed"), (Of(StartupKind.RunKey, Unsigned).PublisherText, Of(StartupKind.RunKey, Unsigned).ExportSignatureText));
        }
        finally
        {
            Loc.Instance.SetLanguage(before);
        }
    }

    /// <summary>
    /// Microsoft signs the drivers other vendors send in: the row names the company its file names, or says how it was signed,
    /// instead of naming Microsoft's certificate as the publisher. The export keeps the name, and the search finds it.
    /// </summary>
    [Fact]
    public void MicrosoftsDriverSigningIsNotThePublisher()
    {
        const string certificate = "Microsoft Windows Hardware Compatibility Publisher";
        var whql = new SignatureInfo(SignatureStatus.Signed, certificate, Catalog: false, MicrosoftRoot: true);
        var row = Row(Entry(StartupKind.Driver, "HWiNFO", enabled: null), whql, now: new(Company: "REALiX"));
        Assert.Equal("REALiX", row.Cell(StartColumn.Publisher));
        Assert.Equal(StartupRow.Capital(Loc.Instance["Startup_HardwareVendorLine"]), Row(Entry(StartupKind.Driver, "HWiNFO", enabled: null), whql).Cell(StartColumn.Publisher));
        Assert.Equal(certificate, row.PublisherText);
        var vm = new StartupViewModel(App.Host, App.Services, App.Runner);
        vm.ShowRows([row]);
        vm.Drivers.Search = "Hardware Compatibility";
        Assert.Single(vm.Drivers.Rows);

        var service = new ServiceRowVm(Service("amd3dvcache", "AMD 3D V-Cache", signature: whql), Loc.Instance.Language, null!);
        Assert.Equal(StartupRow.Capital(Loc.Instance["Startup_HardwareVendorLine"]), service.Cell(StartColumn.Publisher));
    }

    /// <summary>A task whose program Tunero cannot tell (a COM handler registered in a way it does not know) says so: no file is missing.</summary>
    [Fact]
    public void ATaskWithoutAKnownProgramSaysSo()
    {
        var row = Row(Entry(StartupKind.LogonTask, "Handler", startsWithWindows: false) with { Command = null, ImagePath = null }, new SignatureInfo(SignatureStatus.NotFound, null, Catalog: false));
        Assert.Equal(StartupRow.Capital(Loc.Instance["Startup_UnknownProgramLine"]), row.PublisherText);
        // In the columns nothing: they would repeat it on every such row.
        Assert.Equal((null, null), (row.Cell(StartColumn.Publisher), row.Cell(StartColumn.Signature)));
        Assert.False(row.IsPlainMicrosoft);
    }

    /// <summary>
    /// A task is named by the last part of its path, whose folder has a column of its own. Where two would be the same, the
    /// folder is part of the name, and only where that is not enough the ids of the account and the install (here of accounts
    /// this PC does not know).
    /// </summary>
    [Fact]
    public async Task TasksWithTheSameNameAreToldApart()
    {
        const string a = @"SoftLanding\S-1-5-21-1-2-3-1000\Task-{1946c885-144d-45e6-920f-174475f02f22}", b = @"SoftLanding\S-1-5-21-1-2-3-1001\Task-{1946c885-144d-45e6-920f-174475f02f22}";
        const string c = "NvDriverUpdateCheckDaily_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}", d = @"Vendor\Updater", e = @"Other\Updater", f = @"Mozilla\Firefox Background Update";
        foreach (var name in new[] { a, b, c, d, e, f })
            App.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\" + name, true, null, @"C:\Nowhere\x.exe", null, false, false, null));
        var services = new ServicesViewModel(App.Host, App.Services, App.Runner) { ReadServices = () => [], VerifySignature = _ => Vendor, AccountName = _ => null };
        await services.EnsureLoadedAsync();
        Assert.Equal(new[] { "Firefox Background Update", "NvDriverUpdateCheckDaily", @"Other\Updater", @"Vendor\Updater", a, b }.Order(StringComparer.CurrentCultureIgnoreCase),
            services.TaskTable.Lines.Select(l => l.Name).Order(StringComparer.CurrentCultureIgnoreCase));
        Assert.Equal(@"\Mozilla", services.TaskTable.Named("Firefox Background Update").Place);

        // At sign-in they stand among the programs, by the same rule with their folder.
        foreach (var name in new[] { a, b, d })
            App.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\" + name + "x", true, null, @"C:\Nowhere\x.exe", null, true, false, null));
        var startup = new StartupViewModel(App.Host, App.Services, App.Runner) { ReadEntries = s => s.ScheduledTasks(), VerifySignature = _ => Vendor, ReadBootTimes = () => BootTimes.NotReadable, AccountName = _ => null };
        await startup.EnsureLoadedAsync();
        Assert.Equal(3, startup.Programs.Lines.Select(l => l.Name).Distinct().Count());
    }

    /// <summary>A codec registered for 64-bit and for 32-bit programs is two rows: their names, and so their buttons, tell them apart.</summary>
    [Fact]
    public async Task TwoCodecsOfTheSameNameSayWhichIsWhich()
    {
        foreach (var node in new[] { "", @"WOW6432Node\" })
            RegistryValue.Write(App.Pc.Registry, Hive.Machine, $@"SOFTWARE\{node}Microsoft\Windows NT\CurrentVersion\Drivers32", "VIDC.RTV1", "string", "rtvcvfw.dll");
        RegistryValue.Write(App.Pc.Registry, Hive.Machine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Drivers32", "VIDC.ONE", "string", "one.dll");
        var vm = new StartupViewModel(App.Host, App.Services, App.Runner) { ReadEntries = s => s.Codecs(), VerifySignature = _ => Unsigned, ReadBootTimes = () => BootTimes.NotReadable };
        await vm.EnsureLoadedAsync();
        Assert.Equal(["VIDC.ONE", Loc.Instance.Format("Startup_Name32", "VIDC.RTV1"), Loc.Instance.Format("Startup_Name64", "VIDC.RTV1")], vm.Places.Lines.Select(r => r.Name).Order(StringComparer.Ordinal));
        Assert.Equal(3, vm.Places.Lines.Select(r => r.MoreLabel).Distinct().Count());
        Assert.Equal(["VIDC.ONE", "VIDC.RTV1", "VIDC.RTV1"], vm.Places.Lines.Select(r => r.Entry!.Name).Order(StringComparer.Ordinal));
    }
}
