using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Hardware;

namespace Optimizer.App.ViewModels;

/// <summary>
/// What the Overview shows of the first minute: the parts that have not answered yet, and the offer to install this copy
/// (<see cref="Views.FirstStartView"/>), which stays until it is answered.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>For the developer runs, whose pictures and checks need the whole result (<see cref="ScanState.FollowingShown"/>).</summary>
    internal Task FollowingShown => _state.FollowingShown;

    /// <summary>"Reading: graphics card": the parts are read side by side, so it names the one that started last.</summary>
    private static string ReadingText(string part) => Loc.Instance.Format("Scan_Probe", PartName(ScanPart.GroupOf(part)));

    private static string PartName(ScanGroup group) => Loc.Instance[$"Part_{group}"];

    private static string PartNames(IEnumerable<string> parts) => string.Join(", ", parts.Select(ScanPart.GroupOf).Distinct().Order().Select(PartName));

    /// <summary>The parts of the PC that have not answered while the others are shown; null when all have.</summary>
    public string? StillReadingText => HasScore && _state.StillReading is { Count: > 0 } parts ? Loc.Instance.Format("Scan_StillReadingParts", PartNames(parts)) : null;

    private IReadOnlySet<string> _saidStillReading = new HashSet<string>();

    /// <summary>The results have changed: a part that hung has answered, or its time is up.</summary>
    private void OnPartsShown()
    {
        OnPropertyChanged(nameof(StillReadingText));
        var came = _saidStillReading.Where(p => !_state.StillReading.Contains(p) && Profile?.ProbeFailed(p) == false).ToList();
        _saidStillReading = _state.StillReading;
        // Nobody asked for it at this moment, and rows change under the reader.
        if (came.Count > 0) _system.Say(Loc.Instance.Format("Scan_LateAnnounce", PartNames(came), Verdict));
    }

    // ---------------- the offer to install ----------------

    /// <summary>The card "Keep Tunero on this PC?" shows. It stays until it is answered, also at the next start.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IntroLine), nameof(UpdateCheckNote))]
    private bool _installOffered;

    /// <summary>The signature that decides on the card is still being checked: a first start shows the card or the note, not one after the other.</summary>
    private bool _offerPending;

    /// <summary>This copy lies on a stick or a share: an install copies it and leaves it there.</summary>
    private bool _setupPortable;

    public string InstallCardText => _setupPortable ? Loc.Instance.Format("Setup_CardTextStick", SetupFolder) : Loc.Instance["Setup_CardText"];

    /// <summary>An entry for the copy on a stick would lead nowhere once the stick is out: there the box means the installed copy.</summary>
    public string SetupStartMenuText => Loc.Instance[_setupPortable ? "Setup_StartMenuStick" : "Setup_StartMenu"];

    private bool IntroOpen => !_settings.IntroSeen || OfferPreviewed;

    /// <summary>
    /// How the app works, for a first start: a note of its own where no install is offered. With the one request nobody
    /// clicks for, unless that is turned off. Null once it was read.
    /// </summary>
    public string? IntroNote => !IntroOpen ? null : UpdateCheckNote is { } check ? Loc.Instance["Intro_Text"] + " " + check : Loc.Instance["Intro_Text"];

    /// <summary>With the offer, the same in two places: over the verdict that the scan only reads, on the card the check for updates.</summary>
    public string? IntroLine => IntroOpen && InstallOffered ? Loc.Instance["Intro_Text"] : null;

    public string? UpdateCheckNote => IntroOpen && (_settings.CheckForUpdates || OfferPreviewed) ? Loc.Instance["Setup_UpdateCheck"] : null;

    private Task<string?>? _publisher;

    /// <summary>
    /// Free, without a catch, and who signed this copy (the card, Settings > About): the publisher follows once it is read. An
    /// unsigned copy names none.
    /// </summary>
    public string FreeText => _publisher is { IsCompletedSuccessfully: true, Result: { } name }
        ? Loc.Instance["Setup_Free"] + " " + Loc.Instance.Format("Setup_Publisher", name) : Loc.Instance["Setup_Free"];

    /// <summary>
    /// The signature covers the whole exe, about 75 MB: read once, and only when the line comes into view. The binding cannot
    /// say when, because the card is part of the Overview at every start and a hidden one is bound as well.
    /// </summary>
    private async Task ReadPublisherAsync()
    {
        if (_publisher is not null) return;
        _publisher = Task.Run(_setup.Publisher);
        if (await _publisher is not null) OnPropertyChanged(nameof(FreeText));
    }

    partial void OnInstallOfferedChanged(bool value)
    {
        if (value) ReadPublisherAsync().Forget("publisher");
    }

    private bool _installChecked;

    /// <summary>What only Settings shows and costs reading the exe: who signed it, and whether it can install itself where the start did not have to know.</summary>
    private async Task ReadForSettingsAsync()
    {
        ReadPublisherAsync().Forget("publisher");
        if (_installChecked) return;
        _installChecked = true;
        if (await _setup.CanInstallAsync()) CanInstall = true;
    }

    private bool _offerPreviewed;

    private bool OfferPreviewed => _offerPreviewed && InstallOffered;

    /// <summary>
    /// Developer aid (--setup-shot): the card as a signed copy in Downloads or one on a stick gets it at its first start,
    /// whatever this PC's settings say.
    /// </summary>
    internal void PreviewInstallOffer(bool portable)
    {
        (_setupPortable, _offerPreviewed) = (portable, true);
        _publisher = Task.FromResult<string?>("Open Source Developer Joshua Zürn");
        CanInstall = true;
        InstallOffered = true;
        NotifySetupTexts();
        BuildBanners();
    }

    private void NotifySetupTexts()
    {
        foreach (var name in new[] { nameof(InstallCardText), nameof(SetupStartMenuText), nameof(SetupProgramFilesHint), nameof(IntroNote), nameof(IntroLine), nameof(UpdateCheckNote), nameof(FreeText), nameof(StillReadingText) })
            OnPropertyChanged(name);
    }
}
