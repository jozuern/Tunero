using Optimizer.Core.Hardware;

namespace Optimizer.Core.Measure;

/// <summary>
/// What a run was recorded with, so that a later comparison can say what else changed. Null is "not known". Settings inside
/// the game are not among it: nothing outside the game can read them.
/// </summary>
public sealed record MeasureContext
{
    public string? GraphicsCard { get; init; }

    /// <summary>NVIDIA's own version where there is one ("610.47"), else the one Windows shows.</summary>
    public string? GraphicsDriver { get; init; }

    /// <summary>Build and update ("26300.9550").</summary>
    public string? Windows { get; init; }

    /// <summary>The desktop's mode on the main display; a game in full screen can use another one.</summary>
    public int? Width { get; init; }
    public int? Height { get; init; }
    public double? RefreshHz { get; init; }

    public string? PowerPlan { get; init; }
    public bool? OnBattery { get; init; }
    public int? MemoryMts { get; init; }

    /// <summary>The Tunero changes that were on.</summary>
    public IReadOnlyList<string> Changes { get; init; } = [];

    /// <summary>When the game's program was last written: an update of the game can change its speed like a driver.</summary>
    public DateTime? GameFile { get; init; }

    /// <param name="profile">The last scan.</param>
    /// <param name="changes">Ids of the changes that are on.</param>
    public static MeasureContext Of(HardwareProfile profile, IEnumerable<string> changes, DateTime? gameFile)
    {
        var card = MainCard(profile.Gpus ?? []);
        var display = profile.Displays is { } displays ? displays.FirstOrDefault(d => d.IsPrimary) ?? displays.FirstOrDefault() : null;
        return new MeasureContext
        {
            GraphicsCard = card?.ShortName,
            GraphicsDriver = card?.NvidiaDriverVersion ?? card?.DriverVersion,
            Windows = profile.Os.BuildString,
            Width = display?.Width,
            Height = display?.Height,
            RefreshHz = display is null ? null : Math.Round(display.CurrentRefresh.Hz, 2),
            PowerPlan = profile.Power?.ActiveSchemeName is { Length: > 0 } plan ? plan : null,
            OnBattery = !profile.IsLaptop ? null : profile.Power?.OnAc is { } mains ? !mains : null,
            MemoryMts = profile.Memory?.Modules.Select(m => m.ConfiguredMts).FirstOrDefault(s => s > 0),
            Changes = [.. changes.Order(StringComparer.Ordinal)],
            GameFile = gameFile,
        };
    }

    /// <summary>Games run on the graphics card where there is one; on a laptop with two, the driver of the faster one counts.</summary>
    private static GpuInfo? MainCard(IReadOnlyList<GpuInfo> cards) =>
        cards.FirstOrDefault(c => c.Kind == GpuKind.Discrete) ?? cards.FirstOrDefault(c => c.Kind == GpuKind.Integrated) ?? cards.FirstOrDefault(c => c.Kind != GpuKind.Virtual);

    /// <summary>The frame rates that can hold a game back on this PC.</summary>
    public static KnownLimits LimitsOf(HardwareProfile? profile) => profile is null ? KnownLimits.None : new KnownLimits(
        [.. (profile.Displays ?? []).Select(d => d.CurrentRefresh.Hz).Where(hz => hz > 0).Distinct()],
        profile.Extras?.Nvidia?.FrameRateLimit is > 0 and var cap ? cap : null);

    /// <summary>
    /// What differs between two contexts, in the order in which it usually matters. Something unknown on one side is no
    /// difference: nobody can tell.
    /// </summary>
    public static IReadOnlyList<ContextDifference> Differences(MeasureContext? before, MeasureContext? after)
    {
        if (before is null || after is null) return [];
        var found = new List<ContextDifference>();
        void Compare(ContextPart part, object? a, object? b)
        {
            if (a is not null && b is not null && !a.Equals(b)) found.Add(new ContextDifference(part, before, after));
        }
        Compare(ContextPart.GraphicsCard, before.GraphicsCard, after.GraphicsCard);
        Compare(ContextPart.GraphicsDriver, before.GraphicsDriver, after.GraphicsDriver);
        Compare(ContextPart.Windows, before.Windows, after.Windows);
        Compare(ContextPart.Game, before.GameFile, after.GameFile);
        Compare(ContextPart.Display, before.Mode, after.Mode);
        Compare(ContextPart.Memory, before.MemoryMts, after.MemoryMts);
        Compare(ContextPart.PowerPlan, before.PowerPlan, after.PowerPlan);
        Compare(ContextPart.PowerSource, before.OnBattery, after.OnBattery);
        IReadOnlyList<string> added = [.. after.Changes.Except(before.Changes)], removed = [.. before.Changes.Except(after.Changes)];
        if (added.Count + removed.Count > 0) found.Add(new ContextDifference(ContextPart.Changes, before, after) { Added = added, Removed = removed });
        return found;
    }

    private (int, int, double)? Mode => Width is { } w && Height is { } h && RefreshHz is { } hz ? (w, h, hz) : null;
}

public enum ContextPart { GraphicsCard, GraphicsDriver, Windows, Game, Display, Memory, PowerPlan, PowerSource, Changes }

/// <summary>One thing that is different between two sets of runs; the values are in the two contexts.</summary>
public sealed record ContextDifference(ContextPart Part, MeasureContext Before, MeasureContext After)
{
    /// <summary>Tunero changes that are on only in the second context, and only in the first.</summary>
    public IReadOnlyList<string> Added { get; init; } = [];
    public IReadOnlyList<string> Removed { get; init; } = [];
}
