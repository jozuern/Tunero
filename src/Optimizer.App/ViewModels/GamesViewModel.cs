using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Measure;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>The first row of the page: the settings for games, whether games start, the test and the head of the list. The page builds it from the window's data.</summary>
public sealed class GamesTopRow
{
    public override string ToString() => Loc.Instance["Nav_Games"];
}

/// <summary>
/// Games: whether games start and run well here, what helps them, and is each installed one set up well (tab Games), and the graphics driver's settings for all of them
/// with the device interrupts (tab Graphics driver).
/// </summary>
public sealed partial class GamesViewModel(IPageHost owner, AppServices services, IDialogs dialogs) : PageViewModel(owner)
{
    /// <summary>The tabs of the page (<see cref="MainViewModel.GamesTab"/>).</summary>
    public const int TabGames = 0, TabDriver = 1, TabCount = 2;

    /// <summary>The search box shows from this many games on: fewer are seen at a glance.</summary>
    private const int SearchFrom = 9;

    protected override IReadOnlyList<Page> ShownOn => [Page.Games];

    /// <summary>Where the added games are kept (<see cref="AppSettings.AddedGames"/>).</summary>
    internal AppSettings Settings { get; init; } = new();
    internal Action SaveSettings { get; init; } = () => { };

    /// <summary>Opens Performance with this program (file name, title) picked for the benchmark.</summary>
    internal Action<string, string>? Measure { get; init; }

    /// <summary>Opens Performance to find out what limits this program (file name, title).</summary>
    internal Action<string, string>? FindLimit { get; init; }

    /// <summary>Opens Tools, Program start priorities, with this program's file name filled in.</summary>
    internal Action<string>? OpenPriority { get; init; }

    internal string BenchFolder { get; init; } = BenchmarkStore.DefaultFolder;

    /// <summary>
    /// What stands above the games (<see cref="GamesTopRow"/>), the games in view as <see cref="GameRow"/>, those with a warning
    /// first, then one <see cref="GameFeaturesRow"/>. One list, so the page scrolls as a whole and still builds only the rows in view.
    /// </summary>
    public ObservableCollection<object> Rows { get; } = [];

    /// <summary>The set of settings for games on the Tweaks page, on the card that leads there.</summary>
    public string SetTitle => TweakSet.Find(TweakSet.Games)!.TitleIn(Lang);
    public string SetText => TweakSet.Find(TweakSet.Games)!.TextIn(Lang);

    /// <summary>Every game's row, also the ones the search hides.</summary>
    internal IReadOnlyList<GameRow> Games { get; private set; } = [];

    private readonly GamesTopRow _top = new();
    private GameFeaturesRow? _features;

    /// <summary>Added since the last scan, which does not know them yet.</summary>
    private readonly List<InstalledGame> _new = [];

    /// <summary>What stands in place of the list: the scan still runs, the programs could not be read, or there is no game; null while games are listed.</summary>
    [ObservableProperty] private string? _gamesNote;

    /// <summary>"12 games. One of them shows a warning."</summary>
    [ObservableProperty] private string? _summary;

    /// <summary>Entries of the launchers without a program: they are not on the list, and this names them.</summary>
    [ObservableProperty] private string? _leftOut;

    [ObservableProperty] private string _gameSearch = "";
    [ObservableProperty] private bool _gameSearchVisible;
    [ObservableProperty] private bool _gamesNoMatch;

    /// <summary>The guided test; the window gives it, because it needs the benchmark of the page Measure.</summary>
    public BeforeAfterViewModel? BeforeAfter { get; internal set; }

    /// <summary>The row the page scrolls to and gives the focus: a game that was just added.</summary>
    [ObservableProperty] private GameRow? _shownRow;

    partial void OnGameSearchChanged(string value) => ShowRows();

    public ObservableCollection<TweakItemViewModel> DeviceTweaks { get; } = [];
    public ObservableCollection<TweakItemViewModel> GpuTweaks { get; } = [];

    [ObservableProperty] private bool _hasNvidia;
    /// <summary>The scan read the graphics cards and none is NVIDIA (not while the first scan still runs or when the read failed).</summary>
    [ObservableProperty] private bool _noNvidia;

    public bool ShowDeviceTweaks => Owner.ExpertMode && DeviceTweaks.Count > 0;

    /// <summary>Without Expert mode the device interrupts are hidden: a link at the end of the page names them and the way there.</summary>
    public bool ShowDeviceExpertLink => !Owner.ExpertMode && DeviceTweaks.Count > 0;

    /// <summary>The last scan's result, for the rows.</summary>
    internal HardwareProfile? Scan => Owner.Profile;

    protected override Task LoadAsync()
    {
        BuildRows();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Rebuilt after every scan and switch (device states come from the main scan), once the page was opened: until
    /// then nobody sees the rows, and opening the page builds them.
    /// </summary>
    public void Rebuild()
    {
        if (WasLoaded) BuildRows();
    }

    /// <summary>The simple or the full view was chosen.</summary>
    internal void ViewSwitched()
    {
        if (!WasLoaded) return;
        BuildAccess();
        BeforeAfter?.Refresh();
    }

    private void BuildRows()
    {
        // In the language of this moment.
        OnPropertyChanged(nameof(SetTitle));
        OnPropertyChanged(nameof(SetText));
        BuildAccess();
        BeforeAfter?.Refresh();
        BuildGames();
        var lang = Lang;
        DeviceTweaks.Clear();
        // By title: MSI mode rows, then interrupt affinity rows, each by device.
        foreach (var item in Owner.DeviceStates.Select(s => new TweakItemViewModel(s, lang, services.Engine, Owner, subjectAsTitle: true))
                     .OrderBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase))
            DeviceTweaks.Add(item);
        GpuTweaks.Clear();
        foreach (var t in Owner.CatalogItems(t => t.Id.StartsWith("nvidia.", StringComparison.Ordinal))) GpuTweaks.Add(t);
        (HasNvidia, NoNvidia) = NvidiaCards(Owner.Profile?.Gpus);
        OnPropertyChanged(nameof(ShowDeviceTweaks));
        OnPropertyChanged(nameof(ShowDeviceExpertLink));
    }

    private void BuildGames()
    {
        var found = Owner.Profile?.Software?.Games ?? [];
        // One the scan has by now, that was removed again or whose program is gone is no longer new: the last one is what no
        // scan finds, and it stood here until the app closed.
        _new.RemoveAll(n => found.Any(g => g.Executables.Contains(n.Executable!, StringComparer.OrdinalIgnoreCase)) || !IsOnList(n) || !File.Exists(n.Executable));
        var games = found.Where(g => !g.IsAdded || IsOnList(g)).Concat(_new).ToList();
        // A launcher's entry without a program is what an uninstall left, or nothing Tunero can say anything about.
        var gone = games.Where(g => g.Executable is null && !g.FilesElsewhere).Select(g => g.Name).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        LeftOut = gone.Count == 0 ? null : Loc.Instance.Format(gone.Count == 1 ? "Games_LeftOutOne" : "Games_LeftOut", string.Join(", ", gone));

        var before = Games.ToDictionary(r => r.Key, StringComparer.Ordinal);
        var rows = new List<GameRow>();
        foreach (var game in games.Where(g => g.Executable is not null || g.FilesElsewhere).DistinctBy(GameRow.KeyOf, StringComparer.Ordinal))
        {
            var row = before.GetValueOrDefault(GameRow.KeyOf(game)) ?? new GameRow(this, game);
            row.Update(game, WarningOf(game));
            rows.Add(row);
        }
        Games = [.. rows.OrderBy(r => r.Warning is null).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Key, StringComparer.Ordinal)];
        GamesNote = NoteKey(Owner.Profile, Games.Count) is { } note ? Loc.Instance[note] : null;
        Summary = SummaryOf(Games.Count, Games.Count(r => r.Warning is not null));
        GameSearchVisible = Games.Count >= SearchFrom || GameSearch.Length > 0;
        _features ??= new GameFeaturesRow(this);
        _features.Update();
        ShowRows();
        services.Search.UpdateGames(Games.Select(r => (r.Key, r.Name, r.Meta, NamesOf(r.Game))));
    }

    /// <summary>What people type for a game besides its name: the short id of the games list ("cs2") and its program's name.</summary>
    private static IReadOnlyList<string> NamesOf(InstalledGame game) =>
        new[] { game.CatalogId, Path.GetFileNameWithoutExtension(game.Executable) }.OfType<string>().ToList();

    private bool IsOnList(InstalledGame game) => Settings.AddedGames.Contains(game.Executable!, StringComparer.OrdinalIgnoreCase);

    private void ShowRows()
    {
        if (_features is null) return;
        var q = GameSearch.Trim();
        var shown = Games.Where(g => q.Length == 0 || g.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)).ToList<object>();
        GamesNoMatch = Games.Count > 0 && shown.Count == 0;
        // Changed in place: an open row stays open and keeps the focus.
        ActivityList.Sync(Rows, [_top, .. shown, _features]);
    }

    internal static string? SummaryOf(int games, int warnings) => games switch
    {
        0 => null,
        1 => Loc.Instance[warnings == 0 ? "Games_SummaryOne" : "Games_SummaryOneWarning"],
        _ => Loc.Instance.Format(warnings switch { 0 => "Games_Summary", 1 => "Games_SummaryWarning", _ => "Games_SummaryWarnings" }, games, warnings),
    };

    /// <summary>The string key of what the list says when it is empty. Programs that could not be read are not "no games".</summary>
    internal static string? NoteKey(HardwareProfile? profile, int games) =>
        games > 0 ? null
        : profile is null ? "Games_Scanning" : profile.Software is not null ? "Games_None"
        : profile.IsBeingRead(ScanPart.Software) ? "Scan_StillReadingDetails" : "Games_NotRead";

    /// <summary>
    /// Which graphics part the page shows: the NVIDIA settings when the scan found an NVIDIA card, the "No NVIDIA graphics
    /// card found" card only when it read a list of cards and none is NVIDIA. No list (the first scan still runs, or the
    /// graphics card read failed, which System info then shows) or an empty one shows neither.
    /// </summary>
    internal static (bool HasNvidia, bool NoNvidia) NvidiaCards(IReadOnlyList<GpuInfo>? gpus) =>
        gpus is { Count: > 0 } read ? (read.Any(g => g.Vendor == Vendor.Nvidia), read.All(g => g.Vendor != Vendor.Nvidia)) : (false, false);

    internal PhysicalDisk? DiskOf(InstalledGame game) => Owner.Profile?.Storage?.DiskAt(game.DriveRoot);

    internal static AntiCheatSignature? SignatureOf(KnownGame? game) => game is null ? null : CatalogData.Current.AntiCheat.AntiCheats.FirstOrDefault(a => a.Id == game.AntiCheat);

    /// <summary>
    /// The most serious thing about a game: it may not start, it runs on the slow graphics card, it loads from a hard disk.
    /// From the last scan, and on a PC with two kinds of graphics card one registry value per program.
    /// </summary>
    private string? WarningOf(InstalledGame game)
    {
        if (Owner.Profile is not { } p) return null;
        var known = CatalogData.Current.Games.Get(game.CatalogId);
        if (SignatureOf(known) is { } antiCheat
            && antiCheat.Required.Union(known!.Needs).Where(part => GameAccessCheck.PartState(p.Firmware, part) == TriState.No).Select(part => $"@part.{part}").ToList() is { Count: > 0 } missing)
            return Loc.Instance.Format("Games_WarnAntiCheat", antiCheat.Name, Labels.Current.Value(Lang, Labels.PartList(missing)));
        if (GpuPreferences.Matter(p) && GpuPreferences.Readable(game) && GpuPreferences.Of(services.Context.Registry, game) == GpuChoice.PowerSaving)
            return Loc.Instance["Games_WarnPowerSaving"];
        return DiskOf(game)?.MediaType == DiskMedia.Hdd ? Loc.Instance["Games_WarnHdd"] : null;
    }

    /// <summary>What an open row shows besides the scan's result, read off the UI thread.</summary>
    internal Task<GameState> ReadAsync(InstalledGame game) => Task.Run(() =>
    {
        var (registry, store) = (services.Context.Registry, services.Store);
        if (game.Executable is not { } exe) return new GameState(GpuChoice.WindowsDecides, null, [], [], false, null, null, null);
        var nvidia = NvidiaCards(Scan?.Gpus).HasNvidia;
        var file = Path.GetFileName(exe);
        var profile = NvidiaGameProfile.IdOf(game);
        return new GameState(
            GpuPreferences.Of(registry, game),
            SharedGpuChange(game) is not null ? RuntimeFixes.GpuPreferenceDoc : RuntimeFixes.GpuPreferenceIdOf(game) is var own && store.Exists(own) ? own : null,
            nvidia ? NvidiaGameProfile.Read(services.Context.Nvidia, exe) : [],
            NvidiaGameProfile.SetBy(Backup(profile)),
            store.Exists(profile),
            game.Executables.Select(Optimizer.Core.Tweaks.DeviceTweaks.NvidiaGameId).FirstOrDefault(store.Exists) is { } old ? Owner.ResolveTweak(old) : null,
            ProgramPriority.Read(registry).FirstOrDefault(r => string.Equals(r.Exe, file, StringComparison.OrdinalIgnoreCase)),
            BenchmarkStore.Load(BenchFolder, file)?.Sets.SelectMany(s => s.Runs).MaxBy(r => r.Captured));
    });

    /// <summary>The change for all games, when one of this game's programs is in it.</summary>
    private TweakBackup? SharedGpuChange(InstalledGame game) =>
        Backup(RuntimeFixes.GpuPreferenceDoc) is { } shared && RuntimeFixes.GpuPreferenceFor(game).Actions.Any(a => shared.Entry(a.TargetKey) is not null) ? shared : null;

    private TweakBackup? Backup(string id)
    {
        try
        {
            return services.Store.Get(id);
        }
        catch (BackupUnreadableException)
        {
            // The change shows as made; undoing it says what is wrong with its backup.
            return null;
        }
    }

    // Changes from an open row

    /// <summary>One change at a time; the row then shows what is set now, also after Cancel.</summary>
    internal async Task ChangeAsync(GameDetails details, Func<Task<bool>> change)
    {
        if (!RefusedAsBusy()) await change();
        await details.ReadAsync();
    }

    internal Task<bool> UseFastGpuAsync(InstalledGame game)
    {
        if (SharedGpuChange(game) is not { } shared) return Owner.Runner.ApplyAsync(RuntimeFixes.GpuPreferenceFor(game));
        // A game of that change with another choice by now is not what this button is about; its original stays in the backup.
        var others = (services.Engine.Resolve(shared)?.Actions ?? []).OfType<RegistryTokenAction>().Select(a => a.Name)
            .Where(exe => GpuPreferences.Of(services.Context.Registry, exe) == GpuChoice.HighPerformance);
        return Owner.Runner.ApplyAsync(RuntimeFixes.GpuPreferenceFor(game, others));
    }

    internal Task<bool> ApplyProfileAsync(InstalledGame game, IReadOnlyList<GameDriverValue> values) =>
        Owner.Runner.ApplyAsync(NvidiaGameProfile.Build(game, game.Executables, values, Backup(NvidiaGameProfile.IdOf(game))));

    internal Task<bool> UndoAsync(string id) => Owner.ResolveTweak(id) is { } tweak ? Owner.Runner.UndoAsync(tweak) : Task.FromResult(false);

    internal void Say(string text) => Owner.ShowResult(text);

    /// <summary>A page of the catalog, never an address from a launcher or a game.</summary>
    internal void OpenSource(string url) => Owner.OpenLink(url);

    // Games of no launcher

    [RelayCommand]
    private void AddGame()
    {
        if (dialogs.PickOpenFile(Loc.Instance["Prio_ProgramFiles"], ".exe") is not { } path) return;
        var catalog = CatalogData.Current.Games;
        switch (AddedGames.Check(path, Games.Select(r => r.Game), catalog))
        {
            case AddedGameProblem.NotUsable:
                Owner.ShowResult(Loc.Instance["Games_AddNotUsable"], Wpf.Ui.Controls.InfoBarSeverity.Warning);
                return;
            case AddedGameProblem.Known:
                var known = Games.First(r => r.Game.Executables.Contains(AddedGames.Resolve(new AddedGame(path), catalog)!.Executable!, StringComparer.OrdinalIgnoreCase));
                Owner.ShowResult(Loc.Instance.Format("Games_AddKnown", known.Name));
                Show(known);
                return;
            case AddedGameProblem.Helper when !dialogs.Ask(Loc.Instance["Games_AddHelperTitle"], Loc.Instance.Format("Games_AddHelperText", Path.GetFileName(path)), Loc.Instance["Games_AddAnyway"]):
                return;
        }
        var game = AddedGames.Resolve(new AddedGame(path), catalog)!;
        // A new list: a scan may read the old one right now.
        Settings.AddedGames = [.. Settings.AddedGames.Where(p => !string.Equals(p, game.Executable, StringComparison.OrdinalIgnoreCase)), game.Executable!];
        SaveSettings();
        _new.Add(game);
        BuildGames();
        Owner.ShowResult(Loc.Instance.Format("Games_Added", game.Name), Wpf.Ui.Controls.InfoBarSeverity.Success);
        Owner.MarkStale(StaleParts.Current);
        Show(Games.First(r => r.Key == GameRow.KeyOf(game)));
    }

    /// <summary>The search opened a game: its row, opened and in view. One that is gone by now leaves the list as it is.</summary>
    internal async Task RevealAsync(string? key)
    {
        await EnsureLoadedAsync();
        if (Games.FirstOrDefault(r => r.Key == key) is { } row) Show(row);
    }

    private void Show(GameRow row)
    {
        GameSearch = "";
        row.IsExpanded = true;
        ShownRow = null;
        ShownRow = row;
    }

    internal void Remove(GameRow row)
    {
        var at = Rows.OfType<GameRow>().ToList().IndexOf(row);
        Settings.AddedGames = [.. Settings.AddedGames.Where(p => !string.Equals(p, row.Game.Executable, StringComparison.OrdinalIgnoreCase))];
        SaveSettings();
        BuildGames();
        Owner.ShowResult(Loc.Instance.Format("Games_Removed", row.Name));
        Owner.MarkStale(StaleParts.Current);
        // The focus went with the row: to the game that took its place.
        ShownRow = null;
        if (Rows.OfType<GameRow>().ToList() is { Count: > 0 } left) ShownRow = left[Math.Clamp(at, 0, left.Count - 1)];
    }
}
