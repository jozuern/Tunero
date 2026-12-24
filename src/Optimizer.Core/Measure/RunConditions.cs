using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Measure;

/// <summary>
/// What a run is recorded with and can change outside Tunero, read right before the run: the graphics driver, Windows, the
/// display mode, the power plan and the frame limit of the NVIDIA driver. The last scan can be from before a driver install.
/// </summary>
public static class RunConditions
{
    /// <summary>Longest wait for one part. The game waits meanwhile, and without the part the run is only less well described.</summary>
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(5);

    /// <summary>A profile that holds only these parts; one that cannot be read stays null, which counts as "not known".</summary>
    public static async Task<HardwareProfile> ReadAsync(CatalogData catalog)
    {
        var gpus = Part<IReadOnlyList<GpuInfo>>("GPU", () => GpuProbe.Read(catalog));
        var displays = Part<IReadOnlyList<DisplayInfo>>("Displays", () => DisplayProbe.Read(catalog));
        var power = Part("Power", PowerProbe.Read);
        var nvidia = Part("nvidia", ExtrasProbe.ReadFrameRateLimit);
        await Task.WhenAll(gpus, displays, power, nvidia).ConfigureAwait(false);
        return new HardwareProfile
        {
            Os = BuildInfo.Read(),
            Gpus = await gpus.ConfigureAwait(false),
            Displays = await displays.ConfigureAwait(false),
            Power = await power.ConfigureAwait(false),
            Extras = new HardwareExtras { Nvidia = await nvidia.ConfigureAwait(false) },
        };
    }

    private static async Task<T?> Part<T>(string name, Func<T?> read) where T : class
    {
        try
        {
            return await Task.Run(read).WaitAsync(TimeLimit).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Warn("benchmark", $"conditions/{name}: {ex.Message}");
            return null;
        }
    }
}
