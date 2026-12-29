using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Apps;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>
/// Drivers tab: asks Windows Update for drivers (started by the user), installs the one for a device and goes back to the
/// driver before it. One device at a time: a driver that works needs no update.
/// </summary>
public sealed partial class AppsViewModel
{
    /// <summary>Windows Update and going back; tests give their own.</summary>
    internal IDriverUpdates DriverUpdates { get; init; } = new WindowsDriverUpdates();

    /// <summary>Reads a device's hardware and compatible IDs; tests give their own.</summary>
    internal Func<string, IReadOnlyList<string>> ReadDeviceIds { get; init; } = DriverInventory.DeviceIds;

    /// <summary>What Windows Update has, by the device it is for; empty before the first question.</summary>
    private Dictionary<string, DriverOffer> _offers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Finds the devices with one of these hardware IDs; tests give their own.</summary>
    internal Func<IReadOnlySet<string>, IReadOnlyList<DriverRow>> ReadDevicesWithIds { get; init; } = DriverInventory.WithIds;

    /// <summary>
    /// Devices Windows Update has a driver for and the list leaves out (a printer, a webcam), and those that got one: they stay, so
    /// their menu can go back.
    /// </summary>
    private IReadOnlyList<DriverRow> _otherDevices = [];

    /// <summary>The hardware IDs of everything Windows Update offered, to read those devices again after a change.</summary>
    private HashSet<string> _offeredIds = new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> _changedDevices = new(StringComparer.OrdinalIgnoreCase);

    [ObservableProperty] private bool _isCheckingDrivers;

    /// <summary>What came of the question to Windows Update; null before it.</summary>
    [ObservableProperty] private string? _driverUpdatesText;

    private Func<string>? _driverUpdatesSay;

    /// <summary>Installing a driver needs administrator rights, which only a copy started without them lacks.</summary>
    public bool CanChangeDrivers => services.Elevation.IsElevated;

    private void SayDriverUpdates(Func<string>? say)
    {
        _driverUpdatesSay = say;
        DriverUpdatesText = say?.Invoke();
    }

    [RelayCommand]
    private async Task CheckDriversAsync()
    {
        if (IsCheckingDrivers) return;
        IsCheckingDrivers = true;
        SayDriverUpdates(() => Loc.Instance["Drv_Checking"]);
        try
        {
            var listed = (_drivers ?? []).Select(d => (Id: d.DeviceId, HasDriver: true, Version: DriverOffers.MakersVersion(d)))
                .UnionBy((_problemDevices ?? []).Select(d => (Id: d.InstanceId, HasDriver: !d.HasNoDriver, Version: (string?)null)), d => d.Id, StringComparer.OrdinalIgnoreCase).ToList();
            (_offers, _otherDevices, _offeredIds) = await Task.Run(() =>
            {
                var found = DriverUpdates.Search();
                var ids = found.Select(o => o.HardwareId).Where(id => id.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var others = OthersOf(ReadDevicesWithIds(ids), listed.Select(d => d.Id));
                return (Match(found, [.. listed, .. others.Select(d => (d.DeviceId, d.Inf is not null, DriverOffers.MakersVersion(d)))], ReadDeviceIds), others, ids);
            });
            SayOffers(orNone: true);
            ShowDrivers(_drivers ?? []);
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            Log.Warn("drivers", $"Windows Update not asked: 0x{ex.HResult:X8} {ex.Message}");
            SayDriverUpdates(() => ex.HResult == ServiceDisabled ? Loc.Instance["Drv_CheckOff"] : Loc.Instance.Format("Drv_CheckFailed", $"0x{ex.HResult:X8}"));
        }
        finally
        {
            IsCheckingDrivers = false;
        }
    }

    /// <summary>ERROR_SERVICE_DISABLED: the Windows Update service was turned off.</summary>
    private const int ServiceDisabled = unchecked((int)0x80070422);

    private static IReadOnlyList<DriverRow> OthersOf(IReadOnlyList<DriverRow> found, IEnumerable<string> listed) =>
        [.. found.ExceptBy(listed, d => d.DeviceId, StringComparer.OrdinalIgnoreCase).OrderBy(d => d.Device, StringComparer.CurrentCultureIgnoreCase)];

    private static Dictionary<string, DriverOffer> Match(IReadOnlyList<DriverOffer> found, IEnumerable<(string Id, bool HasDriver, string? Version)> devices,
        Func<string, IReadOnlyList<string>> idsOf)
    {
        var offers = new Dictionary<string, DriverOffer>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, hasDriver, version) in devices)
            if (DriverOffers.For(idsOf(id), found.Where(o => DriverOffers.IsShown(o, hasDriver, version))) is { } offer) offers[id] = offer;
        return offers;
    }

    private void SayOffers(bool orNone)
    {
        var count = _offers.Values.DistinctBy(o => o.Id).Count();
        SayDriverUpdates(count > 0 ? () => Loc.Instance.Format("Drv_Offers", count) : orNone ? () => Loc.Instance["Drv_NoOffers"] : null);
    }

    /// <summary>The rows below the list: other devices with an offer or a driver from here.</summary>
    private void ShowOtherDevices()
    {
        var first = true;
        foreach (var d in _otherDevices.Where(d => _offers.ContainsKey(d.DeviceId) || _changedDevices.Contains(d.DeviceId)))
        {
            Drivers.Add(new DriverItem(d.Device, "", d.Provider ?? "", d.Version ?? "", "", "", false)
            {
                GroupHeader = first ? Loc.Instance["Drv_GroupOffers"] : null,
                Page = this,
                DeviceId = d.DeviceId,
                NeedsDriver = d.Inf is null,
                Offer = _offers.GetValueOrDefault(d.DeviceId),
                CanGoBack = DriverOffers.CanGoBack(d),
            });
            first = false;
        }
    }

    [RelayCommand]
    private async Task UpdateDriverAsync(object? item)
    {
        if (item is not DriverItem { Offer: { } offer } row || RefusedAsBusy()) return;
        var t = Loc.Instance;
        var text = t.Format("Drv_InstallText", offer.Title, ByteSize.Format(offer.Bytes));
        // A device without a driver has none to go back to.
        if (!row.NeedsDriver) text += $" {t["Drv_InstallBackNote"]}";
        if (!dialogs.Ask(t.Format("Drv_InstallTitle", row.Device), text, t[row.InstallKey])) return;
        var changed = await ChangeDriverAsync(row, back: false, t["Work_Driver"], scope =>
        {
            IProgress<string> onUi = new Progress<string>(scope.Indeterminate);
            scope.Indeterminate(t["Work_DriverDownload"]);
            return () => DriverUpdates.Install(offer, () => onUi.Report(t["Work_DriverInstall"]));
        });
        if (changed is DriverChange.Done or DriverChange.Restart or DriverChange.Gone)
        {
            foreach (var id in _offers.Where(o => o.Value.Id == offer.Id).Select(o => o.Key).ToList()) _offers.Remove(id);
            _changedDevices.Add(row.DeviceId);
            SayOffers(orNone: false);
        }
        await ReadAgainAfterAChangeAsync();
    }

    /// <summary>
    /// Developer aid for screenshots (--pm-demo drivers): made-up drivers, one device without any and what Windows Update has for
    /// two of them. Nothing is read, asked or installed.
    /// </summary>
    public void UseDriverDemo()
    {
        var today = DateTime.Today;
        _driverDemo = ([
            new DriverRow("NVIDIA GeForce RTX 5070", "DISPLAY", "NVIDIA", "NVIDIA", "32.0.16.1047", today.AddDays(-40), "oem1.inf", "1"),
            new DriverRow("Intel(R) Wi-Fi 7 BE200 320MHz", "NET", "Intel", "Intel Corporation", "23.60.1.2", today.AddYears(-3), "oem2.inf", "2"),
            new DriverRow("Realtek(R) Audio", "MEDIA", "Realtek Semiconductor Corp.", "Realtek", "6.0.9618.1", today.AddDays(-400), "oem3.inf", "3"),
            new DriverRow("Standard NVM Express Controller", "SCSIADAPTER", "Microsoft", "Microsoft", "10.0.26100.1", null, "stornvme.inf", "4"),
        ], [new Optimizer.Core.Hardware.Probes.ProblemDevice("5", "Ethernet Controller", Optimizer.Core.Hardware.Probes.DeviceUse.Network, 28, "PCI 8086:15F3")]);
        _offers = new(StringComparer.OrdinalIgnoreCase)
        {
            ["2"] = new("a", 1, "Intel net Driver Update (24.40.0.4)", "2", "Networking", null, 23L << 20),
            ["5"] = new("b", 1, "Intel - net - 2.1.4.3", "5", "Networking", null, 1L << 20),
        };
        SayDriverUpdates(() => Loc.Instance.Format("Drv_Offers", 2));
    }

    private (IReadOnlyList<DriverRow> Drivers, IReadOnlyList<Optimizer.Core.Hardware.Probes.ProblemDevice> Problems)? _driverDemo;

    /// <summary>For the driver that made things worse: the one Windows kept from before the last update.</summary>
    [RelayCommand]
    private async Task GoBackDriverAsync(object? item)
    {
        if (item is not DriverItem { CanGoBack: true } row || RefusedAsBusy()) return;
        var t = Loc.Instance;
        if (!dialogs.Ask(t.Format("Drv_BackTitle", row.Device), t["Drv_BackText"], t["Drv_BackButton"])) return;
        await ChangeDriverAsync(row, back: true, t["Work_DriverBack"], _ => () => DriverUpdates.GoBack(row.DeviceId));
        await ReadAgainAfterAChangeAsync();
    }

    private async Task ReadAgainAfterAChangeAsync()
    {
        var known = _otherDevices.Select(d => d.DeviceId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (known.Count > 0) _otherDevices = await Task.Run(() => ReadDevicesWithIds(_offeredIds).Where(d => known.Contains(d.DeviceId)).ToList());
        await LoadDriversAsync();
    }

    /// <summary>One driver change with a restore point before it (where System Protection is on), its history line and its result.</summary>
    private async Task<DriverChange?> ChangeDriverAsync(DriverItem row, bool back, string title, Func<WorkProgress.Scope, Func<DriverChangeResult>> change)
    {
        DriverChange? state = null;
        await RunWorkAsync(back ? "driver back" : "driver update", title, async scope =>
        {
            if (await Task.Run(services.RestorePoints.IsEnabled) == true)
            {
                scope.Indeterminate(Loc.Instance["Work_RestorePoint"]);
                if (!await services.RestorePoints.CreateAsync(Loc.Instance["Drv_RestorePointName"])) Log.Warn("drivers", "no restore point before the driver change");
            }
            var run = change(scope);
            var result = await Task.Run(run);
            state = result.State;
            // Nothing was tried where Windows has no such driver, or asks for a restart or to wait first.
            if (result.State is DriverChange.Done or DriverChange.Restart or DriverChange.Failed)
                services.History.DriverChanged(row.Device, back, ok: result.State != DriverChange.Failed);
            Owner.ShowResult(ResultText(row.Device, back, result), result.State switch
            {
                DriverChange.Done or DriverChange.Restart => InfoBarSeverity.Success,
                DriverChange.Failed => InfoBarSeverity.Error,
                _ => InfoBarSeverity.Warning,
            });
        }, slow: true);
        return state;
    }

    internal static string ResultText(string device, bool back, DriverChangeResult result)
    {
        var t = Loc.Instance;
        var done = t.Format(back ? "Drv_WentBack" : "Drv_Updated", device);
        return result.State switch
        {
            DriverChange.Done => done,
            DriverChange.Restart => $"{done} {t["Drv_RestartNote"]}",
            DriverChange.Gone => t.Format("Drv_Gone", device),
            DriverChange.NoPrevious => t.Format("Drv_NoPrevious", device),
            DriverChange.Busy => t["Drv_Busy"],
            DriverChange.RestartFirst => t["Drv_RestartFirst"],
            _ => t.Format("Drv_ChangeFailed", device, $"0x{result.Code:X8}"),
        };
    }
}
