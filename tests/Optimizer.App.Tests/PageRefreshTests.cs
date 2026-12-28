using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// What a page shows after its entries were changed somewhere else (undone on Changes, switched on the other page that
/// lists them): opening it reads them again. Its own switches and changes of other things cost no second read. Startup
/// entries, services, tasks and features are fakes; nothing is read from or changed on this PC.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class PageRefreshTests : IDisposable
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Service = "TuneroTestVendorUpdater";
    private static readonly SignatureInfo Vendor = new(SignatureStatus.Signed, "Vendor Inc.", Catalog: false, MicrosoftRoot: false);

    private readonly AppFixture _fx = new();
    private int _startupReads, _servicesReads, _featureReads;

    public void Dispose() => _fx.Dispose();

    /// <summary>Startup with the Run keys, tasks and services of the fake PC.</summary>
    private async Task<StartupViewModel> Startup()
    {
        var page = new StartupViewModel(_fx.Host, _fx.Services, _fx.Runner)
        {
            ReadEntries = s =>
            {
                Interlocked.Increment(ref _startupReads);
                return s.RunKeys().Concat(s.ScheduledTasks()).Concat(s.ServicesAndDrivers());
            },
            VerifySignature = _ => Vendor,
            ReadBootTimes = () => BootTimes.NotReadable,
        };
        await page.EnsureLoadedAsync();
        return page;
    }

    private async Task<ServicesViewModel> Services()
    {
        var page = new ServicesViewModel(_fx.Host, _fx.Services, _fx.Runner)
        {
            ReadServices = () =>
            {
                Interlocked.Increment(ref _servicesReads);
                return _fx.Pc.Services.GetStartType(Service) is { } start
                    ? [new ServiceRow(Service, "Vendor Updater", null, start, true, null, @"C:\Program Files\Vendor\updater.exe", null) { Signature = Vendor }]
                    : [];
            },
            VerifySignature = _ => Vendor,
        };
        await page.EnsureLoadedAsync();
        return page;
    }

    /// <summary>The vendor's service: its start type in the fake service manager, its entry in the registry sandbox.</summary>
    private void AddService(ServiceStart start)
    {
        const string key = @"SYSTEM\CurrentControlSet\Services\" + Service;
        _fx.Pc.Services.Start[Service] = start;
        RegistryValue.Write(_fx.Pc.Registry, Hive.Machine, key, "Type", "dword", "16");
        RegistryValue.Write(_fx.Pc.Registry, Hive.Machine, key, "ImagePath", "expandString", @"C:\Program Files\Vendor\updater.exe");
        ShowStart();
    }

    /// <summary>Windows keeps the start type in the registry, which the Startup page reads: the fake service manager does not write there.</summary>
    private void ShowStart() =>
        RegistryValue.Write(_fx.Pc.Registry, Hive.Machine, @"SYSTEM\CurrentControlSet\Services\" + Service, "Start", "dword",
            ((int)_fx.Pc.Services.Start[Service]).ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>The changes kept for the service (the first change of a session also keeps one for its restore point).</summary>
    private int ServiceChanges => _fx.Services.Store.All().Count(b => b.Entries.Any(e => e.TargetKey == $"svc:{Service}".ToLowerInvariant()));

    /// <summary>For tests on one thread, as the window has it: elsewhere the row can have its new state a moment before the page hears of it.</summary>
    private static async Task Switch(SwitchRow row, bool on)
    {
        row.SwitchState = on;
        await SingleThread.Until(() => !ChangeGate.Instance.Busy && row.IsOn == on, "the switch");
    }

    [Fact]
    public void AStartupEntryUndoneOnChangesShowsItsState() => SingleThread.Run(async () =>
    {
        RegistryValue.Write(_fx.Pc.Registry, Hive.User, Run, "Discord", "string", @"C:\Nowhere\Discord.exe");
        var page = await Startup();
        var row = Assert.Single(page.Programs.Lines).Entry!;
        await Switch(row, false);
        // Its own switch is on the row already.
        await page.EnsureLoadedAsync();
        Assert.Equal(1, _startupReads);

        Assert.True(await _fx.Runner.UndoAsync(StartupTweaks.Set(row.Entry, enabled: false)!));
        await page.EnsureLoadedAsync();
        Assert.Equal(2, _startupReads);
        Assert.True(Assert.Single(page.Programs.Lines).Entry!.IsOn);

        // Once: opening it again reads nothing.
        await page.EnsureLoadedAsync();
        Assert.Equal(2, _startupReads);
    });

    /// <summary>
    /// Undo all started on Changes, Startup opened while it runs: when it ends, the page in front of the user reads its list
    /// again by itself. It was only marked for the next opening, and its switches showed the state from before.
    /// </summary>
    [Fact]
    public void TheOpenPageIsReadAgainWhenAChangeElsewhereFinishes() => SingleThread.Run(async () =>
    {
        RegistryValue.Write(_fx.Pc.Registry, Hive.User, Run, "Discord", "string", @"C:\Nowhere\Discord.exe");
        var page = await Startup();
        var row = Assert.Single(page.Programs.Lines).Entry!;
        _fx.Host.CurrentPage = Page.Startup;
        await Switch(row, false);
        await page.Loading;
        Assert.Equal(1, _startupReads); // its own switch is on the row already

        Assert.True(await _fx.Runner.UndoAsync(StartupTweaks.Set(row.Entry, enabled: false)!));
        await page.Loading;
        Assert.Equal(2, _startupReads);
        Assert.True(Assert.Single(page.Programs.Lines).Entry!.IsOn);
    });

    /// <summary>
    /// Task Manager turned a program off, the Services console a service, while Tunero was behind them: the list in front is read
    /// again when the window comes back, another page's when it opens. Without a difference nothing is read again.
    /// </summary>
    [Fact]
    public async Task WhatAnotherProgramChangedShowsWhenTheWindowIsBack()
    {
        const string approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        RegistryValue.Write(_fx.Pc.Registry, Hive.User, Run, "Discord", "string", @"C:\Nowhere\Discord.exe");
        AddService(ServiceStart.Automatic);
        var startup = await Startup();
        var services = await Services();
        _fx.Host.CurrentPage = Page.Startup;

        async Task Back()
        {
            var reads = (_startupReads, _servicesReads);
            startup.WindowReturned();
            services.WindowReturned();
            // The comparison itself reads each list once.
            await SingleThread.Until(() => _startupReads > reads._startupReads, "the comparison");
            await Task.Delay(100);
            await startup.Loading;
        }

        var row = Assert.Single(startup.Programs.Lines);
        await Back();
        Assert.Same(row, Assert.Single(startup.Programs.Lines));

        RegistryValue.Write(_fx.Pc.Registry, Hive.User, approved, "Discord", "binary", "030000000000000000000000");
        _fx.Pc.Services.Start[Service] = ServiceStart.Disabled;
        ShowStart();
        await Back();
        await SingleThread.Until(() => startup.Programs.Lines is [{ Entry.IsOn: false }], "the list as it is now");

        // Nobody looks at the services: they are compared when their page opens.
        Assert.Equal(ServiceStart.Automatic, Assert.Single(services.ServiceTable.Lines).Service!.Row.Start);
        _fx.Host.CurrentPage = Page.Services;
        await services.EnsureLoadedAsync();
        await SingleThread.Until(() => services.ServiceTable.Lines is [{ Service.Row.Start: ServiceStart.Disabled }], "the services as they are now");
    }

    [Fact]
    public async Task OnlyChangesThatTouchTheListAreReadAgain()
    {
        var startup = await Startup();
        var services = await Services();
        // Another setting: neither page reads again.
        _fx.Runner.NotifyChanged(TweakCatalog.Current.Tweaks.First(t => t.Actions.All(a => a is RegistryAction)));
        await startup.EnsureLoadedAsync();
        await services.EnsureLoadedAsync();
        Assert.Equal((1, 1), (_startupReads, _servicesReads));

        // A tweak of the catalog that sets a service, and several changes at once (Undo all).
        TweakDefinition?[] changes = [TweakCatalog.Current.Tweaks.First(t => t.Category != "Services" && t.Actions.Any(a => a is ServiceAction or ScheduledTaskAction)), null];
        for (var i = 0; i < changes.Length; i++)
        {
            _fx.Runner.NotifyChanged(changes[i]);
            await startup.EnsureLoadedAsync();
            await services.EnsureLoadedAsync();
            Assert.Equal((i + 2, i + 2), (_startupReads, _servicesReads));
        }
    }

    [Fact]
    public void ATaskSwitchedOnOnePageShowsOnTheOther() => SingleThread.Run(async () =>
    {
        _fx.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Vendor\Updater", true, "Vendor", @"C:\Nowhere\updater.exe", null, true, false, null));
        _fx.Pc.Tasks.Enabled[@"\Vendor\Updater"] = true;
        var startup = await Startup();
        var services = await Services();

        await Switch(Assert.Single(services.TaskTable.Lines).Entry!, false);
        await services.EnsureLoadedAsync();
        Assert.Equal(1, _servicesReads);
        await startup.EnsureLoadedAsync();
        Assert.False(Assert.Single(startup.Programs.Lines).Entry!.IsOn);

        await Switch(Assert.Single(startup.Programs.Lines).Entry!, true);
        await services.EnsureLoadedAsync();
        Assert.True(Assert.Single(services.TaskTable.Lines).Entry!.IsOn);
        Assert.Equal((2, 2), (_startupReads, _servicesReads));
    });

    /// <summary>The change of the switch a service had on Startup before 2.0 (off is Manual): another start type chosen now replaces it instead of being refused as a conflict.</summary>
    [Fact]
    public async Task AServiceTurnedOffBefore20CanGetAnotherStartType()
    {
        AddService(ServiceStart.Automatic);
        var off = await TurnOffAsBefore20();
        Assert.Equal(ServiceStart.Manual, _fx.Pc.Services.Start[Service]);

        var services = await Services();
        Assert.True(await services.ChangeStartAsync(Assert.Single(services.ServiceTable.Lines).Service!, ServiceStart.Disabled));
        Assert.Equal(ServiceStart.Disabled, _fx.Pc.Services.Start[Service]);
        // One change is left, and it holds the start type from before both.
        Assert.False(_fx.Services.Store.Exists(off.Id));
        Assert.Equal("Automatic", _fx.Services.Store.Get(ServiceManager.ChangeId(Service))!.Entries.Single().Original.Data);
        Assert.Equal(ServiceStart.Disabled, Assert.Single(services.ServiceTable.Lines).Service!.Row.Start);
    }

    /// <summary>What the switch of a service on Startup did before 2.0; such backups are still there after an update.</summary>
    private async Task<TweakDefinition> TurnOffAsBefore20()
    {
        var scanner = new StartupScanner(_fx.Pc.Registry, _fx.Pc.Tasks, null);
        var change = StartupTweaks.Set(scanner.AnyService(Service)!, enabled: false)!;
        Assert.True(await _fx.Runner.ApplyAsync(change));
        ShowStart();
        return change;
    }

    /// <summary>Automatic again after that change is its undo, with one confirmation.</summary>
    [Fact]
    public async Task AServiceTurnedOffBefore20GoesBackWithOneUndo()
    {
        AddService(ServiceStart.Automatic);
        await TurnOffAsBefore20();
        var services = await Services();
        var service = Assert.Single(services.ServiceTable.Lines).Service!;
        Assert.Equal(ServiceStart.Manual, service.Selected?.Start);
        var asked = _fx.Dialogs.ConfirmApplyCalls;
        Assert.True(await services.ChangeStartAsync(service, ServiceStart.Automatic));
        Assert.Equal((asked + 1, true), (_fx.Dialogs.ConfirmApplyCalls, _fx.Dialogs.ConfirmApplyRequests[^1].IsUndo));
        Assert.Equal(0, ServiceChanges);
        Assert.Equal(ServiceStart.Automatic, _fx.Pc.Services.Start[Service]);
    }

    /// <summary>One start type after another makes one change per service, and back to the one from before leaves none.</summary>
    [Theory]
    [InlineData(ServiceStart.Manual, ServiceStart.Automatic, ServiceStart.Manual, 0)] // back to what it was: the undo alone
    [InlineData(ServiceStart.Automatic, ServiceStart.AutomaticDelayed, ServiceStart.Manual, 1)]
    [InlineData(ServiceStart.Disabled, ServiceStart.Automatic, ServiceStart.Disabled, 0)]
    public async Task OneStartTypeAfterAnotherIsOneChange(ServiceStart before, ServiceStart chosen, ServiceStart after, int changes)
    {
        AddService(before);
        var services = await Services();
        Assert.True(await services.ChangeStartAsync(Assert.Single(services.ServiceTable.Lines).Service!, chosen));
        Assert.True(await services.ChangeStartAsync(Assert.Single(services.ServiceTable.Lines).Service!, after));
        Assert.Equal(after, _fx.Pc.Services.Start[Service]);
        Assert.Equal(changes, ServiceChanges);
        Assert.Equal(changes == 1, _fx.Services.Store.Exists(ServiceManager.ChangeId(Service)));
    }

    /// <summary>
    /// A Windows feature undone on Changes shows its state on Tools; its own switch does not run DISM's lists again when the
    /// page opens, and neither does an unrelated change.
    /// </summary>
    [Fact]
    public void AFeatureUndoneOnChangesShowsItsState() => SingleThread.Run(async () =>
    {
        const string name = "TelnetClient";
        var feature = CatalogData.Current.Features.Features.First(f => !f.Capability);
        var state = "Enabled";
        // Servicing waits for a restart: the page reads the features with DISM, which is the fake here.
        using (_fx.Pc.Registry.Open(Hive.Machine, Optimizer.Core.Findings.Checks.RestartPendingCheck.ServicingKey, writable: true, create: true)) { }
        _fx.Pc.Processes.Handler = (_, args) =>
        {
            if (args.Contains("/Get-Features"))
            {
                Interlocked.Increment(ref _featureReads);
                return (0, $"Feature Name | State\n------------ | --------\n{feature.Name} | {state}\n{name}x | Disabled\n");
            }
            if (args.Contains("/Get-FeatureInfo")) return (0, $"Feature Name : {feature.Name}\nState : {state}\n");
            if (args.Contains("/Enable-Feature")) state = "Enabled";
            if (args.Contains("/Disable-Feature")) state = "Disabled";
            return (0, "");
        };
        var page = new ToolsViewModel(_fx.Host, _fx.Services, _fx.Runner, _fx.Dialogs);
        await page.EnsureLoadedAsync();
        var row = Assert.Single(page.Features);
        Assert.True(row.IsOn);

        await Switch(row, false);
        _fx.Runner.NotifyChanged(TweakCatalog.Current.Tweaks.First(t => t.Actions.All(a => a is RegistryAction)));
        await page.EnsureLoadedAsync();
        Assert.Equal(1, _featureReads);

        Assert.True(await _fx.Runner.UndoAsync(OptionalFeatureAction.Tweak(feature, enabled: false)));
        await page.EnsureLoadedAsync();
        Assert.Equal(2, _featureReads);
        Assert.True(Assert.Single(page.Features).IsOn);
    });

    /// <summary>
    /// A feature is turned off, and while DISM works the page is read again (F5, or a change made elsewhere): the new row shows
    /// the state from before. When DISM is done the page reads once more, or the switch stayed On over a feature that is off.
    /// </summary>
    [Fact]
    public void ASwitchFlippedWhileThePageReadsShowsItsNewState() => SingleThread.Run(async () =>
    {
        var feature = CatalogData.Current.Features.Features.First(f => !f.Capability);
        var state = "Enabled";
        using var working = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using (_fx.Pc.Registry.Open(Hive.Machine, Optimizer.Core.Findings.Checks.RestartPendingCheck.ServicingKey, writable: true, create: true)) { }
        _fx.Pc.Processes.Handler = (_, args) =>
        {
            if (args.Contains("/Get-Features")) return (0, $"Feature Name | State\n------------ | --------\n{feature.Name} | {state}\n");
            if (args.Contains("/Get-FeatureInfo")) return (0, $"Feature Name : {feature.Name}\nState : {state}\n");
            if (args.Contains("/Disable-Feature"))
            {
                working.Set();
                Assert.True(release.Wait(TimeSpan.FromSeconds(10)));
                state = "Disabled";
            }
            return (0, "");
        };
        var page = new ToolsViewModel(_fx.Host, _fx.Services, _fx.Runner, _fx.Dialogs);
        await page.EnsureLoadedAsync();
        _fx.Host.CurrentPage = Page.Tools;
        var row = Assert.Single(page.Features);
        var flipped = Switch(row, false);
        Assert.True(await Task.Run(() => working.Wait(TimeSpan.FromSeconds(10))));
        await page.ReloadAsync();
        Assert.NotSame(row, Assert.Single(page.Features));
        release.Set();
        await flipped;
        await page.Loading;
        Assert.False(Assert.Single(page.Features).IsOn);
    });

    /// <summary>
    /// The scan and both pages share one list of the scheduled tasks for a short time. Refresh reads them anew: a task changed
    /// in Task Scheduler half a minute ago otherwise stayed as it was.
    /// </summary>
    [Fact]
    public async Task RefreshReadsTheScheduledTasksAnew()
    {
        var startup = await Startup();
        var services = new ServicesViewModel(_fx.Host, _fx.Services, _fx.Runner) { ReadServices = () => [] };
        await services.EnsureLoadedAsync();
        Assert.Equal(0, _fx.Pc.Tasks.Forgotten);
        await startup.ReloadAsync();
        Assert.Equal(1, _fx.Pc.Tasks.Forgotten);
        await services.ReloadAsync();
        Assert.Equal(2, _fx.Pc.Tasks.Forgotten);
    }

    /// <summary>F5 on Tools reads the features and rules again.</summary>
    [Fact]
    public void ToolsCanBeRefreshed() => Assert.NotNull(Views.PageRegistry.Of(Page.Tools).Reload);
}
