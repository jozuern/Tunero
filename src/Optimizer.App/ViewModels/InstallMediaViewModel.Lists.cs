using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Catalog;
using Optimizer.Core.Debloat;
using Optimizer.Core.Docs;
using Optimizer.Core.Logging;
using Optimizer.Core.Media;
using Optimizer.Core.Platform;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

public sealed partial class InstallMediaViewModel
{
    // ---- loading and lists ----

    /// <summary>
    /// Reads this PC's facts, the regions and the keyboards off the UI thread (the current keyboard on it), then builds the
    /// lists. A catalog or ISO read earlier is shown again in the current language.
    /// </summary>
    protected override async Task LoadAsync()
    {
        _pcKeyboard = _system.Keyboard();
        var system = _system;
        var demo = _demo;
        MediaRequestFile? remembered;
        IReadOnlyList<ResumableBuild> resumable;
        (_pc, _regionCultures, _keyboardProfiles, remembered, resumable) = await Task.Run(() =>
        {
            var keyboards = system.Keyboards();
            // A saved build is offered for Resume or Discard (its folders are locked to Administrators: elevated only).
            return (system.ReadPc(), MediaLocales.Regions(), keyboards, demo ? null : ReadRemembered(system.ChoicesFile(), keyboards),
                system.Elevated ? system.FindResumable() : []);
        });
        if (!IsBuilding) Resumable = resumable.FirstOrDefault();
        if (AccountNameText.Length == 0 && _pc.UserName is { } user && AccountName.Problem(user) is null) AccountNameText = user;
        BuildLists();
        if (remembered is not null && !_rememberedApplied)
        {
            _rememberedApplied = true;
            ShowDropped(ApplyChoices(remembered, outputFolderOnly: true));
        }
        if (_files is not null) ShowCatalog();
        OnPropertyChanged(nameof(ArchitectureNote));
        OnPropertyChanged(nameof(ProfileNote));
        RelabelStages();
        if (_demo && _files is null) await CheckCatalogAsync();
        if (_demoStages is { } shown && !IsBuilding) DemoStages(shown.Failure, shown.ResumesAt);
        // --media-demo progress: the build starts by itself and stops in the middle of Apps.
        if (_demoProgress && !IsBuilding && Request() is { } request) _running = RunBuildAsync(request);
    }

    protected override Task RelabelAsync()
    {
        if (_regionCultures is null) return LoadAsync();
        BuildLists();
        if (_files is not null) ShowCatalog();
        OnPropertyChanged(nameof(ArchitectureNote));
        OnPropertyChanged(nameof(ProfileNote));
        RelabelStages();
        return Task.CompletedTask;
    }

    /// <summary>
    /// The stage list and the Resume texts come from the language too: a reload after a language switch (a full one when
    /// something changed meanwhile) shows them in the new one. A failure's detail keeps its words, as the failure card does.
    /// </summary>
    private void RelabelStages()
    {
        foreach (var row in Stages) row.Relabel();
        RefreshResume();
    }

    /// <summary>The lists in the current language; every choice keeps its key.</summary>
    private void BuildLists()
    {
        _buildingLists = true;
        try
        {
            BuildListsCore();
        }
        finally
        {
            _buildingLists = false;
        }
        Changed();
    }

    private void BuildListsCore()
    {
        var lang = Lang;
        var regionKey = Region?.Key ?? _pc.Region ?? "en-US";
        Regions = _regionCultures!.Select(c => new FilterOption(c.Name, c.DisplayName)).OrderBy(o => o.Text, StringComparer.CurrentCulture).ToList();
        Region = Regions.FirstOrDefault(o => o.Key.Equals(regionKey, StringComparison.OrdinalIgnoreCase))
                 ?? Regions.FirstOrDefault(o => o.Key == "en-US");

        Keyboards = _keyboardProfiles.Select(k => new FilterOption(k.Code, $"{k.Keyboard} ({k.LanguageTag})"))
            .OrderBy(o => o.Text, StringComparer.CurrentCulture).ToList();
        var keyboardKey = Keyboard?.Key ?? _pcKeyboard;
        Keyboard = Pick(Keyboards, keyboardKey)
                   ?? Pick(Keyboards, Region is { } r ? DefaultKeyboard(r.Key) : null)
                   ?? Pick(Keyboards, "0409:00000409")
                   ?? Keyboards.FirstOrDefault();

        var profileKey = Profile?.Key ?? _system.ProfileId();
        Profiles = CatalogData.Current.Profiles.Profiles.Select(p => new FilterOption(p.Id, Loc.Instance[$"Profile_{p.Id}"])).ToList();
        Profile = Profiles.FirstOrDefault(o => o.Key == profileKey) ?? Profiles.FirstOrDefault();

        ShowEditions();
        UpdateImageApps();
        BuildInstallGroups();
        BuildPresets();
    }

    /// <summary>
    /// The app list for the source: for the download the apps a Microsoft image can hold (its image is read only in the
    /// build, which skips what it lacks), for an own ISO the apps its chosen edition holds once they are read. The groups
    /// stay open or closed as the user left them.
    /// </summary>
    private void BuildAppGroups()
    {
        var lang = Lang;
        var open = AppGroups.Where(g => g.IsExpanded).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var first = AppGroups.Count == 0;
        var apps = UseDownload ? MeasuredDownloadApps() : ImageAppsRead(out var read) ? read : null;
        AppGroups = MediaChoices.PageApps(CatalogData.Current.Appx, apps)
            .GroupBy(a => a.Group)
            .OrderBy(g => Array.IndexOf(GroupOrder, g.Key) is var i and >= 0 ? i : GroupOrder.Length)
            .Select(g => new MediaAppGroup(g.Key, Labels.Current.Get(lang, $"debloatGroup.{g.Key}"),
                g.OrderBy(a => a.Label(lang), StringComparer.CurrentCulture)
                 .Select(a => new MediaAppRow(a, lang, _ticks.TryGetValue(a.Name, out var ticked) ? ticked : MediaChoices.ChosenByDefault(a))).ToList())
            {
                IsExpanded = first ? g.Key == "consumer" : open.Contains(g.Key),
            })
            .ToList();
        foreach (var row in AppRows)
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(MediaAppRow.IsChecked)) return;
                _ticks[row.Entry.Name] = row.IsChecked;
                OnPropertyChanged(nameof(AppsSummary));
                NotifySummary();
                NotifyPreset();
            };
        OnPropertyChanged(nameof(AppRows));
        BuildUnreviewedRows();
        Changed();
    }

    /// <summary>The apps the chosen download holds when its build and edition were measured (mediaimages.json), else null.</summary>
    private IReadOnlyList<string>? MeasuredDownloadApps() =>
        Download() is { } esd ? MediaChoices.MeasuredApps(CatalogData.Current.MediaImages, esd) : null;

    /// <summary>Whether the apps of the own ISO's chosen image were read; <paramref name="apps"/> is null when that read failed.</summary>
    private bool ImageAppsRead(out IReadOnlyList<string>? apps)
    {
        apps = null;
        return IsoPath is { } iso && SelectedImage() is { } image && _imageApps.TryGetValue((iso, image.Index), out apps);
    }

    /// <summary>The source or the edition changed: the list follows, reading the own ISO's image when it was not read yet.</summary>
    private void UpdateImageApps()
    {
        if (!UseDownload && IsoPath is { } iso && SelectedImage() is { } image && !ImageAppsRead(out _))
        {
            if (_appsReading != (iso, image.Index)) AppsLoading = ReadAppsAsync(iso, image.Index);
            return;
        }
        // A read that still runs is no longer wanted; coming back to that image starts a new one.
        _appsRead?.Cancel();
        _appsRead = null;
        _appsReading = null;
        IsReadingApps = false;
        BuildAppGroups();
    }

    /// <summary>
    /// Lists the chosen image of the own ISO with DISM and keeps its apps; a failed read leaves the list of what a
    /// Microsoft image can hold (the build skips what the image lacks). A newer choice replaces a read that still runs.
    /// </summary>
    private async Task ReadAppsAsync(string iso, int index)
    {
        _appsRead?.Cancel();
        if (!_system.Elevated && !_demo) return;
        using var read = new CancellationTokenSource();
        _appsRead = read;
        _appsReading = (iso, index);
        IsReadingApps = true;
        IReadOnlyList<string>? apps = null;
        try
        {
            apps = await _system.ReadIsoApps(iso, index, read.Token);
        }
        catch (OperationCanceledException) when (read.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The list of what a Microsoft image can hold stays; the build skips what this image lacks. The log has the cause.
            Log.Warn("media", $"apps of the own ISO could not be read: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            if (_appsRead == read)
            {
                _appsRead = null;
                _appsReading = null;
                IsReadingApps = false;
            }
        }
        if (read.IsCancellationRequested) return;
        _imageApps[(iso, index)] = apps;
        BuildAppGroups();
    }

    private static FilterOption? Pick(IEnumerable<FilterOption> options, string? key) =>
        key is null ? null : options.FirstOrDefault(o => o.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    private static string? DefaultKeyboard(string region)
    {
        try
        {
            return MediaLocales.DefaultKeyboard(CultureInfo.GetCultureInfo(region));
        }
        catch (CultureNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// The editions of the chosen download, or the Windows images the own ISO holds (keyed by image index). Default: this
    /// PC's edition when offered, else Pro.
    /// </summary>
    private void ShowEditions()
    {
        var key = Edition?.Key;
        if (UseDownload)
        {
            var keys = _files is { } files && Language is { } language ? MediaCatalog.Editions(files, language.Key, CatalogArchitecture) : MediaCatalog.OfferedEditions;
            Editions = keys.Select(e => new FilterOption(e, EditionName(e, e))).ToList();
            Edition = Pick(Editions, key) ?? Pick(Editions, _downloadEdition) ?? Pick(Editions, _pc.Edition) ?? Pick(Editions, "Professional") ?? Editions.FirstOrDefault();
            return;
        }
        var images = _isoInfo?.Editions ?? [];
        Editions = images.Select(i => new FilterOption(i.Index.ToString(CultureInfo.InvariantCulture), EditionName(i.Edition, i.Name))).ToList();
        string? IndexOf(string? edition) => images.FirstOrDefault(i => string.Equals(i.Edition, edition, StringComparison.OrdinalIgnoreCase))?.Index.ToString(CultureInfo.InvariantCulture);
        Edition = Pick(Editions, key) ?? Pick(Editions, IndexOf(_pc.Edition)) ?? Pick(Editions, IndexOf("Professional")) ?? Editions.FirstOrDefault();
    }

    /// <summary>"Windows 11 Pro" for an edition the page knows, else the image's own name.</summary>
    internal static string EditionName(string? edition, string fallback) =>
        edition is not null && MediaCatalog.OfferedEditions.Contains(edition) ? Loc.Instance[$"Media_Edition_{edition}"] : fallback;

    /// <summary>The app language's Windows language: de-de for German, en-us otherwise.</summary>
    private string DefaultLanguage => MediaChoices.WindowsLanguage(Lang);

    private void ShowCatalog()
    {
        var key = _wantedLanguage ?? Language?.Key ?? DefaultLanguage;
        Languages = _files!.Where(f => f.IsConsumer && f.Architecture.Equals(CatalogArchitecture, StringComparison.OrdinalIgnoreCase))
            .GroupBy(f => f.LanguageCode, StringComparer.OrdinalIgnoreCase)
            .Select(g => new FilterOption(g.Key, LanguageName(g.Key, g.First().Language)))
            .OrderBy(o => o.Text, StringComparer.CurrentCulture)
            .ToList();
        var wanted = _wantedLanguage;
        _wantedLanguage = null;
        Language = Pick(Languages, key) ?? Pick(Languages, "en-us") ?? Languages.FirstOrDefault();
        if (wanted is not null && Pick(Languages, wanted) is null) AddDropped(FieldLabel("language"));
        OnPropertyChanged(nameof(HasCatalog));
        ShowEditions();
        // Now the download is known: the list follows what its image holds where that was measured.
        UpdateImageApps();
        Changed();
    }

    /// <summary>The language in the app's language where .NET knows it, else the catalog's English name.</summary>
    private static string LanguageName(string code, string fallback)
    {
        try
        {
            return new CultureInfo(code).DisplayName;
        }
        catch (CultureNotFoundException)
        {
            return fallback;
        }
    }

    private void UpdateCatalogText() =>
        CatalogText = Download() is { } esd ? Loc.Instance.Format("Media_CatalogFound", esd.Build, ByteSize.Format(esd.Size)) : null;

    /// <summary>
    /// "Windows 11, build 26300.9711, de-DE, x64" for the chosen image; an image below Windows 11's first build is only
    /// "Windows, build 19045.1, ..." (Build then names why it is refused).
    /// </summary>
    private void UpdateIsoText() =>
        IsoText = !UseDownload && (SelectedImage() ?? _isoInfo?.Editions.FirstOrDefault()) is { } image
            ? Loc.Instance.Format(image.Build is >= FirstWindows11Build ? "Media_IsoFound" : "Media_IsoFacts",
                BuildText(image), image.DefaultLanguage ?? image.Languages.FirstOrDefault() ?? "?", image.Architecture ?? "?")
            : null;

    /// <summary>"26300.9711" from the version 10.0.26300.9711, as the catalog names a build.</summary>
    private static string BuildText(WimImageInfo image) =>
        image.Version?.Split('.') is { Length: >= 3 } parts ? string.Join('.', parts.Skip(2)) : image.Build?.ToString(CultureInfo.InvariantCulture) ?? "?";

    /// <summary>
    /// Windows11_26300.9711_de-de_Professional_Tunero.iso in Downloads, until the user picks a file. A name that is taken
    /// gets " (2)" and so on: only a file the user picked in the save dialog (which asked) may be replaced.
    /// </summary>
    private void UpdateOutputName()
    {
        var folder = _outputFolder ?? _pc.DownloadsFolder;
        if (_outputPicked || folder.Length == 0) return;
        // An own ISO's edition comes from its image list, which anyone can write: only letters and digits go into the name.
        var edition = UseDownload ? Edition?.Key ?? "Professional" : SelectedImage()?.Edition ?? "Windows";
        edition = string.Concat(edition.Where(char.IsAsciiLetterOrDigit)) is { Length: > 0 } clean ? clean : "Windows";
        var stem = UseDownload && Download() is { } esd
            ? $"Windows11_{esd.Build}_{esd.LanguageCode}_{edition}_Tunero"
            : $"Windows11_{edition}_Tunero";
        var path = FreeName(folder, stem);
        if (path == OutputPath) return;
        _defaultOutput = path;
        OutputPath = path;
    }

    /// <summary>
    /// The first name not taken in <paramref name="folder"/>. A folder that is not on a local fixed drive (Downloads
    /// redirected to a share) is not asked: this runs on every refresh, and Build refuses that output by its spelling anyway.
    /// </summary>
    private string FreeName(string folder, string stem)
    {
        var path = Path.Combine(folder, stem + ".iso");
        if (!MediaChoices.IsLocalOutput(path)) return path;
        for (var n = 2; _system.FileExists(path) && n < 100; n++) path = Path.Combine(folder, $"{stem} ({n}).iso");
        return path;
    }
}
