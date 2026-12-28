using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Actions;
using Optimizer.Core.Docs;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Wpf.Ui.Controls;
using static Optimizer.App.Tests.StartTestRows;

namespace Optimizer.App.Tests;

/// <summary>
/// What every table of the place Startup does with its rows: order, filters with their numbers, search, ticks and changes of
/// several rows, the details, and what can be done with one row. Changes run on the fake PC; the files are made up.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class StartTableTests : IDisposable
{
    private readonly AppFixture _fx = new();

    public void Dispose() => _fx.Dispose();

    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private static string Word(string key) => Loc.Instance[key];

    // ---- pages ----

    private readonly List<ServiceRow> _services = [];

    private ServicesViewModel NewServices(StartupViewModel? startup = null) => new(_fx.Host, _fx.Services, _fx.Runner, startup)
    {
        ReadServices = () => [.. _services.Select(s => s with { Start = _fx.Pc.Services.GetStartType(s.Name) ?? s.Start })],
        VerifySignature = file => _services.FirstOrDefault(s => s.File == file)?.Signature ?? Vendor,
    };

    private void Add(ServiceRow service)
    {
        _services.Add(service);
        if (service.Start is { } start) _fx.Pc.Services.Start[service.Name] = start;
    }

    /// <summary>Four services: two of a vendor, one of them stopped; Windows' protected DHCP client; and one of Windows that needs "Allow risky changes".</summary>
    private async Task<StartTable> Services()
    {
        Add(Service("TuneroTestAlpha", "Alpha Updater", description: "Keeps Alpha up to date."));
        Add(Service("TuneroTestBeta", "Beta Helper", ServiceStart.Manual, running: false, signature: Unsigned));
        Add(Service("Dhcp", "DHCP Client", signature: OfWindows) with { File = @"C:\Windows\System32\dhcpcore.dll" });
        Add(Service("TuneroTestWindows", "Windows Extra", signature: OfWindows) with { File = @"C:\Windows\System32\extra.dll" });
        var page = NewServices();
        await page.EnsureLoadedAsync();
        return page.ServiceTable;
    }

    private StartupViewModel NewStartup(Func<string?, SignatureInfo>? verify = null) => new(_fx.Host, _fx.Services, _fx.Runner)
    {
        ReadEntries = s => s.RunKeys(),
        VerifySignature = verify ?? (_ => Vendor),
        ReadBootTimes = () => BootTimes.NotReadable,
        ReadRunning = () => new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"C:\Nowhere\Discord.exe" },
        ReadMeasures = _ => StartMeasures.None,
    };

    private void AddRun(string name, string? command = null) => RegistryValue.Write(_fx.Pc.Registry, Hive.User, Run, name, "string", command ?? $@"C:\Nowhere\{name}.exe");

    // ---- the list ----

    [Fact]
    public async Task AGroupOpensAndClosesAndGoesWhileSomethingIsSearchedFilteredOrSorted()
    {
        var table = await Services();
        string others = $"[{Word("Start_GroupOthers")}]", own = $"[{Word("Start_GroupMicrosoft")}]";
        Assert.Equal([others, "Alpha Updater", "Beta Helper", own], table.Listed());
        Assert.True(table.IsGrouped);
        var group = Assert.IsType<StartGroup>(table.Rows[^1]);
        Assert.Equal((false, 2, $"{Word("Start_GroupMicrosoft")}, 2", Word("Start_GroupClosed")), (group.IsExpanded, group.Count, group.RowName, group.RowHelp));

        table.GroupCommand.Execute(group);
        Assert.Equal([others, "Alpha Updater", "Beta Helper", own, "DHCP Client", "Windows Extra"], table.Listed());
        Assert.Equal(Word("Start_GroupOpen"), group.RowHelp);

        // One list then: what belongs to whom is not what was asked for.
        table.Sort.By(nameof(StartColumn.Name));
        Assert.Equal(["Alpha Updater", "Beta Helper", "DHCP Client", "Windows Extra"], table.Listed());
        Assert.False(table.IsGrouped);
        table.Sort.Clear();
        table.Chips.Key = StartTable.Automatic;
        Assert.Equal(["Alpha Updater", "DHCP Client", "Windows Extra"], table.Listed());
        table.Chips.Key = StartTable.All;
        table.Search = "windows";
        Assert.Equal(["DHCP Client", "Windows Extra"], table.Listed());
        table.ShowAllCommand.Execute(null);
        // The group is open as it was left.
        Assert.Equal(6, table.Rows.Count);
    }

    /// <summary>
    /// Microsoft signs drivers other makers send in, and every driver of an antivirus program that loads first: the
    /// certificate names Microsoft, so the file says who made it. Windows' own Defender has one of the second kind.
    /// </summary>
    [Fact]
    public async Task ADriverMicrosoftSignedForItsMakerNamesTheMaker()
    {
        SignatureInfo hardware = new(SignatureStatus.Signed, "Microsoft Windows Hardware Compatibility Publisher", false, true),
            early = new(SignatureStatus.Signed, "Microsoft Windows Early Launch Anti-malware Publisher", false, true);
        var defender = Row(Entry(StartupKind.Driver, "Defender Boot"), early, now: new(Company: "Microsoft Corporation"));
        var antivirus = Row(Entry(StartupKind.Driver, "Antivirus Boot"), early, now: new(Company: "Some Antivirus Ltd."));
        var graphics = Row(Entry(StartupKind.Driver, "Graphics"), hardware, now: new(Company: "Microsoft Corporation"));
        var silent = Row(Entry(StartupKind.Driver, "Silent Boot"), early);
        Assert.Equal(["Microsoft Corporation", "Some Antivirus Ltd.", "Microsoft Corporation", "Microsoft Windows Early Launch Anti-malware Publisher"],
            new[] { defender, antivirus, graphics, silent }.Select(r => r.Cell(StartColumn.Publisher)));
        // Anybody can send in a driver for hardware and name any company in it: that one stays in view.
        Assert.Equal([true, false, false, false], new[] { defender, antivirus, graphics, silent }.Select(r => r.IsWindows));
        Assert.Equal([false, true, true, true], new[] { defender, antivirus, graphics, silent }.Select(r => r.IsFromOthers));

        Add(Service("TuneroTestCache", "Cache Service", signature: hardware));
        var page = new ServicesViewModel(_fx.Host, _fx.Services, _fx.Runner) { ReadServices = () => _services, VerifySignature = _ => hardware, ReadCompany = _ => "Processor Maker Inc." };
        await page.EnsureLoadedAsync();
        Assert.Equal("Processor Maker Inc.", page.ServiceTable.Named("Cache Service").Publisher);
        page.ServiceTable.Search = "processor maker";
        Assert.Equal(["Cache Service"], page.ServiceTable.Names());
    }

    [Fact]
    public async Task TheFiltersSayHowManyRowsTheyLeave()
    {
        var table = await Services();
        Assert.Equal(new Dictionary<string, int?> { [StartTable.All] = 4, [StartTable.Running] = 3, [StartTable.Automatic] = 3, [StartTable.Others] = 2, [StartTable.Unsigned] = 1 }, table.Numbers());
        // Everything, without looking for the rows of the closed group.
        table.GroupCommand.Execute(table.Rows[^1]);
        foreach (var (key, count) in table.Numbers())
        {
            table.Chips.Key = key;
            Assert.Equal(count, table.Names().Length);
        }
        // The numbers follow the search. The filters stay where they are while somebody types, also at 0.
        table.Chips.Key = StartTable.All;
        table.Search = "alpha";
        Assert.Equal(new Dictionary<string, int?> { [StartTable.All] = 1, [StartTable.Running] = 1, [StartTable.Automatic] = 1, [StartTable.Others] = 1, [StartTable.Unsigned] = 0 }, table.Numbers());
        Assert.Equal($"{Word("Start_Running")}, 1", table.Chips[StartTable.Running].ToString());
    }

    /// <summary>"Worth a look" only where it says more than "Not signed"; "New" only after a comparison with a snapshot.</summary>
    [Fact]
    public void AFilterThatRepeatsAnotherIsLeftOut()
    {
        var page = NewStartup();
        page.ShowRows([Row(Entry(StartupKind.RunKey, "Plain"), Unsigned), Row(Entry(StartupKind.RunKey, "Off", enabled: false), Vendor)]);
        Assert.Equal([StartTable.All, StartTable.Automatic, StartTable.Others, StartTable.Unsigned, StartTable.Off], page.Programs.Numbers().Keys);
        page.ShowRows([Row(Entry(StartupKind.RunKey, "Plain"), Unsigned), Row(Entry(StartupKind.RunKey, "Odd") with { Suspicious = true }, Vendor)]);
        Assert.Equal((1, 2), (page.Programs.Numbers()[StartTable.Unsigned], page.Programs.Numbers()[StartTable.Look]));
    }

    /// <summary>
    /// OneDrive stands among the programs, because somebody who looks for what to turn off looks for it there. The filter
    /// "Other vendors" still leaves it out: Microsoft made it.
    /// </summary>
    [Fact]
    public void OtherVendorsLeavesOutTheProgramsOfMicrosoft()
    {
        SignatureInfo microsoft = new(SignatureStatus.Signed, "Microsoft Corporation", Catalog: false, MicrosoftRoot: true);
        var page = NewStartup();
        page.ShowRows([Row(Entry(StartupKind.RunKey, "OneDrive"), microsoft), Row(Entry(StartupKind.RunKey, "Steam"), Vendor), Row(Entry(StartupKind.RunKey, "Plain"), Unsigned)]);
        Assert.Equal(2, page.Programs.Numbers()[StartTable.Others]);
        page.Programs.Chips.Key = StartTable.Others;
        Assert.Equal(["Plain", "Steam"], page.Programs.Names().Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task EveryColumnSortsAndWhatIsNotKnownComesLast()
    {
        var table = await Services();
        string[] By(StartColumn column, bool descending = false)
        {
            table.Sort.Clear();
            table.Sort.By(column.ToString(), descending);
            return table.Names();
        }
        Assert.Equal(["Windows Extra", "DHCP Client", "Beta Helper", "Alpha Updater"], By(StartColumn.Name, descending: true));
        // From "with Windows" to "never", not by the alphabet of the words.
        Assert.Equal("Beta Helper", By(StartColumn.Start)[^1]);
        Assert.Equal("Beta Helper", By(StartColumn.Start, descending: true)[0]);
        Assert.Equal("Alpha Updater", By(StartColumn.About)[0]);
        Assert.Equal("Alpha Updater", By(StartColumn.About, descending: true)[0]);
        Assert.Equal("Beta Helper", By(StartColumn.Publisher)[^1]);
        Assert.Equal("Beta Helper", By(StartColumn.Publisher, descending: true)[^1]);

        var page = NewStartup();
        page.ShowRows([
            Row(Entry(StartupKind.RunKey, "Small"), Vendor, now: new(Impact: StartImpact.Small)),
            Row(Entry(StartupKind.RunKey, "Unknown"), Vendor),
            Row(Entry(StartupKind.RunKey, "Large"), Vendor, now: new(Impact: StartImpact.Large)),
            Row(Entry(StartupKind.RunKey, "Medium", enabled: false), Vendor, now: new(Impact: StartImpact.Noticeable)),
        ]);
        page.Programs.Sort.By(nameof(StartColumn.Impact), largestFirst: true);
        Assert.Equal(["Large", "Medium", "Small", "Unknown"], page.Programs.Names());
        page.Programs.Sort.By(nameof(StartColumn.On));
        Assert.Equal("Medium", page.Programs.Names()[0]);
    }

    [Fact]
    public async Task ATaskSortsByItsTimes()
    {
        ScheduledTaskInfo Task(string path, DateTime? last, DateTime? next) => new(path, true, "Vendor", @"C:\Nowhere\x.exe", null, false, false, last) { NextRun = next };
        _fx.Pc.Tasks.Listed.AddRange([Task(@"\Vendor\Old", new(2026, 9, 2, 8, 0, 0), new(2026, 12, 30, 1, 0, 0)), Task(@"\Vendor\Never", null, null), Task(@"\Vendor\New", new(2026, 12, 26, 9, 0, 0), new(2026, 12, 28, 1, 0, 0))]);
        var page = NewServices();
        await page.EnsureLoadedAsync();
        page.TaskTable.Sort.By(nameof(StartColumn.Last), largestFirst: true);
        Assert.Equal(["New", "Old", "Never"], page.TaskTable.Names());
        page.TaskTable.Sort.By(nameof(StartColumn.Next));
        Assert.Equal(["New", "Old", "Never"], page.TaskTable.Names());
        // Never run: nothing stands there, not "unknown" in every row.
        Assert.Equal((null, null), (page.TaskTable.Named("Never").Last, page.TaskTable.Named("Never").Next));
        Assert.Equal(DateText.DateAndClock(new(2026, 12, 26, 9, 0, 0)), page.TaskTable.Named("New").Last);
    }

    /// <summary>What a driver, a service or a program has no value for stays empty, and no text of Windows' resources shows as "@file.dll,-1".</summary>
    [Fact]
    public void AnEmptyColumnSaysNothing()
    {
        var driver = Row(Entry(StartupKind.Driver, "Vendor Driver", enabled: null), new SignatureInfo(SignatureStatus.NotFound, null, Catalog: false)) as IStartRow;
        foreach (var column in Enum.GetValues<StartColumn>().Except([StartColumn.Name, StartColumn.Place, StartColumn.Signature])) Assert.Null(driver.Cell(column));
        var service = new ServiceRowVm(new ServiceRow("Bare", "Bare", null, ServiceStart.Manual, false, null, null, null), "en", null!);
        foreach (var column in new[] { StartColumn.About, StartColumn.Publisher, StartColumn.Signature, StartColumn.VirusTotal, StartColumn.Impact, StartColumn.Last }) Assert.Null(service.Cell(column));
        var program = Row(Entry(StartupKind.RunKey, "Steam"), Unsigned);
        Assert.Equal((null, null, null), (program.Cell(StartColumn.Publisher), program.Cell(StartColumn.State), program.Cell(StartColumn.Impact)));
    }

    // ---- reading again ----

    /// <summary>Another read keeps the lines, the ticks and the open details; an entry that is gone takes its own with it.</summary>
    [Fact]
    public async Task TicksAndDetailsSurviveANewRead()
    {
        foreach (var name in new[] { "Discord", "Epic", "Steam" }) AddRun(name);
        var page = NewStartup();
        await page.EnsureLoadedAsync();
        var table = page.Programs;
        StartLine discord = table.Named("Discord"), steam = table.Named("Steam");
        discord.IsPicked = steam.IsPicked = true;
        table.OpenCommand.Execute(steam);
        Assert.Same(steam, table.OpenItem);

        AddRun("Battle");
        await page.ReloadAsync();
        Assert.Equal(["Battle", "Discord", "Epic", "Steam"], table.Names());
        Assert.Same(discord, table.Named("Discord"));
        Assert.Equal((true, true, 2), (discord.IsPicked, steam.IsPicked, table.Picks.Count));
        Assert.Same(steam, table.OpenItem);
        Assert.Equal("Steam", _fx.Host.SelectedItem?.Title);

        using (var key = _fx.Pc.Registry.Open(Hive.User, Run, writable: true)!) key.DeleteValue("Steam");
        await page.ReloadAsync();
        Assert.Equal(1, table.Picks.Count);
        Assert.Null(table.OpenItem);
        Assert.Null(_fx.Host.SelectedItem);
    }

    /// <summary>The names and states are there before the signatures, and a line stays where it is when its own arrives.</summary>
    [Fact]
    public void TheSignaturesComeLaterWithoutMovingALine() => SingleThread.Run(async () =>
    {
        foreach (var name in new[] { "Discord", "Epic", "Steam" }) AddRun(name);
        using var signed = new ManualResetEventSlim();
        var page = NewStartup(file =>
        {
            signed.Wait(TimeSpan.FromSeconds(30));
            return file!.Contains("Epic", StringComparison.Ordinal) ? Unsigned : Vendor;
        });
        var table = page.Programs;
        var loading = page.EnsureLoadedAsync();
        await SingleThread.Until(() => table.Rows.Count > 0, "the names");
        ITableRow[] before = [.. table.Rows];
        Assert.Equal(["Discord", "Epic", "Steam"], table.Names());
        Assert.Equal((true, Word("Start_Checking"), null, null), (table.IsChecking, table.BusyText, table.Named("Epic").Signature, table.Named("Epic").AttentionText));
        // Discord runs, its state is known already; whom a file belongs to is not, so those filters have no number yet.
        Assert.NotNull(table.Named("Discord").State);
        Assert.Null(table.Numbers()[StartTable.Unsigned]);
        Assert.Null(table.Numbers()[StartTable.Others]);

        signed.Set();
        await loading;
        Assert.Equal(before, table.Rows);
        Assert.Equal((false, null, Word("Startup_TagUnsigned")), (table.IsChecking, table.BusyText, table.Named("Epic").AttentionText));
        Assert.Equal(1, table.Numbers()[StartTable.Unsigned]);

        // Read again: what the last check said stands there right away.
        signed.Reset();
        loading = page.ReloadAsync();
        await SingleThread.Until(() => table.BusyText is null || table.IsChecking || page.IsLoading, "the second read");
        Assert.Equal(Word("Startup_TagUnsigned"), table.Named("Epic").AttentionText);
        signed.Set();
        await loading;
        Assert.Equal(before, table.Rows);
    });

    // ---- several rows at once ----

    [Fact]
    public async Task TheBoxesTickWhatTheListShows()
    {
        var table = await Services();
        Assert.Equal((false, false), (table.HasPicks, table.AllPickState));
        // Not those of the closed group: nobody saw them.
        table.ToggleAllPicksCommand.Execute(null);
        Assert.Equal((2, true, true, Loc.Instance.Format("Tweaks_Picked", 2)), (table.Picks.Count, table.HasPicks, table.AllPickState, table.PickedText));
        table.Named("Alpha Updater").IsPicked = false;
        Assert.Null(table.AllPickState);
        var others = Assert.IsType<StartGroup>(table.Rows[0]);
        Assert.Null(others.PickState);
        table.PickGroupCommand.Execute(others);
        Assert.True(others.PickState);
        table.PickGroupCommand.Execute(others);
        Assert.Equal((false, 0), (others.PickState, table.Picks.Count));

        // A tick stays through a search that hides its row, and the box in the head follows what the list shows now.
        table.Named("Alpha Updater").IsPicked = true;
        var shown = table.AllPickState;
        table.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(StartTable.AllPickState)) shown = table.AllPickState; };
        table.Search = "alpha";
        Assert.True(shown);
        table.Search = "beta";
        Assert.Equal((1, null, null), (table.Picks.Count, table.AllPickState, shown));
        table.ClearPicksCommand.Execute(null);
        Assert.Equal((false, false), (table.HasPicks, table.Named("Alpha Updater").IsPicked));
    }

    /// <summary>
    /// One confirmation for all of them. What stays as it is, is named in it with the reason: a protected service, one that
    /// needs "Allow risky changes", and one that is set this way already.
    /// </summary>
    [Fact]
    public async Task SeveralServicesGetAStartTypeAtOnce()
    {
        var table = await Services();
        foreach (var line in table.Lines) line.IsPicked = true;
        Assert.Equal((false, true), (table.CanSwitch, table.HasStartTypes));
        await table.SetStartCommand.ExecuteAsync(table.StartTypes.Single(t => t.Start == ServiceStart.Manual));

        var asked = Assert.Single(_fx.Dialogs.ConfirmApplyRequests);
        Assert.Equal((Loc.Instance.Format("Start_TypeTitle", Labels.Current.Get(Loc.Instance.Language, "serviceStart.Manual")), false), (asked.Title, asked.IsUndo));
        Assert.Contains(Loc.Instance.Format("Start_LeftProtected", "DHCP Client"), asked.Summary, StringComparison.Ordinal);
        Assert.Contains(Loc.Instance.Format("Start_LeftRisky", "Windows Extra"), asked.Summary, StringComparison.Ordinal);
        Assert.Contains(Loc.Instance.Format("Start_LeftAlready", "Beta Helper"), asked.Summary, StringComparison.Ordinal);
        var start = _fx.Pc.Services.Start;
        Assert.Equal((ServiceStart.Manual, ServiceStart.Automatic, ServiceStart.Automatic), (start["TuneroTestAlpha"], start["Dhcp"], start["TuneroTestWindows"]));
        // Read again, with nothing ticked any more; one change for the one service that took part.
        Assert.False(table.HasPicks);
        Assert.Equal(ServiceStart.Manual, table.Named("Alpha Updater").Service!.Selected?.Start);
        Assert.True(_fx.Services.Store.Exists(ServiceManager.ChangeId("TuneroTestAlpha")));

        // Allowed in Settings, the one of Windows takes part as well; the protected one never does.
        _fx.Host.ExpertMode = true;
        foreach (var name in new[] { "DHCP Client", "Windows Extra" }) table.Named(name).IsPicked = true;
        await table.SetStartCommand.ExecuteAsync(table.StartTypes.Single(t => t.Start == ServiceStart.Disabled));
        Assert.Equal((ServiceStart.Automatic, ServiceStart.Disabled), (start["Dhcp"], start["TuneroTestWindows"]));
        Assert.Contains(Loc.Instance.Format("Start_LeftProtected", "DHCP Client"), _fx.Dialogs.ConfirmApplyRequests[^1].Summary, StringComparison.Ordinal);
        // Its tick in the table counts: the window does not ask for a second one, and says that it is risky.
        var row = Assert.Single(_fx.Dialogs.ConfirmApplyRequests[^1].Sheet!.Rows);
        Assert.Equal((true, null, null), (row.IsTicked, row.Asks, row.Group));
        Assert.Contains(row.Tags, t => t.Caution);
    }

    /// <summary>With everything ticked, most rows of a list stay as they are: the first ones by name, the rest as a number.</summary>
    [Fact]
    public async Task ManyRowsThatAreLeftOutAreNamedInPart()
    {
        foreach (var i in Enumerable.Range(10, 20)) Add(Service($"TuneroTestMany{i}", $"Many {i}", ServiceStart.Manual));
        var table = await Services();
        foreach (var line in table.Lines) line.IsPicked = true;
        await table.SetStartCommand.ExecuteAsync(table.StartTypes.Single(t => t.Start == ServiceStart.Manual));
        var summary = Assert.Single(_fx.Dialogs.ConfirmApplyRequests).Summary;
        Assert.Contains(Loc.Instance.Format("Start_LeftAlready", Loc.Instance.Format("Activity_AndMore", "Beta Helper, " + string.Join(", ", Enumerable.Range(10, 7).Select(i => $"Many {i}")), 13)), summary, StringComparison.Ordinal);
        Assert.Contains(Loc.Instance.Format("Start_LeftProtected", "DHCP Client"), summary, StringComparison.Ordinal);
    }

    /// <summary>What a single service says before it is turned off, each of several says too: which others do not work without it.</summary>
    [Fact]
    public async Task EachOfSeveralServicesNamesWhatNeedsIt()
    {
        _fx.Pc.Services.Registered.Add(new ServiceConfig("TuneroTestHelper", ServiceStart.Automatic, 0x10, DependsOn: ["TuneroTestAlpha"]) { DisplayName = "Vendor Helper" });
        var table = await Services();
        _fx.Dialogs.ConfirmApplyResult = null;
        foreach (var (start, named) in new[] { (ServiceStart.Disabled, true), (ServiceStart.AutomaticDelayed, false) })
        {
            table.Named("Alpha Updater").IsPicked = table.Named("Beta Helper").IsPicked = true;
            await table.SetStartCommand.ExecuteAsync(table.StartTypes.Single(t => t.Start == start));
            var rows = _fx.Dialogs.ConfirmApplyRequests[^1].Sheet!.Rows;
            Assert.Equal([named, false], rows.Select(r => r.Note?.Contains("Vendor Helper", StringComparison.Ordinal) == true));
            Assert.All(rows, r => Assert.True(r.IsTicked));
        }
    }

    /// <summary>Windows takes no delayed start from some services: they are left out with that reason, and the others change.</summary>
    [Fact]
    public async Task AServiceWithoutADelayedStartIsLeftOut()
    {
        Add(Service("TuneroTestOrdered", "Ordered Service", ServiceStart.Automatic) with { NoDelayedStart = true });
        var table = await Services();
        table.Named("Alpha Updater").IsPicked = table.Named("Ordered Service").IsPicked = true;
        await table.SetStartCommand.ExecuteAsync(table.StartTypes.Single(t => t.Start == ServiceStart.AutomaticDelayed));
        Assert.Contains(Loc.Instance.Format("Start_LeftNoDelay", "Ordered Service"), Assert.Single(_fx.Dialogs.ConfirmApplyRequests).Summary, StringComparison.Ordinal);
        Assert.Equal((ServiceStart.AutomaticDelayed, ServiceStart.Automatic), (_fx.Pc.Services.Start["TuneroTestAlpha"], _fx.Pc.Services.Start["TuneroTestOrdered"]));
    }

    /// <summary>Back to what they were: Tunero's own changes are undone, and no change is left that only sets what was there before.</summary>
    [Fact]
    public async Task SeveralServicesGoBackToTheirStartType()
    {
        var table = await Services();
        table.Named("Alpha Updater").IsPicked = true;
        await table.SetStartCommand.ExecuteAsync(table.StartTypes.Single(t => t.Start == ServiceStart.Disabled));
        table.Named("Alpha Updater").IsPicked = table.Named("Beta Helper").IsPicked = true;
        await table.SetStartCommand.ExecuteAsync(table.StartTypes.Single(t => t.Start == ServiceStart.Automatic));
        Assert.Equal((ServiceStart.Automatic, ServiceStart.Automatic), (_fx.Pc.Services.Start["TuneroTestAlpha"], _fx.Pc.Services.Start["TuneroTestBeta"]));
        Assert.Equal((false, true), (_fx.Services.Store.Exists(ServiceManager.ChangeId("TuneroTestAlpha")), _fx.Services.Store.Exists(ServiceManager.ChangeId("TuneroTestBeta"))));
        Assert.Equal([false, true, false], _fx.Dialogs.ConfirmApplyRequests.Select(r => r.IsUndo));
    }

    [Fact]
    public async Task ACancelledChangeOfSeveralLeavesEverything()
    {
        var table = await Services();
        table.Named("Alpha Updater").IsPicked = true;
        _fx.Dialogs.ConfirmApplyResult = null;
        await table.SetStartCommand.ExecuteAsync(table.StartTypes.Single(t => t.Start == ServiceStart.Disabled));
        Assert.Equal((ServiceStart.Automatic, true), (_fx.Pc.Services.Start["TuneroTestAlpha"], table.Named("Alpha Updater").IsPicked));

        // Nothing of what is ticked can change: the reason, without a dialog that has nothing to confirm.
        table.ClearPicksCommand.Execute(null);
        table.Named("DHCP Client").IsPicked = true;
        var asked = _fx.Dialogs.ConfirmApplyCalls;
        await table.SetStartCommand.ExecuteAsync(table.StartTypes.Single(t => t.Start == ServiceStart.Disabled));
        Assert.Equal((asked, Loc.Instance.Format("Start_LeftProtected", "DHCP Client")), (_fx.Dialogs.ConfirmApplyCalls, _fx.Host.Results[^1].Text));
    }

    [Fact]
    public async Task SeveralProgramsTurnOffAndOnAtOnce()
    {
        foreach (var name in new[] { "Discord", "Epic", "Steam" }) AddRun(name);
        var page = NewStartup();
        await page.EnsureLoadedAsync();
        var table = page.Programs;
        Assert.Equal((true, false), (table.CanSwitch, table.HasStartTypes));
        table.Named("Discord").IsPicked = table.Named("Steam").IsPicked = true;
        await table.TurnOffCommand.ExecuteAsync(null);
        Assert.Equal((Word("Start_OffTitle"), 2), (Assert.Single(_fx.Dialogs.ConfirmApplyRequests).Title, _fx.Dialogs.ConfirmApplyRequests[0].Items.Count));
        Assert.Equal([false, true, false], table.Names().Select(n => table.Named(n).Entry!.IsOn));
        Assert.Equal(2, table.Numbers()[StartTable.Off]);

        // One is on already; the two that Tunero turned off are undone, not written a second time.
        table.PickAllCommand.Execute(null);
        await table.TurnOnCommand.ExecuteAsync(null);
        Assert.True(_fx.Dialogs.ConfirmApplyRequests[^1].IsUndo);
        Assert.Contains(Loc.Instance.Format("Start_LeftAlready", "Epic"), _fx.Dialogs.ConfirmApplyRequests[^1].Summary, StringComparison.Ordinal);
        Assert.All(table.Lines, l => Assert.True(l.Entry!.IsOn));
        Assert.DoesNotContain(_fx.Services.Store.All(), b => b.TweakId.StartsWith("startup.off.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SeveralSignaturesAreReadAgain()
    {
        foreach (var name in new[] { "Discord", "Steam" }) AddRun(name);
        var page = NewStartup();
        await page.EnsureLoadedAsync();
        // Replaced since the list was read: the list remembers the files, this asks the files themselves.
        SignatureInfo steam = Unsigned;
        var table = new StartTable(StartupTab.SignIn, _fx.Host, _fx.Services, page) { ReadSignature = file => file!.Contains("Steam", StringComparison.Ordinal) ? steam : Vendor };
        table.Show(page.Programs.Lines.Select(l => l.Row), checking: false);
        table.PickAllCommand.Execute(null);
        await table.CheckSignaturesCommand.ExecuteAsync(null);
        Assert.Equal((Loc.Instance.Format("Start_SignaturesBad", 2, "Steam"), InfoBarSeverity.Warning), _fx.Host.Results[^1]);
        Assert.Equal(Word("Startup_TagUnsigned"), table.Named("Steam").AttentionText);
        steam = Vendor;
        await table.CheckSignaturesCommand.ExecuteAsync(null);
        Assert.Equal((Loc.Instance.Format("Start_SignaturesGood", 2), InfoBarSeverity.Success), _fx.Host.Results[^1]);
        Assert.Null(table.Named("Steam").AttentionText);
    }

    /// <summary>
    /// The copied rows go into a spreadsheet or a forum post: a name of somebody else's program must not become a formula
    /// there, and neither a tab nor a quotation mark in it moves the columns.
    /// </summary>
    [Fact]
    public void CopiedRowsAreATableAndNoFormula()
    {
        var page = NewStartup();
        page.ShowRows([
            Row(Entry(StartupKind.RunKey, "=HYPERLINK(\"http://x\")"), Vendor), Row(Entry(StartupKind.RunKey, "\"Quoted\" name"), Vendor),
            Row(Entry(StartupKind.RunKey, "Two\tparts"), Vendor), Row(Entry(StartupKind.RunKey, "  =1+1", enabled: false), Vendor), Row(Entry(StartupKind.RunKey, "Plain"), Vendor)]);
        var lines = page.Programs.ListText([.. page.Programs.Lines]).Split(Environment.NewLine);
        var rows = lines.Skip(1).ToDictionary(l => l.Split('\t')[0], l => l.Split('\t'));
        Assert.Equal(new[] { "\"'=HYPERLINK(\"\"http://x\"\")\"", "\"\"\"Quoted\"\" name\"", "Two parts", "'  =1+1", "Plain" }.Order(StringComparer.Ordinal), rows.Keys.Order(StringComparer.Ordinal));
        Assert.All(rows.Values, r => Assert.Equal(lines[0].Split('\t').Length, r.Length));
        Assert.Equal((Word("Start_HeadName"), Word("Start_HeadOn")), (lines[0].Split('\t')[0], lines[0].Split('\t')[1]));
        Assert.Equal((Word("Startup_Enabled"), Word("Startup_Disabled")), (rows["Plain"][1], rows["'  =1+1"][1]));
        // A column that is empty for all of them is left out.
        Assert.DoesNotContain(Word("Start_HeadNext"), lines[0], StringComparison.Ordinal);
    }

    // ---- one row ----

    private string[] Actions(StartLine line) => [.. line.Actions.Select(a => a.Text)];

    /// <summary>
    /// Everything the pages Startup and Services &amp; tasks offered for a row before they became one: the file, the registry
    /// key, the location, a web search, VirusTotal and its report, and deleting with a backup.
    /// </summary>
    [Fact]
    public async Task ARowKeepsEveryFunction()
    {
        string[] always = [Word("Startup_CopyLocation"), Word("Startup_SearchWeb")];
        var service = (await Services()).Named("Alpha Updater");
        Assert.Equal([Word("Startup_ShowFile"), Word("Tweak_OpenRegedit"), Word("Start_OpenServices"), .. always, Word("Vt_AddKey")], Actions(service));
        Assert.Equal((Hive.Machine, @"SYSTEM\CurrentControlSet\Services\TuneroTestAlpha"), service.Row.RegistryKey);

        _fx.Host.VirusTotalKey = "key";
        AddRun("Steam");
        var page = NewStartup();
        await page.EnsureLoadedAsync();
        var program = page.Programs.Named("Steam");
        Assert.Equal([Word("Startup_ShowFile"), Word("Tweak_OpenRegedit"), .. always, Word("Vt_Check"), Word("Startup_Delete")], Actions(program));
        // Deleting changes something: apart from the others, off while another change runs, and by the name of the row for a screen reader.
        Assert.Equal((true, Loc.Instance.Format("Startup_DeleteName", "Steam")), (program.Actions[^1].Changes, program.Actions[^1].Label));
        Assert.All(program.Actions.SkipLast(1), a => Assert.False(a.Changes));
        program.Row.ShowVirusTotal(new VirusTotalResult("00", VirusTotalVerdict.Clean, 0, 0, 70), "en");
        Assert.Contains(Word("Start_OpenReport"), Actions(program));

        page.ShowRows([Row(Entry(StartupKind.LogonTask, "Logon"), Vendor), Row(Entry(StartupKind.Driver, "Driver", enabled: null), Vendor), Row(Entry(StartupKind.StartupFolder, "Folder"), Vendor) ]);
        Assert.Contains(Word("Start_OpenTasks"), Actions(page.Programs.Named("Logon")));
        Assert.DoesNotContain(Word("Startup_Delete"), Actions(page.Drivers.Named("Driver")));
    }

    [Fact]
    public async Task TheFunctionsOfARowDoWhatTheySay()
    {
        List<string> consoles = [];
        List<(Hive, string)> keys = [];
        List<string> copied = [];
        AddRun("Steam");
        _fx.Host.Links = [];
        var page = NewStartup();
        await page.EnsureLoadedAsync();
        var table = new StartTable(StartupTab.SignIn, _fx.Host, _fx.Services, page)
        {
            StartConsole = consoles.Add,
            OpenKeyAt = (hive, path) => { keys.Add((hive, path)); return true; },
            CopyText = text => { copied.Add(text); return true; },
        };
        table.Show([Row(new StartupEntry(StartupKind.LogonTask, "Updater", @"C:\Nowhere\x.exe", @"C:\Nowhere\x.exe", @"\Vendor\Updater", Hive.Machine, true, "task:x") { Target = @"\Vendor\Updater" }, Vendor),
            .. page.Programs.Lines.Select(l => l.Row)], checking: false);
        void Do(string name, string action)
        {
            var a = table.Named(name).Actions.Single(x => x.Text == Word(action));
            a.Command.Execute(a.Parameter);
        }
        Do("Updater", "Start_OpenTasks");
        Do("Steam", "Tweak_OpenRegedit");
        Do("Steam", "Startup_CopyLocation");
        Do("Steam", "Startup_SearchWeb");
        Do("Steam", "Startup_ShowFile"); // the file of this test is not there: said, not opened
        Assert.Equal(["taskschd.msc"], consoles);
        Assert.Equal([(Hive.User, Run)], keys);
        Assert.Equal([$@"HKCU\{Run}"], copied);
        Assert.Equal(["https://duckduckgo.com/?q=Steam.exe%20Valve%20Corp."], _fx.Host.Links);
        Assert.Equal(Word("Startup_FileMissing"), _fx.Host.Results[^1].Text);
    }

    /// <summary>Deleting goes through the engine: gone from the list, and the Changes page puts it back.</summary>
    [Fact]
    public async Task ADeletedEntryIsBackedUp()
    {
        AddRun("Steam");
        AddRun("Discord");
        var page = NewStartup();
        await page.EnsureLoadedAsync();
        _fx.Host.CurrentPage = Page.Startup;
        var drawn = page.Drawn;
        await page.Programs.DeleteCommand.ExecuteAsync(page.Programs.Named("Steam"));
        await page.EnsureLoadedAsync();
        // Read again once, not once for the change and once for the list.
        Assert.Equal((drawn + 1, "Discord"), (page.Drawn, Assert.Single(page.Programs.Names())));
        var backup = Assert.Single(_fx.Services.Store.All(), b => b.TweakId.StartsWith("startup.delete.", StringComparison.Ordinal));
        Assert.True(await _fx.Runner.UndoAsync(_fx.Services.Engine.Resolve(backup)!));
        await page.EnsureLoadedAsync();
        Assert.Equal(["Discord", "Steam"], page.Programs.Names());
    }

    /// <summary>
    /// The check of a whole table asks VirusTotal about the ticked rows, or all it shows, and never about a file signed by
    /// Microsoft: the free key has room for few.
    /// </summary>
    [Fact]
    public async Task VirusTotalIsAskedAboutFilesOfOthersOnly()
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
            StartupRow Program(string name, SignatureInfo signature) => Row(Entry(StartupKind.RunKey, name) with { ImagePath = File(name) }, signature);
            var page = NewStartup();
            List<string> asked = [];
            page.VirusTotal.LookUpFile = (path, _) =>
            {
                asked.Add(System.IO.Path.GetFileName(path));
                return Task.FromResult<VirusTotalResult?>(new VirusTotalResult("00", VirusTotalVerdict.Clean, 0, 0, 70));
            };
            page.ShowRows([Program("a.exe", Vendor), Program("b.exe", OfWindows), Program("c.exe", Unsigned)]);
            Assert.False(page.Programs.HasVirusTotal);
            await page.Programs.LookUpAllCommand.ExecuteAsync(null);
            Assert.Equal(Word("Vt_NoKey"), page.VirusTotal.Status);
            _fx.Host.VirusTotalKey = "key";
            await page.Programs.LookUpAllCommand.ExecuteAsync(null);
            Assert.Equal(["a.exe", "c.exe"], asked);
            // The results have a column from then on.
            Assert.True(page.Programs.HasVirusTotal);
            Assert.Equal((Labels.Current.Get(Loc.Instance.Language, "vt.Clean"), null), (page.Programs.Named("a.exe").VirusTotal, page.Programs.Named("b.exe").VirusTotal));

            asked.Clear();
            page.Programs.Named("c.exe").IsPicked = true;
            await page.Programs.LookUpAllCommand.ExecuteAsync(null);
            Assert.Equal(["c.exe"], asked);
            // One row, whoever made it: it was asked for by name.
            asked.Clear();
            await page.Programs.LookUpCommand.ExecuteAsync(page.Programs.Named("b.exe"));
            Assert.Equal(["b.exe"], asked);
        }
        finally
        {
            Optimizer.Core.Tests.TestFolders.Delete(folder);
        }
    }

    // ---- the details ----

    [Fact]
    public async Task TheDetailsOfAServiceSayWhatItIsAndWhyItStays()
    {
        var table = await Services();
        table.OpenCommand.Execute(table.Named("DHCP Client"));
        var details = Assert.IsType<StartDetails>(_fx.Host.SelectedItem);
        Assert.Equal(("DHCP Client", table.Named("DHCP Client").LockReason), (details.Title, details.Note));
        Assert.False(string.IsNullOrEmpty(details.Note));
        Assert.Equal(table.Named("DHCP Client").Actions, details.Actions);
        // Its box says the start type it has, without anything to choose.
        Assert.Equal((true, 1), (details.Line.Service!.IsLocked, details.Line.Service.Options.Count));

        table.OpenCommand.Execute(table.Named("Alpha Updater"));
        details = Assert.IsType<StartDetails>(_fx.Host.SelectedItem);
        Assert.Null(details.Note);
        var text = await details.MarkdownAsync();
        Assert.Contains("Keeps Alpha up to date", text, StringComparison.Ordinal);
        Assert.Contains("TuneroTestAlpha", text, StringComparison.Ordinal);
        Assert.Equal(4, details.Line.Service!.Options.Count);
        // Closed in the window: the row is no longer marked.
        _fx.Host.SelectedItem = null;
        Assert.Null(table.OpenItem);
    }

    /// <summary>The names in the details come from other programs: what looks like a link or a heading stays text.</summary>
    [Theory]
    [InlineData("[Click](http://x)", @"\[Click\]\(http\:\/\/x\)")]
    [InlineData("# Title\nmore", @"\# Title more")]
    [InlineData("<b>x</b>", @"\<b\>x\<\/b\>")]
    public void ANameOfAnotherProgramIsNoMarkup(string text, string expected) => Assert.Equal(expected, StartDetails.Escape(text));

    [Fact]
    public void ACommandWithBackticksStaysCode() => Assert.Equal("``` a``b ```", StartDetails.Code("a``b"));

    // ---- screen readers ----

    [Fact]
    public async Task ARowReadsAsTheEyeReadsIt()
    {
        var before = Loc.Instance.Language;
        Loc.Instance.SetLanguage("en");
        try
        {
            var table = await Services();
            Assert.Equal(("Alpha Updater", "Running. Automatic. Keeps Alpha up to date. Valve Corp. Signature: Signed"), (table.Named("Alpha Updater").RowName, table.Named("Alpha Updater").RowHelp));
            // What needs a look first, and what cannot be changed with its reason.
            Assert.StartsWith(Loc.Instance.Format("Startup_AttentionSpoken", "Not signed"), table.Named("Beta Helper").RowHelp, StringComparison.Ordinal);
            Assert.EndsWith(table.Named("DHCP Client").LockReason!.TrimEnd('.'), table.Named("DHCP Client").RowHelp, StringComparison.Ordinal);
            Assert.Equal(("Select Alpha Updater", "More options for Alpha Updater"), (table.Named("Alpha Updater").PickLabel, table.Named("Alpha Updater").MoreLabel));
            var page = NewStartup();
            page.ShowRows([Row(Entry(StartupKind.RunKey, "Steam", enabled: false), Vendor, now: new(Impact: StartImpact.Large))]);
            Assert.StartsWith($"{Word("Startup_Disabled")}. ", page.Programs.Named("Steam").RowHelp, StringComparison.Ordinal);
            Assert.Contains(Loc.Instance.Format("Start_ImpactLine", Word("Impact_Large")), page.Programs.Named("Steam").RowHelp, StringComparison.Ordinal);
        }
        finally
        {
            Loc.Instance.SetLanguage(before);
        }
    }

    // ---- the snapshot, for both pages ----

    /// <summary>A comparison with the snapshot marks what is new in the tables of both pages, and each gets a filter for it.</summary>
    [Fact]
    public async Task AComparisonMarksWhatIsNewOnBothPages()
    {
        var folder = Optimizer.Core.Tests.TestFolders.Create("snapshot");
        try
        {
            AddRun("Steam");
            _fx.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Vendor\Old", true, "Vendor", @"C:\Nowhere\old.exe", null, false, false, null));
            var startup = new StartupViewModel(_fx.Host, _fx.Services, _fx.Runner)
            {
                ReadEntries = s => s.RunKeys().Concat(s.ScheduledTasks()), VerifySignature = _ => Vendor, ReadBootTimes = () => BootTimes.NotReadable, SnapshotFile = System.IO.Path.Combine(folder, "snapshot.json"),
            };
            var services = NewServices(startup);
            await services.EnsureLoadedAsync();
            // From the page Services, before Startup was ever open: its list is read for it.
            await startup.CompareSnapshotCommand.ExecuteAsync(null);
            Assert.Equal(Word("Startup_NoSnapshot"), startup.SnapshotText);
            await startup.SaveSnapshotCommand.ExecuteAsync(null);
            Assert.Equal((Loc.Instance.Format("Startup_SnapshotSaved", 2), false), (startup.SnapshotText, startup.HasComparison));

            AddRun("Discord");
            _fx.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Vendor\New", true, "Vendor", @"C:\Nowhere\new.exe", null, false, false, null));
            await startup.ReloadAsync();
            await services.ReloadAsync();
            await startup.CompareSnapshotCommand.ExecuteAsync(null);
            // Each with the section it stands in: one of them is on the other page.
            Assert.Contains($"Discord ({Word("Section_StartPrograms")})", startup.SnapshotText, StringComparison.Ordinal);
            Assert.Contains($"({Word("Section_Tasks")})", startup.SnapshotText, StringComparison.Ordinal);
            startup.Programs.Chips.Key = services.TaskTable.Chips.Key = StartTable.New;
            Assert.Equal(["Discord"], startup.Programs.Names());
            Assert.Equal(["New"], services.TaskTable.Names());

            // A new read keeps the marks.
            await services.ReloadAsync();
            Assert.Equal(["New"], services.TaskTable.Names());
        }
        finally
        {
            Optimizer.Core.Tests.TestFolders.Delete(folder);
        }
    }
}
