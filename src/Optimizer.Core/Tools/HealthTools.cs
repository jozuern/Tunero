using Optimizer.Core.Actions;
using Optimizer.Core.Hardware;

namespace Optimizer.Core.Tools;

/// <summary>
/// System file check and component store repair with live output. No time limit: /RestoreHealth can take an hour on a
/// slow connection, so the page's Stop (cancelling <c>ct</c>) is what ends them early.
/// </summary>
public static class SystemRepair
{
    public static string Sfc => Path.Combine(Environment.SystemDirectory, "sfc.exe");
    public static string Dism => Path.Combine(Environment.SystemDirectory, "dism.exe");

    /// <summary>sfc /scannow. Exit 0 = no violations or repaired; the last lines say which.</summary>
    public static Task<int> ScanNowAsync(IProcessRunner processes, IProgress<string>? lines, CancellationToken ct) =>
        processes.RunAsync(Sfc, "/scannow", null, ct, lines, RunOptions.Utf16);

    /// <summary>DISM /ScanHealth (read-only check of the component store).</summary>
    public static Task<int> ScanHealthAsync(IProcessRunner processes, IProgress<string>? lines, CancellationToken ct) =>
        processes.RunAsync(Dism, "/Online /Cleanup-Image /ScanHealth", null, ct, lines, RunOptions.Oem);

    /// <summary>DISM /RestoreHealth (repairs the component store from Windows Update). Run sfc again afterwards.</summary>
    public static Task<int> RestoreHealthAsync(IProcessRunner processes, IProgress<string>? lines, CancellationToken ct) =>
        processes.RunAsync(Dism, "/Online /Cleanup-Image /RestoreHealth", null, ct, lines, RunOptions.Oem);
}

public sealed record DiskHealth(
    string Name,
    DiskMedia MediaType,
    DiskBus BusType,
    DiskHealthStatus Health,
    int? TemperatureC,
    int? TemperatureMaxC,
    int? WearPercent,
    long? ReadErrorsUncorrected,
    long? WriteErrorsUncorrected,
    long? PowerOnHours)
{
    /// <summary>Windows' own verdict (HealthStatus) or an SSD that used 90 % or more of its rated write endurance.</summary>
    public bool IsProblem => Health is DiskHealthStatus.Warning or DiskHealthStatus.Unhealthy || WearPercent >= 90 || ReadErrorsUncorrected > 0 || WriteErrorsUncorrected > 0
        || Nvme?.Failing == true || Nvme?.MediaErrors > 0;

    public bool IsCritical => Health == DiskHealthStatus.Unhealthy || WriteErrorsUncorrected > 0 || Nvme?.Failing == true;

    /// <summary>The drive's own health log; null for other drives and for one that does not hand it out.</summary>
    public NvmeHealth? Nvme { get; init; }

    /// <summary>The disk number Windows uses (MSFT_PhysicalDisk.DeviceId): two drives of the same model differ here.</summary>
    public string DeviceId { get; init; } = "";
}

/// <summary>
/// Drive health from Storage Management (MSFT_PhysicalDisk.HealthStatus and MSFT_StorageReliabilityCounter, which
/// Windows fills from S.M.A.R.T. / NVMe health logs), and for NVMe drives what the log says beyond that. The reliability
/// counters need administrator rights, the log does not.
/// </summary>
public static class DiskHealthReader
{
    private const string Scope = @"root\Microsoft\Windows\Storage";

    public static IReadOnlyList<DiskHealth> Read()
    {
        var counters = new Dictionary<string, Dictionary<string, object?>>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var c in Wmi.Query("SELECT DeviceId, Temperature, TemperatureMax, Wear, ReadErrorsUncorrected, WriteErrorsUncorrected, PowerOnHours FROM MSFT_StorageReliabilityCounter", Scope))
                counters[c.Str("DeviceId")] = c;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Management.ManagementException)
        {
            // not elevated: health status only
        }

        // Each drive answers by itself: one that takes long does not hold up the others.
        var logs = Wmi.PhysicalDisks().Where(d => DiskCodes.Bus(d.Int("BusType")) == DiskBus.Nvme).Select(d => d.Int("DeviceId")).OfType<int>().Distinct()
            .AsParallel().Select(number => (Number: number, Log: ReadLog(number))).ToDictionary(x => x.Number, x => x.Log);
        var list = new List<DiskHealth>();
        foreach (var d in Wmi.PhysicalDisks())
        {
            counters.TryGetValue(d.Str("DeviceId"), out var c);
            var log = d.Int("DeviceId") is { } number ? logs.GetValueOrDefault(number) : null;
            list.Add(new DiskHealth(
                d.Str("FriendlyName"),
                DiskCodes.Media(d.Int("MediaType")),
                DiskCodes.Bus(d.Int("BusType")),
                DiskCodes.Health(d.Int("HealthStatus")),
                Positive(c, "Temperature") ?? log?.TemperatureC,
                Positive(c, "TemperatureMax"),
                c is null ? log?.PercentageUsed : (int?)Number(c, "Wear"),
                Number(c, "ReadErrorsUncorrected"),
                Number(c, "WriteErrorsUncorrected"),
                Number(c, "PowerOnHours")) { DeviceId = d.Str("DeviceId"), Nvme = log });
        }
        return list;
    }

    /// <summary>A drive whose log cannot be read keeps what Windows says about it.</summary>
    private static NvmeHealth? ReadLog(int number)
    {
        try
        {
            return NvmeHealth.Read(number);
        }
        catch (Exception ex)
        {
            Logging.Log.Warn("scan", $"NVMe health log of drive {number}: {ex.Message}");
            return null;
        }
    }

    private static long? Number(Dictionary<string, object?>? row, string name) =>
        row is not null && row.TryGetValue(name, out var v) && v is not null && long.TryParse(Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture), out var n) ? n : null;

    /// <summary>0 means "not reported" for temperatures.</summary>
    private static int? Positive(Dictionary<string, object?>? row, string name) => Number(row, name) is { } n and > 0 and < 200 ? (int)n : null;
}
