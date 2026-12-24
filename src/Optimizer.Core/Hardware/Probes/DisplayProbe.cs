using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Optimizer.Core.Catalog;
using Optimizer.Core.Interop;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Hardware.Probes;

/// <summary>
/// Active displays via the CCD API: exact rational refresh rates, target -> monitor device path -> EDID,
/// adapter per target. The registry keeps EDIDs of every monitor ever connected, so only mapped EDIDs are used.
/// </summary>
public static class DisplayProbe
{
    private const int ErrorInsufficientBuffer = 122;

    /// <summary>The name of a display that reports none (often a laptop panel); the System info page writes its own then.</summary>
    public const string UnnamedDisplay = "Display";

    /// <summary>
    /// The active paths and their modes. Throws when Windows does not tell: an empty list means that no display is active,
    /// and checks would conclude from it that nothing is connected to a graphics card.
    /// </summary>
    internal static (Native.DISPLAYCONFIG_PATH_INFO[] Paths, Native.DISPLAYCONFIG_MODE_INFO[] Modes) ActivePaths(bool remoteSession)
    {
        // In a Remote Desktop session Windows refuses the query or names only the remote display, never the PC's own monitors.
        if (remoteSession) throw new InvalidOperationException("the monitors of this PC cannot be read in a Remote Desktop session");
        // A display that is added or removed between the two calls (or the refresh-rate change a tweak just made) makes
        // the second one report ERROR_INSUFFICIENT_BUFFER: the sizes are read again, as the API documentation advises.
        for (var attempt = 0; ; attempt++)
        {
            var error = Native.GetDisplayConfigBufferSizes(Native.QdcOnlyActivePaths, out var pathCount, out var modeCount);
            if (error != 0) throw new Win32Exception(error);
            var paths = new Native.DISPLAYCONFIG_PATH_INFO[pathCount];
            var modes = new Native.DISPLAYCONFIG_MODE_INFO[modeCount];
            error = Native.QueryDisplayConfig(Native.QdcOnlyActivePaths, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
            if (error == 0) return (paths[..(int)pathCount], modes[..(int)modeCount]);
            if (error != ErrorInsufficientBuffer || attempt == 2) throw new Win32Exception(error);
        }
    }

    private static bool IsRemoteSession => Native.GetSystemMetrics(Native.SmRemoteSession) != 0;

    /// <summary>The GDI name of a path's source ("\\.\DISPLAY1").</summary>
    private static string SourceName(Native.LUID adapter, uint id)
    {
        var name = new Native.DISPLAYCONFIG_SOURCE_DEVICE_NAME
        {
            header = Header(Native.DeviceInfoGetSourceName, Marshal.SizeOf<Native.DISPLAYCONFIG_SOURCE_DEVICE_NAME>(), adapter, id),
        };
        Native.DisplayConfigGetDeviceInfo(ref name);
        return name.viewGdiDeviceName ?? "";
    }

    private static Native.DISPLAYCONFIG_TARGET_DEVICE_NAME TargetName(Native.LUID adapter, uint id)
    {
        var name = new Native.DISPLAYCONFIG_TARGET_DEVICE_NAME
        {
            header = Header(Native.DeviceInfoGetTargetName, Marshal.SizeOf<Native.DISPLAYCONFIG_TARGET_DEVICE_NAME>(), adapter, id),
        };
        Native.DisplayConfigGetDeviceInfo(ref name);
        return name;
    }

    /// <summary>The GDI name the monitor with this device path has now; null when it is not active.</summary>
    public static string? NameOf(string monitorDevicePath)
    {
        foreach (var path in ActivePaths(IsRemoteSession).Paths)
            if (string.Equals(TargetName(path.targetInfo.adapterId, path.targetInfo.id).monitorDevicePath, monitorDevicePath, StringComparison.OrdinalIgnoreCase) &&
                SourceName(path.sourceInfo.adapterId, path.sourceInfo.id) is { Length: > 0 } name) return name;
        return null;
    }

    public static List<DisplayInfo> Read(CatalogData catalog)
    {
        var result = new List<DisplayInfo>();
        var (paths, modes) = ActivePaths(IsRemoteSession);
        foreach (var path in paths)
        {
            var src = path.sourceInfo;
            var tgt = path.targetInfo;
            var targetName = TargetName(tgt.adapterId, tgt.id);

            var adapterName = new Native.DISPLAYCONFIG_ADAPTER_NAME
            {
                header = Header(Native.DeviceInfoGetAdapterName, Marshal.SizeOf<Native.DISPLAYCONFIG_ADAPTER_NAME>(), tgt.adapterId, 0),
            };
            Native.DisplayConfigGetDeviceInfo(ref adapterName);

            var (hdrSupported, hdrEnabled, color) = ReadColor(tgt.adapterId, tgt.id);

            int width = 0, height = 0;
            var primary = false;
            if (src.modeInfoIdx < modes.Length && modes[src.modeInfoIdx].infoType == Native.ModeInfoTypeSource)
            {
                width = (int)modes[src.modeInfoIdx].sourceWidth;
                height = (int)modes[src.modeInfoIdx].sourceHeight;
                // The primary display's desktop starts at (0,0) (DISPLAYCONFIG_SOURCE_MODE.position).
                primary = modes[src.modeInfoIdx].sourcePositionX == 0 && modes[src.modeInfoIdx].sourcePositionY == 0;
            }

            var gdi = SourceName(src.adapterId, src.id);
            var modeList = EnumModes(gdi);
            var maxAtRes = modeList.Where(m => m.Width == width && m.Height == height).Select(m => m.RefreshHz).DefaultIfEmpty(0).Max();

            var adapterPath = adapterName.adapterDevicePath ?? "";
            var vendor = GpuProbe.VendorFromPnp(adapterPath, catalog);
            var edid = ReadEdid(targetName.monitorDevicePath);

            result.Add(new DisplayInfo(
                gdi,
                string.IsNullOrWhiteSpace(targetName.monitorFriendlyDeviceName)
                    ? edid?.Name is { } edidName && !string.IsNullOrWhiteSpace(edidName) ? edidName : UnnamedDisplay
                    : targetName.monitorFriendlyDeviceName,
                targetName.monitorDevicePath ?? "",
                IsInternalOutput(tgt.outputTechnology),
                tgt.outputTechnology,
                width,
                height,
                new RefreshRate(tgt.refreshRate.Numerator, tgt.refreshRate.Denominator),
                maxAtRes,
                modeList,
                adapterPath,
                vendor,
                null,
                hdrSupported,
                hdrEnabled,
                edid) { IsPrimary = primary, Color = color });
        }
        return result;
    }

    /// <summary>
    /// HDR supported and on, and the color format sent to the display. The second version of the query (24H2 and later) names HDR itself; the first one only knows
    /// "advanced color", which also covers an SDR display with Auto Color Management (wide color gamut) on, so there an
    /// active advanced color counts as HDR only when wide color is not what is enforced (bit 2), and "supported" stays approximate.
    /// </summary>
    private static (bool HdrSupported, bool HdrEnabled, ColorFormat? Color) ReadColor(Native.LUID adapter, uint target)
    {
        var info2 = new Native.DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2
        {
            header = Header(Native.DeviceInfoGetAdvancedColorInfo2, Marshal.SizeOf<Native.DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2>(), adapter, target),
        };
        if (Native.DisplayConfigGetDeviceInfo(ref info2) == 0)
        {
            var (supported, enabled) = HdrFromInfo2(info2.value, info2.activeColorMode);
            return (supported, enabled, Color(info2.colorEncoding, info2.bitsPerColorChannel));
        }
        var info = new Native.DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO
        {
            header = Header(Native.DeviceInfoGetAdvancedColorInfo, Marshal.SizeOf<Native.DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO>(), adapter, target),
        };
        if (Native.DisplayConfigGetDeviceInfo(ref info) != 0) return (false, false, null);
        var hdr = HdrFromInfo1(info.value);
        return (hdr.Supported, hdr.Enabled, Color(info.colorEncoding, info.bitsPerColorChannel));
    }

    /// <summary>Null for a value Windows does not define, and for 0 bits, which means that the driver did not say.</summary>
    internal static ColorFormat? Color(uint encoding, uint bits) =>
        encoding <= (uint)ColorEncoding.Intensity && bits is > 0 and <= 16 ? new ColorFormat((ColorEncoding)encoding, (int)bits) : null;

    /// <summary>DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2: bit 4 highDynamicRangeSupported, and the active color mode is HDR.</summary>
    public static (bool Supported, bool Enabled) HdrFromInfo2(uint value, uint activeColorMode) =>
        ((value & 0x10) != 0, activeColorMode == Native.AdvancedColorModeHdr);

    /// <summary>DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO: bit 0 supported, bit 1 enabled, bit 2 wide color enforced (not HDR).</summary>
    public static (bool Supported, bool Enabled) HdrFromInfo1(uint value) =>
        ((value & 0x1) != 0, (value & 0x2) != 0 && (value & 0x4) == 0);

    /// <summary>DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY values for embedded DisplayPort and embedded UDI.</summary>
    public const uint OutputDisplayPortEmbedded = 11, OutputUdiEmbedded = 13;

    /// <summary>
    /// Built-in panel: drivers report either ..._INTERNAL or the embedded DisplayPort/UDI values for it; Microsoft says
    /// callers should treat the embedded values as internal (DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY remarks).
    /// </summary>
    public static bool IsInternalOutput(uint outputTechnology) =>
        outputTechnology is Native.OutputTechnologyInternal or OutputDisplayPortEmbedded or OutputUdiEmbedded;

    private static Native.DISPLAYCONFIG_DEVICE_INFO_HEADER Header(uint type, int size, Native.LUID adapter, uint id) =>
        new() { type = type, size = (uint)size, adapterId = adapter, id = id };

    private static List<DisplayMode> EnumModes(string gdiName)
    {
        var list = new HashSet<DisplayMode>();
        if (string.IsNullOrEmpty(gdiName)) return [];
        var dm = new Native.DEVMODE { dmDeviceName = "", dmFormName = "", dmSize = (ushort)Marshal.SizeOf<Native.DEVMODE>() };
        for (var i = 0; Native.EnumDisplaySettingsEx(gdiName, i, ref dm, 0); i++)
        {
            if ((dm.dmDisplayFlags & Native.DmInterlaced) != 0) continue;
            // 0 and 1 Hz mean "the hardware's default rate", not a rate that could be chosen.
            if (dm.dmDisplayFrequency <= 1) continue;
            list.Add(new DisplayMode((int)dm.dmPelsWidth, (int)dm.dmPelsHeight, (int)dm.dmDisplayFrequency, (int)dm.dmBitsPerPel));
        }
        return list.OrderByDescending(m => m.Width * m.Height).ThenByDescending(m => m.RefreshHz).ToList();
    }

    /// <summary>"\\?\DISPLAY#AOC2701#5&amp;x&amp;0&amp;UID4352#{guid}" -> "DISPLAY\AOC2701\5&amp;x&amp;0&amp;UID4352".</summary>
    public static string? MonitorPathToInstanceId(string? devicePath)
    {
        if (string.IsNullOrEmpty(devicePath)) return null;
        var p = devicePath.StartsWith(@"\\?\", StringComparison.Ordinal) ? devicePath[4..] : devicePath;
        var guid = p.LastIndexOf("#{", StringComparison.Ordinal);
        if (guid > 0) p = p[..guid];
        return p.Replace('#', '\\');
    }

    private static EdidInfo? ReadEdid(string? monitorDevicePath)
    {
        var instance = MonitorPathToInstanceId(monitorDevicePath);
        if (instance is null) return null;
        return Reg.HklmValue($@"SYSTEM\CurrentControlSet\Enum\{instance}\Device Parameters", "EDID") is byte[] edid ? ParseEdid(edid) : null;
    }

    /// <summary>
    /// EDID 1.x: manufacturer, product, name, range limits and preferred timing of the base block, and the modes the base
    /// and extension blocks list (<see cref="EdidTimings"/>).
    /// </summary>
    public static EdidInfo? ParseEdid(byte[] e)
    {
        if (e.Length < 128 || e[0] != 0x00 || e[1] != 0xFF || e[7] != 0x00) return null;
        var m = (e[8] << 8) | e[9];
        var mfg = new string([(char)('A' - 1 + ((m >> 10) & 0x1F)), (char)('A' - 1 + ((m >> 5) & 0x1F)), (char)('A' - 1 + (m & 0x1F))]);
        var product = (ushort)(e[10] | (e[11] << 8));
        string? name = null;
        int? minV = null, maxV = null, prefW = null, prefH = null;
        double? prefHz = null;
        for (var d = 54; d <= 108; d += 18)
        {
            if (e[d] != 0 || e[d + 1] != 0)
            {
                if (prefW is not null) continue; // first detailed timing = preferred
                var clock = (e[d] | (e[d + 1] << 8)) * 10_000.0;
                var hActive = e[d + 2] | ((e[d + 4] & 0xF0) << 4);
                var hBlank = e[d + 3] | ((e[d + 4] & 0x0F) << 8);
                var vActive = e[d + 5] | ((e[d + 7] & 0xF0) << 4);
                var vBlank = e[d + 6] | ((e[d + 7] & 0x0F) << 8);
                var total = (double)(hActive + hBlank) * (vActive + vBlank);
                prefW = hActive;
                prefH = vActive;
                prefHz = total > 0 ? Math.Round(clock / total, 2) : null;
                continue;
            }
            var tag = e[d + 3];
            if (tag == 0xFC)
            {
                name = Encoding.ASCII.GetString(e, d + 5, 13).Split('\n')[0].Trim();
            }
            else if (tag == 0xFD)
            {
                var flags = e[d + 4];
                minV = e[d + 5] + ((flags & 0x01) != 0 ? 255 : 0);
                maxV = e[d + 6] + ((flags & 0x02) != 0 ? 255 : 0);
            }
        }
        // Byte 18/19 = EDID version/revision; byte 24 bit 0 means "continuous frequency" only in EDID 1.4.
        var continuous = e[18] == 1 && e[19] >= 4 && (e[24] & 0x01) != 0;
        return new EdidInfo(mfg, product, name, minV, maxV, prefW, prefH, prefHz)
        {
            ContinuousFrequency = continuous, Timings = EdidTimings.Read(e, out var missing), ExtensionsMissing = missing,
        };
    }
}
