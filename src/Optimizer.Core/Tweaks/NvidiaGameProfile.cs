using System.Globalization;
using System.Text.Json;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Interop;

namespace Optimizer.Core.Tweaks;

/// <summary>What a player wants from a game's picture; each is a set of driver values (<see cref="NvidiaGameProfile.ForChoice"/>).</summary>
public enum GameProfileChoice
{
    /// <summary>V-Sync on; with G-SYNC also a limit below the refresh rate.</summary>
    NoTearing,

    /// <summary>V-Sync and the driver's limit off: torn images are accepted. A preference, not a measured gain.</summary>
    LowestDelay,
}

/// <summary>The display a game shows on, as far as the choices depend on it.</summary>
/// <param name="RefreshHz">0 when it is not known.</param>
public sealed record GameDisplay(double RefreshHz, bool Gsync)
{
    /// <summary>The primary display: games open there unless told otherwise. Without one, the fastest on an NVIDIA card.</summary>
    public static GameDisplay Of(HardwareProfile p)
    {
        var display = p.Displays?.FirstOrDefault(d => d.IsPrimary)
            ?? p.Displays?.Where(d => d.AdapterVendor == Vendor.Nvidia).MaxBy(d => d.CurrentRefresh.Hz);
        return display is null ? new(0, false) : new(display.CurrentRefresh.Hz, p.Extras?.Nvidia?.Gsync(display.GdiName) == GsyncState.On);
    }
}

/// <summary>A driver setting of a game to write; a null value removes the game's own one, so the global setting applies.</summary>
public sealed record GameDriverValue(uint SettingId, uint? Value);

/// <summary>A driver setting as it applies to a game now, for a row on the page. The texts are label keys or plain values.</summary>
public sealed record GameDriverState(uint SettingId, DriverValue? Current)
{
    /// <summary>"Vertical sync": resolve with <see cref="Docs.Labels.Get"/>.</summary>
    public string NameKey => $"nvidia.setting.{SettingId:X8}";

    /// <summary>"141 FPS", "@on": resolve with <see cref="Docs.Labels.Value"/>.</summary>
    public string Value => Current is null ? "@unknown" : NvidiaValues.Label(SettingId, Current.Value);

    /// <summary>"set for this game", "from the global settings"; resolve with <see cref="Docs.Labels.Value"/>.</summary>
    public string Source => Current is null ? "@unknown" : $"@driverSource.{Current.Source}";

    public bool IsOwn => Current?.Source is DriverValueSource.Game;
}

/// <summary>
/// The NVIDIA driver profile of one game: V-Sync, frame rate limit, pre-rendered frames and power mode, all documented
/// settings (NvApiDriverSettings.h), read with their origin and written as one change with one undo.
/// </summary>
public static class NvidiaGameProfile
{
    public const string Doc = "nvidia.gameProfile";

    /// <summary>The settings a game's row shows, in this order.</summary>
    public static readonly IReadOnlyList<uint> Settings =
        [Nvapi.SettingVSyncMode, Nvapi.SettingFrameRateLimiter, Nvapi.SettingPreRenderLimit, Nvapi.SettingPreferredPState];

    /// <summary>One id per game, not per program: a game can get another exe with an update, and its change stays one change.</summary>
    public static string IdOf(InstalledGame game) => $"{Doc}.{TweakIds.Slug(game.IsAdded ? game.Executable! : game.InstallDir)}";

    /// <summary>The values that apply to a game's program now, each with where it comes from.</summary>
    public static IReadOnlyList<GameDriverState> Read(INvidiaSettings nvidia, string executable) =>
        [.. Settings.Select(id => new GameDriverState(id, SafeRead(nvidia, executable, id)))];

    private static DriverValue? SafeRead(INvidiaSettings nvidia, string executable, uint id)
    {
        try
        {
            return nvidia.Available ? nvidia.ReadEffective(executable, id) : null;
        }
        catch (InvalidOperationException ex)
        {
            Logging.Log.Warn("nvidia", $"{Path.GetFileName(executable)}, setting 0x{id:X8}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// The driver values of a choice. Only what the choice is about: other settings of the profile stay as they are.
    /// </summary>
    /// <param name="reflex">The game has NVIDIA Reflex (games.json); null: not known, treated as "no", because a limit next to Reflex does no harm.</param>
    public static IReadOnlyList<GameDriverValue> ForChoice(GameProfileChoice choice, GameDisplay display, bool? reflex)
    {
        if (choice == GameProfileChoice.LowestDelay)
        {
            var values = new List<GameDriverValue>
            {
                new(Nvapi.SettingVSyncMode, Nvapi.VSyncForceOff),
                // Off for this game even when the global profile has a limit.
                new(Nvapi.SettingFrameRateLimiter, Nvapi.FrameRateLimitOff),
            };
            // Reflex replaces the driver's low latency mode in its games.
            if (reflex != true) values.Add(new(Nvapi.SettingPreRenderLimit, 1));
            return values;
        }
        // Without G-SYNC a limit below the refresh rate makes V-Sync repeat a picture now and then: V-Sync alone. With it,
        // Reflex sets its own limit.
        return display.Gsync && reflex != true && GsyncAdvice.CapFor(display.RefreshHz) is { } cap
            ? [new(Nvapi.SettingVSyncMode, Nvapi.VSyncForceOn), new(Nvapi.SettingFrameRateLimiter, (uint)cap)]
            : [new(Nvapi.SettingVSyncMode, Nvapi.VSyncForceOn)];
    }

    /// <summary>The choice whose values all apply to the game now, wherever they come from; null for a mix of its own.</summary>
    public static GameProfileChoice? Matching(IReadOnlyList<GameDriverState> states, GameDisplay display, bool? reflex)
    {
        foreach (var choice in Enum.GetValues<GameProfileChoice>())
            if (ForChoice(choice, display, reflex).All(v => states.FirstOrDefault(s => s.SettingId == v.SettingId)?.Current is { } now
                    && (now.Value ?? DefaultOf(v.SettingId)) == v.Value))
                return choice;
        return null;
    }

    /// <summary>What the driver does without a stored value (NvApiDriverSettings.h).</summary>
    private static uint DefaultOf(uint settingId) => settingId switch
    {
        Nvapi.SettingVSyncMode => Nvapi.VSyncPassive,
        Nvapi.SettingPreferredPState => Nvapi.PStateOptimalPower,
        _ => 0,
    };

    /// <summary>
    /// The change for a game: every value for every program it runs as. The driver finds a profile by the file name, so two
    /// copies of one exe share it and are written once.
    /// </summary>
    /// <param name="executables">The programs that draw the game, at least one, as full paths.</param>
    /// <param name="earlier">
    /// The backup of this game's change when it is active (<see cref="IdOf"/>): what the earlier choice wrote and this one
    /// does not name goes back to its original in the same step, so nothing of the old choice stays behind.
    /// </param>
    public static TweakDefinition Build(InstalledGame game, IReadOnlyList<string> executables, IReadOnlyList<GameDriverValue> values, TweakBackup? earlier = null)
    {
        ArgumentOutOfRangeException.ThrowIfZero(executables.Count);
        if (values.FirstOrDefault(v => !Settings.Contains(v.SettingId)) is { } other)
            throw new ArgumentException($"0x{other.SettingId:X8} is not a setting of a game's profile", nameof(values));
        var actions = executables.DistinctBy(e => Path.GetFileName(e), StringComparer.OrdinalIgnoreCase)
            .SelectMany(exe => values.Select(v => new NvidiaDrsAction { Profile = exe, SettingId = v.SettingId, Value = v.Value })).ToList();
        var named = actions.Select(a => a.TargetKey).ToHashSet(StringComparer.Ordinal);
        foreach (var entry in earlier?.Entries.Where(e => !named.Contains(e.TargetKey)) ?? [])
            if (Written(entry) is { } old)
                actions.Add(new NvidiaDrsAction { Profile = old.Profile, SettingId = old.SettingId, Value = Original(entry.Original) });
        return new TweakDefinition
        {
            Id = IdOf(game),
            Subject = game.Name,
            Docs = Doc,
            Category = "Graphics",
            // A choice between picture and delay: no measurement says that one of them is better for this game.
            Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["latency", "stutter"] },
            Risk = Risk.Safe,
            Preview = true,
            AppliesTo = new AppliesTo { GpuVendor = ["nvidia"] },
            Actions = [.. actions],
            Sources =
            [
                "https://github.com/NVIDIA/nvapi/blob/main/NvApiDriverSettings.h",
                "https://blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/14/",
            ],
        };
    }

    /// <summary>
    /// The values this game's change set, each once: what a further choice has to name again to keep it. Not the ones it
    /// only put back to their original (<see cref="Build"/>).
    /// </summary>
    public static IReadOnlyList<GameDriverValue> SetBy(TweakBackup? change) =>
        [.. (change?.Entries ?? []).Select(e => (Entry: e, Action: Written(e))).Where(x => x.Action is { } a && a.Value != Original(x.Entry.Original))
            .Select(x => new GameDriverValue(x.Action!.SettingId, x.Action.Value)).DistinctBy(v => v.SettingId)];

    private static NvidiaDrsAction? Written(BackupEntry entry)
    {
        try
        {
            return entry.Action is { } json ? JsonSerializer.Deserialize<TweakAction>(json, TweakCatalog.JsonOptions) as NvidiaDrsAction : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static uint? Original(StoredValue original) =>
        original.Existed && uint.TryParse(original.Data, CultureInfo.InvariantCulture, out var v) ? v : null;
}
