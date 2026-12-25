using System.Globalization;
using System.IO;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Interop;
using Optimizer.Core.Logging;
using Optimizer.Core.Measure;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>
/// One game on the Games page. The closed row is cheap (a library can have hundreds): what it shows comes from the last scan,
/// its icon is read when the row comes into view and everything else when it is opened (<see cref="GameDetails"/>). The object
/// stays the same over rebuilds, so an open row stays open and keeps the keyboard focus.
/// </summary>
public sealed partial class GameRow : ObservableObject
{
    private readonly GamesViewModel _page;
    private ImageSource? _icon;
    private bool _iconAsked;

    internal GameRow(GamesViewModel page, InstalledGame game)
    {
        _page = page;
        Game = game;
        Key = KeyOf(game);
    }

    public string Key { get; }
    internal InstalledGame Game { get; private set; }

    internal static string KeyOf(InstalledGame game) => $"game:{game.Launcher}:{game.Executable ?? game.InstallDir}".ToLowerInvariant();

    public string Name => Game.Name;

    /// <summary>"Steam, SSD, drive D:" under the name.</summary>
    public string Meta
    {
        get
        {
            var from = Game.IsAdded ? Loc.Instance["Games_AddedByYou"] : Game.Launcher;
            return Drive.Length == 0 ? from : Loc.Instance.Format(_page.DiskOf(Game)?.MediaType switch
            {
                DiskMedia.Ssd => "Games_MetaSsd",
                DiskMedia.Hdd => "Games_MetaHdd",
                _ => "Games_Meta",
            }, from, Drive);
        }
    }

    /// <summary>"D:", or "" when the folder does not say.</summary>
    internal string Drive => Game.DriveRoot?.TrimEnd('\\') ?? "";

    /// <summary>The one thing about this game worth a look, the most serious one; null when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string? _warning;

    public string AccessibleName => string.Join(", ", new[] { Name, Meta, Warning }.OfType<string>());

    /// <summary>The program's own icon; null until it is read, and for a game without a program (the page shows its symbol).</summary>
    public ImageSource? Icon
    {
        get
        {
            if (_iconAsked || Game.Executable is not { } exe) return _icon;
            _iconAsked = true;
            ExeIcons.LoadLarge(new Core.Apps.IconFile(exe), icon =>
            {
                _icon = icon;
                OnPropertyChanged(nameof(Icon));
            });
            return _icon;
        }
    }

    [ObservableProperty] private bool _isExpanded;

    /// <summary>What the open row shows; null until it is opened the first time, so a closed row builds none of it.</summary>
    [ObservableProperty] private GameDetails? _details;

    partial void OnIsExpandedChanged(bool value)
    {
        if (!value) return;
        Details ??= new GameDetails(_page, this);
        Details.ReadAsync().Forget("game details");
    }

    /// <summary>After a scan, a change or a language switch.</summary>
    internal void Update(InstalledGame game, string? warning)
    {
        Game = game;
        Warning = warning;
        OnPropertyChanged(string.Empty);
        if (Details is not { } details) return;
        if (IsExpanded) details.ReadAsync().Forget("game details");
    }

    // What screen readers announce for this item in a list.
    public override string ToString() => AccessibleName;
}

/// <summary>What the page reads for one game when its row is open.</summary>
/// <param name="GpuChange">The id of the change that set its graphics card; null when none did.</param>
internal sealed record GameState(GpuChoice Gpu, string? GpuChange, IReadOnlyList<GameDriverState> Driver, IReadOnlyList<GameDriverValue> Written, bool ProfileChanged,
    TweakDefinition? OldPowerChange, PriorityRule? Priority, SavedRun? Last);

/// <summary>A setting of the driver as it applies to the game: "Vertical sync", "On", "set for this game".</summary>
public sealed record GameDriverRow(string Name, string Value, string Source);

/// <summary>A tip of a maker, with the page it is on.</summary>
public sealed record GameTipRow(string Text, string SourceText, string Url);

/// <summary>
/// The open part of a game's row. One object as long as the row lives: after a change its texts change in place, so the
/// button that was pressed keeps the focus. The buttons therefore stay on while a change runs; <see cref="GamesViewModel"/>
/// refuses a second one.
/// </summary>
public sealed partial class GameDetails : ObservableObject
{
    private readonly GamesViewModel _page;
    private readonly GameRow _row;
    private GameState? _state;
    private bool _failed;
    private bool _power;
    private int _reads;

    internal GameDetails(GamesViewModel page, GameRow row)
    {
        _page = page;
        _row = row;
    }

    private InstalledGame Game => _row.Game;
    private HardwareProfile? Profile => _page.Scan;
    private static string Lang => Loc.Instance.Language;
    private static string T(string key, params object?[] args) => args.Length == 0 ? Loc.Instance[key] : Loc.Instance.Format(key, args);
    private static string Label(string value) => Labels.Current.Value(Lang, value);

    /// <summary>Reads the game's settings and shows them; a later call wins over one that still runs.</summary>
    internal async Task ReadAsync()
    {
        var read = ++_reads;
        GameState? state = null;
        try
        {
            state = await _page.ReadAsync(Game);
        }
        catch (Exception ex)
        {
            Log.Warn("games", $"{Game.Name}: settings not read: {ex.Message}");
        }
        if (read != _reads) return;
        _state = state;
        _failed = state is null;
        _power = state?.Driver.FirstOrDefault(s => s.SettingId == Nvapi.SettingPreferredPState)?.Current?.Value == Nvapi.PStatePreferMax;
        OnPropertyChanged(string.Empty);
        if (_failed) Announcer.Say(StatusText);
    }

    /// <summary>In place of the settings while they are read, or when that failed.</summary>
    public string? StatusText => _failed ? T("Games_ReadFailed") : _state is null ? T("Games_Reading") : null;
    public bool IsRead => _state is not null;
    public bool HasProgram => IsRead && Game.Executable is not null;
    public bool NoProgram => IsRead && Game.Executable is null;

    // Drive

    public string DriveText
    {
        get
        {
            if (_row.Drive.Length == 0) return T("Games_DriveElsewhere");
            var disk = _page.DiskOf(Game);
            return disk?.MediaType switch
            {
                DiskMedia.Ssd => T("Games_DriveSsd", _row.Drive, disk.FriendlyName),
                DiskMedia.Hdd => T("Games_DriveHdd", _row.Drive, disk.FriendlyName),
                _ => T("Games_DriveUnknown", _row.Drive),
            };
        }
    }

    // Graphics card

    public string GpuText
    {
        get
        {
            // Without the virtual ones of remote control and streaming programs: no game runs on them.
            var gpus = (Profile?.Gpus ?? []).Where(g => g.Kind is GpuKind.Integrated or GpuKind.Discrete).ToList();
            if (gpus.Count == 0) return Label("@unknown");
            if (gpus is [var only]) return T("Games_GpuOnly", only.ShortName);
            if (!GpuPreferences.Readable(Game)) return T(Game.Launcher == GameLaunchers.Xbox ? "Games_GpuXbox" : "Games_GpuWindows", string.Join(", ", gpus.Select(g => g.ShortName)));
            string Card(GpuKind kind) => gpus.FirstOrDefault(g => g.Kind == kind)?.ShortName ?? string.Join(", ", gpus.Select(g => g.ShortName));
            return _state?.Gpu switch
            {
                GpuChoice.HighPerformance => T("Games_GpuHigh", Card(GpuKind.Discrete)),
                GpuChoice.PowerSaving => T("Games_GpuSaving", Card(GpuKind.Integrated)),
                GpuChoice.Other => T("Games_GpuOther"),
                _ => T("Games_GpuWindows", string.Join(", ", gpus.Select(g => g.ShortName))),
            };
        }
    }

    private bool CanUseFastGpu => Profile is { } p && GpuPreferences.Matter(p) && GpuPreferences.Readable(Game) && _state?.Gpu is GpuChoice.WindowsDecides or GpuChoice.PowerSaving;

    /// <summary>
    /// One button for the fix and its undo: it changes its text and keeps the focus. The fix again when a program of the game
    /// is not set (it is new, or something reset it).
    /// </summary>
    public string? GpuButton => CanUseFastGpu ? T("Games_GpuFix") : _state?.GpuChange is not null ? T("Tweak_Undo") : null;
    public string GpuButtonName => T(CanUseFastGpu ? "Games_GpuFixName" : "Games_GpuUndoName", Game.Name);

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ChangeGpuAsync() => _page.ChangeAsync(this, !CanUseFastGpu && _state?.GpuChange is { } change
        ? () => _page.UndoAsync(change)
        : () => _page.UseFastGpuAsync(Game));

    // Anti-cheat

    private KnownGame? Known => CatalogData.Current.Games.Get(Game.CatalogId);

    public string AntiCheatText
    {
        get
        {
            if (Known is not { } known) return T("Games_AntiCheatUnknown");
            if (known.AntiCheat == "none") return T("Games_AntiCheatNone");
            var signature = GamesViewModel.SignatureOf(known);
            if ((signature?.Name ?? known.AntiCheatName) is not { Length: > 0 } name) return T("Games_AntiCheatUnknown");
            return signature is null ? T("Games_AntiCheatOther", name) : $"{name}: {Label(GameAccessCheck.Readiness(Profile?.Firmware, signature).Value)}";
        }
    }

    // Start priority

    public string PriorityText
    {
        get
        {
            if (_state?.Priority is not { } rule) return T("Games_PriorityNormal");
            var cpu = rule.Cpu is { } c ? T($"Prio_{c}") : rule.OtherCpu is { } other ? T("Prio_Other", other) : T("Games_PriorityNormal");
            return string.Join(", ", new[] { cpu, rule.LowIo ? T("Prio_LowIo") : null, rule.LowMemory ? T("Prio_LowMemory") : null }.OfType<string>());
        }
    }

    public string PriorityButtonName => T("Games_PriorityChangeName", Game.Name);

    [RelayCommand]
    private void ChangePriority() => _page.OpenPriority?.Invoke(Path.GetFileName(Game.Executable!));

    // Measuring

    public string LastText => _state?.Last is { } run
        ? T("Games_LastText", run.Stats.AverageFps, run.Stats.OnePercentLowFps, run.Captured.ToLocalTime())
        : T("Games_LastNone");

    public string MeasureName => T("Games_MeasureName", Game.Name);
    public string FindLimitName => T("Games_FindLimitName", Game.Name);

    [RelayCommand]
    private void Measure() => _page.Measure?.Invoke(Path.GetFileName(Game.Executable!), Game.Name);

    [RelayCommand]
    private void FindLimit() => _page.FindLimit?.Invoke(Path.GetFileName(Game.Executable!), Game.Name);

    // The driver's profile

    private bool Nvidia => Profile?.Gpus?.Any(g => g.Vendor == Vendor.Nvidia) == true;

    /// <summary>The driver answered for at least one setting.</summary>
    private bool DriverRead => _state?.Driver.Any(s => s.Current is not null) == true;

    public bool ShowProfile => HasProgram && Nvidia && DriverRead;

    /// <summary>Why there is no driver profile to see: another maker's card, or the driver did not answer.</summary>
    public string? ProfileNote => !HasProgram || Profile?.Gpus is not { Count: > 0 } ? null : !Nvidia ? T("Games_ProfileOther") : DriverRead ? null : T("Games_ProfileFailed");

    public IReadOnlyList<GameDriverRow> Driver => [.. (_state?.Driver ?? []).Select(s =>
    {
        var (value, source) = (Label(s.Value), Label(s.Source));
        // "Normal (driver default)" says already where it comes from.
        return new GameDriverRow(Labels.Current.Get(Lang, s.NameKey), value, value.Contains(source, StringComparison.CurrentCultureIgnoreCase) ? "" : source);
    })];

    public string PreviewText => Labels.Current.Get(Lang, "badge.preview");

    private GameDisplay Display => Profile is { } p ? GameDisplay.Of(p) : new GameDisplay(0, false);
    private GameProfileChoice? Now => _state is { } s ? NvidiaGameProfile.Matching(s.Driver, Display, Known?.Reflex) : null;

    private static string ChoiceText(GameProfileChoice choice) => T(choice == GameProfileChoice.NoTearing ? "Games_NoTearing" : "Games_LowestDelay");

    /// <summary>"These values match "No tearing"."; null for a mix of its own.</summary>
    public string? ProfileNow => Now is { } choice ? T("Games_ProfileNow", ChoiceText(choice)) : null;

    public string NoTearingName => T("Games_ChoiceName", ChoiceText(GameProfileChoice.NoTearing), Game.Name);
    public string LowestDelayName => T("Games_ChoiceName", ChoiceText(GameProfileChoice.LowestDelay), Game.Name);
    public bool ProfileChanged => _state?.ProfileChanged == true;
    public string ProfileUndoName => T("Games_ProfileUndoName", Game.Name);

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ChooseAsync(GameProfileChoice choice)
    {
        if (_state is not { } state) return Task.CompletedTask;
        if (Now == choice)
        {
            _page.Say(T("Result_NothingToDo"));
            return Task.CompletedTask;
        }
        // The power mode the same change set stays: it is another question.
        var values = NvidiaGameProfile.ForChoice(choice, Display, Known?.Reflex).Concat(state.Written.Where(v => v.SettingId == Nvapi.SettingPreferredPState)).ToList();
        return _page.ChangeAsync(this, () => _page.ApplyProfileAsync(Game, values));
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task UndoProfileAsync() => _page.ChangeAsync(this, () => _page.UndoAsync(NvidiaGameProfile.IdOf(Game)));

    /// <summary>The switch "Prefer maximum performance for this game": shows what applies, wherever it comes from.</summary>
    public bool PowerMax
    {
        get => _power;
        set
        {
            if (value == _power || _state is not { } state) return;
            _power = value;
            OnPropertyChanged();
            _page.ChangeAsync(this, () => SetPowerAsync(state, value)).Forget("power mode of a game");
        }
    }

    public string PowerMaxName => T("Games_ChoiceName", T("Games_PowerMax"), Game.Name);

    private Task<bool> SetPowerAsync(GameState state, bool on)
    {
        // A change of 1.x for this alone: undone as what it is.
        if (!on && state.OldPowerChange is { } old) return _page.UndoAsync(old.Id);
        var others = state.Written.Where(v => v.SettingId != Nvapi.SettingPreferredPState).ToList();
        var ours = state.Written.Any(v => v is { SettingId: Nvapi.SettingPreferredPState, Value: Nvapi.PStatePreferMax });
        if (!on && ours) return others.Count == 0 ? _page.UndoAsync(NvidiaGameProfile.IdOf(Game)) : _page.ApplyProfileAsync(Game, others);
        // Off while the global settings (or the user's own profile) have it on: the game gets the driver's normal mode.
        return _page.ApplyProfileAsync(Game, [.. others, new(Nvapi.SettingPreferredPState, on ? Nvapi.PStatePreferMax : Nvapi.PStateOptimalPower)]);
    }

    // Tips

    public IReadOnlyList<GameTipRow> Tips => [.. (Known?.Tips ?? []).Select(t => new GameTipRow(Lang == "de" ? t.De : t.En, SourceText(t.Source), t.Source))];
    public bool HasTips => Known?.Tips.Count > 0;

    private static string SourceText(string url) => T("Games_TipSource", new Uri(url).Host.Replace("www.", "", StringComparison.Ordinal),
        DateTime.ParseExact(CatalogData.Current.Games.Checked, "yyyy-MM-dd", CultureInfo.InvariantCulture));

    [RelayCommand]
    private void OpenSource(string url) => _page.OpenSource(url);

    // A game the user added

    public bool IsAdded => Game.IsAdded;

    [RelayCommand]
    private void Remove() => _page.Remove(_row);
}

/// <summary>The last row of the list: what came to Windows for games in 2026, what this PC is ready for, and no promise.</summary>
public sealed partial class GameFeaturesRow(GamesViewModel page) : ObservableObject
{
    public const string XboxModePage = "https://support.microsoft.com/en-us/topic/windows-gaming-full-screen-experience-67fb8d12-5467-4a95-8adf-0a10789576ab";

    [ObservableProperty] private bool _isExpanded;

    private static ShaderDeliveryFacts Facts => CatalogData.Current.Games.ShaderDelivery;

    public string ShadersState
    {
        get
        {
            if (page.Scan is not { } p) return Loc.Instance["Games_ShadersUnknown"];
            var card = ShaderDeliveryFacts.GameGpu(p.Gpus);
            return Facts.For(p) switch
            {
                ShaderDelivery.WindowsTooOld => Loc.Instance["Games_ShadersWindows"],
                ShaderDelivery.Ready => Loc.Instance.Format("Games_ShadersReady", card!.NvidiaDriverVersion),
                ShaderDelivery.DriverTooOld => Loc.Instance.Format("Games_ShadersDriver", card!.NvidiaDriverVersion, Facts.NvidiaDriver),
                ShaderDelivery.CardWithoutIt => Loc.Instance.Format("Games_ShadersCard", card!.ShortName),
                ShaderDelivery.Amd => Loc.Instance.Format("Games_ShadersAmd", Facts.AmdSoftware),
                ShaderDelivery.Intel => Loc.Instance["Games_ShadersIntel"],
                _ => Loc.Instance["Games_ShadersUnknown"],
            };
        }
    }

    public string ShadersSource => Loc.Instance.Format("Games_TipSource", new Uri(Facts.Source).Host, DateTime.ParseExact(Facts.Checked, "yyyy-MM-dd", CultureInfo.InvariantCulture));
    public string XboxModeSource => Loc.Instance.Format("Games_TipSource", new Uri(XboxModePage).Host, DateTime.ParseExact(Facts.Checked, "yyyy-MM-dd", CultureInfo.InvariantCulture));

    [RelayCommand]
    private void OpenShadersSource() => page.OpenSource(Facts.Source);

    [RelayCommand]
    private void OpenXboxModeSource() => page.OpenSource(XboxModePage);

    internal void Update() => OnPropertyChanged(string.Empty);

    public override string ToString() => Loc.Instance["Games_Facts"];
}
