using System.Runtime.InteropServices;
using Optimizer.Core.Interop;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Hardware.Probes;

public static class FirmwareProbe
{
    /// <param name="previous">
    /// The last result, after a change made by this app: TPM, BIOS, board, system disk style and drive encryption are taken
    /// from it (no change of the app can alter them, and Win32_Tpm alone takes most of a second). Secure Boot and the virtualization
    /// based security state are read again.
    /// </param>
    public static FirmwareInfo Read(FirmwareInfo? previous = null)
    {
        var isUefi = Native.GetFirmwareType(out var type) && type == Native.FirmwareTypeUefi;

        var secureBoot = Reg.HklmInt(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled") switch
        {
            1 => TriState.Yes,
            0 => TriState.No,
            _ => isUefi ? TriState.Unknown : TriState.No,
        };

        // The WMI queries go to different namespaces and each one costs a connection: they run side by side. Slow parts
        // are logged: elevated, Win32_Tpm takes most of a second (its provider asks the TPM for every property).
        static Task<T> Timed<T>(string part, Func<T> read) => Task.Run(() =>
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                return read();
            }
            finally
            {
                if (watch.ElapsedMilliseconds > 250) Logging.Log.Debug("scan", $"firmware/{part} took {watch.ElapsedMilliseconds} ms");
            }
        });
        var deviceGuard = Timed("deviceguard", ReadDeviceGuard);
        if (previous is not null)
        {
            var (vbsNow, hvciNow, credGuardNow, mbecNow, dmaNow, stackNow) = deviceGuard.Result;
            return previous with
            {
                SecureBoot = secureBoot, VbsStatus = vbsNow, HvciRunning = hvciNow, CredentialGuardRunning = credGuardNow,
                MbecAvailable = mbecNow, DmaProtectionAvailable = dmaNow, StackProtection = stackNow,
            };
        }
        var tpm = Timed("tpm", ReadTpm);
        var bios = Timed("bios", () => Row("SELECT Manufacturer, SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS"));
        var board = Timed("board", () => Row("SELECT Manufacturer, Product FROM Win32_BaseBoard"));
        var style = Timed("diskstyle", ReadSystemDiskStyle);
        var encryption = Timed("encryption", ReadEncryption);
        Task.WaitAll(tpm, deviceGuard, bios, board, style, encryption);

        var (tpmPresent, tpmSpec, tpmReady, tpmMaker) = tpm.Result;
        var (vbs, hvci, credGuard, mbec, dma, stack) = deviceGuard.Result;
        return new FirmwareInfo(isUefi, secureBoot, tpmPresent, tpmSpec, tpmReady, vbs, hvci, credGuard, mbec, dma,
            bios.Result.Str("Manufacturer"), bios.Result.Str("SMBIOSBIOSVersion"), bios.Result.Date("ReleaseDate"),
            board.Result.Str("Manufacturer"), board.Result.Str("Product"), style.Result)
        {
            TpmManufacturer = tpmMaker,
            SystemDriveEncryption = encryption.Result,
            StackProtection = stack,
        };
    }

    /// <summary>
    /// Whether the Windows drive is encrypted (Win32_EncryptableVolume, administrator rights). Only its two states are
    /// used: the recovery key has a method of its own, which this app never calls. Every failure is "unknown", never "off":
    /// the pages warn about the recovery key then.
    /// </summary>
    private static DriveEncryption ReadEncryption()
    {
        if (!DataPaths.ProcessIsElevated) return DriveEncryption.Unknown;
        try
        {
            var letter = Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\');
            var volume = Wmi.Query($"SELECT * FROM Win32_EncryptableVolume WHERE DriveLetter = '{letter}'", @"root\CIMV2\Security\MicrosoftVolumeEncryption").FirstOrDefault();
            return volume is null ? DriveEncryption.Unknown : Encryption(volume.Int("ConversionStatus"), volume.Int("ProtectionStatus"));
        }
        catch (Exception ex)
        {
            Logging.Log.Debug("scan", $"firmware/encryption: {ex.Message}");
            return DriveEncryption.Unknown;
        }
    }

    /// <summary>
    /// ProtectionStatus 0 alone says nothing: a drive that is not encrypted has it, and an encrypted one whose protection is
    /// paused too, so it is read together with ConversionStatus (0 decrypted, 1 encrypted, 2 to 5 on the way or stopped).
    /// </summary>
    internal static DriveEncryption Encryption(int? conversion, int? protection) => (conversion, protection) switch
    {
        (0, 0) => DriveEncryption.Off,
        (>= 1 and <= 5, 1) => DriveEncryption.On,
        (>= 1 and <= 5, 0) => DriveEncryption.NotProtected,
        _ => DriveEncryption.Unknown,
    };

    /// <summary>
    /// Win32_Tpm needs administrator rights; without them it only answers "access denied", after several seconds. Not
    /// elevated, the TPM Base Services (Tbsi_GetDeviceInfo, allowed for every user) give presence and version instead.
    /// </summary>
    private static (TriState Present, string? Spec, TriState Ready, string? Manufacturer) ReadTpm()
    {
        if (!DataPaths.ProcessIsElevated) return ReadTpmFromTbs();
        try
        {
            var tpm = Wmi.Query("SELECT IsEnabled_InitialValue, IsActivated_InitialValue, SpecVersion, ManufacturerIdTxt FROM Win32_Tpm", @"root\CIMV2\Security\MicrosoftTpm");
            if (tpm.Count == 0) return (TriState.No, null, TriState.Unknown, null);
            var ready = tpm[0].Bool("IsEnabled_InitialValue") == true && tpm[0].Bool("IsActivated_InitialValue") == true ? TriState.Yes : TriState.No;
            return (TriState.Yes, SpecVersion(tpm[0].Str("SpecVersion")), ready, tpm[0].Str("ManufacturerIdTxt") is { Length: > 0 } m ? m : null);
        }
        catch (Exception)
        {
            // TPM WMI provider missing: what TBS knows.
            return ReadTpmFromTbs();
        }
    }

    /// <summary>"2.0, 0, 1.59" -> "2.0"; null when the TPM does not tell (Win32_Tpm then says "Not Supported").</summary>
    internal static string? SpecVersion(string value) =>
        value.Split(',')[0].Trim() is { Length: > 0 } version && char.IsAsciiDigit(version[0]) ? version : null;

    private static (TriState, string?, TriState, string?) ReadTpmFromTbs()
    {
        try
        {
            var info = new TpmDeviceInfo { StructVersion = 1 };
            var result = Tbsi_GetDeviceInfo((uint)Marshal.SizeOf<TpmDeviceInfo>(), ref info);
            if (result == TbsETpmNotFound) return (TriState.No, null, TriState.Unknown, null);
            if (result != 0) return (TriState.Unknown, null, TriState.Unknown, null);
            return (TriState.Yes, info.TpmVersion switch { 2 => "2.0", 1 => "1.2", _ => null }, TriState.Unknown, null);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return (TriState.Unknown, null, TriState.Unknown, null);
        }
    }

    private static (int Vbs, bool Hvci, bool CredentialGuard, bool Mbec, bool Dma, TriState StackProtection) ReadDeviceGuard()
    {
        try
        {
            var dg = Wmi.Query("SELECT * FROM Win32_DeviceGuard", @"root\Microsoft\Windows\DeviceGuard").FirstOrDefault();
            if (dg is null) return (-1, false, false, false, false, TriState.Unknown);
            var running = dg.IntArray("SecurityServicesRunning");
            var available = dg.IntArray("AvailableSecurityProperties");
            // Running: 1 = Credential Guard, 2 = memory integrity (HVCI), 5 = Kernel-mode Hardware-enforced Stack Protection
            // (6 = the same only as an audit, which blocks nothing). Available: 3 = DMA protection (IOMMU), 7 = Mode Based
            // Execution Control (Intel MBEC / AMD GMET).
            // https://learn.microsoft.com/en-us/windows/security/hardware-security/enable-virtualization-based-protection-of-code-integrity
            return (dg.Int("VirtualizationBasedSecurityStatus") ?? -1, running.Contains(2), running.Contains(1), available.Contains(7), available.Contains(3),
                running.Contains(5) ? TriState.Yes : TriState.No);
        }
        catch (Exception)
        {
            return (-1, false, false, false, false, TriState.Unknown);
        }
    }

    private static PartitionStyle ReadSystemDiskStyle()
    {
        try
        {
            var disk = Wmi.Query("SELECT PartitionStyle, IsBoot, IsSystem FROM MSFT_Disk", @"root\Microsoft\Windows\Storage")
                .FirstOrDefault(d => d.Bool("IsSystem") == true || d.Bool("IsBoot") == true);
            return disk?.Int("PartitionStyle") switch { 1 => PartitionStyle.Mbr, 2 => PartitionStyle.Gpt, _ => PartitionStyle.Unknown };
        }
        catch (Exception)
        {
            return PartitionStyle.Unknown;
        }
    }

    // Each query on its own: a failing BIOS or board query leaves those fields empty instead of losing the whole section.
    private static Dictionary<string, object?> Row(string wql)
    {
        try
        {
            return Wmi.Query(wql).FirstOrDefault() ?? [];
        }
        catch (Exception ex)
        {
            Logging.Log.Warn("scan", $"firmware: {wql}: {ex.Message}");
            return [];
        }
    }

    private const uint TbsETpmNotFound = 0x8028400F;

    /// <summary>TPM_DEVICE_INFO (tbs.h): structVersion 1; tpmVersion 1 = TPM 1.2, 2 = TPM 2.0.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct TpmDeviceInfo
    {
        public uint StructVersion;
        public uint TpmVersion;
        public uint TpmInterfaceType;
        public uint TpmImpRevision;
    }

    [DllImport("tbs.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint Tbsi_GetDeviceInfo(uint size, ref TpmDeviceInfo info);
}
