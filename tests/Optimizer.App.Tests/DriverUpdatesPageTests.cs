using System.Runtime.InteropServices;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Apps;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.History;
using Wpf.Ui.Controls;

namespace Optimizer.App.Tests;

/// <summary>
/// Drivers tab: what Windows Update has stands at its device, is installed only after a yes, and the driver before it can
/// come back. Windows Update and the devices are made up: nothing is asked, installed or read on this PC.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class DriverUpdatesPageTests : IDisposable
{
    private sealed class FakeUpdates : IDriverUpdates
    {
        public List<DriverOffer> Offers { get; init; } = [];
        public Exception? Fails { get; init; }
        public Exception? InstallFails { get; init; }
        public DriverChangeResult Result { get; init; } = new(DriverChange.Done);
        public List<string> Calls { get; } = [];

        public IReadOnlyList<DriverOffer> Search()
        {
            Calls.Add("search");
            return Fails is { } ex ? throw ex : [.. Offers];
        }

        public DriverChangeResult Install(DriverOffer offer, Action installing)
        {
            installing();
            Calls.Add($"install {offer.Id}");
            return InstallFails is { } ex ? throw ex : Result;
        }

        public DriverChangeResult GoBack(string deviceId)
        {
            Calls.Add($"back {deviceId}");
            return Result;
        }
    }

    private const string Lan = @"PCI\VEN_8086&DEV_15F3\3", Wifi = @"PCI\VEN_8086&DEV_2725\2", Gpu = @"PCI\VEN_10DE&DEV_2C02\1", Nvme = @"PCI\VEN_144D&DEV_A808\4",
        Printer = @"USB\VID_04A9&PID_1\5";
    private readonly AppFixture _app = new();

    public void Dispose() => _app.Dispose();

    private static DriverOffer Offer(string id, string hardware, string cls = "Networking") =>
        new(id, 1, $"Contoso driver {id} (3.0.0.1)", hardware, cls, new DateTime(2026, 3, 12), 4 << 20);

    private async Task<AppsViewModel> PageAsync(FakeUpdates updates, int wifiDays = 10)
    {
        var page = new AppsViewModel(_app.Host, _app.Services, _app.Dialogs)
        {
            DriverUpdates = updates,
            ReadDeviceIds = id => [id[..id.LastIndexOf('\\')]],
            ReadDevicesWithIds = ids => [.. new[] { new DriverRow("Office printer", "", "Contoso", "Contoso", "1.0", null, "oem9.inf", Printer) }.Where(d => ids.Contains(@"USB\VID_04A9&PID_1"))],
            ReadProblemDevices = () => [new ProblemDevice(Lan, "Ethernet Controller", DeviceUse.Network, 28, "PCI 8086:15F3")],
            ReadDrivers = () =>
            [
                new DriverRow("Graphics", "DISPLAY", "NVIDIA", "NVIDIA", "1.0", DateTime.Today.AddDays(-10), "oem1.inf", Gpu),
                new DriverRow("Wi-Fi", "NET", "Intel", "Intel", "2.0", DateTime.Today.AddDays(-wifiDays), "oem2.inf", Wifi),
                new DriverRow("Standard NVM Express Controller", "SCSIADAPTER", "Microsoft", "Microsoft", "10.0", null, "stornvme.inf", Nvme),
            ],
        };
        await page.LoadDriversAsync();
        return page;
    }

    private static DriverItem Row(AppsViewModel page, string device) => page.Drivers.Single(d => d.Device.StartsWith(device, StringComparison.Ordinal));

    [Fact]
    public async Task NothingIsAskedUntilTheButtonIsUsed()
    {
        var updates = new FakeUpdates { Offers = [Offer("wifi", @"PCI\VEN_8086&DEV_2725")] };
        var page = await PageAsync(updates);
        Assert.Empty(updates.Calls);
        Assert.Null(page.DriverUpdatesText);
        Assert.All(page.Drivers, d => Assert.Null(d.Offer));

        await page.CheckDriversCommand.ExecuteAsync(null);
        Assert.Equal(["search"], updates.Calls);
        Assert.False(page.IsCheckingDrivers);
    }

    /// <summary>An old driver's row asks to check for an update only until Windows Update has one for it.</summary>
    [Fact]
    public async Task AnOldDriverWithAnUpdateNoLongerAsksToLookForOne()
    {
        var page = await PageAsync(new FakeUpdates { Offers = [Offer("wifi", @"PCI\VEN_8086&DEV_2725")] }, wifiDays: 3 * 365);
        Assert.Equal(Loc.Instance.Format("Drv_AgeOld", 3), Row(page, "Wi-Fi").AgeText);
        await page.CheckDriversCommand.ExecuteAsync(null);
        Assert.Equal((Loc.Instance.Format("Drv_AgeYears", 3), true), (Row(page, "Wi-Fi").AgeText, Row(page, "Wi-Fi").Old));
    }

    /// <summary>Each offer at its device; the graphics card that works keeps its maker's driver, and firmware is left to Windows Update.</summary>
    [Fact]
    public async Task EveryOfferStandsAtItsDevice()
    {
        var page = await PageAsync(new FakeUpdates
        {
            Offers = [Offer("wifi", @"PCI\VEN_8086&DEV_2725"), Offer("lan", @"PCI\VEN_8086&DEV_15F3"), Offer("gpu", @"PCI\VEN_10DE&DEV_2C02", "Video"),
                Offer("bios", @"UEFI\RES_{1}", "Firmware"), Offer("printer", @"USB\VID_04A9&PID_1", "Printer")],
        });
        await page.CheckDriversCommand.ExecuteAsync(null);
        Assert.Equal("wifi", Row(page, "Wi-Fi").Offer?.Id);
        Assert.Equal(("lan", true), (Row(page, "Ethernet").Offer?.Id, Row(page, "Ethernet").NeedsDriver));
        Assert.Null(Row(page, "Graphics").Offer);
        var other = page.Drivers[^1];
        Assert.Equal(("Office printer", "printer", Loc.Instance["Drv_GroupOffers"]), (other.Device, other.Offer?.Id, other.GroupHeader));
        Assert.DoesNotContain(page.Drivers, d => d.Offer?.Id == "bios");
        Assert.Equal(Loc.Instance.Format("Drv_Offers", 3), page.DriverUpdatesText);
        Assert.Equal(Loc.Instance["Drv_InstallNew"], Row(page, "Ethernet").InstallButton);
        Assert.Equal(Loc.Instance["Drv_InstallButton"], Row(page, "Wi-Fi").InstallButton);
        Assert.Equal(Loc.Instance.Format("Drv_OfferText", "3.0.0.1", "4 MB"), Row(page, "Wi-Fi").OfferText);
    }

    /// <summary>A device outside the list stays after its update: the way back is in its menu.</summary>
    [Fact]
    public async Task AnotherDeviceStaysAfterItsUpdate()
    {
        var updates = new FakeUpdates { Offers = [Offer("printer", @"USB\VID_04A9&PID_1", "Printers")] };
        var page = await PageAsync(updates);
        await page.CheckDriversCommand.ExecuteAsync(null);
        await page.UpdateDriverCommand.ExecuteAsync(Row(page, "Office printer"));
        Assert.Equal((null, true), (Row(page, "Office printer").Offer, Row(page, "Office printer").CanGoBack));
        await page.GoBackDriverCommand.ExecuteAsync(Row(page, "Office printer"));
        Assert.Equal(["search", "install printer", $"back {Printer}"], updates.Calls);
    }

    [Fact]
    public async Task WithoutAnOfferThePageSaysWhereElseToLook()
    {
        var page = await PageAsync(new FakeUpdates());
        await page.CheckDriversCommand.ExecuteAsync(null);
        Assert.Equal(Loc.Instance["Drv_NoOffers"], page.DriverUpdatesText);
    }

    /// <summary>A Windows Update that is turned off is named; any other failure comes with its code, and the button works again.</summary>
    [Theory]
    [InlineData(unchecked((int)0x80070422), "Drv_CheckOff", null)]
    [InlineData(unchecked((int)0x8024402C), "Drv_CheckFailed", "0x8024402C")]
    public async Task AFailedQuestionSaysWhy(int code, string key, string? shown)
    {
        var page = await PageAsync(new FakeUpdates { Fails = new COMException("no", code) });
        await page.CheckDriversCommand.ExecuteAsync(null);
        Assert.Equal(shown is null ? Loc.Instance[key] : Loc.Instance.Format(key, shown), page.DriverUpdatesText);
        Assert.False(page.IsCheckingDrivers);
        Assert.NotEmpty(page.Drivers);
    }

    [Fact]
    public async Task AnUpdateRunsAfterAYesAndIsInTheHistory()
    {
        var updates = new FakeUpdates { Offers = [Offer("wifi", @"PCI\VEN_8086&DEV_2725")], Result = new(DriverChange.Restart) };
        var page = await PageAsync(updates);
        await page.CheckDriversCommand.ExecuteAsync(null);
        _app.Dialogs.Answer = false;
        await page.UpdateDriverCommand.ExecuteAsync(Row(page, "Wi-Fi"));
        Assert.Equal(["search"], updates.Calls);

        _app.Dialogs.Answer = true;
        await page.UpdateDriverCommand.ExecuteAsync(Row(page, "Wi-Fi"));
        Assert.Equal(["search", "install wifi"], updates.Calls);
        var (text, severity) = _app.Host.Results[^1];
        Assert.Equal(($"{Loc.Instance.Format("Drv_Updated", "Wi-Fi")} {Loc.Instance["Drv_RestartNote"]}", InfoBarSeverity.Success), (text, severity));
        // The offer is taken: its button and the count go.
        Assert.Null(Row(page, "Wi-Fi").Offer);
        Assert.Null(page.DriverUpdatesText);
    }

    /// <summary>Windows' interface is bound only when it runs: whatever it throws then is said, and the page goes on working.</summary>
    [Fact]
    public async Task AnUnexpectedErrorWhileInstallingIsSaid()
    {
        var updates = new FakeUpdates { Offers = [Offer("wifi", @"PCI\VEN_8086&DEV_2725")], InstallFails = new Microsoft.CSharp.RuntimeBinder.RuntimeBinderException("no such method") };
        var page = await PageAsync(updates);
        await page.CheckDriversCommand.ExecuteAsync(null);
        await page.UpdateDriverCommand.ExecuteAsync(Row(page, "Wi-Fi"));
        Assert.Equal(InfoBarSeverity.Error, _app.Host.Results[^1].Severity);
        Assert.NotNull(Row(page, "Wi-Fi").Offer);
        Assert.False(page.IsWorking);
    }

    /// <summary>The question names the way back only where there is one: not for a device that has no driver yet.</summary>
    [Theory]
    [InlineData("Wi-Fi", @"PCI\VEN_8086&DEV_2725", true)]
    [InlineData("Ethernet", @"PCI\VEN_8086&DEV_15F3", false)]
    public async Task TheQuestionNamesTheWayBackOnlyWhereThereIsOne(string device, string hardware, bool named)
    {
        var page = await PageAsync(new FakeUpdates { Offers = [Offer("one", hardware)] });
        await page.CheckDriversCommand.ExecuteAsync(null);
        _app.Dialogs.Answer = false;
        await page.UpdateDriverCommand.ExecuteAsync(Row(page, device));
        Assert.Equal(named, _app.Dialogs.AskedTexts[^1].EndsWith(Loc.Instance["Drv_InstallBackNote"], StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFailedUpdateKeepsTheOfferAndNamesTheCode()
    {
        var page = await PageAsync(new FakeUpdates { Offers = [Offer("wifi", @"PCI\VEN_8086&DEV_2725")], Result = new(DriverChange.Failed, unchecked((int)0x80240017)) });
        await page.CheckDriversCommand.ExecuteAsync(null);
        await page.UpdateDriverCommand.ExecuteAsync(Row(page, "Wi-Fi"));
        Assert.Equal((Loc.Instance.Format("Drv_ChangeFailed", "Wi-Fi", "0x80240017"), InfoBarSeverity.Error), _app.Host.Results[^1]);
        Assert.NotNull(Row(page, "Wi-Fi").Offer);
    }

    /// <summary>Only a maker's driver has one before it; a graphics card's is left to its maker, a part of Windows to Windows.</summary>
    [Fact]
    public async Task GoingBackAsksTheDeviceItIsAbout()
    {
        var updates = new FakeUpdates { Result = new(DriverChange.NoPrevious) };
        var page = await PageAsync(updates);
        Assert.Equal(["Wi-Fi"], page.Drivers.Where(d => d.CanGoBack).Select(d => d.Device));
        await page.GoBackDriverCommand.ExecuteAsync(Row(page, "Graphics"));
        Assert.Empty(updates.Calls);
        await page.GoBackDriverCommand.ExecuteAsync(Row(page, "Wi-Fi"));
        Assert.Equal([$"back {Wifi}"], updates.Calls);
        Assert.Equal((Loc.Instance.Format("Drv_NoPrevious", "Wi-Fi"), InfoBarSeverity.Warning), _app.Host.Results[^1]);
    }

    [Theory]
    [InlineData(false, HistoryResult.Done, "Past_DriverUpdated")]
    [InlineData(false, HistoryResult.Failed, "Past_DriverNotUpdated")]
    [InlineData(true, HistoryResult.Done, "Past_DriverBack")]
    [InlineData(true, HistoryResult.Failed, "Past_DriverNotBack")]
    public void TheHistoryNamesTheDevice(bool back, HistoryResult result, string key) =>
        Assert.Equal(Loc.Instance.Format(key, "Wi-Fi"), HistoryText.Of(new DriverRecord { Device = "Wi-Fi", Back = back, Result = result }, "en"));
}
