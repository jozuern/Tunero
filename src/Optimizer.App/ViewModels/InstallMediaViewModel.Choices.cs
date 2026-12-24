using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Logging;
using Optimizer.Core.Media;
using Optimizer.Core.Platform;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

public sealed partial class InstallMediaViewModel
{
    // ---- remembered, saved and loaded choices ----

    /// <summary>What the last Choices action did, or which remembered values no longer fit; shown above the bar.</summary>
    [ObservableProperty] private string? _choicesNote;

    [ObservableProperty] private InfoBarSeverity _choicesNoteSeverity;

    /// <summary>Shows a note; the names of dropped values belong to the note that listed them and end with it.</summary>
    private void ShowChoicesNote(string text, InfoBarSeverity severity)
    {
        _droppedNames = [];
        ChoicesNote = text;
        ChoicesNoteSeverity = severity;
    }

    /// <summary>Names the values that could not be used (nothing to say when there are none).</summary>
    private void ShowDropped(IEnumerable<string> names)
    {
        var list = names.ToList();
        if (list.Count > 0)
            ShowChoicesNote(Loc.Instance.Format("Media_ChoicesDropped", string.Join(", ", list)), InfoBarSeverity.Warning);
        _droppedNames = list;
    }

    /// <summary>A value found unusable after the choices were applied (the catalog or the ISO's images were not there yet).</summary>
    private void AddDropped(string name)
    {
        _droppedNames.Add(name);
        ShowDropped(_droppedNames);
    }

    private static string FieldLabel(string field)
    {
        var key = $"Media_Field_{field}";
        var label = Loc.Instance[key];
        return label == key ? field : label;
    }

    private static string DroppedText(MediaDroppedValue value) =>
        value.Item is { } item ? $"{FieldLabel(value.Field)}: {item}" : FieldLabel(value.Field);

    /// <summary>The text of a choices file, or null for a link, a file over the cap or one that cannot be read through the checked handle.</summary>
    private static string? ReadChoicesFile(string path)
    {
        if (SafeDelete.ReadFile(path, MaxChoicesBytes) is not { } bytes) return null;
        using var reader = new StreamReader(new MemoryStream(bytes), System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    /// <summary>The remembered choices, every value that still fits kept; null without a file or when it is no request at all.</summary>
    private static MediaRequestFile? ReadRemembered(string path, IReadOnlyList<InputProfile> keyboards)
    {
        try
        {
            if (!File.Exists(path)) return null;
            return ReadChoicesFile(path) is { } text ? MediaRequestFile.ParseKeepingWhatFits(text, keyboards) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or MediaRequestFileException or ArgumentException)
        {
            Log.Warn("media", $"the remembered choices were not used: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Keeps the choices of a build that succeeded for the next visit, flushed to the disk before the rename (a power loss
    /// leaves the old file or the new one). A failure to write is logged and costs nothing else.
    /// </summary>
    private void Remember(MediaChoices choices)
    {
        try
        {
            var path = _system.ChoicesFile();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            DurableFile.WriteAllText(path, MediaRequestFile.FromChoices(choices, choices.Tunero?.Profile, choices.Tunero?.Theme).ToJson());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Log.Warn("media", $"the choices could not be remembered: {ex.Message}");
        }
    }

    /// <summary>
    /// Sets the page from a request file and returns the names of the values it could not use (the page keeps its own for
    /// them). The output file is the file's exact path.
    /// </summary>
    public IReadOnlyList<string> ApplyChoices(MediaRequestFile file) => ApplyChoices(file, outputFolderOnly: false);

    /// <summary>With <paramref name="outputFolderOnly"/> (the remembered choices) only the output's folder is taken: a new build gets a new name.</summary>
    private List<string> ApplyChoices(MediaRequestFile f, bool outputFolderOnly)
    {
        var dropped = f.Dropped.Select(DroppedText).ToList();
        bool Given(string field) => !f.StandIns.Contains(field);
        _wantedIsoEdition = null;
        _wantedIsoIndex = null;
        _keptIsoEdition = null;
        _wantedLanguage = null;

        if (Given("source"))
        {
            if (f.IsDownload)
            {
                UseDownload = true;
            }
            else
            {
                var same = string.Equals(f.Source, IsoPath, StringComparison.OrdinalIgnoreCase);
                _wantedIsoEdition = f.Edition;
                _wantedIsoIndex = Given("imageIndex") ? f.ImageIndex : null;
                UseDownload = false;
                IsoPath = f.Source;
                // The same file is not read again: its images are known already. While its read still runs they are not:
                // the read applies the edition (or names it as dropped) when it ends.
                if (same && !IsReadingIso) ApplyWantedIsoEdition();
            }
        }
        if (UseDownload && f.IsDownload)
        {
            if (Given("language") && f.Language is { } language)
            {
                _wantedLanguage = language;
                if (_savedDownload is not null)
                {
                    // Resume builds from the saved build's own catalog file: the page follows where its lists can.
                    if (Pick(Languages, language) is { } listed) Language = listed;
                    if (_files is not null) _wantedLanguage = null;
                }
                else if (_files is not null)
                {
                    if (Pick(Languages, language) is { } found) Language = found;
                    else dropped.Add(FieldLabel("language"));
                    _wantedLanguage = null;
                }
            }
            if (Given("edition"))
            {
                _downloadEdition = f.Edition;
                if (Pick(Editions, f.Edition) is { } edition) Edition = edition;
                else if (_savedDownload is null) dropped.Add(FieldLabel("edition"));
            }
        }

        if (Given("removeApps"))
        {
            foreach (var app in MediaChoices.OfferedApps(CatalogData.Current.Appx))
                _ticks[app.Name] = f.RemoveApps.Contains(app.Name, StringComparer.OrdinalIgnoreCase);
            RemoveApps = f.RemoveApps.Count > 0;
            BuildAppGroups();
        }

        if (Given("skipSetup"))
        {
            if (f.SkipSetup is { } setup)
            {
                SkipSetup = true;
                AccountNameText = setup.AccountName;
                if (Pick(Regions, setup.Region) is { } region) Region = region;
                else dropped.Add(FieldLabel("skipSetup"));
                // The keyboard of the file stays whatever the region brings.
                if (Pick(Keyboards, setup.Keyboard) is { } keyboard)
                {
                    SetKeyboard(keyboard);
                    _keyboardPicked = true;
                }
            }
            else
            {
                SkipSetup = false;
            }
        }

        if (Given("profile"))
        {
            if (f.Profile is { } id)
            {
                if (CanApplyProfile && Pick(Profiles, id) is { } profile)
                {
                    ApplyProfile = true;
                    Profile = profile;
                }
                else
                {
                    dropped.Add(FieldLabel("profile"));
                }
            }
            else
            {
                ApplyProfile = false;
            }
        }

        if (Given("allowUnsupported")) AllowUnsupported = f.AllowUnsupported;
        if (Given("allowUnsupportedUpgrades")) AllowUnsupportedUpgrades = f.AllowUnsupportedUpgrades;
        if (Given("compression")) SmallerIso = f.Compression == MediaCompression.Recovery;
        if (Given("noReservedStorage")) NoReservedStorage = f.NoReservedStorage;
        // After the source: a new ISO starts without its scripts. The remembered choices of the last build do not bring
        // them back, only a file the user loads or the saved build they resume does.
        if (Given("keepIsoScripts") && !outputFolderOnly) KeepIsoScripts = f.KeepIsoScripts;

        if (Given("installApps"))
        {
            _installTicks.Clear();
            _installTicks.UnionWith(f.InstallApps);
            InstallApps = f.InstallApps.Count > 0;
            BuildInstallGroups();
        }

        if (Given("applyChanges"))
        {
            SetOwnChanges(f.ApplyChanges);
            ApplyOwnChanges = f.ApplyChanges.Count > 0;
            OwnChangesText = null;
        }

        if (Given("removeUnreviewed"))
        {
            _unreviewedTicks.Clear();
            _unreviewedTicks.UnionWith(f.RemoveUnreviewed);
            RemoveUnreviewed = f.RemoveUnreviewed.Count > 0;
            BuildUnreviewedRows();
        }

        if (Given("output"))
        {
            if (outputFolderOnly)
            {
                _outputFolder = Path.GetDirectoryName(f.Output);
                _outputPicked = false;
                UpdateOutputName();
            }
            else
            {
                _outputPicked = true;
                OutputPath = f.Output;
            }
        }
        Changed();
        return dropped;
    }

    /// <summary>
    /// An own ISO's image by the edition a file named, once the ISO was read; if it holds none, the page keeps its default
    /// and says so. An ISO can hold several images of one edition: the image with the file's number is taken when it is
    /// that edition, else the first image of the edition (the ISO changed, or the file names no number). While no image
    /// list is known (the file is missing, or could not be attached) the edition waits for the read that finds one. An
    /// edition kept from before the file changed on disk is named as such, not as a saved choice.
    /// </summary>
    private void ApplyWantedIsoEdition()
    {
        if (_wantedIsoEdition is not { } wanted || _isoInfo is not { } info) return;
        var kept = _keptIsoEdition;
        var index = _wantedIsoIndex;
        _wantedIsoEdition = null;
        _wantedIsoIndex = null;
        _keptIsoEdition = null;
        bool IsWanted(WimImageInfo i) => string.Equals(i.Edition, wanted, StringComparison.OrdinalIgnoreCase)
                                         || string.Equals(i.Name, wanted, StringComparison.OrdinalIgnoreCase);
        var image = info.Editions.FirstOrDefault(i => i.Index == index && IsWanted(i)) ?? info.Editions.FirstOrDefault(IsWanted);
        if (image is not null && Pick(Editions, image.Index.ToString(CultureInfo.InvariantCulture)) is { } edition) Edition = edition;
        else if (kept is not null) ShowChoicesNote(Loc.Instance.Format("Media_IsoEditionGone", kept), InfoBarSeverity.Warning);
        else AddDropped(FieldLabel("edition"));
    }

    /// <summary>What <see cref="SaveChoices"/> needs before it can say anything about the choices: a source and an edition.</summary>
    private bool CanSaveChoices => !IsBuilding && Source() is not null && Edition is not null;

    /// <summary>Saves the page's choices as a request file. The file holds the account name and the paths (the dialog's caption says so); no password exists.</summary>
    [RelayCommand(CanExecute = nameof(CanSaveChoices))]
    private void SaveChoices()
    {
        if (Choices() is not { } choices) return;
        // Load choices refuses a whole file for one of these: say what is missing instead of saving it.
        if ((SetupProblem() ?? OutputProblem()) is { } problem)
        {
            ShowChoicesNote(Loc.Instance[problem], InfoBarSeverity.Warning);
            return;
        }
        if (_dialogs.PickSaveFile("Windows11_choices.json", Loc.Instance["Media_ChoicesFiles"], ".json", null, Loc.Instance["Media_SaveChoicesTitle"]) is not { } path) return;
        try
        {
            SafeDelete.WriteReplacing(path, MediaRequestFile.FromChoices(choices, choices.Tunero?.Profile, choices.Tunero?.Theme).ToJson());
            ShowChoicesNote(Loc.Instance.Format("Media_ChoicesSaved", path), InfoBarSeverity.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("media", $"the choices could not be saved: {ex.Message}");
            ShowChoicesNote(ex is LinkedFolderException linked ? Loc.Instance.Format("Export_LinkedFolder", linked.Folder) : Loc.Instance.Format("Media_ChoicesSaveFailed", path),
                InfoBarSeverity.Warning);
        }
    }

    /// <summary>
    /// Loads a request file as the page checks it: a file with a value the page would refuse changes nothing. The check
    /// runs off the window's thread: it looks for an own ISO the file names, which may lie on a share that went away.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task LoadChoicesAsync()
    {
        if (!CanHold || _dialogs.PickOpenFile(Loc.Instance["Media_ChoicesFiles"], ".json") is not { } path) return;
        // While the file is checked, Build and Resume stay off: the file is applied, or the note says why not.
        IsPreparing = true;
        MediaRequestFile? file;
        try
        {
            var keyboards = _keyboardProfiles;
            file = await Task.Run(() => ReadChoicesFile(path) is { } text ? MediaRequestFile.Parse(text, keyboards) : null);
            if (file is null)
            {
                ShowChoicesNote(Loc.Instance.Format("Media_ChoicesUnreadable", path), InfoBarSeverity.Warning);
                return;
            }
        }
        catch (MediaRequestFileException ex)
        {
            // The parser's reason is written for the developer switch: it goes to the log, the page names the field.
            Log.Warn("media", $"the choices file {path} was refused: {ex.Message}");
            ShowChoicesNote(ex.Field == "request" ? Loc.Instance["Media_ChoicesNotRequest"]
                : Loc.Instance.Format("Media_ChoicesRefused", FieldLabel(ex.Field.Split('.')[0])), InfoBarSeverity.Warning);
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Log.Warn("media", $"the choices file could not be read: {ex.Message}");
            ShowChoicesNote(Loc.Instance.Format("Media_ChoicesUnreadable", path), InfoBarSeverity.Warning);
            return;
        }
        finally
        {
            IsPreparing = false;
        }
        _droppedNames = [];
        var dropped = ApplyChoices(file);
        if (dropped.Count > 0) ShowDropped(dropped);
        else ShowChoicesNote(Loc.Instance.Format("Media_ChoicesLoaded", path), InfoBarSeverity.Success);
    }

    /// <summary>Back to what the page has when it opens without a remembered file, and forgets the remembered one.</summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void ResetChoices()
    {
        ForgetPickedPreset();
        try
        {
            if (!_demo) File.Delete(_system.ChoicesFile());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("media", $"the remembered choices could not be deleted: {ex.Message}");
        }
        if (_regionCultures is null) return;
        _ticks.Clear();
        _installTicks.Clear();
        _unreviewedTicks.Clear();
        _downloadEdition = null;
        _wantedLanguage = null;
        _wantedIsoEdition = null;
        _wantedIsoIndex = null;
        _keptIsoEdition = null;
        _outputFolder = null;
        _outputPicked = false;
        _confirmedOutput = null;
        _droppedNames = [];
        UseDownload = true;
        IsoPath = null;
        RemoveApps = true;
        SkipSetup = true;
        AllowUnsupported = false;
        AllowUnsupportedUpgrades = false;
        SmallerIso = false;
        NoReservedStorage = false;
        KeepIsoScripts = false;
        RemoveUnreviewed = false;
        InstallApps = false;
        InstalledText = null;
        ApplyOwnChanges = false;
        SetOwnChanges([]);
        OwnChangesText = null;
        AccountNameText = _pc.UserName is { } user && AccountName.Problem(user) is null ? user : "";
        ApplyProfile = CanApplyProfile;
        // The lists pick this PC's region, keyboard, profile, edition and the app language's language again.
        Region = null;
        SetKeyboard(null);
        _keyboardPicked = false;
        Profile = null;
        Edition = null;
        Language = null;
        BuildLists();
        if (_files is not null) ShowCatalog();
        ShowChoicesNote(Loc.Instance["Media_ChoicesReset"], InfoBarSeverity.Success);
    }
}
