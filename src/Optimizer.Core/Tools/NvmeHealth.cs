using System.Buffers.Binary;
using Optimizer.Core.Interop;

namespace Optimizer.Core.Tools;

/// <summary>
/// The SMART / Health Information log of an NVMe drive (NVME_HEALTH_INFO_LOG), as far as the app uses it. Counters and
/// minutes are totals over the life of the drive; a counter that does not fit is null.
/// </summary>
public sealed record NvmeHealth(
    byte CriticalWarning,
    int? TemperatureC,
    int AvailableSparePercent,
    int SpareThresholdPercent,
    int PercentageUsed,
    long? BytesWritten,
    long? UnsafeShutdowns,
    long? MediaErrors,
    long WarningTemperatureMinutes,
    long CriticalTemperatureMinutes)
{
    /// <summary>
    /// The drive itself says that it can fail: its spare space is used up (bit 0), it became unreliable (2) or it only
    /// takes reads (3). Bit 4 is about a backup battery that drives for PCs do not have.
    /// </summary>
    public bool Failing => (CriticalWarning & 0b1101) != 0 || SpareThresholdPercent > 0 && AvailableSparePercent < SpareThresholdPercent;

    /// <summary>Bit 1 is also set for a drive that is too cold, which nobody can mean at 50 °C and more.</summary>
    public bool TooHotNow => (CriticalWarning & 0b0010) != 0 && TemperatureC >= 50;

    private const int DescriptorSize = 8, DataOffset = 40, LogSize = 512, BufferSize = DescriptorSize + DataOffset + LogSize;

    /// <summary>
    /// The log of physical drive <paramref name="number"/>, asked for with IOCTL_STORAGE_QUERY_PROPERTY as Microsoft documents
    /// it ("Working with NVMe drives"). The drive is opened without read or write access. Null when it does not answer (a
    /// drive behind a USB adapter or a RAID driver): unknown, never healthy.
    /// </summary>
    public static NvmeHealth? Read(int number)
    {
        using var drive = Native.CreateFile($@"\\.\PhysicalDrive{number}", 0, Native.FileShareReadWrite, IntPtr.Zero, Native.OpenExisting, 0, IntPtr.Zero);
        if (drive.IsInvalid) return null;
        var answer = new byte[BufferSize];
        return Native.DeviceIoControlBuffer(drive, Native.IoctlStorageQueryProperty, Request(), BufferSize, answer, BufferSize, out var returned, IntPtr.Zero)
            ? Parse(answer.AsSpan(0, (int)Math.Min(returned, BufferSize))) : null;
    }

    /// <summary>STORAGE_PROPERTY_QUERY with a STORAGE_PROTOCOL_SPECIFIC_DATA that asks for log page 2.</summary>
    private static byte[] Request()
    {
        const int deviceProtocolSpecificProperty = 50, protocolNvme = 3, dataTypeLogPage = 2, logPageHealth = 2;
        var request = new byte[BufferSize];
        void Set(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(request.AsSpan(at), value);
        Set(0, deviceProtocolSpecificProperty);
        Set(8, protocolNvme);
        Set(12, dataTypeLogPage);
        Set(16, logPageHealth);
        Set(24, DataOffset);
        Set(28, LogSize);
        return request;
    }

    /// <summary>The answer of the driver (STORAGE_PROTOCOL_DATA_DESCRIPTOR and the log); null when it holds no whole log.</summary>
    internal static NvmeHealth? Parse(ReadOnlySpan<byte> answer)
    {
        if (answer.Length < DescriptorSize + DataOffset) return null;
        var offset = BinaryPrimitives.ReadInt32LittleEndian(answer[24..]);
        var length = BinaryPrimitives.ReadInt32LittleEndian(answer[28..]);
        if (offset < DataOffset || length < LogSize || offset > answer.Length - DescriptorSize - LogSize) return null;
        var log = answer.Slice(DescriptorSize + offset, LogSize);
        // Some drivers answer with an empty log instead of an error. 0 Kelvin is no temperature.
        var kelvin = BinaryPrimitives.ReadUInt16LittleEndian(log[1..]);
        if (kelvin == 0 && log[3] == 0) return null;
        var written = Counter(log[48..]);
        return new NvmeHealth(log[0], kelvin is > 200 and < 500 ? kelvin - 273 : null, log[3], log[4], log[5],
            // A unit is 1000 blocks of 512 bytes.
            written is < long.MaxValue / 512_000 ? written * 512_000 : null,
            Counter(log[144..]), Counter(log[160..]),
            BinaryPrimitives.ReadUInt32LittleEndian(log[192..]), BinaryPrimitives.ReadUInt32LittleEndian(log[196..]));
    }

    /// <summary>The counters have 128 bits.</summary>
    private static long? Counter(ReadOnlySpan<byte> at)
    {
        var value = BinaryPrimitives.ReadUInt128LittleEndian(at);
        return value <= long.MaxValue ? (long)value : null;
    }
}
