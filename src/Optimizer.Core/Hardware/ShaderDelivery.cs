using Optimizer.Core.Catalog;

namespace Optimizer.Core.Hardware;

/// <summary>What is known about precompiled shaders on this PC (Microsoft calls it Advanced Shader Delivery).</summary>
public enum ShaderDelivery
{
    /// <summary>The graphics card or its driver was not read, or its maker is not one of the three.</summary>
    Unknown,
    WindowsTooOld,

    /// <summary>A GeForce RTX card with a driver that has it.</summary>
    Ready,

    /// <summary>A GeForce RTX card, and a driver from before it.</summary>
    DriverTooOld,

    /// <summary>An NVIDIA card without RTX.</summary>
    CardWithoutIt,

    /// <summary>AMD names its driver by the version of AMD Software, which Windows does not report: only what it takes.</summary>
    Amd,

    /// <summary>Announced for Intel; no version of the driver is confirmed.</summary>
    Intel,
}

/// <summary>
/// From which version on a game can bring its shaders ready made (games.json). Windows has no documented way to read whether
/// a game does, so this only says what the PC is ready for.
/// </summary>
public sealed class ShaderDeliveryFacts
{
    public string Checked { get; init; } = "";
    public int WindowsBuild { get; init; }

    /// <summary>The first GeForce driver with it ("621.01").</summary>
    public string NvidiaDriver { get; init; } = "";

    /// <summary>The first AMD Software: Adrenalin Edition with it ("26.6.1").</summary>
    public string AmdSoftware { get; init; } = "";
    public string Source { get; init; } = "";
    public string NvidiaSource { get; init; } = "";

    public ShaderDelivery For(HardwareProfile p)
    {
        if (p.Os.Build < WindowsBuild) return ShaderDelivery.WindowsTooOld;
        return GameGpu(p.Gpus) switch
        {
            { Vendor: Vendor.Nvidia } card when !card.Name.Contains("RTX", StringComparison.OrdinalIgnoreCase) => ShaderDelivery.CardWithoutIt,
            { Vendor: Vendor.Nvidia, NvidiaDriverVersion: { } version } => Version.Parse(version) >= Version.Parse(NvidiaDriver) ? ShaderDelivery.Ready : ShaderDelivery.DriverTooOld,
            { Vendor: Vendor.Amd } => ShaderDelivery.Amd,
            { Vendor: Vendor.Intel } => ShaderDelivery.Intel,
            _ => ShaderDelivery.Unknown,
        };
    }

    /// <summary>The card games run on: the dedicated one where there is one.</summary>
    public static GpuInfo? GameGpu(IReadOnlyList<GpuInfo>? gpus) => gpus?.FirstOrDefault(g => g.Kind == GpuKind.Discrete) ?? gpus?.FirstOrDefault(g => g.Kind == GpuKind.Integrated);
}
