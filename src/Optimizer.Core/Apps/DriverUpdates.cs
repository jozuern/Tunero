using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Optimizer.Core.Interop;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Apps;

/// <summary>A driver Windows Update has for a device of this PC and Windows has not installed.</summary>
/// <param name="Title">"Intel - net - 23.150.0.4" or "Intel net Driver Update (24.40.0.4)": the kind of driver and the version stand only here.</param>
/// <param name="HardwareId">The hardware or compatible ID the device must have for it.</param>
/// <param name="Class">Windows Update's own word for the kind: "Networking", "Video", "Extension".</param>
/// <param name="Date">The date the driver itself carries. Only for sorting: a Realtek driver of 2025 says 2016 (seen 2026-12-29).</param>
public sealed partial record DriverOffer(string Id, int Revision, string Title, string HardwareId, string Class, DateTime? Date, long Bytes)
{
    /// <summary>The version in the title; null when there is none.</summary>
    public Version? Version { get; } = Version.TryParse(VersionInTitle().Match(Title).Value, out var v) ? v : null;

    [GeneratedRegex(@"(?<![\d.])\d+(\.\d+){1,3}(?![\d.])", RegexOptions.RightToLeft)]
    private static partial Regex VersionInTitle();
}

/// <summary>How the installation of a driver, or going back to the one before it, ended.</summary>
public enum DriverChange
{
    Done,

    /// <summary>Done; Windows uses it after a restart.</summary>
    Restart,

    /// <summary>Windows Update does not have it any more.</summary>
    Gone,

    /// <summary>Windows kept no earlier driver for the device: it does so only when the device worked with it.</summary>
    NoPrevious,

    /// <summary>Windows installs something else right now.</summary>
    Busy,

    /// <summary>Windows wants a restart before it installs anything.</summary>
    RestartFirst,
    Failed,
}

/// <param name="Code">Windows' error code for <see cref="DriverChange.Failed"/>, 0 without one.</param>
public sealed record DriverChangeResult(DriverChange State, int Code = 0);

/// <summary>The drivers of Windows Update; tests give their own.</summary>
public interface IDriverUpdates
{
    /// <summary>Asks Windows Update (Microsoft) which drivers it has for this PC. Takes seconds to a minute; installs nothing.</summary>
    /// <exception cref="COMException">Windows Update did not answer.</exception>
    IReadOnlyList<DriverOffer> Search();

    /// <summary>Downloads and installs one driver. <paramref name="installing"/> is called when the download is done.</summary>
    DriverChangeResult Install(DriverOffer offer, Action installing);

    /// <summary>Puts the driver back that the device had before its last update.</summary>
    DriverChangeResult GoBack(string deviceId);
}

/// <summary>Which offer belongs to which device, and which ones Tunero leaves alone.</summary>
public static partial class DriverOffers
{
    /// <summary>
    /// The offer for a device with these hardware and compatible IDs (the most exact one first, as Windows lists them): the
    /// one with the most exact ID, and of those the newest.
    /// </summary>
    public static DriverOffer? For(IReadOnlyList<string> ids, IEnumerable<DriverOffer> offers) =>
        offers.Select(o => (Offer: o, Rank: IndexOf(ids, o.HardwareId))).Where(x => x.Rank >= 0)
            .OrderBy(x => x.Rank).ThenByDescending(x => x.Offer.Version).ThenByDescending(x => x.Offer.Date).Select(x => x.Offer).FirstOrDefault();

    private static int IndexOf(IReadOnlyList<string> ids, string id)
    {
        if (id.Length == 0) return -1;
        for (var i = 0; i < ids.Count; i++)
            if (string.Equals(ids[i], id, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    /// <summary>
    /// Whether the offer is shown for a device with this driver version (null: none to compare with, <see cref="MakersVersion"/>).
    /// Not firmware (Windows Update installs it by itself, and a failure can cost the device), and not the parts that only add
    /// to another driver (extensions, software components). A graphics card's driver only when it has none: its maker's is newer. Nothing older than what is installed.
    /// </summary>
    public static bool IsShown(DriverOffer offer, bool hasDriver, string? installed = null) =>
        !NoDriverOfItsOwn().IsMatch(offer.Class) && !NoDriverOfItsOwn().IsMatch(offer.Title) && !offer.HardwareId.StartsWith(@"UEFI\", StringComparison.OrdinalIgnoreCase)
        && !(hasDriver && offer.Class.ToUpperInvariant() is ("VIDEO" or "DISPLAY"))
        && !(hasDriver && offer.Version is { } version && Version.TryParse(installed, out var has) && version <= has);

    [GeneratedRegex(@"\b(Firmware|Extension|Software ?Component)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NoDriverOfItsOwn();

    /// <summary>
    /// The version of a maker's driver. Null for one that came with Windows: its version is Windows' own (10.0.26100.1), higher than
    /// most makers', and says nothing about theirs.
    /// </summary>
    public static string? MakersVersion(DriverRow driver) => IsFromMaker(driver) ? driver.Version : null;

    /// <summary>Windows names every driver that did not come with it oem1.inf, oem2.inf and so on.</summary>
    private static bool IsFromMaker(DriverRow driver) => driver.Inf?.StartsWith("oem", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// Whether going back is offered: for a maker's driver, not for a part of Windows, which has none before it. Not for
    /// graphics: NVIDIA advises against it (A.gpuResets), and a graphics driver is more than the part Windows would put back.
    /// </summary>
    public static bool CanGoBack(DriverRow driver) =>
        driver.Class != "DISPLAY" && IsFromMaker(driver);

    /// <summary>Windows Update's OperationResultCode: 2 is success; 3 (with errors) is none for a single driver.</summary>
    public static DriverChange StateOf(int code, bool restart) => code != 2 ? DriverChange.Failed : restart ? DriverChange.Restart : DriverChange.Done;
}

/// <summary>
/// Windows Update's documented programming interface (the Windows Update Agent, wuapi) and DiRollbackDriver (newdev.h). Drivers
/// come from Microsoft, and Windows itself decides which ones fit a device. Installing and going back need administrator rights.
/// </summary>
public sealed class WindowsDriverUpdates : IDriverUpdates
{
    private static readonly Guid SessionClass = new("4CB43D7F-7EEE-4906-8698-60DA1C38F2FE"), CollectionClass = new("13639463-00DB-4646-803D-528026140D88");

    /// <summary>The usual drivers and the ones Settings lists under "Optional updates", which a search leaves out unless asked.</summary>
    private const string Criteria = "(IsInstalled=0 and IsHidden=0 and Type='Driver') or (IsInstalled=0 and IsHidden=0 and Type='Driver' and DeploymentAction='OptionalInstallation')";

    private const int ErrorNoMoreItems = 259;

    public IReadOnlyList<DriverOffer> Search()
    {
        var offers = new List<DriverOffer>();
        foreach (dynamic update in Find(Session(), Criteria))
        {
            try
            {
                // Left to Windows Update: one whose license terms have to be accepted first. That a driver could ask questions while it
                // installs (CanRequestUserInput) says nothing: Windows Update marks every driver so (2026-12-29).
                if (!(bool)update.EulaAccepted) continue;
                var date = (DateTime)update.DriverVerDate;
                offers.Add(new DriverOffer((string)update.Identity.UpdateID, (int)update.Identity.RevisionNumber, (string)update.Title, (string?)update.DriverHardwareID ?? "",
                    (string?)update.DriverClass ?? "", date.Year < 1990 ? null : date.Date, (long)(decimal)update.MaxDownloadSize));
            }
            catch (Exception ex) when (ex is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or InvalidCastException)
            {
                Log.Warn("drivers", $"an update of Windows Update could not be read: {ex.Message}");
            }
        }
        Log.Info("drivers", $"Windows Update has {offers.Count} drivers: {string.Join("; ", offers.Select(o => $"{o.Title} ({o.Class}, {o.HardwareId})"))}");
        return offers.DistinctBy(o => o.Id).ToList();
    }

    public DriverChangeResult Install(DriverOffer offer, Action installing)
    {
        try
        {
            var com = Session();
            dynamic session = com;
            // Only the id of Windows Update's own answer goes into the query.
            var update = Find(com, $"UpdateID='{Guid.Parse(offer.Id)}' and RevisionNumber={offer.Revision} and IsInstalled=0").FirstOrDefault();
            if (update is null) return new(DriverChange.Gone);
            dynamic one = Create(CollectionClass);
            one.Add(update);

            var installer = session.CreateUpdateInstaller();
            if ((bool)installer.IsBusy) return new(DriverChange.Busy);
            if ((bool)installer.RebootRequiredBeforeInstallation) return new(DriverChange.RestartFirst);

            var downloader = session.CreateUpdateDownloader();
            downloader.Updates = one;
            var download = downloader.Download();
            if ((int)download.ResultCode != 2) return Failed("download", (int)download.HResult);

            installing();
            installer.Updates = one;
            var result = installer.Install();
            var state = DriverOffers.StateOf((int)result.ResultCode, (bool)result.RebootRequired);
            return state == DriverChange.Failed ? Failed("installation", (int)result.GetUpdateResult(0).HResult) : new(state);
        }
        catch (COMException ex)
        {
            return Failed("Windows Update", ex.HResult);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Failed("Windows Update", ex.HResult);
        }
    }

    public DriverChangeResult GoBack(string deviceId)
    {
        var set = NativeWrite.SetupDiCreateDeviceInfoList(IntPtr.Zero, IntPtr.Zero);
        if (set == NativeWrite.InvalidHandle) return Failed("device list", Marshal.GetLastPInvokeError());
        try
        {
            var device = new NativeWrite.SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<NativeWrite.SP_DEVINFO_DATA>() };
            if (!NativeWrite.SetupDiOpenDeviceInfoW(set, deviceId, IntPtr.Zero, 0, ref device)) return Failed("device", Marshal.GetLastPInvokeError());
            if (NativeWrite.DiRollbackDriver(set, ref device, IntPtr.Zero, NativeWrite.RollbackFlagNoUi, out var restart)) return new(restart ? DriverChange.Restart : DriverChange.Done);
            var error = Marshal.GetLastPInvokeError();
            return error == ErrorNoMoreItems ? new(DriverChange.NoPrevious) : Failed("going back", error);
        }
        finally
        {
            NativeWrite.SetupDiDestroyDeviceInfoList(set);
        }
    }

    private static DriverChangeResult Failed(string what, int code)
    {
        Log.Warn("drivers", $"{what} failed: 0x{code:X8} {new Win32Exception(code).Message}");
        return new(DriverChange.Failed, code);
    }

    private static object Session()
    {
        var session = Create(SessionClass);
        ((dynamic)session).ClientApplicationID = "Tunero";
        return session;
    }

    // Objects and not "dynamic" in and out: with one the compiler would look for the list's methods only when it runs.
    private static List<object> Find(object session, string criteria)
    {
        dynamic result = ((dynamic)session).CreateUpdateSearcher().Search(criteria);
        // 3 is "with errors": what was found is still right. 4 and 5 are a failure without an exception.
        if ((int)result.ResultCode is not (2 or 3)) throw new COMException($"search ended with {(int)result.ResultCode}");
        var found = new List<object>();
        for (var i = 0; i < (int)result.Updates.Count; i++) found.Add(result.Updates.Item(i));
        return found;
    }

    private static object Create(Guid cls) => Activator.CreateInstance(Type.GetTypeFromCLSID(cls, throwOnError: true)!)!;
}
