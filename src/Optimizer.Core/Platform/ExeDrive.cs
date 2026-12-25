using System.Buffers.Binary;
using Optimizer.Core.Interop;

namespace Optimizer.Core.Platform;

/// <summary>
/// Whether the drive an exe was started from belongs to this PC. A copy on a USB stick or a share is there for other PCs
/// too: the setup copies it and leaves it as it is.
/// </summary>
public static class ExeDrive
{
    /// <summary>
    /// STORAGE_BUS_TYPE of built-in drives: ATA, RAID, SAS, SATA, storage spaces, NVMe, storage-class memory and UFS. SCSI and
    /// virtual disks are left out: a case that speaks USB Attached SCSI may call itself that, and a virtual disk can lie on a stick.
    /// </summary>
    private static readonly int[] BuiltIn = [3, 8, 10, 11, 16, 17, 18, 19];

    /// <summary>
    /// True for a share, a removable drive, a drive on USB (hard disks in a case say they are fixed) or on another bus that
    /// leads out of the PC, and for a drive that cannot be read, such as a stick that was pulled out.
    /// </summary>
    public static bool IsPortable(string exe) => IsPortable(exe, Path.GetPathRoot(Environment.SystemDirectory), root => new DriveInfo(root).DriveType, BusOf);

    /// <param name="systemRoot">The root of the drive Windows runs from: it belongs to this PC whatever it is connected to.</param>
    /// <param name="bus">The bus of a drive (its letter), or null when it does not say.</param>
    internal static bool IsPortable(string exe, string? systemRoot, Func<string, DriveType> type, Func<char, int?> bus)
    {
        try
        {
            var full = Path.GetFullPath(exe);
            if (full.StartsWith(@"\\", StringComparison.Ordinal) || Path.GetPathRoot(full) is not { Length: 3 } root) return true;
            if (string.Equals(root, systemRoot, StringComparison.OrdinalIgnoreCase)) return false;
            return type(root) != DriveType.Fixed || bus(root[0]) is not { } known || !BuiltIn.Contains(known);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return true;
        }
    }

    /// <summary>BusType of the volume's STORAGE_DEVICE_DESCRIPTOR. The volume is opened without read or write access.</summary>
    private static int? BusOf(char letter)
    {
        const int descriptorSize = 40, busTypeOffset = 28;
        using var volume = Native.CreateFile($@"\\.\{letter}:", 0, Native.FileShareReadWrite, IntPtr.Zero, Native.OpenExisting, 0, IntPtr.Zero);
        if (volume.IsInvalid) return null;
        // STORAGE_PROPERTY_QUERY: StorageDeviceProperty and PropertyStandardQuery are both 0.
        var query = new byte[12];
        var answer = new byte[1024];
        return Native.DeviceIoControlBuffer(volume, Native.IoctlStorageQueryProperty, query, (uint)query.Length, answer, (uint)answer.Length, out var returned, IntPtr.Zero)
            && returned >= descriptorSize - 4 ? BinaryPrimitives.ReadInt32LittleEndian(answer.AsSpan(busTypeOffset)) : null;
    }
}
