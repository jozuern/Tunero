using System.IO;
using System.Text.Json;

namespace Optimizer.App.Services;

/// <summary>UI preferences in %ProgramData%\Tunero\settings.json (app-owned data; elevated profiles differ per account).</summary>
public sealed class AppSettings
{
    public string? Language { get; set; }
    public string Theme { get; set; } = "System";

    /// <summary>Size of the content in percent (<see cref="TextScale.Choices"/>); 0 follows Windows' Text size.</summary>
    public int TextSize { get; set; }

    /// <summary>Shows Expert tweaks (security trade-offs, boot configuration). Off by default.</summary>
    public bool ExpertMode { get; set; }

    /// <summary>
    /// Ask GitHub for the latest release at start. On for a new settings file (<see cref="ForNewFile"/>). The initializer stays
    /// false: a file saved while the check was off by default keeps it off, and so does one that cannot be read.
    /// </summary>
    public bool CheckForUpdates { get; set; }

    /// <summary>
    /// Version ("0.8.4") whose update bar a copy installed by a package manager has shown at start: that copy gets it once,
    /// because winget and Chocolatey offer a version only after their review, which can take days.
    /// </summary>
    public string? UpdateNoticeShownFor { get; set; }

    /// <summary>The first start asked whether to add the app to the Start menu (asked once, whatever the answer).</summary>
    public bool StartMenuAsked { get; set; }

    /// <summary>The first start's setup was answered with Run from here: it is not shown again (Settings still offers Install).</summary>
    public bool SetupDeclined { get; set; }

    /// <summary>VirusTotal API key, DPAPI-protected for the current user (never stored in clear text).</summary>
    public string? VirusTotalKey { get; set; }

    /// <summary>Windows version seen at the last scan ("26300.9550"), to notice updates.</summary>
    public string? LastSeenWindowsVersion { get; set; }

    /// <summary>
    /// The latest run of the re-apply task the Overview has reported, by account (<see cref="Optimizer.Core.History.HistoryRecorder.Account"/>):
    /// each run is reported once.
    /// </summary>
    public Dictionary<string, DateTimeOffset> ReapplySeen { get; set; } = [];

    /// <summary>
    /// The full view (<see cref="ViewModels.MainViewModel.FullView"/>). Off for a new settings file (<see cref="ForNewFile"/>): a
    /// newcomer starts with the simple view. The initializer stays true: a file saved by an older version has no such key, and
    /// whoever used that version keeps every page they know.
    /// </summary>
    public bool FullView { get; set; } = true;

    /// <summary>The details pane as wide as the window allows, instead of its usual width.</summary>
    public bool DetailsWide { get; set; }

    /// <summary>The overview's note on how the app works (reads only, asks first, can undo) was dismissed.</summary>
    public bool IntroSeen { get; set; }

    /// <summary>
    /// The Overview's note on the pages that moved in 2.0 was closed. True for a new settings file (<see cref="ForNewFile"/>):
    /// a newcomer has no old place to look for. A file saved by 1.x has no such key, and the note shows.
    /// </summary>
    public bool MovedPagesSeen { get; set; }

    /// <summary>
    /// The version whose news ("What's new") the Overview has shown until they were closed, as "2.0". A newcomer's settings
    /// file starts with the running one (<see cref="ForNewFile"/>): everything is new to them.
    /// </summary>
    public string? NewsSeenFor { get; set; }

    /// <summary>Ids of the changes that waited for a restart when the last scan ended: the first scan after it says that they work now.</summary>
    public List<string> AwaitingRestart { get; set; } = [];

    /// <summary>Scan results the user ignores (<see cref="Optimizer.Core.Findings.IgnoredResults.Key"/>): left out of the lists, the score and the facts.</summary>
    public List<string> IgnoredFindings { get; set; } = [];

    /// <summary>
    /// How bad each of <see cref="IgnoredFindings"/> was when it was ignored, for the ones whose check has steps. A key
    /// without an entry (ignored by an older version) takes the step of the next scan.
    /// </summary>
    public Dictionary<string, Optimizer.Core.Findings.IgnoredStep> IgnoredSteps { get; set; } = [];

    /// <summary>Results that show again because they got worse, with the time they were ignored (null: not known): their row says so.</summary>
    public Dictionary<string, DateTimeOffset?> ShownAgain { get; set; } = [];

    /// <summary>Tweak ids whose recommendation the user ignores (<see cref="Optimizer.Core.Profiles.ProfiledTweak.Ignored"/>): never recommended or flagged.</summary>
    public List<string> IgnoredTweaks { get; set; } = [];

    /// <summary>
    /// "What is this PC for?" was answered. False only for a new settings file (<see cref="ForNewFile"/>): an update keeps the
    /// profile it finds and asks nothing.
    /// </summary>
    public bool GoalAsked { get; set; } = true;

    /// <summary>
    /// Problems the user says they have solved, by <see cref="ViewModels.ScanState.ProblemKey"/>: a check that looks back over
    /// the last weeks cannot see it yet, and its result leaves the list until a newer sign says that it is back.
    /// </summary>
    public Dictionary<string, ViewModels.DoneStep> DoneSteps { get; set; } = [];

    /// <summary>
    /// Changes the user undid and wants recommended again, with the time they said so. Without an entry an undone change is not
    /// recommended any more (<see cref="Optimizer.Core.History.TakenBack"/>).
    /// </summary>
    public Dictionary<string, DateTimeOffset> RecommendedAgain { get; set; } = [];

    /// <summary>The opt-in sections of an export on the Changes page (removed apps, service start types, startup entries turned off).</summary>
    public bool ExportApps { get; set; }
    public bool ExportServices { get; set; }
    public bool ExportStartup { get; set; }

    /// <summary>The free space the user wants on the system drive, in GB, chosen on the Cleanup page; 0: no goal.</summary>
    public int SpaceGoalGb { get; set; }

    /// <summary>The same for the settings that were on without Tunero, and the installed programs.</summary>
    public bool ExportExisting { get; set; }
    public bool ExportInstalled { get; set; }

    /// <summary>The same for the settings of the power plan that were changed one by one.</summary>
    public bool ExportPower { get; set; }

    /// <summary>An import ran here: Changes shows what is left to do on this PC, also after the restart, until the user closes it.</summary>
    public bool FinishListShown { get; set; }

    /// <summary>The benchmark's start: 5, 10 or 20 seconds after the button, or 0 for a key pressed in the game.</summary>
    public int BenchmarkStart { get; set; } = 10;

    /// <summary>A tone when a benchmark run starts and two when it ends.</summary>
    public bool BenchmarkSound { get; set; } = true;

    /// <summary>Programs the user added as games on the Games page, as full paths (<see cref="Optimizer.Core.Hardware.AddedGames"/> checks each one again).</summary>
    public List<string> AddedGames { get; set; } = [];

    /// <summary>Usage profile id ("gaming", "battery", ...); null until the first scan suggests one.</summary>
    public string? Profile { get; set; }

    internal static string FilePath =>
        Optimizer.Core.Platform.DataPaths.Settings;

    public static AppSettings Load() => Load(FilePath);

    /// <summary>The settings in <paramref name="path"/>; without the file, the defaults of a new settings file (<see cref="ForNewFile"/>).</summary>
    internal static AppSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return ForNewFile();
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new();
            Optimizer.Core.Findings.IgnoredResults.Renew(settings.IgnoredFindings);
            return settings;
        }
        catch (Exception ex)
        {
            Optimizer.Core.Logging.Log.Warn("settings", $"settings not readable, defaults used (the file is kept as settings.json.bad): {ex.Message}");
            try
            {
                if (File.Exists(path)) File.Copy(path, path + ".bad", overwrite: true);
            }
            catch (Exception copy) when (copy is IOException or UnauthorizedAccessException)
            {
                Optimizer.Core.Logging.Log.Warn("settings", $"settings.json.bad not written: {copy.Message}");
            }
            return new();
        }
    }

    /// <summary>
    /// The settings of a first start: as the initializers say, but with the check for a new version at start, with the simple
    /// view, with the question what this PC is for and without the notes on moved pages and on what is new.
    /// </summary>
    internal static AppSettings ForNewFile() => new() { CheckForUpdates = true, FullView = false, GoalAsked = false, MovedPagesSeen = true, NewsSeenFor = Optimizer.Core.Platform.AppInfo.Minor };

    /// <summary>The file the last save could not write, or null: the window saves once more before the choice is lost (<see cref="SaveUnsaved"/>).</summary>
    private string? _unsaved;

    public void Save() => Save(FilePath);

    /// <summary>For a run that saves once and ends (the command line): waits a moment for whoever has the file open.</summary>
    public void SaveAndWait() => Save(FilePath, wait: true);

    /// <summary>Saves again what a save could not write; nothing when every save worked.</summary>
    public void SaveUnsaved(bool wait)
    {
        if (_unsaved is { } path) Save(path, wait);
    }

    internal void Save(string path, bool wait = false)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // A crash or power loss while saving never leaves half a file. Tried once: the window waits for it at every switch,
            // the choice holds for this run anyway, and the next save writes it with the others, at the latest when the window closes.
            Optimizer.Core.Platform.DurableFile.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }), wait: wait);
            _unsaved = null;
        }
        catch (Exception ex)
        {
            // Preferences are a convenience; failing to save them must not break the app, but the log says why.
            _unsaved = path;
            Optimizer.Core.Logging.Log.Warn("settings", $"settings not saved: {ex.Message}");
        }
    }
}
