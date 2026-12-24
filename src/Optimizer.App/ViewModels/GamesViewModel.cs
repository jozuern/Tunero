using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Hardware;

namespace Optimizer.App.ViewModels;

/// <summary>One installed game: its name, the launcher it came with and the drive its files are on ("" when the folder does not say).</summary>
public sealed record GameRow(string Name, string Launcher, string Drive)
{
    /// <summary>"Steam, drive D:" under the name.</summary>
    public string Meta => Drive.Length > 0 ? Loc.Instance.Format("Games_Meta", Launcher, Drive) : Launcher;

    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => $"{Name}, {Meta}";
}

/// <summary>Games: the installed games the scan knows, and (tab Graphics driver) the NVIDIA settings, their profiles per game and the device interrupts.</summary>
public sealed partial class GamesViewModel(IPageHost owner, AppServices services) : PageViewModel(owner)
{
    /// <summary>The tabs of the page (<see cref="MainViewModel.GamesTab"/>).</summary>
    public const int TabGames = 0, TabDriver = 1, TabCount = 2;

    protected override IReadOnlyList<Page> ShownOn => [Page.Games];

    /// <summary>The installed games by name.</summary>
    public ObservableCollection<GameRow> Games { get; } = [];

    /// <summary>What stands in place of the list: the scan still runs, the programs could not be read, or there is no game; null while games are listed.</summary>
    [ObservableProperty] private string? _gamesNote;

    public ObservableCollection<TweakItemViewModel> GameProfiles { get; } = [];
    public ObservableCollection<TweakItemViewModel> DeviceTweaks { get; } = [];
    public ObservableCollection<TweakItemViewModel> GpuTweaks { get; } = [];

    [ObservableProperty] private bool _hasNvidia;
    /// <summary>The scan read the graphics cards and none is NVIDIA (not while the first scan still runs or when the read failed).</summary>
    [ObservableProperty] private bool _noNvidia;

    public bool ShowDeviceTweaks => Owner.ExpertMode && DeviceTweaks.Count > 0;

    /// <summary>Without Expert mode the device interrupts are hidden: a link at the end of the page names them and the way there.</summary>
    public bool ShowDeviceExpertLink => !Owner.ExpertMode && DeviceTweaks.Count > 0;
    public bool GameProfilesEmpty => GameProfiles.Count == 0;

    /// <summary>
    /// The game rows in view. A library can list dozens of games, which made the page endless: without a search the first
    /// few show, plus every game whose profile is on (the ones people come back for), and "Show all" opens the rest.
    /// </summary>
    public ObservableCollection<TweakItemViewModel> GameProfilesShown { get; } = [];

    private const int GamesShownFirst = 6;

    [ObservableProperty] private string _gameSearch = "";
    [ObservableProperty] private bool _showAllGames;
    [ObservableProperty] private string? _showAllGamesText;

    partial void OnGameSearchChanged(string value) => ShowGames();
    partial void OnShowAllGamesChanged(bool value) => ShowGames();

    /// <summary>The search box only for a list longer than what shows at first.</summary>
    public bool GameSearchVisible => GameProfiles.Count > GamesShownFirst;

    public bool GameSearchEmpty => GameProfiles.Count > 0 && GameProfilesShown.Count == 0;

    [RelayCommand]
    private void ExpandGames() => ShowAllGames = true;

    private void ShowGames()
    {
        var q = GameSearch.Trim();
        var matches = GameProfiles.Where(g => q.Length == 0 || g.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase)).ToList();
        var shown = q.Length > 0 || ShowAllGames ? matches : matches.Where((g, i) => i < GamesShownFirst || g.IsOn).ToList();
        GameProfilesShown.Clear();
        foreach (var g in shown) GameProfilesShown.Add(g);
        ShowAllGamesText = shown.Count < matches.Count ? Loc.Instance.Format("Net_ShowAllGames", matches.Count) : null;
        OnPropertyChanged(nameof(GameSearchVisible));
        OnPropertyChanged(nameof(GameSearchEmpty));
    }

    /// <summary>Impact, effects and tags the rows of a list share ("Impact 1 of 5, 1 % lows, Preview"), shown once above it.</summary>
    [ObservableProperty] private string? _gameProfilesFacts;

    [ObservableProperty] private string? _deviceFacts;

    private static string? SharedFacts(IReadOnlyCollection<TweakItemViewModel> rows)
    {
        if (rows.Count == 0) return null;
        // "Impact 1 of 5. Affects: 1 % lows. Preview", in the words of a row's line
        static string Facts(TweakItemViewModel r) => string.Join(". ", new[]
        {
            r.ImpactText,
            r.EffectsText.Length > 0 ? Loc.Instance.Format("Meta_Affects", r.EffectsText) : "",
            r.BadgesText,
        }.Where(x => !string.IsNullOrEmpty(x)));
        var all = rows.Select(Facts).Distinct().ToList();
        return all.Count == 1 ? all[0] : null;
    }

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

    private void BuildRows()
    {
        var lang = Lang;
        var engine = services.Engine;
        Games.Clear();
        foreach (var game in RowsOf(Owner.Profile?.Software?.Games)) Games.Add(game);
        GamesNote = NoteKey(Owner.Profile, Games.Count) is { } note ? Loc.Instance[note] : null;
        GameProfiles.Clear();
        DeviceTweaks.Clear();
        // By title: MSI mode rows, then interrupt affinity rows, each by device.
        foreach (var item in Owner.DeviceStates.Select(s => new TweakItemViewModel(s, lang, engine, Owner, subjectAsTitle: true))
                     .OrderBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase))
        {
            if (item.Tweak.Id.StartsWith("nvidia.game.", StringComparison.Ordinal)) GameProfiles.Add(item);
            else DeviceTweaks.Add(item);
        }
        GpuTweaks.Clear();
        foreach (var t in Owner.CatalogItems(t => t.Id.StartsWith("nvidia.", StringComparison.Ordinal))) GpuTweaks.Add(t);
        (HasNvidia, NoNvidia) = NvidiaCards(Owner.Profile?.Gpus);
        GameProfilesFacts = SharedFacts(GameProfiles);
        DeviceFacts = SharedFacts(DeviceTweaks);
        ShowGames();
        OnPropertyChanged(nameof(ShowDeviceTweaks));
        OnPropertyChanged(nameof(ShowDeviceExpertLink));
        OnPropertyChanged(nameof(GameProfilesEmpty));
    }

    internal static IReadOnlyList<GameRow> RowsOf(IReadOnlyList<InstalledGame>? games) => (games ?? [])
        .Select(g => new GameRow(g.Name, g.Launcher, g.DriveRoot?.TrimEnd('\\') ?? ""))
        .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(g => g.Launcher, StringComparer.Ordinal).ToList();

    /// <summary>The string key of what the list says when it is empty. Programs that could not be read are not "no games".</summary>
    internal static string? NoteKey(HardwareProfile? profile, int games) =>
        games > 0 ? null : profile is null ? "Games_Scanning" : profile.Software is null ? "Games_NotRead" : "Games_None";

    /// <summary>
    /// Which graphics part the page shows: the NVIDIA settings when the scan found an NVIDIA card, the "No NVIDIA graphics
    /// card found" card only when it read a list of cards and none is NVIDIA. No list (the first scan still runs, or the
    /// graphics card read failed, which System info then shows) or an empty one shows neither.
    /// </summary>
    internal static (bool HasNvidia, bool NoNvidia) NvidiaCards(IReadOnlyList<Optimizer.Core.Hardware.GpuInfo>? gpus) =>
        gpus is { Count: > 0 } read
            ? (read.Any(g => g.Vendor == Optimizer.Core.Hardware.Vendor.Nvidia), read.All(g => g.Vendor != Optimizer.Core.Hardware.Vendor.Nvidia))
            : (false, false);
}
