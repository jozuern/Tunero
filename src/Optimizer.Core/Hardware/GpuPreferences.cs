using Optimizer.Core.Actions;
using Optimizer.Core.Findings.Checks;

namespace Optimizer.Core.Hardware;

/// <summary>What is set for a program under Settings > System > Display > Graphics.</summary>
public enum GpuChoice
{
    /// <summary>Nothing: Windows and the graphics driver decide.</summary>
    WindowsDecides,
    PowerSaving,
    HighPerformance,

    /// <summary>Something else, such as a certain card.</summary>
    Other,
}

/// <summary>The graphics card Windows gives a program, from the signed-in user's list (UserGpuPreferences). Read-only.</summary>
public static class GpuPreferences
{
    public const string Key = @"Software\Microsoft\DirectX\UserGpuPreferences";
    internal const string Token = "GpuPreference";

    public static GpuChoice Of(IRegistryRoots registry, string exe) =>
        RegistryTokenAction.Parse(RegistryValue.Read(registry, Hive.User, Key, exe).Data).TryGetValue(Token, out var value)
            ? value switch { "0" => GpuChoice.WindowsDecides, "1" => GpuChoice.PowerSaving, "2" => GpuChoice.HighPerformance, _ => GpuChoice.Other }
            : GpuChoice.WindowsDecides;

    /// <summary>
    /// The choice for a game with several programs: high performance only when all of them have it, else what stands out most
    /// (a preference on one copy does nothing while the other one runs).
    /// </summary>
    public static GpuChoice Of(IRegistryRoots registry, InstalledGame game)
    {
        var all = game.Executables.Select(exe => Of(registry, exe)).Distinct().ToList();
        return all.Count == 1 ? all[0] : all.Contains(GpuChoice.PowerSaving) ? GpuChoice.PowerSaving : all.Contains(GpuChoice.Other) ? GpuChoice.Other : GpuChoice.WindowsDecides;
    }

    /// <summary>A PC where a game can land on the wrong card: a dedicated one beside the processor's own.</summary>
    public static bool Matter(HardwareProfile p) => p.Gpus is { } gpus && gpus.Any(g => g.Kind == GpuKind.Integrated) && gpus.Any(g => g.Kind == GpuKind.Discrete);

    /// <summary>
    /// The preference can be read and set for the game. Not for games of the Xbox app: Windows can keep the preference of a
    /// packaged app under its app id instead of a path, so a value written for the path could do nothing and still read as set.
    /// </summary>
    public static bool Readable(InstalledGame game) => game.Executable is not null && game.Launcher != Probes.GameLaunchers.Xbox;
}
