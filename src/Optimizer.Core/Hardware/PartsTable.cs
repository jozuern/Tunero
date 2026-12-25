using System.Globalization;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;

namespace Optimizer.Core.Hardware;

/// <summary>What a row of "Do the parts run as they should?" is about.</summary>
public enum PartKind { MemorySpeed, MemoryChannels, GraphicsLink, ResizableBar, SsdLink, Monitor, MonitorSync, Network, Usb }

/// <summary>How a part runs, from the result of its check.</summary>
public enum PartState { Good, Look, Note, Unknown }

/// <summary>One part: how it runs now and what is possible in this PC.</summary>
/// <param name="Name">The part's own name; null for the memory.</param>
/// <param name="Now">A value or a label key ("@off"), for <see cref="Labels.Value"/>. So is <paramref name="Possible"/>.</param>
/// <param name="Finding">The result that explains the row.</param>
/// <param name="OtherEnd">It could do more, and the router, switch or cable sets the limit: no fault of this PC.</param>
public sealed record PartRow(PartKind Kind, string? Name, string Now, string Possible, PartState State, Finding Finding, bool OtherEnd = false);

/// <summary>
/// The table for somebody with a new PC: does each part run as fast as it can here? It repeats what the checks found and
/// judges nothing itself, so the table and the results can never say different things. What a check could not read stays
/// unknown, and a part no check speaks about has no row.
/// </summary>
public static class PartsTable
{
    /// <summary>In place of a value nobody read.</summary>
    public const string Unknown = "@unknown";

    public static IReadOnlyList<PartRow> Build(HardwareProfile p, IReadOnlyList<Finding> findings, CatalogData catalog)
    {
        var rows = new List<PartRow>();
        Finding? One(string id, string? key = null) => findings.FirstOrDefault(f => f.Id == id && (key is null || f.InstanceKey == key));

        if (One(XmpCheck.Id) is { } xmp)
            rows.Add(Row(PartKind.MemorySpeed, xmp, MemoryName(p.Memory), Mts(xmp, "configured"), Mts(xmp, "rated")));
        if (One(DualChannelCheck.Id) is { } dual)
        {
            var used = dual.Status switch
            {
                FindingStatus.Ok => p.Memory?.Modules.Select(m => RamSpeed.Channel(m, catalog)).Distinct().Count(),
                FindingStatus.Problem => 1,
                _ => null,
            };
            rows.Add(Row(PartKind.MemoryChannels, dual, null, Channels(used), Channels(used is null ? null : Math.Max(2, used.Value))));
        }
        foreach (var g in p.Gpus ?? [])
        {
            if (One(PcieLinkCheck.Id, g.PnpDeviceId) is { } link)
                rows.Add(Row(PartKind.GraphicsLink, link, g.ShortName, GraphicsNow(g, link), Link(Param(link, "gen"), g.CardLink?.MaxWidth?.ToString(CultureInfo.InvariantCulture))));
            // A card that has no Resizable BAR is missing nothing.
            if (One(RebarCheck.Id, g.PnpDeviceId) is { } rebar && rebar.Status != FindingStatus.Unsupported)
                rows.Add(Row(PartKind.ResizableBar, rebar, g.ShortName, rebar.Variant switch { "active" => "@on", "off" or "laptop" or "platform" => "@off", _ => Unknown },
                    rebar.Variant is "active" or "off" ? "@on" : Unknown));
        }
        foreach (var n in p.Extras?.NvmeLinks ?? [])
            if (One(NvmeLinkCheck.Id, n.PnpId) is { } nvme)
                rows.Add(Row(PartKind.SsdLink, nvme, n.Disk, Link(n.Link?.CurrentGen, n.Link?.CurrentWidth), Link(n.Link?.MaxGen, n.Link?.MaxWidth)));
        foreach (var d in p.Displays ?? [])
        {
            if (One(RefreshRateCheck.Id, d.GdiName) is { } refresh) rows.Add(Monitor(d, refresh, One(EdidRefreshCheck.Id, d.GdiName)));
            if (One(VrrCheck.Id, d.GdiName) is { Variant: not "fixed" } vrr)
                rows.Add(Row(PartKind.MonitorSync, vrr, d.FriendlyName,
                    vrr.Variant switch { "on" => "@on", "off" or "offForMonitor" => "@off", _ => Unknown }, vrr.Variant is "on" or "off" or "offForMonitor" or "notInEffect" ? "@on" : Unknown));
        }
        foreach (var n in p.Extras?.Nics ?? [])
            if (One(EthernetSpeedCheck.Id, n.Id) is { } lan)
                rows.Add(Row(PartKind.Network, lan, n.Description, Param(lan, "link") ?? Unknown, Param(lan, "max") ?? Unknown) with
                {
                    OtherEnd = lan.Status == FindingStatus.Ok && Param(lan, "link") != Param(lan, "max"),
                });
        if (One(UsbSpeedCheck.Id) is { Status: FindingStatus.Info } usb)
            rows.AddRange((p.Extras?.UsbDevices ?? []).Where(u => !u.AtFullSpeed).Select(u => Row(PartKind.Usb, usb, u.Name, "USB 2", "USB 3")));
        return rows;
    }

    private static PartRow Row(PartKind kind, Finding f, string? name, string now, string possible) => new(kind, name, now, possible, f.Status switch
    {
        FindingStatus.Ok => PartState.Good,
        FindingStatus.Problem => PartState.Look,
        FindingStatus.Info => PartState.Note,
        _ => PartState.Unknown,
    }, f);

    /// <summary>What Windows offers and what the monitor itself can do are two checks; the one with something to say decides.</summary>
    private static PartRow Monitor(DisplayInfo d, Finding refresh, Finding? edid)
    {
        var limited = refresh.Status == FindingStatus.Ok && edid?.Status is FindingStatus.Problem or FindingStatus.Info;
        var listed = limited ? Param(edid!, "nativeListed") ?? Param(edid!, "edidMax") : null;
        return Row(PartKind.Monitor, limited ? edid! : refresh, d.FriendlyName, Param(refresh, "current") is { } now ? $"{now} Hz" : $"{d.CurrentRefresh.Hz.ToString("0.##", CultureInfo.CurrentCulture)} Hz",
            listed is not null ? $"{listed} Hz" : !limited && Param(refresh, "max") is { } max and not "0" ? $"{max} Hz" : Unknown);
    }

    /// <summary>
    /// A card at rest lowers the generation to save power: its number only counts when it was measured under load or is
    /// already the highest. Otherwise only the lanes are named.
    /// </summary>
    private static string GraphicsNow(GpuInfo g, Finding link)
    {
        if (Param(link, "lanes") is not { } lanes) return Unknown;
        if (Param(link, "loadGen") is { } load) return Link(load, lanes);
        return Param(link, "gen") is { } gen && g.CardLink?.CurrentGen?.ToString(CultureInfo.InvariantCulture) == gen ? Link(gen, lanes)
            : lanes == "1" ? "@oneLane" : Labels.Compose("lanes", lanes);
    }

    private static string Link(int? gen, int? width) => Link(gen?.ToString(CultureInfo.InvariantCulture), width?.ToString(CultureInfo.InvariantCulture));

    private static string Link(string? gen, string? width) => gen is null || width is null or "0" ? Unknown : $"PCIe {gen}.0 x{width}";

    private static string Channels(int? count) => count switch { null or 0 => Unknown, 1 => "@oneChannel", { } n => Labels.Compose("channels", n.ToString(CultureInfo.InvariantCulture)) };

    private static string Mts(Finding f, string param) => Param(f, param) is { } mts ? $"{mts} MT/s" : Unknown;

    private static string? Param(Finding f, string name) => f.Params.GetValueOrDefault(name) is { Length: > 0 } value ? value : null;

    /// <summary>"2 x 16 GB DDR5"; null when the modules differ or are not known.</summary>
    internal static string? MemoryName(MemoryInfo? memory)
    {
        if (memory?.Modules is not { Count: > 0 } modules || modules.Any(m => m.CapacityBytes != modules[0].CapacityBytes || m.Type != modules[0].Type)) return null;
        var type = modules[0].Type == "Unknown" ? "" : " " + modules[0].Type;
        return string.Create(CultureInfo.InvariantCulture, $"{modules.Count} x {modules[0].CapacityBytes >> 30} GB{type}");
    }
}
