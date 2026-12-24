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

    private static async Task Switch(SwitchRow row, bool on)
    {
        row.SwitchState = on;
        await SingleThread.Until(() => !ChangeGate.Instance.Busy && row.IsOn == on, "the switch");
    }

    [Fact]
    public async Task AStartupEntryUndoneOnChangesShowsItsState()
    {
        RegistryValue.Write(_fx.Pc.Registry, Hive.User, Run, "Discord", "string", @"C:\Nowhere\Discord.exe");
        var page = await Startup();
        var row = Assert.Single(page.Rows);
        await Switch(row, false);
        // Its own switch is on the row already.
        await page.EnsureLoadedAsync();
        Assert.Equal(1, _startupReads);

        Assert.True(await _fx.Runner.UndoAsync(StartupTweaks.Set(row.Entry, enabled: false)!));
        await page.EnsureLoadedAsync();
        Assert.Equal(2, _startupReads);
        Assert.True(Assert.Single(page.Rows).IsOn);

        // Once: opening it again reads nothing.
        await page.EnsureLoadedAsync();
        Assert.Equal(2, _startupReads);
    }

    /// <summary>
    /// Undo all started on Changes, Startup opened while it runs: when it ends, the page in front of the user reads its list
    /// again by itself. It was only marked for the next opening, and its switches showed the state from before.
    /// </summary>
    [Fact]
    public async Task TheOpenPageIsReadAgainWhenAChangeElsewhereFinishes()
    {
        RegistryValue.Write(_fx.Pc.Registry, Hive.User, Run, "Discord", "string", @"C:\Nowhere\Discord.exe");
        var page = await Startup();
        var row = Assert.Single(page.Rows);
        _fx.Host.CurrentPage = Page.Startup;
        await Switch(row, false);
        await page.Loading;
        Assert.Equal(1, _startupReads); // its own switch is on the row already

        Assert.True(await _fx.Runner.UndoAsync(StartupTweaks.Set(row.Entry, enabled: false)!));
        await page.Loading;
        Assert.Equal(2, _startupReads);
        Assert.True(Assert.Single(page.Rows).IsOn);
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
    public async Task ATaskSwitchedOnOnePageShowsOnTheOther()
    {
        _fx.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Vendor\Updater", true, "Vendor", @"C:\Nowhere\updater.exe", null, true, false, null));
        _fx.Pc.Tasks.Enabled[@"\Vendor\Updater"] = true;
        var startup = await Startup();
        var services = await Services();

        await Switch(Assert.Single(services.Tasks), false);
        await services.EnsureLoadedAsync();
        Assert.Equal(1, _servicesReads);
        await startup.EnsureLoadedAsync();
        Assert.False(Assert.Single(startup.Rows).IsOn);

        await Switch(Assert.Single(startup.Rows), true);
        await services.EnsureLoadedAsync();
        Assert.True(Assert.Single(services.Tasks).IsOn);
        Assert.Equal((2, 2), (_startupReads, _servicesReads));
    }

    /// <summary>The change of the switch a service had on Startup before 2.0 (off is Manual): another start type chosen now replaces it instead of being refused as a conflict.</summary>
    [Fact]
    public async Task AServiceTurnedOffBefore20CanGetAnotherStartType()
    {
        AddService(ServiceStart.Automatic);
        var off = await TurnOffAsBefore20();
        Assert.Equal(ServiceStart.Manual, _fx.Pc.Services.Start[Service]);

        var services = await Services();
        Assert.True(await services.ChangeStartAsync(Assert.Single(services.Rows), ServiceStart.Disabled));
        Assert.Equal(ServiceStart.Disabled, _fx.Pc.Services.Start[Service]);
        // One change is left, and it holds the start type from before both.
        Assert.False(_fx.Services.Store.Exists(off.Id));
        Assert.Equal("Automatic", _fx.Services.Store.Get(ServiceManager.ChangeId(Service))!.Entries.Single().Original.Data);
        Assert.Equal(ServiceStart.Disabled, Assert.Single(services.Rows).Row.Start);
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

    /// <summary>Automatic again after that change is its undo, with one confirmation, also in the box on Startup.</summary>
    [Fact]
    public async Task AServiceTurnedOffBefore20GoesBackWithOneUndo()
    {
        AddService(ServiceStart.Automatic);
        await TurnOffAsBefore20();
        // It no longer starts with Windows, but the page still lists it: the way back is here.
        var startup = await Startup();
        startup.SelectedTab = (int)StartupTab.Services;
        var box = await Box(startup);
        Assert.Equal(ServiceStart.Manual, box.Selected?.Start);
        var asked = _fx.Dialogs.ConfirmApplyCalls;
        Assert.True(await startup.ChangeStartAsync(box, ServiceStart.Automatic));
        Assert.Equal((asked + 1, true), (_fx.Dialogs.ConfirmApplyCalls, _fx.Dialogs.ConfirmApplyRequests[^1].IsUndo));
        Assert.Equal(0, ServiceChanges);
        Assert.Equal(ServiceStart.Automatic, _fx.Pc.Services.Start[Service]);
    }

    /// <summary>The start type box of the vendor's service on Startup, once its signature is read.</summary>
    private static async Task<ServiceRowVm> Box(StartupViewModel startup)
    {
        await SingleThread.Until(() => startup.Rows.SingleOrDefault()?.Service is not null, "the box with the start types");
        return startup.Rows.Single().Service!;
    }

    /// <summary>The same box on both pages makes one change per service: chosen on Services &amp; tasks, then another start type on Startup.</summary>
    [Theory]
    [InlineData(ServiceStart.Manual, ServiceStart.Automatic, ServiceStart.Manual, 0)] // back to what it was: the undo alone
    [InlineData(ServiceStart.Automatic, ServiceStart.AutomaticDelayed, ServiceStart.Manual, 1)]
    [InlineData(ServiceStart.Disabled, ServiceStart.Automatic, ServiceStart.Disabled, 0)]
    public async Task AStartTypeChosenOnOnePageCanBeChangedOnTheOther(ServiceStart before, ServiceStart chosen, ServiceStart after, int changes)
    {
        AddService(before);
        var services = await Services();
        Assert.True(await services.ChangeStartAsync(Assert.Single(services.Rows), chosen));
        // AutomaticDelayed is Automatic with a flag of its own in the registry.
        RegistryValue.Write(_fx.Pc.Registry, Hive.Machine, @"SYSTEM\CurrentControlSet\Services\" + Service, "Start", "dword", "2");

        var startup = await Startup();
        startup.SelectedTab = (int)StartupTab.Services;
        Assert.True(await startup.ChangeStartAsync(await Box(startup), after));
        Assert.Equal(after, _fx.Pc.Services.Start[Service]);
        Assert.Equal(changes, ServiceChanges);
        Assert.Equal(changes == 1, _fx.Services.Store.Exists(ServiceManager.ChangeId(Service)));
    }

    /// <summary>
    /// A Windows feature undone on Changes shows its state on Tools; its own switch does not run DISM's lists again when the
    /// page opens, and neither does an unrelated change.
    /// </summary>
    [Fact]
    public async Task AFeatureUndoneOnChangesShowsItsState()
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
    }

    /// <summary>
    /// A feature is turned off, and while DISM works the page is read again (F5, or a change made elsewhere): the new row shows
    /// the state from before. When DISM is done the page reads once more, or the switch stayed On over a feature that is off.
    /// </summary>
    [Fact]
    public async Task ASwitchFlippedWhileThePageReadsShowsItsNewState()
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
    }

    /// <summary>F5 on Tools reads the features and rules again.</summary>
    [Fact]
    public void ToolsCanBeRefreshed() => Assert.NotNull(Views.PageRegistry.Of(Page.Tools).Reload);
}
