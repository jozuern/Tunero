using System.Globalization;
using System.IO;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Catalog;
using Optimizer.Core.Media;
using Optimizer.Core.Platform;
using Wpf.Ui.Controls;

namespace Optimizer.App.Tests;

/// <summary>
/// The install media page without the window: a fake catalog, a fake ISO reader, a build that only records the request
/// (or fails as told), fixed keyboards, and a temp folder for the files the page checks. Nothing downloads, attaches an
/// ISO, runs DISM or writes outside the temp folder.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class InstallMediaViewModelTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "tunero-media-vm-" + Guid.NewGuid().ToString("N"));
    private readonly FakePageHost _host = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly List<MediaRequest> _requests = [];
    private readonly string _language = Loc.Instance.Language;

    /// <summary>What the fake build does with a request; null: records it and returns its output path.</summary>
    private Func<MediaRequest, CancellationToken, Task<string>>? _build;

    /// <summary>The size, hash and log the fake build returns for the ISO it is asked for; null: a sample.</summary>
    private MediaBuildResult? _result;

    private string? _clipboard;
    private readonly List<string> _shown = [];

    /// <summary>What the fake build reports before it ends; null: one report of Unpack at 50 percent.</summary>
    private Action<IProgress<MediaProgress>>? _reports;

    /// <summary>What the fake ISO reader finds in an own ISO.</summary>
    private IsoInfo _iso = Iso(Image(1, "Core", "Windows 11 Home"), Image(2, "Professional", "Windows 11 Pro"));

    public InstallMediaViewModelTests()
    {
        Directory.CreateDirectory(_root);
        // The review before a build is confirmed unless a test cancels it.
        _dialogs.ConfirmApplyResult = new ConfirmResult(false);
    }

    public void Dispose()
    {
        Loc.Instance.SetLanguage(_language);
        Directory.Delete(_root, recursive: true);
    }

    private static readonly IReadOnlyList<EsdFile> Files =
    [
        Esd("en-us", "English (United States)", "Professional"), Esd("en-us", "English (United States)", "Core"),
        Esd("de-de", "German (Germany)", "Professional"), Esd("de-de", "German (Germany)", "Core"),
    ];

    private static EsdFile Esd(string code, string language, string edition, string build = "26300.9711") =>
        new($"{build}.261011-1601.26h2_ge_release_svc_refresh_CLIENTCONSUMER_RET_x64FRE_{code}.esd", code, language, edition, "x64",
            6L << 30, new string('a', 64), new Uri($"http://dl.delivery.mp.microsoft.com/filestreamingservice/files/{code}.esd"));

    private static WimImageInfo Image(int index, string edition, string name, string arch = "x64", int build = 26300, string language = "de-DE") =>
        new(index, name, edition, arch, $"10.0.{build}.1", build, language, [language]);

    private static IsoInfo Iso(params WimImageInfo[] images) => new("install.wim", images, HasBootWim: true);

    private sealed class FakeCatalog : IMediaCatalogSource
    {
        public Task<IReadOnlyList<EsdFile>> LoadAsync(string arch, IProgress<string>? p, CancellationToken ct) => Task.FromResult(Files);
    }

    private sealed class FixedCatalog(IReadOnlyList<EsdFile> files) : IMediaCatalogSource
    {
        public Task<IReadOnlyList<EsdFile>> LoadAsync(string arch, IProgress<string>? p, CancellationToken ct) => Task.FromResult(files);
    }

    private string RememberedFile => Path.Combine(_root, "media-choices.json");

    private string Exe()
    {
        var exe = Path.Combine(_root, "Tunero.exe");
        File.WriteAllText(exe, "MZ");
        return exe;
    }

    private static readonly IReadOnlyList<InputProfile> Keyboards =
    [
        new("0407:00000407", "German", "de-DE"), new("0C07:00000407", "German", "de-AT"), new("0409:00000409", "US", "en-US"),
    ];

    private InstallMediaSystem System(string? edition = "Professional", bool published = true) => new()
    {
        Elevated = true,
        ExePath = published ? Exe() : null,
        IsPublishedExe = published,
        ProfileId = () => "office",
        FreeBytes = _ => long.MaxValue,
        ReadPc = () => new ThisPcFacts(edition, false, "Anna", "de-AT", _root),
        Keyboard = () => null,
        Keyboards = () => Keyboards,
        ChoicesFile = () => RememberedFile,
        ReadIso = (_, _) => Task.FromResult(_iso),
        // The real look at the file, without the thread hop: each test goes on only once the read ended.
        IsoLength = path => Task.FromResult(InstallMediaSystem.LengthOf(path)),
        CopyText = text => (_clipboard = text) is not null,
        ShowInExplorer = path => _shown.Add(path),
    };

    private InstallMediaViewModel Media(string? edition = "Professional", bool published = true, InstallMediaSystem? system = null,
        Func<CancellationToken, Task>? cleanup = null) => new(_host, _dialogs, new FakeCatalog(),
        async (request, progress, ct) =>
        {
            _requests.Add(request);
            if (_reports is { } reports) reports(progress);
            else progress.Report(new MediaProgress(MediaStage.Unpack, 50, null));
            var iso = await (_build?.Invoke(request, ct) ?? Task.FromResult(request.OutputIso));
            return (_result ?? new MediaBuildResult(iso, 1234, new string('A', 64))) with { Iso = iso };
        },
        system ?? System(edition, published), cleanup);

    private static async Task<InstallMediaViewModel> Loaded(InstallMediaViewModel media)
    {
        await media.EnsureLoadedAsync();
        return media;
    }

    /// <summary>The file dialog of an app that runs as administrator lacks the letters of network drives: the page says what to enter.</summary>
    [Fact]
    public async Task ANetworkDriveIsReachedByItsPath()
    {
        Assert.Null((await Loaded(Media())).NetworkDriveHint);
        var system = System() with
        {
            ReadPc = () => new ThisPcFacts("Professional", false, "Anna", "de-AT", _root) { HiddenDrives = [new("Z:", @"\\nas\iso")] },
        };
        Assert.Equal(Loc.Instance.Format("Media_NetworkDrive", "Z:", @"\\nas\iso"), (await Loaded(Media(system: system))).NetworkDriveHint);
    }

    private async Task<InstallMediaViewModel> WithCatalog(InstallMediaViewModel? media = null)
    {
        media = await Loaded(media ?? Media());
        await media.CheckCatalogCommand.ExecuteAsync(null);
        return media;
    }

    /// <summary>An own ISO file in the temp folder, read by the fake reader.</summary>
    private async Task<InstallMediaViewModel> WithOwnIso(InstallMediaViewModel? media = null)
    {
        media = await Loaded(media ?? Media());
        var iso = Path.Combine(_root, "Win11.iso");
        File.WriteAllText(iso, "iso");
        media.UseDownload = false;
        media.IsoPath = iso;
        await media.IsoLoading;
        return media;
    }

    [Fact]
    public async Task FinishedCardShowsHashAndOffersCopyFolderAndLog()
    {
        var hash = "5E3A9B1C7D2F4086A1B3C5D7E9F0123456789ABCDEF0123456789ABCDEF01234";
        _result = new MediaBuildResult("", 5_712_000_000, hash) { LogPath = Path.Combine(_root, "build.log") };
        var media = await WithCatalog();
        Assert.False(media.HasFinished);
        await media.BuildCommand.ExecuteAsync(null);

        Assert.True(media.HasFinished);
        Assert.Equal(hash, media.ResultSha256);
        Assert.Equal(ByteSize.Format(5_712_000_000), media.ResultSizeText);
        Assert.Equal(media.OutputPath, media.ResultIso);
        Assert.Equal(InfoBarSeverity.Success, media.ResultSeverity);
        media.CopyHashCommand.Execute(null);
        Assert.Equal(hash, _clipboard);
        media.OpenFolderCommand.Execute(null);
        Assert.Equal([media.OutputPath!], _shown);
        Assert.True(media.ShowLogCommand.CanExecute(null));
        media.ShowLogCommand.Execute(null);
        Assert.Equal(_result.LogPath, _shown[^1]);
    }

    [Fact]
    public async Task AFailedOrNewBuildClearsTheEarlierHash()
    {
        var media = await WithCatalog();
        await media.BuildCommand.ExecuteAsync(null);
        Assert.NotNull(media.ResultSha256);

        _build = (_, _) => throw new MediaBuildException(MediaStage.Unpack, "x", 87) { LogPath = Path.Combine(_root, "build.log") };
        await media.BuildCommand.ExecuteAsync(null);
        Assert.False(media.HasFinished);
        Assert.Null(media.ResultSha256);
        Assert.Null(media.ResultIso);
        Assert.True(media.HasFailed);
        Assert.True(media.ShowLogCommand.CanExecute(null));
    }

    [Fact]
    public async Task DefaultsFollowThisPc()
    {
        Loc.Instance.SetLanguage("de");
        var media = await WithCatalog(Media("Core"));
        Assert.Equal("Core", media.Edition?.Key);
        Assert.Equal("office", media.Profile?.Key);
        Assert.Equal("de-de", media.Language?.Key);
        Assert.Equal("de-AT", media.Region?.Key);
        // No keyboard read from this PC: the region's default.
        Assert.Equal(MediaLocales.DefaultKeyboard(new CultureInfo("de-AT")), media.Keyboard?.Key);
        Assert.Equal("Anna", media.AccountNameText);
        Assert.Equal(_root, Path.GetDirectoryName(media.OutputPath));

        // An edition the media does not offer (Enterprise): Pro.
        Assert.Equal("Professional", (await WithCatalog(Media("Enterprise"))).Edition?.Key);
    }

    [Fact]
    public async Task InvalidAccountNameBlocksBuild()
    {
        var media = await WithCatalog();
        media.SkipSetup = true;
        media.AccountNameText = "Anna";
        Assert.Null(media.AccountProblem);
        Assert.True(media.CanBuild);
        media.AccountNameText = "a/b";
        Assert.Equal(Loc.Instance["Media_NameInvalid"], media.AccountProblem);
        Assert.False(media.CanBuild);
        media.AccountNameText = "Jürgen";
        Assert.Equal(Loc.Instance["Media_NameNotAscii"], media.AccountProblem);
        Assert.False(media.CanBuild);
    }

    [Fact]
    public async Task OwnIsoNeedsAFile()
    {
        var media = await Loaded(Media());
        media.UseDownload = false;
        Assert.Null(media.IsoPath);
        Assert.False(media.CanBuild);
        Assert.Equal(Loc.Instance["Media_NeedsIso"], media.BuildNote);
        media = await WithOwnIso(media);
        Assert.True(media.CanBuild);
    }

    /// <summary>
    /// The own ISO file is looked at once per read and never by a refresh: on a share that went away each look waits for
    /// the SMB timeout, and the page refreshes many times per click. While the look runs, the page goes on and says it reads.
    /// </summary>
    [Fact]
    public async Task TheOwnIsoFileIsLookedAtOncePerReadNotOnEveryRefresh()
    {
        var looks = 0;
        var answer = new TaskCompletionSource<long?>();
        var media = await Loaded(Media(system: System() with
        {
            IsoLength = _ =>
            {
                looks++;
                return answer.Task;
            },
        }));
        media.UseDownload = false;
        media.IsoPath = Path.Combine(_root, "Win11.iso");   // no such file: only the look says what is there
        Assert.True(media.IsReadingIso);
        Assert.Equal(Loc.Instance["Media_ReadingIso"], media.BuildNote);
        answer.SetResult(3L << 30);
        await media.IsoLoading;
        Assert.True(media.CanBuild);
        Assert.Contains(ByteSize.Format(MediaBuild.NeededBytes(new MediaSource(null, media.IsoPath), 3L << 30)), media.NeededText);
        // The path of the ISO file is in another card: the line names its drive.
        media.OutputPath = Path.Combine(_root, "out.iso");
        Assert.Matches($@"(drive|Laufwerk) {Path.GetPathRoot(_root)![0]}\b", media.NeededText);

        media.SmallerIso = true;
        media.SkipSetup = false;
        media.AccountNameText = "Berta";
        media.RemoveApps = false;
        media.AllowUnsupported = true;
        _ = media.SummaryText + media.BarNote + media.NeededText + media.CanBuild;
        Assert.Equal(1, looks);
    }

    /// <summary>An ISO that is gone at the read is not attached: Build names the missing file.</summary>
    [Fact]
    public async Task AMissingIsoIsNotAttached()
    {
        var reads = 0;
        var media = await Loaded(Media(system: System() with
        {
            ReadIso = (_, _) =>
            {
                reads++;
                return Task.FromResult(_iso);
            },
        }));
        media.UseDownload = false;
        media.IsoPath = Path.Combine(_root, "Gone.iso");
        await media.IsoLoading;
        Assert.Equal(0, reads);
        Assert.False(media.CanBuild);
        Assert.Equal(Loc.Instance["Media_SourceMissing"], media.BuildNote);
        Assert.Null(media.NeededText);
    }

    /// <summary>
    /// An ISO deleted after its read: the page notices when it is shown again or when Build is clicked (looked at off the
    /// window's thread), and Build then asks nothing. One that is back is read again.
    /// </summary>
    [Fact]
    public async Task AnIsoDeletedAfterItsReadIsNoticedWhenThePageIsShownOrBuildIsClicked()
    {
        var media = await WithOwnIso();
        var iso = media.IsoPath!;
        Assert.True(media.CanBuild);
        File.Delete(iso);
        Assert.True(media.CanBuild);   // a refresh does not ask the file
        media.PageShown();
        Assert.False(media.CanBuild);
        Assert.Equal(Loc.Instance["Media_SourceMissing"], media.BuildNote);

        File.WriteAllText(iso, "iso");
        media.PageShown();
        await media.IsoLoading;
        Assert.True(media.CanBuild);

        File.Delete(iso);
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(0, _dialogs.ConfirmApplyCalls);
        Assert.Empty(_requests);
        Assert.Equal(Loc.Instance["Media_SourceMissing"], media.BuildNote);
    }

    /// <summary>An ISO that is gone and back is read again with the edition chosen before, not this PC's.</summary>
    [Fact]
    public async Task AnIsoThatComesBackKeepsTheChosenEdition()
    {
        var media = await WithOwnIso();
        var iso = media.IsoPath!;
        Assert.Equal("2", media.Edition?.Key);   // this PC's Pro
        media.Edition = media.Editions.Single(e => e.Key == "1");
        File.Delete(iso);
        media.PageShown();
        Assert.False(media.CanBuild);

        File.WriteAllText(iso, "iso");
        media.PageShown();
        await media.IsoLoading;
        Assert.Equal("1", media.Edition?.Key);
        Assert.True(media.CanBuild);
        Assert.Null(media.ChoicesNote);
    }

    /// <summary>
    /// An ISO replaced by one without the chosen edition says so by that edition's name: no saved choices were involved, so
    /// it is not the note about saved choices that no longer fit.
    /// </summary>
    [Fact]
    public async Task AReplacedIsoWithoutTheChosenEditionNamesIt()
    {
        var media = await WithOwnIso();
        media.Edition = media.Editions.Single(e => e.Key == "1");
        var chosen = media.Edition.Text;
        _iso = Iso(Image(1, "Professional", "Windows 11 Pro"));
        File.WriteAllText(media.IsoPath!, "another, longer ISO");

        media.PageShown();
        await media.IsoLoading;
        Assert.Equal(InfoBarSeverity.Warning, media.ChoicesNoteSeverity);
        Assert.Equal(Loc.Instance.Format("Media_IsoEditionGone", chosen), media.ChoicesNote);
    }

    /// <summary>An ISO replaced by a file of another length is read again before Build reviews it: the checks see the new file.</summary>
    [Fact]
    public async Task AnIsoReplacedByAnotherFileIsReadAgainBeforeBuild()
    {
        var reads = 0;
        var media = await WithOwnIso(Media(system: System() with
        {
            ReadIso = (_, _) =>
            {
                reads++;
                return Task.FromResult(_iso);
            },
        }));
        Assert.Equal(1, reads);
        _iso = Iso(Image(1, "Professional", "Windows 11 Pro", arch: "ARM64"));
        File.WriteAllText(media.IsoPath!, "another, longer ISO");

        await media.BuildCommand.ExecuteAsync(null);
        await media.IsoLoading;
        Assert.Equal(2, reads);
        Assert.Equal(0, _dialogs.ConfirmApplyCalls);
        Assert.Equal("1", media.Edition?.Key);
        Assert.Equal(Loc.Instance["Media_NotX64"], media.BuildNote);
    }

    /// <summary>A replaced ISO that passes the checks: the same click reviews it once the new read is done, as Resume does.</summary>
    [Fact]
    public async Task AReplacedIsoThatFitsIsReviewedByTheSameClick()
    {
        var reads = 0;
        var media = await WithOwnIso(Media(system: System() with
        {
            ReadIso = (_, _) =>
            {
                reads++;
                return Task.FromResult(_iso);
            },
        }));
        media.Edition = media.Editions.Single(e => e.Key == "1");
        File.WriteAllText(media.IsoPath!, "another, longer ISO");
        _dialogs.ConfirmApplyResult = null;

        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(2, reads);
        Assert.Equal(1, _dialogs.ConfirmApplyCalls);
        Assert.Equal("1", media.Edition?.Key);
        Assert.Empty(_requests);
    }

    /// <summary>A look at the own ISO that ends after the switch to the download reads nothing and leaves the download's edition.</summary>
    [Fact]
    public async Task ALookThatEndsAfterTheSwitchToTheDownloadReadsNothing()
    {
        var reads = 0;
        TaskCompletionSource<long?>? look = null;
        var media = await WithCatalog(Media(system: System() with
        {
            ReadIso = (_, _) =>
            {
                reads++;
                return Task.FromResult(_iso);
            },
            IsoLength = path => look?.Task ?? Task.FromResult(InstallMediaSystem.LengthOf(path)),
        }));
        var iso = Path.Combine(_root, "Win11.iso");
        media.UseDownload = false;
        media.IsoPath = iso;   // not there yet
        await media.IsoLoading;
        Assert.Equal(0, reads);

        File.WriteAllText(iso, "iso");
        // Without RunContinuationsAsynchronously the look's end runs inside SetResult.
        look = new TaskCompletionSource<long?>();
        media.PageShown();
        media.UseDownload = true;
        media.Edition = media.Editions.Single(e => e.Key == "Core");
        look.SetResult(InstallMediaSystem.LengthOf(iso));
        Assert.Equal(0, reads);
        Assert.False(media.IsReadingIso);
        Assert.Equal("Core", media.Edition?.Key);
    }

    /// <summary>Showing the page again while the last look at the ISO still waits (a share that went away) starts no second look.</summary>
    [Fact]
    public async Task PageVisitsShareTheLookAtTheIso()
    {
        var looks = 0;
        TaskCompletionSource<long?>? look = null;
        var media = await WithOwnIso(Media(system: System() with
        {
            IsoLength = path =>
            {
                looks++;
                return look?.Task ?? Task.FromResult(InstallMediaSystem.LengthOf(path));
            },
        }));
        looks = 0;
        look = new TaskCompletionSource<long?>();
        media.PageShown();
        media.PageShown();
        media.PageShown();
        Assert.Equal(1, looks);
        look.SetResult(InstallMediaSystem.LengthOf(media.IsoPath!));
        Assert.True(media.CanBuild);
        Assert.Equal(1, looks);
    }

    /// <summary>A Downloads folder redirected to a share is not asked for a free name (each refresh would wait for the share); Build refuses it by its spelling.</summary>
    [Fact]
    public async Task ADownloadsFolderOnAShareIsNotAskedForAFreeName()
    {
        const string share = @"\\tunero-test.invalid\home\Downloads";
        var asked = new List<string>();
        var media = await WithCatalog(Media(system: System() with
        {
            ReadPc = () => new ThisPcFacts("Professional", false, "Anna", "de-AT", share),
            FileExists = path =>
            {
                asked.Add(path);
                return true;
            },
        }));
        Assert.Empty(asked);
        Assert.Equal(share, Path.GetDirectoryName(media.OutputPath));
        Assert.DoesNotContain("(2)", media.OutputPath);
        Assert.Equal(Loc.Instance["Media_OutputNotLocal"], media.BuildNote);
    }

    /// <summary>The own ISO is read before the build: its editions are offered, with its build, language and architecture.</summary>
    [Fact]
    public async Task OwnIsoShowsItsEditionsAndBuildsTheChosenImage()
    {
        var media = await WithOwnIso();
        Assert.Equal(["1", "2"], media.Editions.Select(e => e.Key));
        Assert.Equal([Loc.Instance["Media_Edition_Core"], Loc.Instance["Media_Edition_Professional"]], media.Editions.Select(e => e.Text));
        Assert.Equal("2", media.Edition?.Key);
        Assert.Contains("26300", media.IsoText);
        Assert.Contains("de-DE", media.IsoText);
        Assert.Contains("x64", media.IsoText);

        await media.BuildCommand.ExecuteAsync(null);
        var r = Assert.Single(_requests);
        Assert.Equal(Path.Combine(_root, "Win11.iso"), r.Source.IsoPath);
        Assert.Equal(("Professional", 2), (r.Edition, r.IsoIndex));
        Assert.Equal("de-DE", r.Answers.UiLanguage);
    }

    [Fact]
    public async Task OwnIsoThatIsNotWindows11ForX64IsRefused()
    {
        _iso = Iso(Image(1, "Professional", "Windows 11 Pro", arch: "ARM64"));
        var media = await WithOwnIso();
        Assert.False(media.CanBuild);
        Assert.Equal(Loc.Instance["Media_NotX64"], media.BuildNote);

        _iso = Iso(Image(1, "Professional", "Windows 10 Pro", build: 19045));
        media = await WithOwnIso();
        Assert.Equal(Loc.Instance["Media_NotWindows11"], media.BuildNote);

        _iso = new IsoInfo(null, [], HasBootWim: true);
        media = await WithOwnIso();
        Assert.Equal(Loc.Instance["Media_NotWindows11"], media.BuildNote);
        Assert.Empty(media.Editions);
    }

    /// <summary>
    /// A "debloated" ISO with a SetupComplete.cmd: the page names the file and where it ends up, leaves it out unless the
    /// user keeps it, and says so in the review. Keeping it counts for this ISO only: another one, and the next visit with the
    /// remembered choices, start without scripts again.
    /// </summary>
    [Fact]
    public async Task OwnIsoFilesAreListedAndItsScriptsLeftOutUnlessKept()
    {
        Loc.Instance.SetLanguage("en");
        var media = await WithOwnIso();
        Assert.Equal(Loc.Instance["Media_AddsNone"], media.IsoAddsNone);
        Assert.Null(media.IsoAddsNote);

        var plain = _iso;
        _iso = plain with { Additions = [new(@"sources\$OEM$\$$\Setup\Scripts\SetupComplete.cmd", true), new(@"sources\$OEM$\$1\Drivers\lan.inf", false)] };
        media = await WithOwnIso();
        Assert.Null(media.IsoAddsNone);
        Assert.Equal(Loc.Instance.Format("Media_AddsMany", 2), media.IsoAddsNote);
        Assert.Equal(InfoBarSeverity.Warning, media.IsoAddsSeverity);
        Assert.Equal(@"C:\Windows\Setup\Scripts\SetupComplete.cmd", media.IsoScripts);
        Assert.Equal(@"C:\Drivers\lan.inf", media.IsoOtherFiles);
        Assert.True(media.LeaveOutIsoScripts);
        Assert.Contains(media.ReviewRequest()!.Changes, l => l.Target == Loc.Instance["Media_Review_IsoOut"] && l.After == media.IsoScripts);
        await media.BuildCommand.ExecuteAsync(null);
        Assert.False(_requests[^1].KeepIsoScripts);

        media.LeaveOutIsoScripts = false;
        await media.BuildCommand.ExecuteAsync(null);
        Assert.True(_requests[^1].KeepIsoScripts);

        // The download has nothing to list or to keep.
        media.UseDownload = true;
        Assert.Null(media.IsoAddsNote);
        media.UseDownload = false;

        // The next visit: the ISO is remembered, agreeing to its scripts is not.
        media = await Loaded(Media());
        await media.IsoLoading;
        Assert.NotNull(media.IsoPath);
        Assert.True(media.LeaveOutIsoScripts);

        media.LeaveOutIsoScripts = false;
        media.IsoPath = IsoFile("Other.iso");
        await media.IsoLoading;
        Assert.True(media.LeaveOutIsoScripts);

        _iso = plain with { Additions = null };
        media = await WithOwnIso();
        Assert.Equal(Loc.Instance["Media_AddsUnread"], media.IsoAddsNote);
        Assert.Equal(InfoBarSeverity.Warning, media.IsoAddsSeverity);
        Assert.False(media.HasIsoScripts);
    }

    [Fact]
    public async Task OwnIsoInUseIsSaid()
    {
        var system = System() with { ReadIso = (_, _) => throw new IsoAttachException(32, "in use") };
        var media = await WithOwnIso(Media(system: system));
        Assert.False(media.CanBuild);
        Assert.Equal(Loc.Instance["Media_IsoInUse"], media.BuildNote);
    }

    [Fact]
    public async Task BuildAsksForTheReviewAndCancelBuildsNothing()
    {
        var media = await WithCatalog();
        _dialogs.ConfirmApplyResult = null;
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(1, _dialogs.ConfirmApplyCalls);
        Assert.Empty(_requests);
        Assert.False(media.IsBuilding);

        _dialogs.ConfirmApplyResult = new ConfirmResult(false);
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(2, _dialogs.ConfirmApplyCalls);
        Assert.Single(_requests);
        Assert.Equal(Loc.Instance["Media_BuildButton"], _dialogs.ConfirmApplyRequests[1].Primary);
    }

    [Fact]
    public async Task SummaryTextFollowsTheChoices()
    {
        var media = await WithCatalog();
        var changed = new List<string?>();
        media.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        // The first line names the image, the second what goes into it.
        Assert.Contains("Windows 11 ", media.SummaryText);
        Assert.Contains("26300.9711", media.SummaryText);
        var before = media.SummaryChangesText;
        Assert.Contains("Anna", before);
        var count = media.AppRows.Count(r => r.IsChecked);
        Assert.True(count > 0);
        Assert.Contains(Loc.Instance.Format("Media_Summary_Apps", count), before, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Loc.Instance.Format("Media_Summary_Apps", count), media.SummaryText, StringComparison.OrdinalIgnoreCase);

        foreach (var row in media.AppGroups.First(g => g.Rows.Any(r => r.IsChecked)).Rows) row.IsChecked = false;
        Assert.Contains(nameof(InstallMediaViewModel.SummaryChangesText), changed);
        Assert.NotEqual(before, media.SummaryChangesText);
        Assert.DoesNotContain(Loc.Instance.Format("Media_Summary_Apps", count), media.SummaryChangesText, StringComparison.OrdinalIgnoreCase);

        changed.Clear();
        media.AccountNameText = "Berta";
        Assert.Contains(nameof(InstallMediaViewModel.SummaryChangesText), changed);
        Assert.Contains("Berta", media.SummaryChangesText);
    }

    /// <summary>Before there is an image the bar's line says what keeps Build off, and the note beside it does not repeat it.</summary>
    [Fact]
    public async Task WithoutAnImageTheBarSaysWhatIsMissingOnce()
    {
        var media = await Loaded(Media());
        Assert.Equal(Loc.Instance["Media_NeedsCatalog"], media.SummaryText);
        Assert.Null(media.SummaryChangesText);
        Assert.Null(media.BarNote);
        Assert.Equal(Loc.Instance["Media_NeedsCatalog"], media.BuildNote);

        media.UseDownload = false;
        Assert.Equal(Loc.Instance["Media_NeedsIso"], media.SummaryText);
        Assert.Null(media.BarNote);

        var unelevated = await Loaded(Media(system: System() with { Elevated = false }));
        Assert.Equal(Loc.Instance["Media_NeedsAdmin"], unelevated.SummaryText);
        Assert.Null(unelevated.BarNote);
        await unelevated.CheckCatalogCommand.ExecuteAsync(null);
        // With an image the bar names it, and the note beside it says why Build is off.
        Assert.Contains("26300.9711", unelevated.SummaryText);
        Assert.Equal(Loc.Instance["Media_NeedsAdmin"], unelevated.BarNote);
    }

    [Fact]
    public async Task BuildPassesTheChoices()
    {
        var media = await WithCatalog();
        media.Language = media.Languages.Single(l => l.Key == "en-us");
        media.RemoveApps = true;
        media.SkipSetup = true;
        media.AccountNameText = "Anna";
        media.Region = media.Regions.Single(r => r.Key == "hi-IN");
        media.Keyboard = media.Keyboards.Single(k => k.Key == "0407:00000407");
        media.AllowUnsupported = true;
        media.ApplyProfile = true;
        media.Profile = media.Profiles.Single(p => p.Key == "gaming");
        await media.BuildCommand.ExecuteAsync(null);

        var r = Assert.Single(_requests);
        // The consumer apps the measured image of this build and edition holds (mediaimages.json), not the whole group.
        var measured = MediaChoices.MeasuredApps(CatalogData.Current.MediaImages, r.Source.Download!)!;
        var consumer = MediaChoices.PageApps(CatalogData.Current.Appx, measured).Where(a => a.Group == "consumer").Select(a => a.Name).Order();
        Assert.Equal(consumer, r.RemoveApps.Order());
        Assert.DoesNotContain("Microsoft.People", r.RemoveApps);
        Assert.Equal("en-us", r.Source.Download?.LanguageCode);
        Assert.Equal("Professional", r.Edition);
        Assert.Null(r.IsoIndex);
        Assert.Equal("Professional", r.Source.Download?.Edition);
        Assert.True(r.Answers.AllowUnsupported);
        Assert.True(r.Answers.SkipSetup);
        Assert.Equal("Anna", r.Answers.AccountName);
        Assert.Equal("amd64", r.Answers.Architecture);
        Assert.Equal("en-US", r.Answers.UiLanguage);
        Assert.Equal("0407:00000407", r.Answers.InputLocale);
        Assert.Equal("hi-IN", r.Answers.UserLocale);
        // Hindi is Unicode-only: Windows takes no such system locale.
        Assert.Equal("en-US", r.Answers.SystemLocale);
        Assert.True(r.Answers.FirstSignInTunero);
        Assert.Equal("gaming", r.FirstSignIn?.Profile);
        Assert.Equal(media.OutputPath, r.OutputIso);
        Assert.Equal(_root, Path.GetDirectoryName(r.OutputIso));
        Assert.Equal(InfoBarSeverity.Success, media.ResultSeverity);
        Assert.False(media.IsBuilding);
    }

    [Fact]
    public async Task FailureShowsStageAndLog()
    {
        var log = Path.Combine(_root, "media.log");
        _build = (_, _) => throw new MediaBuildException(MediaStage.Unpack, "x", 87) { LogPath = log };
        var media = await WithCatalog();
        var shown = 0;
        media.ResultShown += (_, _) => shown++;
        Assert.False(media.ShowFailedBar);
        await media.BuildCommand.ExecuteAsync(null);

        // The reason is on the Build card at the page's end: it scrolls into view, and the bar says the build failed.
        Assert.Equal(1, shown);
        Assert.True(media.ShowFailedBar);
        Assert.Contains(Loc.Instance["Media_Stage_Unpack"], media.ResultText);
        Assert.Contains("87", media.ResultText);
        Assert.Contains(log, media.ResultText);
        Assert.Equal(log, media.ResultLogPath);
        Assert.Equal(InfoBarSeverity.Error, media.ResultSeverity);
        Assert.Contains(_host.Results, r => r.Severity == InfoBarSeverity.Error && r.Text.Contains(Loc.Instance["Media_Stage_Unpack"]));

        _build = null;
        await media.BuildCommand.ExecuteAsync(null);
        Assert.False(media.ShowFailedBar);
        Assert.Equal(1, shown);
    }

    [Fact]
    public async Task AFailureWithAKnownReasonShowsItsText()
    {
        _build = (_, _) => throw new MediaBuildException(MediaStage.Download, "x", key: "Media_NotEnoughSpace");
        var media = await WithCatalog();
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Contains(Loc.Instance["Media_NotEnoughSpace"], media.ResultText);
    }

    /// <summary>The download: the allowlist apps Microsoft's image can hold (no manufacturer, third-party or legacy apps).</summary>
    [Fact]
    public async Task AppRowsComeFromTheAllowlist()
    {
        var media = await Loaded(Media());
        var appx = CatalogData.Current.Appx;
        var offered = appx.Apps.Where(a => MediaChoices.MicrosoftImageGroups.Contains(a.Group)).ToList();
        Assert.Equal(offered.Count, media.AppRows.Count);
        Assert.DoesNotContain(media.AppRows, r => appx.IsProtected(r.Entry.Name));
        Assert.DoesNotContain(media.AppRows, r => r.Entry.Group is "oem" or "thirdParty" or "legacy");
        Assert.All(media.AppRows, r => Assert.Equal(r.Entry.Group == "consumer", r.IsChecked));
        Assert.Equal(offered.Select(a => a.Group).Distinct().Count(), media.AppGroups.Count);
        Assert.Equal(Loc.Instance["Media_AppsFromDownload"], media.AppsSourceText);
        var consumer = appx.Apps.Count(a => a.Group == "consumer");
        // Nobody knows yet which of them this image holds: the count is the most it can be.
        Assert.Equal(Loc.Instance.Format("Media_AppsSummaryUpTo", consumer), media.AppsSummary);
        media.AppRows[0].IsChecked = !media.AppRows[0].IsChecked;
        Assert.NotEqual(Loc.Instance.Format("Media_AppsSummaryUpTo", consumer), media.AppsSummary);
    }

    /// <summary>The number of apps is exact only once the list is the image's own; until then the card and the bar say "up to".</summary>
    [Fact]
    public async Task TheAppCountSaysUpToUntilTheImageIsKnown()
    {
        // A catalog image nobody measured.
        var unknown = Files.Select(f => Esd(f.LanguageCode, f.Language, f.Edition, "99999.1")).ToList();
        var media = await WithCatalog(new InstallMediaViewModel(_host, _dialogs, new FixedCatalog(unknown), (_, _, _) => throw new NotSupportedException(), System()));
        var count = media.AppRows.Count(r => r.IsChecked);
        Assert.Equal(Loc.Instance.Format("Media_AppsSummaryUpTo", count), media.AppsSummary);
        Assert.Contains(Loc.Instance.Format("Media_Summary_AppsUpTo", count), media.SummaryChangesText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Loc.Instance.Format("Media_Summary_AppsUpTo", count) + ",", media.SummaryChangeParts, StringComparer.OrdinalIgnoreCase);

        // Measured (mediaimages.json), and an own ISO whose apps were read: exactly these.
        media = await WithCatalog();
        Assert.Equal(Loc.Instance.Format("Media_AppsSummary", media.AppRows.Count(r => r.IsChecked)), media.AppsSummary);
        var system = System() with { ReadIsoApps = (_, _, _) => Task.FromResult<IReadOnlyList<string>>(["Microsoft.BingNews_4.1.0.0_x64__8wekyb3d8bbwe"]) };
        media = await WithOwnIso(Media(system: system));
        await media.AppsLoading;
        Assert.Equal(Loc.Instance.Format("Media_AppsSummary", 1), media.AppsSummary);
        Assert.Contains(Loc.Instance.Format("Media_Summary_Apps", 1), media.SummaryChangesText, StringComparison.OrdinalIgnoreCase);

        // An own ISO whose apps could not be read.
        media = await WithOwnIso(Media(system: System() with { ReadIsoApps = (_, _, _) => throw new IOException("dism") }));
        await media.AppsLoading;
        Assert.StartsWith(Loc.Instance.Format("Media_AppsSummaryUpTo", ""), media.AppsSummary);
    }

    /// <summary>An own ISO: the list holds exactly the allowlist apps its chosen edition has, read again for another edition.</summary>
    [Fact]
    public async Task OwnIsoListsTheAppsOfItsEdition()
    {
        var reads = new List<int>();
        var system = System() with
        {
            ReadIsoApps = (_, index, _) =>
            {
                reads.Add(index);
                IReadOnlyList<string> apps = index == 2
                    ? ["Microsoft.BingNews_4.1.0.0_x64__8wekyb3d8bbwe", "Microsoft.GamingApp_2.0.0.0_x64__8wekyb3d8bbwe", "Microsoft.WindowsStore_1.0.0.0_x64__8wekyb3d8bbwe",
                       "SpotifyAB.SpotifyMusic_1.0.0.0_x64__zpdnekdrzrea0"]
                    : ["Microsoft.BingWeather_4.0.0.0_x64__8wekyb3d8bbwe"];
                return Task.FromResult(apps);
            },
        };
        var media = await WithOwnIso(Media(system: system));
        await media.AppsLoading;
        Assert.Equal([2], reads);
        // The Store is protected: never offered. A third-party app the image holds is listed, unticked.
        Assert.Equal(["Microsoft.BingNews", "Microsoft.GamingApp", "SpotifyAB.SpotifyMusic"], media.AppRows.Select(r => r.Entry.Name).Order());
        Assert.Equal([true, false, false], media.AppRows.OrderBy(r => r.Entry.Name).Select(r => r.IsChecked));
        Assert.Equal(Loc.Instance.Format("Media_AppsFromIso", 3), media.AppsSourceText);

        // News unticked by hand stays unticked when the list comes back.
        media.AppRows.Single(r => r.Entry.Name == "Microsoft.BingNews").IsChecked = false;
        media.Edition = media.Editions.Single(e => e.Key == "1");
        await media.AppsLoading;
        Assert.Equal(["Microsoft.BingWeather"], media.AppRows.Select(r => r.Entry.Name));
        media.Edition = media.Editions.Single(e => e.Key == "2");
        await media.AppsLoading;
        Assert.Equal([2, 1], reads);
        Assert.False(media.AppRows.Single(r => r.Entry.Name == "Microsoft.BingNews").IsChecked);

        await media.BuildCommand.ExecuteAsync(null);
        Assert.Empty(Assert.Single(_requests).RemoveApps);

        // Back to the download: the list of what Microsoft's image can hold again.
        media.UseDownload = true;
        Assert.Equal(Loc.Instance["Media_AppsFromDownload"], media.AppsSourceText);
        Assert.DoesNotContain(media.AppRows, r => r.Entry.Name == "SpotifyAB.SpotifyMusic");
    }

    /// <summary>A failed read of the image's apps leaves the list of what a Microsoft image can hold, and says so.</summary>
    [Fact]
    public async Task OwnIsoWhoseAppsCannotBeReadKeepsTheMicrosoftList()
    {
        var system = System() with { ReadIsoApps = (_, _, _) => Task.FromException<IReadOnlyList<string>>(new DismException(5, "Error: 5")) };
        var media = await WithOwnIso(Media(system: system));
        await media.AppsLoading;
        Assert.Equal(Loc.Instance["Media_AppsIsoFailed"], media.AppsSourceText);
        Assert.Equal(CatalogData.Current.Appx.Apps.Count(a => MediaChoices.MicrosoftImageGroups.Contains(a.Group)), media.AppRows.Count);
        Assert.True(media.CanBuild);
    }

    /// <summary>A group's check box ticks all of the group, then none; with some ticked it shows neither.</summary>
    [Fact]
    public async Task GroupCheckBoxTicksTheWholeGroup()
    {
        var media = await Loaded(Media());
        var group = media.AppGroups.Single(g => g.Key == "microsoft");
        Assert.False(group.AllChecked);
        group.Rows[0].IsChecked = true;
        Assert.Null(group.AllChecked);
        group.AllChecked = true;
        Assert.All(group.Rows, r => Assert.True(r.IsChecked));
        Assert.True(group.AllChecked);
        group.AllChecked = false;
        Assert.All(group.Rows, r => Assert.False(r.IsChecked));
        Assert.Equal(Loc.Instance.Format("Media_AppsChosen", 0, group.Rows.Count), group.Summary);
    }

    /// <summary>
    /// A two-state check box turns a click on the mixed state into false (WPF's ToggleButton): that ticks the rest of the
    /// group instead of clearing the ticks it opened with.
    /// </summary>
    [Fact]
    public async Task AClickOnAGroupWithSomeTickedTicksAll()
    {
        var media = await Loaded(Media());
        var group = media.AppGroups.Single(g => g.Key == "microsoft");
        group.Rows[0].IsChecked = true;
        Assert.Null(group.AllChecked);
        // The page's check box, bound as in the XAML, toggled the way a click or a screen reader toggles it.
        bool? afterFirst = false, afterSecond = true, boxAfterFirst = false;
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                var box = new global::System.Windows.Controls.CheckBox { DataContext = group };
                box.SetBinding(global::System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, nameof(MediaAppGroup.AllChecked));
                var toggle = (global::System.Windows.Automation.Provider.IToggleProvider)new global::System.Windows.Automation.Peers.CheckBoxAutomationPeer(box);
                toggle.Toggle();
                afterFirst = group.AllChecked;
                boxAfterFirst = box.IsChecked;
                toggle.Toggle();
                afterSecond = group.AllChecked;
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        Assert.Null(error);
        Assert.True(afterFirst);
        Assert.True(boxAfterFirst);
        Assert.False(afterSecond);
    }

    [Fact]
    public async Task ProfileNeedsTheSingleFileExe()
    {
        var media = await Loaded(Media(published: false));
        Assert.False(media.CanApplyProfile);
        Assert.False(media.ApplyProfile);
        Assert.Equal(Loc.Instance["Media_ProfileNeedsRelease"], media.ProfileNote);
        // The apps to install need the Tunero copy too.
        Assert.False(media.CanInstallApps);
        Assert.Equal(Loc.Instance["Media_InstallNeedsProfile"], media.InstallNote);
    }

    /// <summary>The app catalog's machine-wide apps, none ticked; the ticked ones go to the first sign-in with the profile.</summary>
    [Fact]
    public async Task TickedAppsGoToTheFirstSignIn()
    {
        var media = await WithCatalog();
        Assert.Equal(MediaChoices.InstallableApps(CatalogData.Current.Apps).Count(), media.InstallRows.Count);
        // Per-user apps too: the first sign-in installs them as the account that signed in.
        Assert.Contains(media.InstallRows, r => r.App.Scope == Optimizer.Core.Apps.AppScope.User);
        Assert.All(media.InstallRows, r => Assert.False(r.IsChecked));
        Assert.Null(media.InstallSummary);

        media.InstallRows.Single(r => r.Key == "Valve.Steam").IsChecked = true;
        // Ticked while the card is off: nothing is installed.
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Null(Assert.Single(_requests).FirstSignIn!.Apps);

        media.InstallApps = true;
        Assert.Equal(Loc.Instance.Format("Media_InstallSummary", 1), media.InstallSummary);
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(["Valve.Steam"], _requests[^1].FirstSignIn!.Apps);

        // Without the profile there is no Tunero copy to install them: the greyed switch says Off, and the choice stays.
        media.ApplyProfile = false;
        Assert.False(media.CanInstallApps);
        Assert.False(media.InstallAppsSwitch);
        Assert.True(media.InstallApps);
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Null(_requests[^1].FirstSignIn);
        media.ApplyProfile = true;
        Assert.True(media.InstallAppsSwitch);
    }

    /// <summary>
    /// The user's own changes: ids of this PC, all ticked, without the ones nobody could confirm at the first sign-in. Only the
    /// ticked ones go to the media, and only while the profile does.
    /// </summary>
    [Fact]
    public async Task OwnChangesOfThisPcGoToTheFirstSignIn()
    {
        var media = await WithCatalog(Media(system: System() with { OwnChanges = () => ["gpu.gameMode", "input.mouseAccelOff", "security.vbsOff", "nvidia.made.up"] }));
        Assert.Equal((false, false, null), (media.OwnChangesSwitch, media.HasOwnChanges, media.OwnChangesSummary));
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Null(Assert.Single(_requests).FirstSignIn!.Changes);

        await media.TakeOwnChangesCommand.ExecuteAsync(null);
        Assert.True(media.OwnChangesSwitch);
        Assert.Equal(["gpu.gameMode", "input.mouseAccelOff"], media.OwnChanges!.Rows.Select(r => r.Key).Order(StringComparer.Ordinal));
        // What stays out is counted, with the way to it.
        Assert.Equal(Loc.Instance.Format("Media_OwnFromHere", 2) + " " + Loc.Instance.Format("Media_OwnLeftOut", 2), media.OwnChangesText);

        media.OwnChanges.Rows.Single(r => r.Key == "gpu.gameMode").IsChecked = false;
        Assert.Equal(Loc.Instance.Format("Media_OwnSummary", 1), media.OwnChangesSummary);
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(["input.mouseAccelOff"], _requests[^1].FirstSignIn!.Changes);
        // The review before the build names it.
        var title = ChangeRunner.TitleOf(Optimizer.Core.Tweaks.TweakCatalog.Current.Get("input.mouseAccelOff")!, Loc.Instance.Language);
        Assert.Contains(_dialogs.ConfirmApplyRequests[^1].Changes, l => l.After.Contains(title, StringComparison.Ordinal));

        media.ApplyProfile = false;
        Assert.False(media.OwnChangesSwitch);
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Null(_requests[^1].FirstSignIn);
    }

    /// <summary>A change with a number of the user's own says it in the list and in the review, and goes on the media with it.</summary>
    [Fact]
    public async Task AnOwnNumberGoesToTheFirstSignIn()
    {
        var media = await WithCatalog(Media(system: System() with { OwnChanges = () => ["explorer.multiSelectMenu=60"] }));
        await media.TakeOwnChangesCommand.ExecuteAsync(null);
        var tweak = Optimizer.Core.Tweaks.TweakCatalog.Current.Get("explorer.multiSelectMenu")!;
        var title = $"{ChangeRunner.TitleOf(tweak, Loc.Instance.Language)}: {tweak.Value!.Text(Loc.Instance.Language, 60)}";
        Assert.Equal(title, Assert.Single(media.OwnChanges!.Rows).Title);
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(["explorer.multiSelectMenu=60"], _requests[^1].FirstSignIn!.Changes);
        Assert.Contains(_dialogs.ConfirmApplyRequests[^1].Changes, l => l.After.Contains(title, StringComparison.Ordinal));
    }

    /// <summary>The same from an exported file. One that is none changes nothing; without changes here the switch goes back off.</summary>
    [Fact]
    public async Task OwnChangesCanComeFromAChangesFile()
    {
        var media = await WithCatalog(Media(system: System() with { OwnChanges = () => [] }));
        media.OwnChangesSwitch = true;
        await (media.TakeOwnChangesCommand.ExecutionTask ?? Task.CompletedTask);
        Assert.Equal((false, false, Loc.Instance["Media_OwnNoneHere"]), (media.OwnChangesSwitch, media.HasOwnChanges, media.OwnChangesText));

        _dialogs.OpenFile = Path.Combine(_root, "changes.tunero.json");
        File.WriteAllText(_dialogs.OpenFile, """{"kind":"pcoptimizer-changes","format":1,"tweaks":["input.mouseAccelOff"],"priorities":[],"existing":["gpu.gameMode"],"command":"cmd.exe"}""");
        await media.LoadOwnChangesCommand.ExecuteAsync(null);
        Assert.Equal(Loc.Instance.Format("Media_OwnFromFile", 2, "changes.tunero.json"), media.OwnChangesText);
        Assert.Equal(2, media.OwnChanges!.Rows.Count);

        File.WriteAllText(_dialogs.OpenFile, """{"kind":"something else"}""");
        await media.LoadOwnChangesCommand.ExecuteAsync(null);
        Assert.Equal((Loc.Instance["Transfer_Invalid"], 2), (media.OwnChangesText, media.OwnChanges.Rows.Count));
    }

    /// <summary>The apps installed here are ticked, whatever is ticked already stays, and an app off the list is not offered.</summary>
    [Fact]
    public async Task TheAppsInstalledHereCanBeTicked()
    {
        IReadOnlySet<string> here = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "valve.steam", "Vendor.App" };
        var media = await WithCatalog(Media(system: System() with { InstalledApps = () => Task.FromResult(here) }));
        media.InstallRows.Single(r => r.Key == "Mozilla.Firefox").IsChecked = true;
        await media.TickInstalledCommand.ExecuteAsync(null);
        Assert.Equal(["Mozilla.Firefox", "Valve.Steam"], media.InstallRows.Where(r => r.IsChecked).Select(r => r.Key).Order(StringComparer.Ordinal));
        Assert.True(media.InstallAppsSwitch);
        Assert.Equal(Loc.Instance.Format("Media_InstalledTicked", 1), media.InstalledText);

        here = new HashSet<string>();
        await media.TickInstalledCommand.ExecuteAsync(null);
        Assert.Equal(Loc.Instance.Format("Media_InstalledNone", 0), media.InstalledText);
    }

    /// <summary>Expert: the own ISO's apps beyond the reviewed list, unticked; only ticked ones are removed, never for the download.</summary>
    [Fact]
    public async Task UnreviewedAppsOfTheOwnIsoCanBeRemoved()
    {
        var system = System() with
        {
            ReadIsoApps = (_, _, _) => Task.FromResult<IReadOnlyList<string>>(
            [
                "Microsoft.BingNews_4.1.0.0_x64__8wekyb3d8bbwe", "Microsoft.WindowsStore_1.0.0.0_x64__8wekyb3d8bbwe",
                "MicrosoftWindows.Client.CBS_1.0.0.0_x64__cw5n1h2txyewy", "Contoso.Notes_1.0.0.0_x64__abcdefghijklm",
            ]),
        };
        var media = await WithOwnIso(Media(system: system));
        await media.AppsLoading;
        // The reviewed, protected and Windows parts are not listed.
        Assert.Equal(["Contoso.Notes"], media.UnreviewedRows.Select(r => r.Key));
        Assert.False(media.UnreviewedRows[0].IsChecked);
        Assert.Equal(Loc.Instance.Format("Media_UnreviewedFound", 1), media.UnreviewedSourceText);

        media.UnreviewedRows[0].IsChecked = true;
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Empty(_requests[^1].RemoveUnreviewed);
        media.RemoveUnreviewed = true;
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(["Contoso.Notes"], _requests[^1].RemoveUnreviewed);
        Assert.True(media.UnreviewedSwitch);

        media.UseDownload = true;
        // No app beyond the list is removed from the download: the greyed switch says Off, and the choice comes back with the ISO.
        Assert.False(media.UnreviewedSwitch);
        media.UseDownload = false;
        Assert.True(media.UnreviewedSwitch);
        var raised = new List<string?>();
        media.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        media.UseDownload = true;
        Assert.Contains(nameof(InstallMediaViewModel.UnreviewedSwitch), raised);
        Assert.Equal(Loc.Instance["Media_UnreviewedDownload"], media.UnreviewedSourceText);
        Assert.Empty(media.UnreviewedRows);
        // The folded card's header says why its switch is off.
        Assert.Equal(Loc.Instance["Media_UnreviewedOnlyIso"], media.UnreviewedSummary);
    }

    [Fact]
    public async Task StopEndsTheBuildAndWaits()
    {
        var started = new TaskCompletionSource();
        var media = await WithCatalog();
        _build = async (_, ct) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return "";
        };
        var shown = 0;
        media.ResultShown += (_, _) => shown++;
        var build = media.BuildCommand.ExecuteAsync(null);
        await started.Task;
        Assert.True(media.IsBuilding);
        await media.StopAndWaitAsync();
        Assert.False(media.IsBuilding);
        await build;
        Assert.Equal(Loc.Instance["Media_Stopped"], media.ResultText);
        Assert.Equal(1, shown);
    }

    private static MediaStageRow Row(InstallMediaViewModel media, MediaStage stage) => media.Stages.Single(s => s.Stage == stage);

    /// <summary>
    /// In the window, progress reaches the rows through the dispatcher; without one (these tests) WindowProgress applies it
    /// before Report returns, so this only guards against a later change to that.
    /// </summary>
    private static Task WaitFor(Func<bool> condition) => SingleThread.Until(condition, "the progress to reach the stage rows");

    private static void Begin(IProgress<MediaProgress> progress, params MediaStage[] stages)
    {
        foreach (var stage in stages) progress.Report(new MediaProgress(stage, null, null));
    }

    [Fact]
    public async Task TheStageListIsThePlannedStagesOfTheRequest()
    {
        var media = await WithCatalog();
        _build = (_, _) => Task.FromResult("");
        await media.BuildCommand.ExecuteAsync(null);
        var request = Assert.Single(_requests);
        Assert.Equal(MediaBuild.PlannedStages(request), media.Stages.Select(s => s.Stage));
        Assert.All(media.Stages, s => Assert.Equal(Loc.Instance[$"Media_Stage_{s.Stage}"], s.Title));
        Assert.True(media.HasStages);
    }

    [Fact]
    public async Task RowsFollowTheProgressAndTheFailure()
    {
        _reports = p => Begin(p, MediaStage.Download, MediaStage.Check, MediaStage.Unpack);
        _build = (_, _) => throw new MediaBuildException(MediaStage.Unpack, "x", 87, "Media_ImageCheckFailed");
        var media = await WithCatalog();
        await media.BuildCommand.ExecuteAsync(null);

        Assert.Equal(MediaStageState.Done, Row(media, MediaStage.Download).State);
        Assert.Equal(MediaStageState.Done, Row(media, MediaStage.Check).State);
        Assert.NotNull(Row(media, MediaStage.Download).Duration);
        var failed = Row(media, MediaStage.Unpack);
        Assert.Equal(MediaStageState.Failed, failed.State);
        // The reason as the result line says it, and the error code.
        Assert.Contains(Loc.Instance["Media_ImageCheckFailed"], failed.Detail);
        Assert.Contains("87", failed.Detail);
        Assert.Contains(Loc.Instance["Media_ImageCheckFailed"], media.ResultText);
        Assert.All(media.Stages.SkipWhile(s => s.Stage != MediaStage.Unpack).Skip(1), s => Assert.Equal(MediaStageState.NotRun, s.State));
    }

    [Fact]
    public async Task StopMarksTheRunningStageStopped()
    {
        var started = new TaskCompletionSource();
        _reports = p => Begin(p, MediaStage.Download, MediaStage.Check, MediaStage.Unpack, MediaStage.Apps);
        _build = async (_, ct) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return "";
        };
        var media = await WithCatalog();
        var build = media.BuildCommand.ExecuteAsync(null);
        await started.Task;
        await WaitFor(() => media.Stages.Count > 0 && Row(media, MediaStage.Apps).State == MediaStageState.Running
            && Row(media, MediaStage.Unpack).State == MediaStageState.Done);
        await media.StopAndWaitAsync();
        await build;

        Assert.Equal(MediaStageState.Stopped, Row(media, MediaStage.Apps).State);
        Assert.Equal(MediaStageState.Done, Row(media, MediaStage.Unpack).State);
        Assert.All(media.Stages.SkipWhile(s => s.Stage != MediaStage.Apps).Skip(1), s => Assert.Equal(MediaStageState.NotRun, s.State));
    }

    /// <summary>
    /// The window's banner (all other pages show) counts the stages as the stage list does ("4 of 8"), while its bar and
    /// line show the running stage's percentage and item.
    /// </summary>
    [Fact]
    public async Task TheBannerCountsTheStages()
    {
        var started = new TaskCompletionSource();
        _reports = p =>
        {
            Begin(p, MediaStage.Download, MediaStage.Check, MediaStage.Unpack, MediaStage.Apps);
            p.Report(new MediaProgress(MediaStage.Apps, 50, "Microsoft.BingNews"));
        };
        _build = async (_, ct) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return "";
        };
        var media = await WithCatalog();
        var build = media.BuildCommand.ExecuteAsync(null);
        await started.Task;
        await WaitFor(() => media.Stages.Count > 0 && Row(media, MediaStage.Apps).State == MediaStageState.Running);
        var work = _host.Runner.Work;
        var apps = media.Stages.IndexOf(Row(media, MediaStage.Apps));
        Assert.Equal(3, apps);
        Assert.Equal(Loc.Instance.Format("Work_Count", apps + 1, media.Stages.Count), work.Count);
        Assert.Equal(50, work.Value);
        Assert.StartsWith($"{Loc.Instance["Media_Stage_Apps"]}: {media.AppRows.Single(r => r.Entry.Name == "Microsoft.BingNews").Title}", work.Detail);
        await media.StopAndWaitAsync();
        await build;
    }

    /// <summary>The engine reports Cleanup before it rethrows a Stop or a failure: the running row still ends Stopped or Failed.</summary>
    [Fact]
    public async Task CleanupReportedBeforeAStopStillMarksTheStageStopped()
    {
        var started = new TaskCompletionSource();
        IProgress<MediaProgress>? engine = null;
        _reports = p =>
        {
            engine = p;
            Begin(p, MediaStage.Download, MediaStage.Check, MediaStage.Unpack, MediaStage.Apps);
        };
        _build = async (_, ct) =>
        {
            started.SetResult();
            try
            {
                await Task.Delay(Timeout.Infinite, ct);
            }
            catch (OperationCanceledException)
            {
                Begin(engine!, MediaStage.Cleanup);   // as CleanUpAfterFailureAsync does, before it rethrows
                throw;
            }
            return "";
        };
        var media = await WithCatalog();
        var build = media.BuildCommand.ExecuteAsync(null);
        await started.Task;
        await media.StopAndWaitAsync();
        await build;
        Assert.Equal(MediaStageState.Stopped, Row(media, MediaStage.Apps).State);
        Assert.Equal(MediaStageState.Done, Row(media, MediaStage.Unpack).State);
        Assert.Equal(Loc.Instance["Media_StageStopped"], Row(media, MediaStage.Apps).Note);
    }

    [Fact]
    public async Task CleanupReportedBeforeAFailureStillMarksTheStageFailed()
    {
        _reports = p => Begin(p, MediaStage.Download, MediaStage.Check, MediaStage.Unpack, MediaStage.Cleanup);
        _build = (_, _) => throw new MediaBuildException(MediaStage.Unpack, "x", 87, "Media_ImageCheckFailed");
        var media = await WithCatalog();
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(MediaStageState.Failed, Row(media, MediaStage.Unpack).State);
        Assert.Contains("87", Row(media, MediaStage.Unpack).Detail);
    }

    [Fact]
    public async Task CleanupAfterASuccessLeavesEveryRowDone()
    {
        IProgress<MediaProgress>? engine = null;
        _reports = p => engine = p;
        _build = (request, _) =>
        {
            Begin(engine!, [.. MediaBuild.PlannedStages(request), MediaStage.Cleanup]);
            return Task.FromResult(request.OutputIso);
        };
        var media = await WithCatalog();
        await media.BuildCommand.ExecuteAsync(null);
        Assert.All(media.Stages, s => Assert.Equal(MediaStageState.Done, s.State));
    }

    [Fact]
    public async Task TheRowShowsTheCurrentPackageAndPercent()
    {
        var reported = new TaskCompletionSource();
        var finish = new TaskCompletionSource<string>();
        _reports = p =>
        {
            Begin(p, MediaStage.Download, MediaStage.Check, MediaStage.Unpack, MediaStage.Apps);
            p.Report(new MediaProgress(MediaStage.Apps, 50, "Microsoft.BingNews"));
        };
        _build = (_, _) =>
        {
            reported.SetResult();
            return finish.Task;
        };
        var media = await WithCatalog();
        var build = media.BuildCommand.ExecuteAsync(null);
        await reported.Task;
        await WaitFor(() => Row(media, MediaStage.Apps).Percent is not null);

        var row = Row(media, MediaStage.Apps);
        Assert.Equal(MediaStageState.Running, row.State);
        // The app by its name, as the list above names it.
        Assert.Equal(media.AppRows.Single(r => r.Entry.Name == "Microsoft.BingNews").Title, row.Detail);
        Assert.Equal(50, row.Percent);
        Assert.StartsWith(Loc.Instance.Format("Media_StagesCount", 4, media.Stages.Count, ""), media.StagesText);

        finish.SetResult(media.OutputPath!);
        await build;
        Assert.All(media.Stages.Take(4), s => Assert.Equal(MediaStageState.Done, s.State));
        Assert.All(media.Stages, s => Assert.Null(s.Percent));
        Assert.Null(Row(media, MediaStage.Apps).Detail);
    }

    /// <summary>An app beyond the reviewed list has no name here: its package name stays. A file of another stage is no app.</summary>
    [Fact]
    public async Task ThePackageNameStaysForAnAppTheListDoesNotKnow()
    {
        var details = new List<string?>();
        InstallMediaViewModel? media = null;
        _reports = p =>
        {
            Begin(p, MediaStage.Download, MediaStage.Check, MediaStage.Unpack);
            p.Report(new MediaProgress(MediaStage.Unpack, 10, "install.wim"));
            details.Add(Row(media!, MediaStage.Unpack).Detail);
            Begin(p, MediaStage.Apps);
            p.Report(new MediaProgress(MediaStage.Apps, 50, "Contoso.Notes"));
            details.Add(Row(media!, MediaStage.Apps).Detail);
        };
        media = await WithCatalog();
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(["install.wim", "Contoso.Notes"], details);
    }

    /// <summary>A running build uses the choices it started with: the page locks them until it ends.</summary>
    [Fact]
    public async Task ChoicesAreLockedWhileABuildRuns()
    {
        var started = new TaskCompletionSource();
        var media = await WithCatalog();
        _build = async (_, ct) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return "";
        };
        Assert.True(media.CanEdit);
        var build = media.BuildCommand.ExecuteAsync(null);
        await started.Task;
        Assert.False(media.CanEdit);
        // The window's banner says that it builds, with its own Stop: the note beside the bar does not repeat it.
        Assert.False(media.CanBuild);
        Assert.Null(media.BuildNote);
        Assert.Null(media.BarNote);
        await media.StopAndWaitAsync();
        await build;
        Assert.True(media.CanEdit);
    }

    /// <summary>A look at the own ISO and back keeps the edition chosen for the download.</summary>
    [Fact]
    public async Task TheDownloadEditionSurvivesALookAtTheOwnIso()
    {
        var media = await WithCatalog();
        media.Edition = media.Editions.Single(e => e.Key == "Core");
        media.UseDownload = false;
        media.UseDownload = true;
        Assert.Equal("Core", media.Edition?.Key);
    }

    /// <summary>An own ISO's edition name is written by whoever made the ISO: it cannot move the default file out of Downloads.</summary>
    [Fact]
    public async Task AnOwnIsoEditionCannotStepOutOfDownloads()
    {
        _iso = Iso(Image(1, @"\..\..\Pro:x", "Odd"));
        var media = await WithOwnIso();
        Assert.Equal(_root, Path.GetDirectoryName(media.OutputPath));
        Assert.Equal("Windows11_Prox_Tunero.iso", Path.GetFileName(media.OutputPath));
    }

    // ---- what keeps Build off ----

    [Fact]
    public async Task OutputProblemsBlockBuild()
    {
        var media = await WithCatalog();
        Assert.True(media.CanBuild);
        media.OutputPath = Path.Combine(_root, "Win11.txt");
        Assert.Equal(Loc.Instance["Media_OutputInvalid"], media.BuildNote);
        media.OutputPath = Path.Combine(_root, "missing", "Win11.iso");
        Assert.False(media.CanBuild);
        media.OutputPath = "Win11.iso";
        Assert.False(media.CanBuild);
        media.OutputPath = Path.Combine(_root, "Win11.iso");
        Assert.True(media.CanBuild);
    }

    [Theory]
    [InlineData(@"\\server\share\Win11.iso")]
    [InlineData(@"\\?\C:\Win11.iso")]
    public async Task OutputOffTheLocalDrivesBlocksBuild(string output)
    {
        var media = await WithCatalog();
        media.OutputPath = output;
        Assert.False(media.CanBuild);
        Assert.Equal(Loc.Instance["Media_OutputNotLocal"], media.BuildNote);
    }

    [Fact]
    public async Task OutputCannotBeTheSourceIso()
    {
        var media = await WithOwnIso();
        media.OutputPath = media.IsoPath;
        Assert.False(media.CanBuild);
        Assert.Equal(Loc.Instance["Media_OutputInvalid"], media.BuildNote);
    }

    [Fact]
    public async Task NotEnoughSpaceBlocksBuild()
    {
        var media = await WithCatalog(Media(system: System() with { FreeBytes = _ => 1L << 30 }));
        Assert.False(media.CanBuild);
        Assert.Equal(Loc.Instance["Media_NotEnoughSpace"], media.BuildNote);
    }

    /// <summary>
    /// A leftover work folder holds the space the start cleanup is about to free, and the build checks the space again after
    /// it waited for the cleanup: while the cleanup runs, too little free space does not keep Build off.
    /// </summary>
    [Fact]
    public async Task WhileTheCleanupRunsLittleFreeSpaceDoesNotKeepBuildOff()
    {
        var free = 1L << 30;
        var cleanup = new TaskCompletionSource();
        var media = await WithCatalog(Media(system: System() with { FreeBytes = _ => free }, cleanup: _ => cleanup.Task));
        Assert.Equal(Loc.Instance["Media_NotEnoughSpace"], media.BuildNote);
        var cleaning = media.CleanLeftoversAsync();
        Assert.True(media.CanBuild);
        Assert.True(media.BuildCommand.CanExecute(null));
        Assert.Equal(Loc.Instance["Media_CleanupRunning"], media.BuildNote);
        cleanup.SetResult();
        await cleaning;
    }

    [Fact]
    public async Task WhenTheCleanupEndsWithLittleSpaceBuildTurnsOff()
    {
        var free = 1L << 30;
        var cleanup = new TaskCompletionSource();
        var media = await WithCatalog(Media(system: System() with { FreeBytes = _ => free }, cleanup: _ => cleanup.Task));
        var cleaning = media.CleanLeftoversAsync();
        var changed = new List<string?>();
        var canExecute = 0;
        media.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        media.BuildCommand.CanExecuteChanged += (_, _) => canExecute++;
        cleanup.SetResult();
        await cleaning;
        Assert.Contains(nameof(InstallMediaViewModel.CanBuild), changed);
        Assert.Contains(nameof(InstallMediaViewModel.BuildNote), changed);
        Assert.True(canExecute > 0);
        Assert.False(media.CanBuild);
        Assert.Equal(Loc.Instance["Media_NotEnoughSpace"], media.BuildNote);
    }

    [Fact]
    public async Task WhenTheCleanupFreedTheSpaceBuildStaysOnWithoutANote()
    {
        var free = 1L << 30;
        var cleanup = new TaskCompletionSource();
        var media = await WithCatalog(Media(system: System() with { FreeBytes = _ => free }, cleanup: _ => cleanup.Task));
        var cleaning = media.CleanLeftoversAsync();
        free = long.MaxValue;
        cleanup.SetResult();
        await cleaning;
        Assert.True(media.CanBuild);
        Assert.Null(media.BuildNote);
    }

    [Fact]
    public async Task AFailedCleanupAlsoEndsTheNote()
    {
        var media = await WithCatalog(Media(cleanup: _ => Task.FromException(new IOException("x"))));
        await media.CleanLeftoversAsync();
        Assert.Null(media.BuildNote);
    }

    [Fact]
    public async Task ShowingThePageAgainReadsTheFreeSpaceAgain()
    {
        var free = 1L << 30;
        var media = await WithCatalog(Media(system: System() with { FreeBytes = _ => free }));
        Assert.False(media.CanBuild);
        free = long.MaxValue;
        var changed = new List<string?>();
        media.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        media.PageShown();
        Assert.Contains(nameof(InstallMediaViewModel.BuildNote), changed);
        Assert.Contains(nameof(InstallMediaViewModel.CanBuild), changed);
        Assert.Contains(nameof(InstallMediaViewModel.NeededText), changed);
    }

    [Fact]
    public async Task WithoutAdminRightsNothingIsBuilt()
    {
        var media = await WithCatalog(Media(system: System() with { Elevated = false }));
        Assert.False(media.CanBuild);
        Assert.Equal(Loc.Instance["Media_NeedsAdmin"], media.BuildNote);
    }

    [Fact]
    public async Task AMissingRegionBlocksBuild()
    {
        var media = await WithCatalog();
        media.Region = null;
        Assert.Equal(Loc.Instance["Media_NeedsRegion"], media.BuildNote);
        media.SkipSetup = false;
        Assert.True(media.CanBuild);
    }

    /// <summary>The cleanup after earlier builds at start and a build never run together: the build waits for it.</summary>
    [Fact]
    public async Task ABuildWaitsForTheStartupCleanup()
    {
        var cleanup = new TaskCompletionSource();
        var media = await WithCatalog(Media(cleanup: _ => cleanup.Task));
        var cleaning = media.CleanLeftoversAsync();
        var build = media.BuildCommand.ExecuteAsync(null);
        Assert.True(media.IsBuilding);
        Assert.Empty(_requests);
        cleanup.SetResult();
        await cleaning;
        await build;
        Assert.Single(_requests);
    }

    /// <summary>
    /// The real cleanup at the app start polls DISM through WMI for up to 15 minutes and deletes gigabytes: none of it may run
    /// on the window's thread. A context that never runs what is posted to it stands in for a busy dispatcher: the cleanup
    /// must get to DISM without it.
    /// </summary>
    [Fact]
    public async Task TheStartupCleanupRunsOffTheCallingThread()
    {
        var steps = new LeftoverSteps();
        var window = new NeverRuns();
        var previous = SynchronizationContext.Current;
        Task cleaning;
        SynchronizationContext.SetSynchronizationContext(window);
        try
        {
            cleaning = InstallMediaSystem.CleanLeftoversAsync(steps, CancellationToken.None);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
        var context = await steps.DismAskedOn.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.NotSame(window, context);
        Assert.NotEqual(Environment.CurrentManagedThreadId, steps.DismThread);
        await cleaning.WaitAsync(TimeSpan.FromSeconds(10));
    }

    private sealed class NeverRuns : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
        }

        public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();
    }

    /// <summary>One leftover work folder and a DISM whose command line cannot be read: the cleanup then stops there, touching nothing.</summary>
    private sealed class LeftoverSteps : IMediaSteps
    {
        public TaskCompletionSource<SynchronizationContext?> DismAskedOn { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int DismThread { get; private set; }

        public IReadOnlyList<string>? DismCommandLines()
        {
            DismThread = Environment.CurrentManagedThreadId;
            DismAskedOn.TrySetResult(SynchronizationContext.Current);
            return null;
        }

        public IEnumerable<string> LocalDrives() => [@"X:\"];
        public IEnumerable<string> LeftoverWorkFolders(string drive) => [@"X:\TuneroMedia.0000ffff"];
        public void Log(string line)
        {
        }

        public string LogPath => "";
        public IDism Dism => throw new NotSupportedException();
        public IIsoWriter IsoWriter => throw new NotSupportedException();
        public IIsoReader IsoReader => throw new NotSupportedException();
        public Task DownloadAsync(EsdFile file, string target, IProgress<(long Done, long Total)>? p, CancellationToken ct) => throw new NotSupportedException();
        public WorkFolder NewWorkFolder(string outputIso) => throw new NotSupportedException();
        public void DeleteWorkFolder(string folder) => throw new NotSupportedException();
        public long FreeBytes(string path) => throw new NotSupportedException();
        public IOfflineHive LoadSystemHive(string file) => throw new NotSupportedException();
        public IWritableHive LoadWritableHive(string file) => throw new NotSupportedException();
        public void UnloadLeftoverHives() => throw new NotSupportedException();
        public string? TuneroExeProblem(string file, string startSha256) => throw new NotSupportedException();
        public bool IsTrustedWorkFolder(string folder) => false;
    }

    /// <summary>
    /// The cleanup can wait minutes for a DISM a killed build left running: meanwhile the banner says it cleans up, and Stop
    /// ends the build at once (the cleanup goes on by itself).
    /// </summary>
    [Fact]
    public async Task ABuildWaitingForTheCleanupSaysSoAndStops()
    {
        var cleanup = new TaskCompletionSource();
        var media = await WithCatalog(Media(cleanup: _ => cleanup.Task));
        var cleaning = media.CleanLeftoversAsync();
        var build = media.BuildCommand.ExecuteAsync(null);
        Assert.True(media.IsBuilding);
        Assert.Equal(Loc.Instance["Media_Building"], _host.Runner.Work.Title);
        Assert.StartsWith(Loc.Instance["Media_Stage_Cleanup"], _host.Runner.Work.Detail);
        Assert.True(_host.Runner.Work.CanStop);

        await media.StopAndWaitAsync();
        await build;
        Assert.False(media.IsBuilding);
        Assert.Empty(_requests);
        Assert.Equal(Loc.Instance["Media_Stopped"], media.ResultText);
        Assert.False(cleaning.IsCompleted);
        cleanup.SetResult();
        await cleaning;
    }

    /// <summary>A default name that is already taken in Downloads is not replaced: the page picks a free one.</summary>
    [Fact]
    public async Task TheDefaultOutputNameIsAFreeOne()
    {
        var media = await WithCatalog();
        var taken = media.OutputPath!;
        File.WriteAllText(taken, "an older ISO");
        media.AllowUnsupported = true;
        Assert.NotEqual(taken, media.OutputPath);
        Assert.EndsWith(" (2).iso", media.OutputPath);
        Assert.True(File.Exists(taken));
    }

    /// <summary>The review says when the output file exists and no save dialog asked about it: a loaded choices file can name one.</summary>
    [Fact]
    public async Task TheReviewWarnsBeforeAnExistingFileIsReplaced()
    {
        var media = await WithCatalog();
        var existing = Path.Combine(_root, "existing.iso");
        media.OutputPath = existing;
        await media.BuildCommand.ExecuteAsync(null);
        Assert.DoesNotContain(Loc.Instance["Media_Review_Replaces"], _dialogs.ConfirmApplyRequests[^1].Warnings);

        File.WriteAllText(existing, "an earlier ISO");
        media.OutputPath = existing;
        _dialogs.ConfirmApplyResult = null;
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Contains(Loc.Instance["Media_Review_Replaces"], _dialogs.ConfirmApplyRequests[^1].Warnings);

        // Picked in the save dialog, which asked about replacing it: the review does not ask again.
        _dialogs.SaveFile = existing;
        media.PickOutputCommand.Execute(null);
        Assert.Equal(existing, media.OutputPath);
        await media.BuildCommand.ExecuteAsync(null);
        Assert.DoesNotContain(Loc.Instance["Media_Review_Replaces"], _dialogs.ConfirmApplyRequests[^1].Warnings);
    }

    /// <summary>
    /// After a finished build the picked name is used up: the next build gets a free name that follows the choices, in the
    /// same folder, and the finished ISO stays. The name was agreed to once, not for every later build.
    /// </summary>
    [Fact]
    public async Task ASecondBuildGetsItsOwnFile()
    {
        _build = (request, _) =>
        {
            File.WriteAllText(request.OutputIso, "ISO");
            return Task.FromResult(request.OutputIso);
        };
        var folder = Directory.CreateDirectory(Path.Combine(_root, "isos")).FullName;
        var first = Path.Combine(folder, "mine.iso");
        var media = await WithCatalog();
        _dialogs.SaveFile = first;
        media.PickOutputCommand.Execute(null);
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(first, media.ResultIso);

        media.Edition = media.Editions.Single(e => e.Key == "Core");
        Assert.Equal(folder, Path.GetDirectoryName(media.OutputPath));
        Assert.Contains("_Core_", Path.GetFileName(media.OutputPath));
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(2, _requests.Count);
        Assert.NotEqual(first, _requests[1].OutputIso);
        // The finished card still names the ISO of its build, though the next name is another one.
        Assert.Equal(_requests[1].OutputIso, media.ResultIso);
        Assert.NotEqual(media.ResultIso, media.OutputPath);
        Assert.EndsWith(" (2).iso", media.OutputPath);
    }

    // ---- languages and summaries ----

    /// <summary>A full reload (after a change elsewhere) keeps the catalog and names its languages in the new language.</summary>
    [Fact]
    public async Task AReloadRelabelsTheCatalog()
    {
        Loc.Instance.SetLanguage("en");
        var media = await WithCatalog();
        Loc.Instance.SetLanguage("de");
        await media.ReloadCommand.ExecuteAsync(null);
        Assert.True(media.HasCatalog);
        Assert.Equal(new CultureInfo("de-DE").DisplayName, media.Languages.Single(l => l.Key == "de-de").Text);
        Assert.NotNull(media.CatalogText);
    }

    /// <summary>The summary left of a card's switch says what is on; while it is off there is none, the switch says Off.</summary>
    [Fact]
    public async Task FoldedCardsSayWhatTheyHold()
    {
        var media = await WithCatalog();
        Assert.Contains("Anna", media.SetupSummary);
        Assert.Contains(media.Region!.Text, media.SetupSummary);
        Assert.Equal(media.Profile!.Text, media.ProfileSummary);
        media.SkipSetup = false;
        media.ApplyProfile = false;
        media.RemoveApps = false;
        Assert.Null(media.SetupSummary);
        Assert.Null(media.ProfileSummary);
        Assert.Null(media.AppsSummary);
        Assert.Null(media.InstallSummary);
    }

    [Fact]
    public async Task ACatalogErrorThatIsNoDownloadErrorKeepsItsMessageOutOfTheText()
    {
        var media = new InstallMediaViewModel(_host, _dialogs, new ThrowingCatalog(), (_, _, _) => Task.FromResult(new MediaBuildResult("", 0, "")), System());
        await Loaded(media);
        await media.CheckCatalogCommand.ExecuteAsync(null);
        Assert.Equal(Loc.Instance.Format("Media_CatalogFailed", Loc.Instance["Media_CatalogStepUnknown"]), media.CatalogError);
        Assert.DoesNotContain("secret detail", media.CatalogError);
    }

    // ---- reading an own ISO again, states and summaries (fix round 2) ----

    private string IsoFile(string name = "Win11.iso")
    {
        var iso = Path.Combine(_root, name);
        File.WriteAllText(iso, "iso");
        return iso;
    }

    /// <summary>A read that failed (the ISO was mounted in Explorer) is tried again when the same file is picked again.</summary>
    [Fact]
    public async Task PickingTheSameIsoAgainReadsItAgain()
    {
        var reads = 0;
        var system = System() with
        {
            ReadIso = (_, _) => ++reads == 1 ? throw new IsoAttachException(32, "in use") : Task.FromResult(_iso),
        };
        var media = await Loaded(Media(system: system));
        _dialogs.OpenFile = IsoFile();
        media.PickIsoCommand.Execute(null);
        await media.IsoLoading;
        Assert.Equal(Loc.Instance["Media_IsoInUse"], media.BuildNote);
        media.PickIsoCommand.Execute(null);
        await media.IsoLoading;
        Assert.Equal(2, reads);
        Assert.True(media.CanBuild);
    }

    /// <summary>
    /// The same file picked again in another letter case (replaced by a newer download): its apps are read again, not taken
    /// from the cache of the old file.
    /// </summary>
    [Fact]
    public async Task PickingTheSameIsoInAnotherCaseReadsItsAppsAgain()
    {
        var reads = 0;
        var system = System() with
        {
            ReadIsoApps = (_, _, _) =>
            {
                reads++;
                return Task.FromResult<IReadOnlyList<string>>(["Microsoft.BingNews_4.1.0.0_x64__8wekyb3d8bbwe"]);
            },
        };
        var media = await WithOwnIso(Media(system: system));
        await media.AppsLoading;
        Assert.Equal(1, reads);
        var picked = media.IsoPath!;
        _dialogs.OpenFile = Path.Combine(Path.GetDirectoryName(picked)!, Path.GetFileName(picked).ToLowerInvariant());
        Assert.NotEqual(picked, _dialogs.OpenFile);
        media.PickIsoCommand.Execute(null);
        await media.IsoLoading;
        await media.AppsLoading;
        Assert.Equal(2, reads);
        Assert.Equal(picked, media.IsoPath);
    }

    /// <summary>A second ISO starts from this PC's edition, not from the image index chosen in the first one.</summary>
    [Fact]
    public async Task AnotherIsoPreselectsByEditionNotByIndex()
    {
        var media = await WithOwnIso();
        media.Edition = media.Editions.Single(e => e.Key == "1");   // Home in the first ISO
        _iso = Iso(Image(1, "Education", "Windows 11 Education"), Image(2, "Professional", "Windows 11 Pro"));
        media.IsoPath = IsoFile("Other.iso");
        await media.IsoLoading;
        Assert.Equal("2", media.Edition?.Key);
    }

    [Fact]
    public async Task ARefusedIsoIsNotCalledWindows11()
    {
        _iso = Iso(Image(1, "Professional", "Windows 10 Pro", build: 19045));
        var media = await WithOwnIso();
        Assert.DoesNotContain("Windows 11", media.IsoText);
        Assert.Contains("19045", media.IsoText);
        Assert.Equal(Loc.Instance["Media_NotWindows11"], media.BuildNote);
    }

    [Fact]
    public async Task AnUnexpectedErrorWhileReadingIsAReadFailure()
    {
        var media = await WithOwnIso(Media(system: System() with { ReadIso = (_, _) => throw new InvalidOperationException("odd") }));
        Assert.Equal(Loc.Instance["Media_IsoReadFailed"], media.BuildNote);
        Assert.True(media.IsoLoading.IsCompletedSuccessfully);
    }

    /// <summary>An install image whose metadata could not be read is a read failure, not "not Windows 11".</summary>
    [Fact]
    public async Task UnreadableMetadataIsAReadFailure()
    {
        _iso = new IsoInfo("install.wim", [], HasBootWim: true);
        var media = await WithOwnIso();
        Assert.Equal(Loc.Instance["Media_IsoReadFailed"], media.BuildNote);
    }

    [Fact]
    public async Task SetupSummaryWithoutANameShowsNoEmptyAccount()
    {
        var media = await WithCatalog();
        media.AccountNameText = "";
        Assert.Equal(Loc.Instance.Format("Media_SetupSummaryNoName", media.Region!.Text), media.SetupSummary);
    }

    /// <summary>Without a region format the summary names no "format" label without its value.</summary>
    [Fact]
    public async Task SetupSummaryWithoutARegionLeavesTheFormatOut()
    {
        var media = await WithCatalog();
        media.Region = null;
        Assert.Equal(Loc.Instance.Format("Media_SetupSummaryNoRegion", "Anna"), media.SetupSummary);
        media.AccountNameText = "";
        Assert.Equal(Loc.Instance["Media_SetupSummaryNothing"], media.SetupSummary);
    }

    /// <summary>A region brings its keyboard along, until a keyboard was picked by hand.</summary>
    [Fact]
    public async Task ARegionPreselectsItsKeyboardUntilOneIsPicked()
    {
        var media = await WithCatalog();
        media.Region = media.Regions.Single(r => r.Key == "de-AT");
        Assert.Equal(MediaLocales.DefaultKeyboard(new CultureInfo("de-AT")), media.Keyboard?.Key);
        media.Region = media.Regions.Single(r => r.Key == "en-US");
        Assert.Equal("0409:00000409", media.Keyboard?.Key);
        media.Keyboard = media.Keyboards.Single(k => k.Key == "0407:00000407");
        media.Region = media.Regions.Single(r => r.Key == "de-AT");
        Assert.Equal("0407:00000407", media.Keyboard?.Key);
    }

    /// <summary>A timeout of the catalog request (HttpClient's TaskCanceledException) shows the catalog failure.</summary>
    [Fact]
    public async Task ACatalogTimeoutShowsTheFailure()
    {
        var media = new InstallMediaViewModel(_host, _dialogs, new TimingOutCatalog(), (_, _, _) => Task.FromResult(new MediaBuildResult("", 0, "")), System());
        await Loaded(media);
        await media.CheckCatalogCommand.ExecuteAsync(null);
        Assert.Equal(Loc.Instance.Format("Media_CatalogFailed", Loc.Instance["Media_CatalogStepUnknown"]), media.CatalogError);
        Assert.False(media.IsCheckingCatalog);
    }

    private sealed class TimingOutCatalog : IMediaCatalogSource
    {
        public Task<IReadOnlyList<EsdFile>> LoadAsync(string arch, IProgress<string>? p, CancellationToken ct) =>
            Task.FromException<IReadOnlyList<EsdFile>>(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout."));
    }

    private sealed class ThrowingCatalog : IMediaCatalogSource
    {
        public Task<IReadOnlyList<EsdFile>> LoadAsync(string arch, IProgress<string>? p, CancellationToken ct) =>
            throw new InvalidOperationException("secret detail");
    }

    // ---- remembered, saved, loaded and reset choices ----

    /// <summary>A complete request file for a download; tests change a field or add one.</summary>
    private System.Text.Json.Nodes.JsonObject Saved() => new()
    {
        ["source"] = "download",
        ["language"] = "de-de",
        ["edition"] = "Core",
        ["removeApps"] = new System.Text.Json.Nodes.JsonArray("Microsoft.BingNews"),
        ["skipSetup"] = new System.Text.Json.Nodes.JsonObject { ["accountName"] = "Berta", ["region"] = "de-DE", ["keyboard"] = "0407:00000407" },
        ["profile"] = "gaming",
        ["allowUnsupported"] = true,
        ["output"] = Path.Combine(_root, "Old-name.iso"),
        ["installApps"] = new System.Text.Json.Nodes.JsonArray("Valve.Steam"),
        ["removeUnreviewed"] = new System.Text.Json.Nodes.JsonArray(),
    };

    private string Write(System.Text.Json.Nodes.JsonObject json, string name = "media-choices.json")
    {
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, json.ToJsonString());
        return path;
    }

    [Fact]
    public async Task PageOpensWithTheLastBuildsChoices()
    {
        Write(Saved());
        var media = await WithCatalog();
        Assert.Null(media.ChoicesNote);
        Assert.True(media.UseDownload);
        Assert.Equal("Core", media.Edition?.Key);
        Assert.Equal("de-de", media.Language?.Key);
        Assert.Equal("Berta", media.AccountNameText);
        Assert.Equal("de-DE", media.Region?.Key);
        Assert.Equal("0407:00000407", media.Keyboard?.Key);
        Assert.Equal("gaming", media.Profile?.Key);
        Assert.True(media.ApplyProfile);
        Assert.True(media.AllowUnsupported);
        Assert.True(media.InstallApps);
        Assert.Equal(["Valve.Steam"], media.InstallRows.Where(r => r.IsChecked).Select(r => r.Key));
        // The folder is remembered, not the file name: a new build gets a new name there.
        Assert.Equal(_root, Path.GetDirectoryName(media.OutputPath));
        Assert.NotEqual("Old-name.iso", Path.GetFileName(media.OutputPath));

        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(["Microsoft.BingNews"], Assert.Single(_requests).RemoveApps);
    }

    [Fact]
    public async Task UnusableRememberedValuesAreDroppedAndNamed()
    {
        var json = Saved();
        json["source"] = Path.Combine(_root, "moved.iso");
        json["profile"] = "old";
        json["removeApps"] = new System.Text.Json.Nodes.JsonArray("Microsoft.BingNews", "Contoso.NotAnApp");
        Write(json);
        var media = await WithCatalog();

        Assert.True(media.UseDownload);
        Assert.Null(media.IsoPath);
        Assert.NotEqual("old", media.Profile?.Key);
        Assert.Equal("Berta", media.AccountNameText);
        Assert.Equal(InfoBarSeverity.Warning, media.ChoicesNoteSeverity);
        Assert.Contains(Loc.Instance["Media_Field_source"], media.ChoicesNote);
        Assert.Contains(Loc.Instance["Media_Field_profile"], media.ChoicesNote);
        Assert.Contains("Contoso.NotAnApp", media.ChoicesNote);
        Assert.DoesNotContain("BingNews", media.ChoicesNote);
        // Nothing unchecked reaches a build.
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(["Microsoft.BingNews"], Assert.Single(_requests).RemoveApps);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1]")]
    public async Task ARememberedFileThatIsNoRequestIsIgnored(string text)
    {
        File.WriteAllText(RememberedFile, text);
        var media = await WithCatalog();
        Assert.Null(media.ChoicesNote);
        Assert.Equal("Anna", media.AccountNameText);
        Assert.True(media.CanBuild);
    }

    [Fact]
    public async Task ARememberedOwnIsoComesBackWithItsEdition()
    {
        var iso = Path.Combine(_root, "Win11.iso");
        File.WriteAllText(iso, "iso");
        var json = Saved();
        json["source"] = iso;
        json.Remove("language");
        json["edition"] = "Core";
        Write(json);
        var media = await Loaded(Media());
        await media.IsoLoading;
        Assert.False(media.UseDownload);
        Assert.Equal(iso, media.IsoPath);
        Assert.Equal("1", media.Edition?.Key);
        Assert.Null(media.ChoicesNote);

        // The image is gone from the ISO: the page keeps its default edition and says so.
        json["edition"] = "Education";
        Write(json);
        media = await Loaded(Media());
        await media.IsoLoading;
        Assert.Equal("2", media.Edition?.Key);
        Assert.Contains(Loc.Instance["Media_Field_edition"], media.ChoicesNote);
    }

    /// <summary>
    /// An ISO can hold two images of one edition. The remembered file names the image's number, so the next start shows the
    /// image that was built, not the first one of its edition.
    /// </summary>
    [Fact]
    public async Task ARememberedOwnIsoWithTwoImagesOfOneEditionComesBackWithItsImage()
    {
        _iso = Iso(Image(1, "Core", "Windows 11 Home"), Image(2, "Professional", "Windows 11 Pro"), Image(3, "Professional", "Windows 11 Pro with drivers"));
        var media = await WithOwnIso();
        media.Edition = media.Editions.Single(e => e.Key == "3");
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(("Professional", 3), (_requests[^1].Edition, _requests[^1].IsoIndex));

        media = await Loaded(Media());
        await media.IsoLoading;
        Assert.Equal("3", media.Edition?.Key);
        Assert.Null(media.ChoicesNote);

        // A file without the number (written by an earlier version) takes the first image of the edition.
        var json = global::System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(RememberedFile))!.AsObject();
        Assert.Equal(3, json["imageIndex"]!.GetValue<int>());
        json.Remove("imageIndex");
        Write(json);
        media = await Loaded(Media());
        await media.IsoLoading;
        Assert.Equal("2", media.Edition?.Key);

        // The ISO was replaced and its third image is another edition now: the first image of the remembered edition.
        json["imageIndex"] = 3;
        Write(json);
        _iso = Iso(Image(1, "Core", "Windows 11 Home"), Image(2, "Professional", "Windows 11 Pro"), Image(3, "Education", "Windows 11 Education"));
        media = await Loaded(Media());
        await media.IsoLoading;
        Assert.Equal("2", media.Edition?.Key);
        Assert.Null(media.ChoicesNote);
    }

    /// <summary>The ISO changed on disk and is read again: the chosen image of two with one edition stays chosen.</summary>
    [Fact]
    public async Task AnIsoReadAgainKeepsTheChosenImageOfTwoWithOneEdition()
    {
        _iso = Iso(Image(1, "Core", "Windows 11 Home"), Image(2, "Professional", "Windows 11 Pro"), Image(3, "Professional", "Windows 11 Pro with drivers"));
        var media = await WithOwnIso();
        media.Edition = media.Editions.Single(e => e.Key == "3");
        File.WriteAllText(media.IsoPath!, "another iso of another length");
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal("3", media.Edition?.Key);
    }

    /// <summary>A file loaded while the same ISO is still read keeps its edition: the read applies it when it ends.</summary>
    [Fact]
    public async Task ALoadDuringTheReadOfTheSameIsoKeepsItsEdition()
    {
        var reading = new TaskCompletionSource<IsoInfo>();
        var media = await Loaded(Media(system: System() with { ReadIso = (_, _) => reading.Task }));
        var iso = Path.Combine(_root, "Win11.iso");
        File.WriteAllText(iso, "iso");
        media.UseDownload = false;
        media.IsoPath = iso;
        Assert.True(media.IsReadingIso);
        var json = Saved();
        json["source"] = iso;
        json.Remove("language");
        json["edition"] = "Core";
        _dialogs.OpenFile = Write(json, "mine.json");
        await media.LoadChoicesCommand.ExecuteAsync(null);

        reading.SetResult(_iso);
        await media.IsoLoading;
        Assert.Equal("1", media.Edition?.Key);
        Assert.DoesNotContain(Loc.Instance["Media_Field_edition"], media.ChoicesNote ?? "");
    }

    [Fact]
    public async Task OnlyASuccessfulBuildRemembersItsChoices()
    {
        var media = await WithCatalog();
        media.AccountNameText = "Berta";
        _build = (_, _) => throw new MediaBuildException(MediaStage.Unpack, "x", 87);
        await media.BuildCommand.ExecuteAsync(null);
        Assert.False(File.Exists(RememberedFile));

        _build = null;
        await media.BuildCommand.ExecuteAsync(null);
        var file = MediaRequestFile.Parse(File.ReadAllText(RememberedFile), Keyboards);
        Assert.Equal("Berta", file.SkipSetup?.AccountName);
        Assert.Equal(media.OutputPath, file.Output);
        Assert.True(file.IsDownload);

        // A page opened without administrator rights builds nothing, so it remembers nothing either.
        File.Delete(RememberedFile);
        var guest = await WithCatalog(Media(system: System() with { Elevated = false }));
        Assert.False(guest.CanBuild);
        Assert.False(File.Exists(RememberedFile));
    }

    [Fact]
    public async Task LoadRefusesAFileThatDoesNotParse()
    {
        var media = await WithCatalog();
        media.AccountNameText = "Anna";
        var json = Saved();
        json["edition"] = 5;
        _dialogs.OpenFile = Write(json, "bad.json");
        await media.LoadChoicesCommand.ExecuteAsync(null);
        Assert.Equal(InfoBarSeverity.Warning, media.ChoicesNoteSeverity);
        Assert.Contains(Loc.Instance["Media_Field_edition"], media.ChoicesNote);
        Assert.DoesNotContain("must be", media.ChoicesNote);
        Assert.Equal("Anna", media.AccountNameText);
        Assert.NotEqual("Core", media.Edition?.Key);
        Assert.False(media.AllowUnsupported);

        _dialogs.OpenFile = Path.Combine(_root, "missing.json");
        await media.LoadChoicesCommand.ExecuteAsync(null);
        Assert.Contains("missing.json", media.ChoicesNote);

        // Not a request file at all: its own sentence. German names the field in German.
        File.WriteAllText(Path.Combine(_root, "junk.json"), "[1]");
        _dialogs.OpenFile = Path.Combine(_root, "junk.json");
        await media.LoadChoicesCommand.ExecuteAsync(null);
        Assert.Equal(Loc.Instance["Media_ChoicesNotRequest"], media.ChoicesNote);
        Loc.Instance.SetLanguage("de");
        _dialogs.OpenFile = Path.Combine(_root, "bad.json");
        await media.LoadChoicesCommand.ExecuteAsync(null);
        Assert.Contains("Problem bei", media.ChoicesNote);
        json["theme"] = 5;
        json["edition"] = "Core";
        _dialogs.OpenFile = Write(json, "bad3.json");
        await media.LoadChoicesCommand.ExecuteAsync(null);
        Assert.Contains("Problem bei: Design.", media.ChoicesNote);
        json.Remove("theme");
        json["skipSetup"]!["region"] = 5;
        json["edition"] = "Core";
        _dialogs.OpenFile = Write(json, "bad2.json");
        await media.LoadChoicesCommand.ExecuteAsync(null);
        Assert.Contains("Konto und Einrichtungsfragen", media.ChoicesNote);
        Assert.DoesNotContain("must be", media.ChoicesNote);
    }

    [Fact]
    public void EveryRequestFileFieldHasALabelInBothLanguages()
    {
        foreach (var language in new[] { "en", "de" })
        {
            Loc.Instance.SetLanguage(language);
            foreach (var field in MediaRequestFile.FieldNames.Concat(MediaRequestFile.RemovedFieldNames))
                Assert.NotEqual($"Media_Field_{field}", Loc.Instance[$"Media_Field_{field}"]);
        }
    }

    [Fact]
    public async Task LoadAppliesAGoodFileAndKeepsItsOutputFile()
    {
        var media = await WithCatalog();
        _dialogs.OpenFile = Write(Saved(), "mine.json");
        await media.LoadChoicesCommand.ExecuteAsync(null);
        Assert.Equal(InfoBarSeverity.Success, media.ChoicesNoteSeverity);
        Assert.Contains("mine.json", media.ChoicesNote);
        Assert.Equal("Berta", media.AccountNameText);
        Assert.Equal("gaming", media.Profile?.Key);
        Assert.Equal(Path.Combine(_root, "Old-name.iso"), media.OutputPath);
        Assert.False(File.Exists(RememberedFile));
    }

    [Fact]
    public async Task TheInstallImageDefaultsToFasterBuildAndTheChoiceReachesTheRequest()
    {
        var media = await WithCatalog();
        Assert.False(media.SmallerIso);
        Assert.True(media.FasterBuild);
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(MediaCompression.Wim, Assert.Single(_requests).Compression);

        _requests.Clear();
        media.SmallerIso = true;
        Assert.False(media.FasterBuild);
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(MediaCompression.Recovery, Assert.Single(_requests).Compression);
    }

    [Fact]
    public async Task SmallerIsoChangesTheBarTheSpaceAndTheSavedFile()
    {
        var media = await WithCatalog();
        var changed = new List<string?>();
        media.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        var bytes = media.NeededText;
        media.SmallerIso = true;
        Assert.Contains(nameof(InstallMediaViewModel.SummaryChangesText), changed);
        Assert.Contains(nameof(InstallMediaViewModel.NeededText), changed);
        Assert.NotEqual(bytes, media.NeededText);
        Assert.Contains(Loc.Instance["Media_Summary_Smaller"], media.SummaryChangesText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(media.ReviewRequest()!.Changes, l => l.Target == Loc.Instance["Media_CompressionTitle"]);

        _dialogs.SaveFile = Path.Combine(_root, "smaller.json");
        media.SaveChoicesCommand.Execute(null);
        Assert.Equal(MediaCompression.Recovery, MediaRequestFile.Parse(File.ReadAllText(_dialogs.SaveFile), Keyboards).Compression);

        media.FasterBuild = true;
        Assert.False(media.SmallerIso);
        Assert.DoesNotContain(Loc.Instance["Media_Summary_Smaller"], media.SummaryChangesText ?? "", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ALoadedFileSetsTheInstallImageAndResetGoesBackToFasterBuild()
    {
        var media = await WithCatalog();
        var json = Saved();
        json["compression"] = "recovery";
        _dialogs.OpenFile = Write(json, "smaller.json");
        await media.LoadChoicesCommand.ExecuteAsync(null);
        Assert.True(media.SmallerIso);

        media.ResetChoicesCommand.Execute(null);
        Assert.True(media.FasterBuild);
    }

    [Fact]
    public async Task TheImageSettingsAreOffAndReachTheRequestSummaryReviewAndSavedFile()
    {
        var media = await WithCatalog();
        Assert.False(media.NoReservedStorage);
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(MediaImageSettings.None, Assert.Single(_requests).Settings);

        _requests.Clear();
        var changed = new List<string?>();
        media.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        media.NoReservedStorage = true;
        Assert.Contains(nameof(InstallMediaViewModel.SummaryChangesText), changed);
        Assert.Contains(Loc.Instance["Media_Summary_Reserved"], media.SummaryChangesText, StringComparison.OrdinalIgnoreCase);
        var review = media.ReviewRequest()!;
        Assert.Contains(review.Changes, l => l.Target == Loc.Instance["Media_ReservedTitle"]);
        Assert.Single(review.Warnings, w => w.Contains(Loc.Instance["Media_ReservedText"], StringComparison.Ordinal));

        _dialogs.SaveFile = Path.Combine(_root, "settings.json");
        media.SaveChoicesCommand.Execute(null);
        var saved = MediaRequestFile.Parse(File.ReadAllText(_dialogs.SaveFile), Keyboards);
        Assert.True(saved.NoReservedStorage);

        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(new MediaImageSettings(true, false), Assert.Single(_requests).Settings);
    }

    /// <summary>
    /// Keep device encryption off was removed (2026-12-17): remembered choices with it on leave it out and name it, a loaded
    /// file with it on is refused and changes nothing, false loads as before, and a saved build made with it does not resume.
    /// </summary>
    [Fact]
    public async Task RemovedDeviceEncryptionIsNamedWhenRememberedAndRefusedWhenLoaded()
    {
        Loc.Instance.SetLanguage("en");
        var json = Saved();
        json["preventDeviceEncryption"] = true;
        Write(json);
        var media = await WithCatalog();
        Assert.Equal(InfoBarSeverity.Warning, media.ChoicesNoteSeverity);
        Assert.Contains(Loc.Instance["Media_Field_preventDeviceEncryption"], media.ChoicesNote);
        Assert.True(media.AllowUnsupported);

        media.AllowUnsupported = false;
        _dialogs.OpenFile = Write(json, "encryption.json");
        await media.LoadChoicesCommand.ExecuteAsync(null);
        Assert.Equal(Loc.Instance.Format("Media_ChoicesRefused", Loc.Instance["Media_Field_preventDeviceEncryption"]), media.ChoicesNote);
        Assert.False(media.AllowUnsupported);

        json["preventDeviceEncryption"] = false;
        _dialogs.OpenFile = Write(json, "off.json");
        await media.LoadChoicesCommand.ExecuteAsync(null);
        Assert.Equal(InfoBarSeverity.Success, media.ChoicesNoteSeverity);
    }

    [Fact]
    public async Task ResumeOfABuildSavedWithDeviceEncryptionOffIsRefused()
    {
        Loc.Instance.SetLanguage("en");
        var saved = SavedBuild(await SavedChoices());
        var file = Path.Combine(saved.WorkFolder, MediaCheckpoint.ChoicesFileName);
        var json = global::System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        json["preventDeviceEncryption"] = true;
        File.WriteAllText(file, json.ToJsonString());
        var (system, _, resumed) = WithSaved(() => saved);
        var media = await WithCatalog(Media(system: system));
        await media.ResumeCommand.ExecuteAsync(null);
        Assert.Empty(resumed);
        Assert.Equal(Loc.Instance["Media_ResumeInvalid"], media.ResumeNote);
        Assert.Contains(Loc.Instance["Media_Field_preventDeviceEncryption"], media.ChoicesNote);
    }

    [Fact]
    public async Task ALoadedFileSetsTheImageSettingsAndResetTurnsThemOff()
    {
        var media = await WithCatalog();
        var json = Saved();
        json["noReservedStorage"] = true;
        _dialogs.OpenFile = Write(json, "settings.json");
        await media.LoadChoicesCommand.ExecuteAsync(null);
        Assert.True(media.NoReservedStorage);

        media.ResetChoicesCommand.Execute(null);
        Assert.False(media.NoReservedStorage);
    }

    [Fact]
    public async Task LaterUpgradesNeedAllowUnsupportedAndReachTheRequestAndTheSavedFile()
    {
        var media = await WithCatalog();
        Assert.False(media.AllowUnsupportedUpgrades);
        media.AllowUnsupported = true;
        media.AllowUnsupportedUpgrades = true;
        media.AllowUnsupported = false;
        Assert.False(media.AllowUnsupportedUpgrades);

        media.AllowUnsupported = true;
        media.AllowUnsupportedUpgrades = true;
        Assert.Contains(Loc.Instance["Media_Summary_Upgrades"], media.SummaryChangesText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(media.ReviewRequest()!.Changes, l => l.Target == Loc.Instance["Media_UpgradesTitle"]);
        _dialogs.SaveFile = Path.Combine(_root, "upgrades.json");
        media.SaveChoicesCommand.Execute(null);
        Assert.True(MediaRequestFile.Parse(File.ReadAllText(_dialogs.SaveFile), Keyboards).AllowUnsupportedUpgrades);
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(new MediaImageSettings(false, true), Assert.Single(_requests).Settings);

        media.ResetChoicesCommand.Execute(null);
        Assert.False(media.AllowUnsupportedUpgrades);
        var json = Saved();
        json["allowUnsupported"] = true;
        json["allowUnsupportedUpgrades"] = true;
        _dialogs.OpenFile = Write(json, "upgrades-in.json");
        await media.LoadChoicesCommand.ExecuteAsync(null);
        Assert.True(media.AllowUnsupportedUpgrades);
    }

    [Fact]
    public async Task TheStageListIncludesSettingsWhenAnImageSettingIsOn()
    {
        var media = await WithCatalog();
        media.RemoveApps = false;
        media.NoReservedStorage = true;
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Contains(MediaStage.Settings, media.Stages.Select(s => s.Stage));
    }

    [Fact]
    public async Task SaveWritesTheChoicesWithACaptionThatNamesWhatTheFileHolds()
    {
        var media = await WithCatalog();
        media.AccountNameText = "Berta";
        media.AllowUnsupported = true;
        _dialogs.SaveFile = Path.Combine(_root, "mine.json");
        media.SaveChoicesCommand.Execute(null);

        var (name, filter, extension, title) = Assert.Single(_dialogs.SaveRequests);
        Assert.Equal(("Windows11_choices.json", ".json"), (name, extension));
        Assert.Equal(Loc.Instance["Media_ChoicesFiles"], filter);
        Assert.Equal(Loc.Instance["Media_SaveChoicesTitle"], title);
        var file = MediaRequestFile.Parse(File.ReadAllText(_dialogs.SaveFile), Keyboards);
        Assert.Equal("Berta", file.SkipSetup?.AccountName);
        Assert.True(file.AllowUnsupported);
        Assert.Equal(media.OutputPath, file.Output);
        Assert.Equal(InfoBarSeverity.Success, media.ChoicesNoteSeverity);

        // Cancelling the dialog writes nothing.
        _dialogs.SaveFile = null;
        media.SaveChoicesCommand.Execute(null);
        Assert.Equal(2, _dialogs.SaveRequests.Count);
    }

    /// <summary>
    /// What Load choices would refuse is not saved as if it were fine: the note says what is missing, and no dialog opens.
    /// What only keeps Build off (free space, administrator rights) does not matter for a file.
    /// </summary>
    [Fact]
    public async Task SaveRefusesChoicesThatCouldNotBeLoadedAgain()
    {
        var media = await WithCatalog();
        _dialogs.SaveFile = Path.Combine(_root, "mine.json");
        media.AccountNameText = "";
        media.SaveChoicesCommand.Execute(null);
        Assert.Equal(Loc.Instance["Media_NameEmpty"], media.ChoicesNote);
        Assert.Equal(InfoBarSeverity.Warning, media.ChoicesNoteSeverity);

        media.AccountNameText = "Anna";
        media.OutputPath = @"\\server\share\Win11.iso";
        media.SaveChoicesCommand.Execute(null);
        Assert.Equal(Loc.Instance["Media_OutputNotLocal"], media.ChoicesNote);
        Assert.Empty(_dialogs.SaveRequests);
        Assert.False(File.Exists(_dialogs.SaveFile));

        media = await WithCatalog(Media(system: System() with { Elevated = false, FreeBytes = _ => 0 }));
        // Without the setup questions skipped no account name is needed.
        media.SkipSetup = false;
        media.AccountNameText = "";
        Assert.False(media.CanBuild);
        media.SaveChoicesCommand.Execute(null);
        Assert.Equal(InfoBarSeverity.Success, media.ChoicesNoteSeverity);
        MediaRequestFile.Parse(File.ReadAllText(_dialogs.SaveFile), Keyboards);
    }

    [Fact]
    public async Task SaveNeedsAnImageToSave()
    {
        var media = await Loaded(Media());
        Assert.False(media.SaveChoicesCommand.CanExecute(null));
        await media.CheckCatalogCommand.ExecuteAsync(null);
        Assert.True(media.SaveChoicesCommand.CanExecute(null));
    }

    [Fact]
    public async Task ResetRestoresTheDefaults()
    {
        Loc.Instance.SetLanguage("en");
        Write(Saved());
        var media = await WithCatalog();
        media.Language = media.Languages.Single(l => l.Key == "en-us");
        media.RemoveApps = false;
        media.AppGroups.First().AllChecked = false;
        media.SkipSetup = false;
        media.AccountNameText = "Berta";
        media.Region = media.Regions.Single(r => r.Key == "hi-IN");
        media.AllowUnsupported = true;
        media.InstallApps = true;
        media.RemoveUnreviewed = true;
        media.OutputPath = Path.Combine(_root, "mine.iso");
        Assert.True(File.Exists(RememberedFile));

        media.ResetChoicesCommand.Execute(null);
        Assert.False(File.Exists(RememberedFile));
        Assert.True(media.UseDownload);
        Assert.True(media.RemoveApps);
        Assert.True(media.SkipSetup);
        Assert.False(media.AllowUnsupported);
        Assert.False(media.InstallApps);
        Assert.False(media.RemoveUnreviewed);
        Assert.DoesNotContain(media.InstallRows, r => r.IsChecked);
        Assert.Equal("Anna", media.AccountNameText);
        Assert.Equal("de-AT", media.Region?.Key);
        Assert.Equal(MediaLocales.DefaultKeyboard(new CultureInfo("de-AT")), media.Keyboard?.Key);
        Assert.Equal("Professional", media.Edition?.Key);
        Assert.Equal("en-us", media.Language?.Key);
        Assert.Equal("office", media.Profile?.Key);
        Assert.Equal(_root, Path.GetDirectoryName(media.OutputPath));
        Assert.StartsWith("Windows11_", Path.GetFileName(media.OutputPath));
        var consumer = media.AppRows.Where(r => r.Entry.Group == "consumer").ToList();
        Assert.NotEmpty(consumer);
        Assert.All(consumer, r => Assert.True(r.IsChecked));
        Assert.All(media.AppRows.Where(r => r.Entry.Group != "consumer"), r => Assert.False(r.IsChecked));
    }

    // ---- completeness: every request file field is applied, saved and reset by the page ----

    /// <summary>Request file fields the page does not apply, with the reason. Every other one is applied, saved again and reset.</summary>
    private static readonly Dictionary<string, string> NotApplied = new()
    {
        ["appLanguage"] = "the page builds in the app's language and never writes the field",
        ["theme"] = "the copy on the media takes the app's theme; the page has no choice for it",
    };

    /// <summary>
    /// Files that set every field to something other than the page's default when it opens: a download, and an own ISO
    /// for what only an own ISO has (its path, the apps beyond the reviewed list).
    /// </summary>
    private System.Text.Json.Nodes.JsonObject[] ChangedFiles()
    {
        var download = Saved();
        download["edition"] = "Core";
        download["compression"] = "recovery";
        download["noReservedStorage"] = true;
        download["allowUnsupportedUpgrades"] = true;
        download["applyChanges"] = new System.Text.Json.Nodes.JsonArray("gpu.gameMode", "input.mouseAccelOff");
        var own = Saved();
        own["source"] = IsoFile();
        own.Remove("language");
        own["edition"] = "Core";
        own["imageIndex"] = 1;
        own["keepIsoScripts"] = true;
        own["removeUnreviewed"] = new System.Text.Json.Nodes.JsonArray("Contoso.Notes");
        return [download, own];
    }

    /// <summary>What Save writes for the page as it stands, lists sorted (the page keeps its own order).</summary>
    private System.Text.Json.Nodes.JsonObject SavedNow(InstallMediaViewModel media, string name)
    {
        _dialogs.SaveFile = Path.Combine(_root, name);
        media.SaveChoicesCommand.Execute(null);
        return Sorted(global::System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(_dialogs.SaveFile))!.AsObject());
    }

    private static System.Text.Json.Nodes.JsonObject Sorted(System.Text.Json.Nodes.JsonObject json)
    {
        var copy = json.DeepClone().AsObject();
        foreach (var (key, value) in copy.ToList())
            if (value is System.Text.Json.Nodes.JsonArray list)
                copy[key] = new System.Text.Json.Nodes.JsonArray(list.Select(n => n!.GetValue<string>()).Order(StringComparer.OrdinalIgnoreCase).Select(s => (System.Text.Json.Nodes.JsonNode?)s).ToArray());
        return copy;
    }

    /// <summary>
    /// Every request file field is set on the page by Load (and so by the remembered choices and Resume), comes back in what
    /// Save writes, and goes back to the default with Reset, unless <see cref="NotApplied"/> names it. A new field that one
    /// of these forgets fails here with its name.
    /// </summary>
    [Fact]
    public async Task EveryRequestFileFieldIsAppliedSavedAndReset()
    {
        Loc.Instance.SetLanguage("en");
        var problems = new List<string>();
        var applied = new HashSet<string>(StringComparer.Ordinal);
        var changedAnywhere = new HashSet<string>(StringComparer.Ordinal);
        var step = 0;
        foreach (var changed in ChangedFiles())
        {
            var system = System() with
            {
                ReadIsoApps = (_, _, _) => Task.FromResult<IReadOnlyList<string>>(["Microsoft.BingNews_4.1.0.0_x64__8wekyb3d8bbwe", "Contoso.Notes_1.0.0.0_x64__abcdefghijklm"]),
            };
            var media = await WithCatalog(Media(system: system));
            var defaults = SavedNow(media, $"defaults{step}.json");

            _dialogs.OpenFile = Write(changed, $"changed{step}.json");
            await media.LoadChoicesCommand.ExecuteAsync(null);
            await media.IsoLoading;
            await media.AppsLoading;
            if (media.ChoicesNoteSeverity != InfoBarSeverity.Success) problems.Add($"The changed file {step} was not loaded whole: {media.ChoicesNote}");
            var loaded = SavedNow(media, $"loaded{step}.json");

            media.ResetChoicesCommand.Execute(null);
            var reset = SavedNow(media, $"reset{step}.json");

            var wanted = Sorted(changed);
            foreach (var field in MediaRequestFile.FieldNames.Where(f => !NotApplied.ContainsKey(f)))
            {
                if (global::System.Text.Json.Nodes.JsonNode.DeepEquals(wanted[field], defaults[field])) continue;
                changedAnywhere.Add(field);
                if (global::System.Text.Json.Nodes.JsonNode.DeepEquals(loaded[field], wanted[field])) applied.Add(field);
                if (!global::System.Text.Json.Nodes.JsonNode.DeepEquals(reset[field], defaults[field]))
                    problems.Add($"{field}: ResetChoices does not restore the default {defaults[field]?.ToJsonString() ?? "null"} (it keeps {reset[field]?.ToJsonString() ?? "null"})");
            }
            step++;
        }
        foreach (var field in MediaRequestFile.FieldNames.Where(f => !NotApplied.ContainsKey(f)))
        {
            if (!changedAnywhere.Contains(field))
                problems.Add($"{field}: ChangedFiles gives no value other than the page's default; add one");
            else if (!applied.Contains(field))
                problems.Add($"{field}: a loaded file's value does not reach the page's choices (ApplyChoices, Choices() and FromChoices)");
        }
        problems.AddRange(NotApplied.Keys.Where(k => !MediaRequestFile.FieldNames.Contains(k)).Select(k => $"NotApplied names {k}, which is no request file field"));
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    // ---- a saved build: Resume and Discard ----

    /// <summary>A work folder in the temp folder holding <paramref name="choices"/> as its saved choices, with a checkpoint for them.</summary>
    private ResumableBuild SavedBuild(MediaChoices choices, CheckpointKind kind = CheckpointKind.ImageReady)
    {
        var folder = Path.Combine(_root, "TuneroMedia.0000abcd");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, MediaCheckpoint.ChoicesFileName), MediaRequestFile.FromChoices(choices, null, null).ToJson());
        var ready = kind == CheckpointKind.ImageReady;
        var checkpoint = new MediaCheckpoint(kind, MediaCheckpoint.HashOf(choices.ToRequest()), new string('A', 64), ready ? new string('B', 64) : null,
            ready ? "26300" : "", DateTimeOffset.Now) { UiLanguage = ready ? "de-DE" : null };
        return new ResumableBuild(folder, checkpoint) { Bytes = 9_870_000_000 };
    }

    /// <summary>The page's system with a saved build that FindResumable lists until it is discarded or resumed.</summary>
    private (InstallMediaSystem System, List<string> Discarded, List<(string Folder, MediaRequest Request)> Resumed) WithSaved(Func<ResumableBuild?> saved)
    {
        var discarded = new List<string>();
        var resumed = new List<(string, MediaRequest)>();
        var system = System() with
        {
            FindResumable = () => saved() is { } s && !discarded.Contains(s.WorkFolder) && resumed.Count == 0 ? [s] : [],
            DiscardBuild = discarded.Add,
            ResumeBuild = (folder, request, progress, ct) =>
            {
                resumed.Add((folder, request));
                progress.Report(new MediaProgress(MediaStage.Files, null, null));
                progress.Report(new MediaProgress(MediaStage.Iso, null, null));
                progress.Report(new MediaProgress(MediaStage.Verify, null, null));
                return Task.FromResult(new MediaBuildResult(request.OutputIso, 1234, new string('A', 64)));
            },
        };
        return (system, discarded, resumed);
    }

    /// <summary>The choices the page makes with the catalog when one app less is ticked and the setup questions stay.</summary>
    private async Task<MediaChoices> SavedChoices()
    {
        var media = await WithCatalog();
        media.AppRows.First(r => r.IsChecked).IsChecked = false;
        media.SkipSetup = false;
        await media.BuildCommand.ExecuteAsync(null);
        var request = _requests[^1];
        _requests.Clear();
        _dialogs.ConfirmApplyRequests.Clear();
        // A finished build is remembered: the page under test opens with its own defaults.
        File.Delete(RememberedFile);
        // Region and keyboard reach the answer file even when the setup questions stay (the page's defaults then, as on resume).
        return new MediaChoices(request.Source, request.Edition, null, null, "en", request.RemoveApps, false, null, request.Answers.UserLocale, request.Answers.InputLocale, false,
            new TuneroCopy(request.TuneroExe!, request.FirstSignIn!.Profile, request.FirstSignIn.Theme), request.OutputIso);
    }

    [Fact]
    public async Task ASavedBuildOffersResumeAndDiscard()
    {
        Loc.Instance.SetLanguage("en");
        var saved = SavedBuild(await SavedChoices());
        var (system, discarded, _) = WithSaved(() => saved);
        var media = await Loaded(Media(system: system));
        Assert.True(media.ShowResumeBar);
        Assert.Equal(Loc.Instance.Format("Media_ResumeImageReady", ByteSize.Format(saved.Bytes), Path.GetPathRoot(saved.WorkFolder)!.TrimEnd('\\', ':')), media.ResumeText);
        Assert.True(media.ResumeCommand.CanExecute(null));

        // A language switch tells the info bar its text changed (it is read again in the new language).
        var changed = new List<string?>();
        media.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Loc.Instance.SetLanguage("de");
        media.OnLanguageChanged();
        await media.Loading;
        Assert.Contains(nameof(media.ResumeText), changed);
        Assert.Equal(Loc.Instance.Format("Media_ResumeImageReady", ByteSize.Format(saved.Bytes), Path.GetPathRoot(saved.WorkFolder)!.TrimEnd('\\', ':')), media.ResumeText);

        _dialogs.Answer = false;
        await media.DiscardCommand.ExecuteAsync(null);
        Assert.Empty(discarded);
        Assert.True(media.ShowResumeBar);

        _dialogs.Answer = true;
        await media.DiscardCommand.ExecuteAsync(null);
        Assert.Equal([saved.WorkFolder], discarded);
        Assert.False(media.ShowResumeBar);
        Assert.Null(media.Resumable);
    }

    [Fact]
    public async Task ResumeAppliesTheSavedChoicesAndShowsTheSavedStagesAsDone()
    {
        Loc.Instance.SetLanguage("en");
        var choices = await SavedChoices();
        var saved = SavedBuild(choices);
        var (system, _, resumed) = WithSaved(() => saved);
        var media = await WithCatalog(Media(system: system));
        // The page opens with its defaults: the setup questions skipped.
        Assert.True(media.SkipSetup);

        await media.ResumeCommand.ExecuteAsync(null);
        var (folder, request) = Assert.Single(resumed);
        Assert.Equal(saved.WorkFolder, folder);
        Assert.Equal(saved.Checkpoint.RequestHash, MediaCheckpoint.HashOf(request));
        Assert.False(media.SkipSetup);
        Assert.Equal(choices.OutputIso, media.OutputPath);
        Assert.Empty(_requests);
        // No review before a resume: the choices are the saved ones.
        Assert.Equal(0, _dialogs.ConfirmApplyCalls);

        Assert.Equal(MediaBuild.PlannedStages(request), media.Stages.Select(s => s.Stage));
        foreach (var row in media.Stages.TakeWhile(s => s.Stage < MediaStage.Files))
        {
            Assert.Equal(MediaStageState.Done, row.State);
            Assert.Equal(Loc.Instance["Media_StageSaved"], row.Note);
        }
        Assert.All(media.Stages.SkipWhile(s => s.Stage < MediaStage.Files), s => Assert.Equal(MediaStageState.Done, s.State));
        Assert.Null(Row(media, MediaStage.Files).Note);
        Assert.True(media.HasFinished);
        Assert.False(media.ShowResumeBar);

        // After a language switch the rows tell the page their titles, states and notes changed; the saved note is German.
        var first = media.Stages[0];
        var raised = new List<string?>();
        first.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var english = first.Note;
        Loc.Instance.SetLanguage("de");
        media.OnLanguageChanged();
        await media.Loading;
        Assert.Contains(nameof(MediaStageRow.Title), raised);
        Assert.Contains(nameof(MediaStageRow.StateText), raised);
        Assert.Contains(nameof(MediaStageRow.AccessibleName), raised);
        Assert.Contains(nameof(MediaStageRow.Note), raised);
        Assert.Equal(Loc.Instance["Media_StageSaved"], first.Note);
        Assert.NotEqual(english, first.Note);
    }

    /// <summary>
    /// A saved build of the second of two images with one edition resumes: the work folder's choices name the image's
    /// number, so the page makes the request the checkpoint was written for (before, it chose the first image of the
    /// edition and the saved build was refused).
    /// </summary>
    [Fact]
    public async Task ResumeOfAnOwnIsoBuildsTheSavedImageOfTwoWithOneEdition()
    {
        Loc.Instance.SetLanguage("en");
        _iso = Iso(Image(1, "Core", "Windows 11 Home"), Image(2, "Professional", "Windows 11 Pro"), Image(3, "Professional", "Windows 11 Pro with drivers"));
        var first = await WithOwnIso();
        first.Edition = first.Editions.Single(e => e.Key == "3");
        await first.BuildCommand.ExecuteAsync(null);
        var built = _requests[^1];
        Assert.Equal(3, built.IsoIndex);
        _requests.Clear();
        _dialogs.ConfirmApplyRequests.Clear();
        File.Delete(RememberedFile);

        // The work folder as a build that failed late leaves it: the request's choices and a checkpoint for that request.
        var folder = Path.Combine(_root, "TuneroMedia.0000abcd");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, MediaCheckpoint.ChoicesFileName), MediaRequestFile.FromRequest(built).ToJson());
        var saved = new ResumableBuild(folder, new MediaCheckpoint(CheckpointKind.ImageReady, MediaCheckpoint.HashOf(built), new string('A', 64),
            new string('B', 64), "26300", DateTimeOffset.Now) { UiLanguage = "de-DE" }) { Bytes = 9_870_000_000 };
        var (system, _, resumed) = WithSaved(() => saved);
        var media = await Loaded(Media(system: system));

        await media.ResumeCommand.ExecuteAsync(null);
        Assert.Null(media.ResumeNote);
        var (_, request) = Assert.Single(resumed);
        Assert.Equal(("Professional", 3), (request.Edition, request.IsoIndex));
        Assert.Equal(saved.Checkpoint.RequestHash, MediaCheckpoint.HashOf(request));
    }

    [Fact]
    public async Task ResumeWithoutTheCatalogSaysWhatIsMissing()
    {
        Loc.Instance.SetLanguage("en");
        var saved = SavedBuild(await SavedChoices());
        var (system, _, resumed) = WithSaved(() => saved);
        var media = await Loaded(Media(system: system));
        await media.ResumeCommand.ExecuteAsync(null);
        Assert.Empty(resumed);
        Assert.Equal(Loc.Instance["Media_NeedsCatalog"], media.ResumeNote);
        Assert.True(media.ShowResumeBar);
    }

    /// <summary>
    /// The saved build names its catalog file, so it resumes with that one: also when Microsoft's catalog lists a newer
    /// image by now, no longer has the language or edition, or was not read at all.
    /// </summary>
    [Theory]
    [InlineData("newer")]
    [InlineData("other")]
    [InlineData("none")]
    public async Task ResumeUsesTheCatalogFileOfTheSavedBuild(string catalog)
    {
        Loc.Instance.SetLanguage("en");
        var choices = await SavedChoices();
        var esd = choices.Source.Download!;
        var saved = SavedBuild(choices) with { Download = esd };
        var (system, _, resumed) = WithSaved(() => saved);
        IReadOnlyList<EsdFile> files = catalog == "newer"
            ? Files.Select(f => Esd(f.LanguageCode, f.Language, f.Edition, "26300.9999") with { Sha256 = new string('b', 64) }).ToList()
            : [Esd("fr-fr", "French (France)", "Core")];
        var media = await Loaded(new InstallMediaViewModel(_host, _dialogs, new FixedCatalog(files), (_, _, _) => throw new NotSupportedException(), system));
        if (catalog != "none") await media.CheckCatalogCommand.ExecuteAsync(null);

        await media.ResumeCommand.ExecuteAsync(null);
        Assert.Null(media.ResumeNote);
        var (_, request) = Assert.Single(resumed);
        Assert.Equal(esd, request.Source.Download);
        Assert.Equal(saved.Checkpoint.RequestHash, MediaCheckpoint.HashOf(request));
        // The next build is a new one: the catalog's image again, or none before it was read.
        if (catalog == "newer") Assert.Contains("26300.9999", media.CatalogText);
        if (catalog == "none") Assert.Null(media.CatalogText);
        Assert.Equal(catalog != "none", media.CanBuild);
    }

    /// <summary>A build saved with optional Windows parts (before the option was removed) does not resume without them.</summary>
    [Fact]
    public async Task ResumeOfABuildSavedWithWindowsPartsIsRefused()
    {
        Loc.Instance.SetLanguage("en");
        var saved = SavedBuild(await SavedChoices());
        var file = Path.Combine(saved.WorkFolder, MediaCheckpoint.ChoicesFileName);
        var json = global::System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        json["removeParts"] = new System.Text.Json.Nodes.JsonArray("wordpad");
        File.WriteAllText(file, json.ToJsonString());
        var (system, _, resumed) = WithSaved(() => saved);
        var media = await WithCatalog(Media(system: system));
        await media.ResumeCommand.ExecuteAsync(null);
        Assert.Empty(resumed);
        Assert.Equal(Loc.Instance["Media_ResumeInvalid"], media.ResumeNote);
        Assert.Contains(Loc.Instance["Media_Field_removeParts"], media.ChoicesNote);
    }

    [Fact]
    public async Task ResumeWithSavedChoicesThatCannotBeReadIsRefused()
    {
        Loc.Instance.SetLanguage("en");
        var saved = SavedBuild(await SavedChoices());
        File.WriteAllText(Path.Combine(saved.WorkFolder, MediaCheckpoint.ChoicesFileName), "not json");
        var (system, _, resumed) = WithSaved(() => saved);
        var media = await WithCatalog(Media(system: system));
        await media.ResumeCommand.ExecuteAsync(null);
        Assert.Empty(resumed);
        Assert.Equal(Loc.Instance["Media_ResumeInvalid"], media.ResumeNote);
    }

    /// <summary>
    /// Resume checks the saved choices off the window's thread (on a share that went away this takes long). Meanwhile the
    /// choices are locked and Build, Load choices and Discard stay off, so the saved choices it applies are the ones it
    /// resumes with and the saved build is still there; a click that arrives before the buttons turned off does nothing.
    /// </summary>
    [Fact]
    public async Task WhileResumeChecksTheSavedChoicesNothingElseStarts()
    {
        Loc.Instance.SetLanguage("en");
        var saved = SavedBuild(await SavedChoices());
        var choicesFile = Path.Combine(saved.WorkFolder, MediaCheckpoint.ChoicesFileName);
        var json = global::System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(choicesFile))!.AsObject();
        // The keyboard makes the parse ask the keyboard list, which holds it until the build runs.
        json["skipSetup"] = new global::System.Text.Json.Nodes.JsonObject { ["accountName"] = "Berta", ["region"] = "de-DE", ["keyboard"] = "0407:00000407" };
        File.WriteAllText(choicesFile, json.ToJsonString());
        var keyboards = new HeldList<InputProfile>(Keyboards);
        var (system, discarded, resumed) = WithSaved(() => saved);
        system = system with
        {
            Keyboards = () => keyboards,
            SavedChoices = folder =>
            {
                keyboards.HoldNextLook();
                return MediaCheckpoint.ReadChoices(folder);
            },
        };
        var media = await WithCatalog(Media(system: system));
        Assert.Equal("Anna", media.AccountNameText);
        Assert.True(media.CanEdit);
        _dialogs.OpenFile = Write(Saved(), "mine.json");
        _dialogs.Answer = true;

        var resume = media.ResumeCommand.ExecuteAsync(null);
        await keyboards.Held.Task;
        Assert.False(media.CanEdit);
        Assert.False(media.CanBuild);
        Assert.False(media.BuildCommand.CanExecute(null));
        Assert.False(media.LoadChoicesCommand.CanExecute(null));
        Assert.False(media.ResetChoicesCommand.CanExecute(null));
        Assert.False(media.DiscardCommand.CanExecute(null));
        Assert.Equal(Loc.Instance["Media_Preparing"], media.BuildNote);
        var asked = _dialogs.Asked.Count;
        await media.BuildCommand.ExecuteAsync(null);
        await media.LoadChoicesCommand.ExecuteAsync(null);
        await media.DiscardCommand.ExecuteAsync(null);
        Assert.Equal(0, _dialogs.ConfirmApplyCalls);
        Assert.Equal(asked, _dialogs.Asked.Count);
        Assert.Empty(discarded);
        Assert.Null(media.ChoicesNote);
        keyboards.Release.SetResult();
        await resume;

        var (folder, _) = Assert.Single(resumed);
        Assert.Equal(saved.WorkFolder, folder);
        Assert.Empty(_requests);
        Assert.Equal("Berta", media.AccountNameText);
        Assert.True(media.CanEdit);
    }

    /// <summary>
    /// Build looks at the own ISO off the window's thread before its review, and the review is modal: a resume clicked in
    /// that time applies no saved choices under the review and starts no second build.
    /// </summary>
    [Fact]
    public async Task AResumeClickedWhileBuildLooksAtTheIsoChangesNothing()
    {
        Loc.Instance.SetLanguage("en");
        var saved = SavedBuild(await SavedChoices());
        var choicesFile = Path.Combine(saved.WorkFolder, MediaCheckpoint.ChoicesFileName);
        var json = global::System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(choicesFile))!.AsObject();
        json["skipSetup"] = new global::System.Text.Json.Nodes.JsonObject { ["accountName"] = "Berta", ["region"] = "de-DE", ["keyboard"] = "0407:00000407" };
        File.WriteAllText(choicesFile, json.ToJsonString());
        var (system, discarded, resumed) = WithSaved(() => saved);
        TaskCompletionSource<long?>? look = null;
        system = system with { IsoLength = path => look?.Task ?? Task.FromResult(InstallMediaSystem.LengthOf(path)) };
        var media = await WithOwnIso(Media(system: system));
        Assert.Equal("Anna", media.AccountNameText);

        look = new TaskCompletionSource<long?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var build = media.BuildCommand.ExecuteAsync(null);
        Assert.True(media.BuildCommand.IsRunning);
        Assert.Equal(0, _dialogs.ConfirmApplyCalls);
        // The note says that Build checks; the choices and Resume wait for the review.
        Assert.Equal(Loc.Instance["Media_Preparing"], media.BuildNote);
        Assert.False(media.CanEdit);
        Assert.False(media.ResumeCommand.CanExecute(null));
        Assert.False(media.DiscardCommand.CanExecute(null));
        await media.ResumeCommand.ExecuteAsync(null);

        Assert.Empty(resumed);
        Assert.Equal("Anna", media.AccountNameText);
        Assert.Null(media.ResumeNote);
        Assert.False(media.IsBuilding);

        look.SetResult(InstallMediaSystem.LengthOf(media.IsoPath!));
        await build;
        Assert.Equal(1, _dialogs.ConfirmApplyCalls);
        Assert.Equal([saved.WorkFolder], discarded);
        Assert.Single(_requests);
        Assert.Empty(resumed);
        Assert.Equal("Anna", media.AccountNameText);
    }

    /// <summary>A choices file loaded while Build looks at the own ISO (its review comes next) does not replace the choices it builds.</summary>
    [Fact]
    public async Task ChoicesLoadedWhileBuildLooksAtTheIsoAreNotApplied()
    {
        TaskCompletionSource<long?>? look = null;
        var media = await WithOwnIso(Media(system: System() with { IsoLength = path => look?.Task ?? Task.FromResult(InstallMediaSystem.LengthOf(path)) }));
        Assert.Equal("Anna", media.AccountNameText);
        _dialogs.OpenFile = Write(Saved(), "mine.json");

        look = new TaskCompletionSource<long?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var build = media.BuildCommand.ExecuteAsync(null);
        Assert.True(media.BuildCommand.IsRunning);
        Assert.False(media.LoadChoicesCommand.CanExecute(null));
        await media.LoadChoicesCommand.ExecuteAsync(null);
        Assert.Equal("Anna", media.AccountNameText);
        Assert.False(media.UseDownload);
        // Not even the file dialog opened: nothing was picked that the page then drops without a word.
        Assert.Null(media.ChoicesNote);

        look.SetResult(InstallMediaSystem.LengthOf(media.IsoPath!));
        await build;
        Assert.Single(_requests);
        Assert.Equal("Anna", media.AccountNameText);
    }

    /// <summary>A list whose next look, once asked for, waits on <see cref="Release"/> (and says so through <see cref="Held"/>).</summary>
    private sealed class HeldList<T>(IReadOnlyList<T> items) : IReadOnlyList<T>
    {
        private int _hold;
        public TaskCompletionSource Held { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void HoldNextLook() => Volatile.Write(ref _hold, 1);

        private void Look()
        {
            if (Interlocked.Exchange(ref _hold, 0) == 0) return;
            Held.SetResult();
            Release.Task.Wait(TimeSpan.FromSeconds(30));
        }

        public T this[int index]
        {
            get
            {
                Look();
                return items[index];
            }
        }

        public int Count
        {
            get
            {
                Look();
                return items.Count;
            }
        }

        public IEnumerator<T> GetEnumerator()
        {
            Look();
            return items.GetEnumerator();
        }

        global::System.Collections.IEnumerator global::System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public async Task BuildWithASavedBuildAsksToDiscardItFirst()
    {
        Loc.Instance.SetLanguage("en");
        var saved = SavedBuild(await SavedChoices());
        var (system, discarded, resumed) = WithSaved(() => saved);
        var media = await WithCatalog(Media(system: system));

        _dialogs.Answer = false;
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Empty(_requests);
        Assert.Empty(discarded);
        Assert.Equal(Loc.Instance["Media_DiscardTitle"], _dialogs.Asked[^1]);
        // The review came first; answering no to the discard question keeps the saved build.
        Assert.Equal(1, _dialogs.ConfirmApplyCalls);
        Assert.Same(saved, media.Resumable);

        _dialogs.Answer = true;
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal([saved.WorkFolder], discarded);
        Assert.Single(_requests);
        Assert.Empty(resumed);
    }

    /// <summary>
    /// Another change (on any page, or an update) keeps Build and Resume off; Discard stays. A click that arrives before the
    /// button turned off is refused by the runner before the saved build is discarded or the stage list filled.
    /// </summary>
    [Fact]
    public async Task AnotherChangeKeepsBuildAndResumeOffAndTheSavedBuild()
    {
        Loc.Instance.SetLanguage("en");
        var saved = SavedBuild(await SavedChoices());
        var (system, discarded, resumed) = WithSaved(() => saved);
        var media = await WithCatalog(Media(system: system));
        Assert.True(media.BuildCommand.CanExecute(null));
        try
        {
            ChangeGate.Instance.Busy = true;
            Assert.False(media.CanBuild);
            Assert.False(media.BuildCommand.CanExecute(null));
            Assert.False(media.ResumeCommand.CanExecute(null));
            Assert.True(media.DiscardCommand.CanExecute(null));
            Assert.Equal(Loc.Instance["Change_Busy"], media.BuildNote);
            ChangeGate.Instance.Busy = false;
            ChangeGate.Instance.Updating = true;
            Assert.False(media.BuildCommand.CanExecute(null));
            ChangeGate.Instance.Updating = false;
            Assert.True(media.BuildCommand.CanExecute(null));
            Assert.True(media.ResumeCommand.CanExecute(null));

            _dialogs.Asking = () => ChangeGate.Instance.Busy = true;
            await media.BuildCommand.ExecuteAsync(null);
            Assert.Equal(Loc.Instance["Media_DiscardTitle"], _dialogs.Asked[^1]);
            Assert.Empty(discarded);
            Assert.Empty(_requests);
            Assert.Empty(resumed);
            Assert.Same(saved, media.Resumable);
            Assert.Empty(media.Stages);
            Assert.False(media.HasFailed);
            Assert.False(media.IsBuilding);
        }
        finally
        {
            _dialogs.Asking = null;
            ChangeGate.Instance.Busy = false;
            ChangeGate.Instance.Updating = false;
        }
    }

    /// <summary>The review comes first: cancelling it asks nothing more and keeps the saved build.</summary>
    [Fact]
    public async Task CancellingTheReviewKeepsTheSavedBuild()
    {
        var saved = SavedBuild(await SavedChoices());
        var (system, discarded, _) = WithSaved(() => saved);
        var media = await WithCatalog(Media(system: system));
        _dialogs.ConfirmApplyResult = null;
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(1, _dialogs.ConfirmApplyCalls);
        Assert.Empty(_dialogs.Asked);
        Assert.Empty(discarded);
        Assert.Empty(_requests);
        Assert.Same(saved, media.Resumable);
    }

    [Fact]
    public async Task AFailureThatLeftASavedBuildOffersResumeOnTheFailureCard()
    {
        var choices = await SavedChoices();
        ResumableBuild? saved = null;
        var (system, _, _) = WithSaved(() => saved);
        var media = await WithCatalog(Media(system: system));
        Assert.False(media.ShowResumeBar);
        Assert.Null(media.SavedBuildText);
        _build = (_, _) =>
        {
            saved = SavedBuild(choices);
            throw new MediaBuildException(MediaStage.Iso, "x") { LogPath = Path.Combine(_root, "build.log") };
        };
        await media.BuildCommand.ExecuteAsync(null);
        Assert.True(media.HasFailed);
        Assert.True(media.CanResumeAfterFailure);
        // The card says what is kept, what Resume and Build ISO do with it, and how much stays on which drive.
        Assert.Equal(Loc.Instance.Format("Media_FailedKeptImage", ByteSize.Format(9_870_000_000), Path.GetPathRoot(_root)!.TrimEnd('\\', ':')), media.SavedBuildText);
        // The failure card offers Resume and Discard; the info bar would say it twice.
        Assert.False(media.ShowResumeBar);
        Assert.True(media.ResumeCommand.CanExecute(null));
        Assert.True(media.DiscardCommand.CanExecute(null));
    }

    /// <summary>A failure that left nothing says that Build ISO starts over; one whose files stay says the next start removes them.</summary>
    [Fact]
    public async Task AFailureThatLeftNothingSaysBuildStartsOver()
    {
        var media = await WithCatalog(Media());
        _build = (_, _) => throw new MediaBuildException(MediaStage.Apps, "x") { Left = MediaLeftover.Deleted };
        await media.BuildCommand.ExecuteAsync(null);
        Assert.True(media.HasFailed);
        Assert.False(media.CanResumeAfterFailure);
        Assert.Equal(Loc.Instance[media.UseDownload ? "Media_FailedNothingKeptDownload" : "Media_FailedNothingKept"], media.SavedBuildText);

        _build = (_, _) => throw new MediaBuildException(MediaStage.Apps, "x") { Left = MediaLeftover.UntilNextStart };
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(Loc.Instance["Media_FailedWorkFilesStay"], media.SavedBuildText);

        _build = (_, _) => throw new MediaBuildException(MediaStage.Files, "x") { Left = MediaLeftover.SavedBuildMounted };
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Equal(Loc.Instance["Media_FailedKeptMounted"], media.SavedBuildText);

        // A failure from before the build ran adds nothing it cannot know.
        _build = (_, _) => throw new MediaBuildException(MediaStage.Apps, "x");
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Null(media.SavedBuildText);
    }

    /// <summary>
    /// A Stop that left gigabytes says so as a failure does; one that cleaned up, or left a saved build the Resume bar
    /// offers, says nothing more. The stop comes through the thread pool, as in the app.
    /// </summary>
    [Theory]
    [InlineData(MediaLeftover.UntilNextStart, "Media_FailedWorkFilesStay")]
    [InlineData(MediaLeftover.SavedBuildMounted, "Media_FailedKeptMounted")]
    [InlineData(MediaLeftover.SavedBuild, null)]
    [InlineData(MediaLeftover.Deleted, null)]
    public async Task AStopSaysWhatItLeftOnTheDrive(MediaLeftover left, string? key)
    {
        var started = new TaskCompletionSource();
        _build = (_, ct) => Task.Run(async () =>
        {
            started.SetResult();
            try
            {
                await Task.Delay(Timeout.Infinite, ct);
                return "";
            }
            catch (OperationCanceledException ex)
            {
                throw new MediaBuildStoppedException(left, ex, ct);
            }
        }, ct);
        var media = await WithCatalog();
        var raised = new List<string?>();
        media.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var build = media.BuildCommand.ExecuteAsync(null);
        await started.Task;
        raised.Clear();
        await media.StopAndWaitAsync();
        await build;
        Assert.Equal(Loc.Instance["Media_Stopped"], media.ResultText);
        Assert.Equal(key is null ? null : Loc.Instance[key], media.SavedBuildText);
        Assert.Contains(nameof(InstallMediaViewModel.SavedBuildText), raised);

        // The next build starts without it.
        _build = null;
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Null(media.SavedBuildText);
    }

    // ---- presets ----

    private static FilterOption PresetOption(InstallMediaViewModel media, string id) => media.Presets.Single(p => p.Key == id);

    [Fact]
    public async Task PageOpensWithStandardPreset()
    {
        var media = await WithCatalog();
        Assert.Equal("standard", media.Preset!.Key);
        // Standard takes this PC's profile: the note says which, as the bar names a profile the preset does not.
        Assert.Equal(Loc.Instance.Format("Media_PresetNote_standard", Loc.Instance["Profile_office"]), media.PresetNote);
        Assert.Equal(["standard", "gaming", InstallMediaViewModel.CustomPreset], media.Presets.Select(p => p.Key));
    }

    [Fact]
    public async Task GamingPresetTicksConsumerAndTeamsKeepsXboxAndSetsGamingProfile()
    {
        var media = await WithCatalog();
        media.ApplyProfile = false;
        media.Preset = PresetOption(media, "gaming");

        Assert.True(media.RemoveApps);
        Assert.Contains(media.AppRows, r => r.Entry.Group == "xbox");
        foreach (var row in media.AppRows)
            Assert.Equal(row.Entry.Group == "consumer" || row.Entry.Name == "MSTeams", row.IsChecked);
        Assert.True(media.ApplyProfile);
        Assert.Equal("gaming", media.Profile!.Key);
        Assert.Equal("gaming", media.Preset!.Key);
        Assert.Equal(Loc.Instance["Media_PresetNote_gaming"], media.PresetNote);
        await media.BuildCommand.ExecuteAsync(null);
        Assert.Contains("MSTeams", _requests[^1].RemoveApps);
        Assert.DoesNotContain("Microsoft.GamingApp", _requests[^1].RemoveApps);
        Assert.Equal("gaming", _requests[^1].FirstSignIn!.Profile);
    }

    [Fact]
    public async Task GamingPresetLeavesPersonalChoicesAlone()
    {
        var media = await WithCatalog();
        media.AccountNameText = "Kim";
        media.InstallApps = true;
        media.SmallerIso = true;
        media.NoReservedStorage = true;
        media.SkipSetup = false;
        media.Preset = PresetOption(media, "gaming");

        Assert.Equal("Kim", media.AccountNameText);
        Assert.True(media.InstallApps);
        Assert.True(media.SmallerIso);
        Assert.True(media.NoReservedStorage);
        Assert.False(media.SkipSetup);
    }

    [Fact]
    public async Task ChangingATickShowsCustomAndPickingAgainRestores()
    {
        var media = await WithCatalog();
        media.Preset = PresetOption(media, "gaming");
        media.AppRows.First(r => r.Entry.Group == "consumer").IsChecked = false;
        Assert.Equal(InstallMediaViewModel.CustomPreset, media.Preset!.Key);
        Assert.Null(media.PresetNote);

        media.Preset = PresetOption(media, "gaming");
        Assert.Equal("gaming", media.Preset!.Key);
        media.Profile = media.Profiles.First(p => p.Key != "gaming");
        Assert.Equal(InstallMediaViewModel.CustomPreset, media.Preset!.Key);
    }

    [Fact]
    public async Task CustomInThePickerChangesNothing()
    {
        var media = await WithCatalog();
        var ticks = media.AppRows.Select(r => r.IsChecked).ToList();
        var profile = media.Profile;
        media.Preset = PresetOption(media, InstallMediaViewModel.CustomPreset);
        Assert.Equal(ticks, media.AppRows.Select(r => r.IsChecked));
        Assert.Equal(profile, media.Profile);
        Assert.Equal("standard", media.Preset!.Key);
    }

    /// <summary>A build that cannot put a profile on the media sets none, so Standard names none either.</summary>
    [Fact]
    public async Task StandardPresetWithoutTheReleaseBuildNamesNoProfile()
    {
        var media = await WithCatalog(Media(published: false));
        Assert.Equal("standard", media.Preset!.Key);
        Assert.Null(media.PresetNote);
    }

    [Fact]
    public async Task GamingPresetWithoutTheReleaseBuildSetsOnlyTheApps()
    {
        var media = await WithCatalog(Media(published: false));
        media.Preset = PresetOption(media, "gaming");
        Assert.False(media.ApplyProfile);
        Assert.Contains(media.AppRows, r => r.Entry.Name == "MSTeams" && r.IsChecked);
        Assert.Equal("gaming", media.Preset!.Key);
    }

    [Fact]
    public async Task GamingPresetHoldsOnAnOwnIsoWithoutTeams()
    {
        var system = System() with
        {
            ReadIsoApps = (_, _, _) => Task.FromResult<IReadOnlyList<string>>(
                ["Microsoft.BingNews_4.1.0.0_x64__8wekyb3d8bbwe", "Microsoft.GamingApp_1.0.0.0_x64__8wekyb3d8bbwe", "Microsoft.WindowsCamera_1.0.0.0_x64__8wekyb3d8bbwe"]),
        };
        var media = await WithOwnIso(Media(system: system));
        await media.AppsLoading;
        Assert.DoesNotContain(media.AppRows, r => r.Entry.Name == "MSTeams");
        media.Preset = PresetOption(media, "gaming");
        Assert.Equal("gaming", media.Preset!.Key);
        Assert.True(media.AppRows.Single(r => r.Entry.Name == "Microsoft.BingNews").IsChecked);
        Assert.False(media.AppRows.Single(r => r.Entry.Name == "Microsoft.GamingApp").IsChecked);
    }

    /// <summary>Without Teams in the list, on a PC whose own profile is Gaming, both presets set the same: the picked one stays shown.</summary>
    [Fact]
    public async Task APickedPresetStaysShownWhenAnotherSetsTheSame()
    {
        var system = System() with
        {
            ProfileId = () => "gaming",
            ReadIsoApps = (_, _, _) => Task.FromResult<IReadOnlyList<string>>(["Microsoft.BingNews_4.1.0.0_x64__8wekyb3d8bbwe"]),
        };
        var media = await WithOwnIso(Media(system: system));
        await media.AppsLoading;
        Assert.Equal("standard", media.Preset!.Key);
        media.Preset = PresetOption(media, "gaming");
        Assert.Equal("gaming", media.Preset!.Key);
        Assert.NotNull(media.PresetNote);
        media.ResetChoicesCommand.Execute(null);
        await media.IsoLoading;
        Assert.Equal("standard", media.Preset!.Key);
    }

    /// <summary>Standard follows this PC's profile: a change elsewhere shows once the page is shown again.</summary>
    [Fact]
    public async Task ThePresetIsReadAgainWhenThePageIsShown()
    {
        var profile = "office";
        var media = await WithCatalog(Media(system: System() with { ProfileId = () => profile }));
        Assert.Equal("standard", media.Preset!.Key);
        profile = "quiet";
        var notified = false;
        media.PropertyChanged += (_, e) => notified |= e.PropertyName == nameof(InstallMediaViewModel.Preset);
        media.PageShown();
        Assert.True(notified);
        Assert.Equal(InstallMediaViewModel.CustomPreset, media.Preset!.Key);
    }

    [Fact]
    public async Task GamingPresetTicksFollowASourceSwitch()
    {
        var media = await WithCatalog();
        media.Preset = PresetOption(media, "gaming");
        await WithOwnIso(media);
        await media.AppsLoading;
        Assert.Equal("gaming", media.Preset!.Key);
        media.UseDownload = true;
        Assert.Equal("gaming", media.Preset!.Key);
        Assert.Contains(media.AppRows, r => r.Entry.Name == "MSTeams" && r.IsChecked);
    }

    [Fact]
    public async Task ResetChoicesShowsStandard()
    {
        var media = await WithCatalog();
        media.Preset = PresetOption(media, "gaming");
        media.ResetChoicesCommand.Execute(null);
        Assert.Equal("standard", media.Preset!.Key);
    }

    [Fact]
    public async Task StandardPresetUsesThisPcsProfile()
    {
        var media = await WithCatalog();
        media.Preset = PresetOption(media, "gaming");
        media.Preset = PresetOption(media, "standard");
        Assert.Equal("office", media.Profile!.Key);
        Assert.DoesNotContain(media.AppRows, r => r.Entry.Name == "MSTeams" && r.IsChecked);
        Assert.Equal("standard", media.Preset!.Key);
    }

    [Fact]
    public async Task PresetsFollowTheAppLanguage()
    {
        Loc.Instance.SetLanguage("en");
        var media = await WithCatalog();
        media.Preset = PresetOption(media, "gaming");
        Loc.Instance.SetLanguage("de");
        await media.ReloadCommand.ExecuteAsync(null);
        Assert.Equal("Eigene Auswahl", media.Presets[^1].Text);
        Assert.Equal("gaming", media.Preset!.Key);
    }
}
