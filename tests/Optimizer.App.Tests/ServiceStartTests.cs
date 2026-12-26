using System.IO;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Wpf.Ui.Controls;

namespace Optimizer.App.Tests;

/// <summary>
/// A service's start type on Services &amp; tasks (<see cref="ServicesViewModel.ChangeStartAsync"/> and the combo box of
/// <see cref="ServiceRowVm"/>): back to the original start type undoes the change instead of making a second one, a
/// backup that cannot be read changes nothing, and a cancelled or refused change shows the start type in effect. The
/// service is a fake one of a vendor (no catalog note, a vendor signature), the start types live in the fake service
/// manager, and the engine applies and undoes through the change runner.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class ServiceStartTests : IDisposable
{
    private const string Name = "TuneroTestVendorUpdater";
    private static readonly SignatureInfo Vendor = new(SignatureStatus.Signed, "Vendor Inc.", Catalog: false, MicrosoftRoot: false);

    private readonly AppFixture _fx = new();

    public ServiceStartTests() => _fx.Pc.Services.Start[Name] = ServiceStart.Automatic;

    public void Dispose() => _fx.Dispose();

    /// <summary>The service as the service list reads it now.</summary>
    private ServiceRow Read() =>
        new(Name, "Vendor Updater", null, _fx.Pc.Services.GetStartType(Name), true, @"""C:\Program Files\Vendor\updater.exe""", @"C:\Program Files\Vendor\updater.exe", null)
        {
            Signature = Vendor,
        };

    /// <summary>
    /// Undo of several changes names the one that failed and why, as Undo all does: the result bar said "Not fully undone:
    /// 1", and the reason was only in the log.
    /// </summary>
    [Fact]
    public async Task UndoOfSeveralNamesTheOneThatFailed()
    {
        const string other = "TuneroTestOtherUpdater";
        _fx.Pc.Services.Start[other] = ServiceStart.Automatic;
        var good = ServiceManager.Change(Read(), ServiceStart.Manual)!;
        var bad = ServiceManager.Change(Read() with { Name = other, DisplayName = "Other Updater" }, ServiceStart.Manual)!;
        Assert.True(await _fx.Runner.ApplyAsync(good));
        Assert.True(await _fx.Runner.ApplyAsync(bad));

        _fx.Pc.Services.FailOnWrite.Add(other);
        await _fx.Runner.UndoBatchAsync([good, bad]);
        var (text, severity) = _fx.Host.Results[^1];
        Assert.Equal(InfoBarSeverity.Error, severity);
        Assert.Contains(_fx.Runner.Title(bad), text, StringComparison.Ordinal);
        Assert.Contains("access denied", text, StringComparison.Ordinal);
        Assert.DoesNotContain(_fx.Runner.Title(good), text, StringComparison.Ordinal);
    }

    private async Task<ServicesViewModel> Page()
    {
        var page = new ServicesViewModel(_fx.Host, _fx.Services, _fx.Runner) { ReadServices = () => [Read()] };
        await page.EnsureLoadedAsync();
        return page;
    }

    private static ServiceRowVm Row(ServicesViewModel page) => page.Rows.Single(r => r.Name == Name);

    private string Id => ServiceManager.ChangeId(Name);

    /// <summary>Chooses a start type in the row's combo box and waits until the row shows the start type in effect again.</summary>
    private static async Task ChooseRefused(ServiceRowVm row, ServiceStart start)
    {
        var notices = 0;
        row.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ServiceRowVm.Selected)) Interlocked.Increment(ref notices);
        };
        row.Selected = row.Options.Single(o => o.Start == start);
        // One notice from the choice, one when the row goes back.
        await SingleThread.Until(() => Volatile.Read(ref notices) >= 2, "the combo box to show the start type in effect");
    }

    /// <summary>
    /// A Windows service Tunero explains: Manual offered with the catalog's warning, and once it is on Manual a caption
    /// that says there is nothing to change (the locked box alone would look broken). The others say that Expert mode
    /// changes them, and with it every start type is offered.
    /// </summary>
    [Theory]
    [InlineData(ServiceMode.Warn, ServiceStart.Automatic, "Svc_Warn", false)]
    [InlineData(ServiceMode.ManualOk, ServiceStart.Automatic, null, false)]
    [InlineData(ServiceMode.Warn, ServiceStart.Manual, "Svc_AlreadyManual", true)]
    [InlineData(ServiceMode.ManualOk, ServiceStart.Manual, "Svc_AlreadyManual", true)]
    [InlineData(ServiceMode.Tweak, ServiceStart.Manual, "Startup_NeedsExpert", true)]
    public void AWindowsServiceSaysWhyItsBoxIsLocked(ServiceMode mode, ServiceStart start, string? key, bool locked)
    {
        var windows = new SignatureInfo(SignatureStatus.Signed, "Microsoft Windows", Catalog: true, MicrosoftRoot: true);
        var service = new ServiceRow("bthserv", "Bluetooth Support Service", null, start, false, null, @"C:\Windows\System32\bthserv.dll",
            new ServiceNote { Name = "bthserv", Mode = mode }) { Signature = windows };
        var row = new ServiceRowVm(service, "en", null!);
        Assert.Equal((key is null ? null : Loc.Instance[key], locked), (row.EditText, row.IsLocked));
        var expert = new ServiceRowVm(service, "en", null!, allowRisky: true);
        Assert.Equal((false, 4), (expert.IsLocked, expert.Options.Count));
    }

    /// <summary>A protected service stays locked in Expert mode too, and the row and its lock say why.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AProtectedServiceSaysWhyItStays(bool expert)
    {
        var row = new ServiceRowVm(new ServiceRow("Dhcp", "DHCP Client", null, ServiceStart.Automatic, true, null, @"C:\Windows\System32\dhcpcore.dll", null), "en", null!, expert);
        Assert.Equal((true, Loc.Instance["Svc_ReadOnly"], "Needed for the network and the internet connection."), (row.IsLocked, row.EditText, row.LockTipShown));
        Assert.Equal(row.LockTip, row.Note);
        Assert.Equal([ServiceStart.Automatic], row.Options.Select(o => o.Start));
    }

    /// <summary>Turning a service off names the services that need it, before it is decided.</summary>
    [Fact]
    public async Task TheConfirmationNamesTheServicesThatNeedIt()
    {
        _fx.Pc.Services.Registered.Add(new ServiceConfig("TuneroTestHelper", ServiceStart.Automatic, 0x10, DependsOn: [Name]) { DisplayName = "Vendor Helper" });
        _fx.Dialogs.ConfirmApplyResult = null;
        await _fx.Runner.ApplyAsync(ServiceManager.Change(Read(), ServiceStart.Disabled)!);
        Assert.Contains(_fx.Dialogs.ConfirmApplyRequests[^1].Warnings, w => w.Contains("Vendor Helper", StringComparison.Ordinal));
        await _fx.Runner.ApplyAsync(ServiceManager.Change(Read(), ServiceStart.Manual)!);
        Assert.DoesNotContain(_fx.Dialogs.ConfirmApplyRequests[^1].Warnings, w => w.Contains("Vendor Helper", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BackToTheOriginalStartTypeUndoesTheChange()
    {
        var page = await Page();
        Assert.True(await page.ChangeStartAsync(Row(page), ServiceStart.Manual));
        Assert.Equal(ServiceStart.Manual, _fx.Pc.Services.Start[Name]);
        Assert.Equal("Automatic", _fx.Services.Store.Get(Id)!.Entries.Single().Original.Data);
        Assert.Equal(ServiceStart.Manual, Row(page).Selected?.Start);

        Assert.True(await page.ChangeStartAsync(Row(page), ServiceStart.Automatic));
        Assert.True(_fx.Dialogs.ConfirmApplyRequests[^1].IsUndo);
        Assert.Equal(ServiceStart.Automatic, _fx.Pc.Services.Start[Name]);
        // No change is left that only sets what was there before.
        Assert.False(_fx.Services.Store.Exists(Id));
    }

    [Fact]
    public async Task AnUnreadableBackupChangesNothing()
    {
        var page = await Page();
        Assert.True(await page.ChangeStartAsync(Row(page), ServiceStart.Manual));
        var confirmations = _fx.Dialogs.ConfirmApplyCalls;
        var backup = Directory.GetFiles(_fx.Services.Store.BackupFolder, "*.json").Single(f => Path.GetFileName(f).StartsWith(Id, StringComparison.OrdinalIgnoreCase));

        // Another program (a virus scanner) holds the backup file: without its original a change could record Manual as one.
        using (new FileStream(backup, FileMode.Open, FileAccess.Read, FileShare.None))
            await ChooseRefused(Row(page), ServiceStart.Disabled);

        Assert.Equal(ServiceStart.Manual, _fx.Pc.Services.Start[Name]);
        Assert.Equal(ServiceStart.Manual, Row(page).Selected?.Start);
        Assert.Equal(confirmations, _fx.Dialogs.ConfirmApplyCalls);
        Assert.Contains(_fx.Host.Results, r => r.Severity == InfoBarSeverity.Error && r.Text.Contains(backup, StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Automatic", _fx.Services.Store.Get(Id)!.Entries.Single().Original.Data);
    }

    [Fact]
    public async Task ACancelledChangeShowsTheOldStartType()
    {
        var page = await Page();
        _fx.Dialogs.ConfirmApplyResult = null;

        await ChooseRefused(Row(page), ServiceStart.Disabled);
        Assert.Equal(1, _fx.Dialogs.ConfirmApplyCalls);
        Assert.Equal(ServiceStart.Automatic, Row(page).Selected?.Start);
        Assert.Equal(ServiceStart.Automatic, _fx.Pc.Services.Start[Name]);
        Assert.False(_fx.Services.Store.Exists(Id));
    }
}
