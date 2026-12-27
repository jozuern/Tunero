using System.IO;
using Optimizer.Core.Catalog;
using Optimizer.Core.Media;
using Optimizer.Core.Network;
using Optimizer.Core.Platform;

namespace Optimizer.App.Services;

/// <summary>Runs one build (<see cref="MediaBuild.RunAsync"/> in the app; a fake in tests and the demo).</summary>
public delegate Task<MediaBuildResult> MediaBuilder(MediaRequest request, IProgress<MediaProgress> progress, CancellationToken ct);

/// <summary>
/// What the page reads about this PC when it opens (off the UI thread, never at app start): its edition, whether it is
/// ARM64, the signed-in user's name and region format, and their Downloads folder.
/// </summary>
public sealed record ThisPcFacts(string? Edition, bool Arm64, string? UserName, string? Region, string DownloadsFolder)
{
    /// <summary>The user's network drives whose letters this app cannot see, because it runs as administrator.</summary>
    public IReadOnlyList<NetworkDrive> HiddenDrives { get; init; } = [];
}

/// <summary>What the install media page needs to know about this PC and this copy of Tunero. Tests pass their own.</summary>
public sealed record InstallMediaSystem
{
    /// <summary>DISM, attaching an ISO and the locked work folder need administrator rights.</summary>
    public bool Elevated { get; init; }

    /// <summary>The running exe, copied onto the media for the first sign-in.</summary>
    public string? ExePath { get; init; }

    /// <summary>The running exe is the published single file (a Debug or Release build has Tunero.dll beside it).</summary>
    public bool IsPublishedExe { get; init; }

    public Func<string> ProfileId { get; init; } = () => CatalogData.Current.Profiles.Default.Id;

    /// <summary>The app's theme setting (System, Dark or Light), which the copy on the media starts with.</summary>
    public Func<string> Theme { get; init; } = () => "System";

    /// <summary>Reads <see cref="ThisPcFacts"/>; called on a background thread when the page opens.</summary>
    public Func<ThisPcFacts> ReadPc { get; init; } = () => new ThisPcFacts(null, false, null, null, "");

    /// <summary>The keyboard this PC uses now (an input profile), read on the UI thread: the layout is per thread.</summary>
    public Func<string?> Keyboard { get; init; } = () => null;

    /// <summary>The keyboards to offer (Windows' own list, read from the registry on a background thread).</summary>
    public Func<IReadOnlyList<InputProfile>> Keyboards { get; init; } = () => MediaLocales.Keyboards;

    /// <summary>Reads what an own ISO holds (attaches it read-only); throws <see cref="IsoAttachException"/>.</summary>
    public Func<string, CancellationToken, Task<IsoInfo>> ReadIso { get; init; } = (_, _) => throw new NotSupportedException();

    /// <summary>
    /// The length of the own ISO file, or null when it is not there or cannot be read; off the window's thread, since an
    /// ISO on a share that went away blocks the caller until the SMB client gives up. The page asks once per read and when
    /// it is shown, never while it refreshes.
    /// </summary>
    public Func<string, Task<long?>> IsoLength { get; init; } = path => Task.Run(() => LengthOf(path));

    /// <summary>The apps one image of an own ISO holds, as full package names (attaches it read-only and lists the image with DISM).</summary>
    public Func<string, int, CancellationToken, Task<IReadOnlyList<string>>> ReadIsoApps { get; init; } = (_, _, _) => throw new NotSupportedException();

    /// <summary>Where the choices of the last successful build are remembered (media-choices.json in the data folder).</summary>
    public Func<string> ChoicesFile { get; init; } = () => Path.Combine(DataPaths.Root, "media-choices.json");

    /// <summary>The saved builds that can be resumed, the newest first (<see cref="MediaBuild.FindResumable"/>); read off the window's thread.</summary>
    public Func<IReadOnlyList<ResumableBuild>> FindResumable { get; init; } = () => [];

    /// <summary>Deletes a saved build (<see cref="MediaBuild.Discard"/>); throws IOException, UnauthorizedAccessException or ArgumentException.</summary>
    public Action<string> DiscardBuild { get; init; } = _ => { };

    /// <summary>Goes on with the saved build in a work folder (<see cref="MediaBuild.ResumeAsync"/>).</summary>
    public Func<string, MediaRequest, IProgress<MediaProgress>, CancellationToken, Task<MediaBuildResult>> ResumeBuild { get; init; } =
        (_, _, _, _) => throw new NotSupportedException();

    /// <summary>The choices a saved build was made with (choices.json of its work folder), or null when they cannot be read.</summary>
    public Func<string, string?> SavedChoices { get; init; } = MediaCheckpoint.ReadChoices;

    /// <summary>The ids of the changes Tunero made on this PC (the backups), read off the window's thread.</summary>
    public Func<IReadOnlyList<string>> OwnChanges { get; init; } = () => [];

    /// <summary>The winget ids of the programs installed on this PC; empty when winget is missing or gives no list.</summary>
    public Func<Task<IReadOnlySet<string>>> InstalledApps { get; init; } = () => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());

    /// <summary>Free bytes on the drive of a path, or null when that cannot be read.</summary>
    public Func<string, long?> FreeBytes { get; init; } = _ => null;

    /// <summary>Whether a file is there; asked for the free output name, only in a folder on a local fixed drive.</summary>
    public Func<string, bool> FileExists { get; init; } = File.Exists;

    /// <summary>Shows a file selected in Explorer (as the signed-in user).</summary>
    public Action<string> ShowInExplorer { get; init; } = _ => { };

    /// <summary>Puts text on the clipboard (the hash of the finished ISO); false when another program held it.</summary>
    public Func<string, bool> CopyText { get; init; } = _ => true;

    /// <summary>The real system. Reads nothing now: this runs while the window is built.</summary>
    public static InstallMediaSystem ForThisPc(AppServices services, Func<string> profileId, Func<string> theme, Action<string> showInExplorer, bool isPublishedExe) => new()
    {
        Elevated = DataPaths.ProcessIsElevated,
        ExePath = Environment.ProcessPath,
        IsPublishedExe = isPublishedExe,
        CopyText = ClipboardText.TryCopy,
        ProfileId = profileId,
        Theme = theme,
        ReadPc = () =>
        {
            var os = BuildInfo.Read();
            // The signed-in user's folders, not the elevated account's (over-the-shoulder elevation).
            return new ThisPcFacts(os.Edition, os.NativeArchitecture == CpuArchitecture.Arm64, services.SessionUserName(), MediaLocales.ThisPcRegion(),
                services.SessionDownloadsFolder() ?? services.SessionDocumentsFolder() ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments))
            {
                HiddenDrives = DataPaths.ProcessIsElevated && !NetworkDrives.AreLinked(services.Context.Registry) ? NetworkDrives.Of(services.Context.Registry) : [],
            };
        },
        Keyboard = MediaLocales.ThisPcKeyboard,
        ReadIso = new IsoReader().ReadInfoAsync,
        ReadIsoApps = new IsoReader().ReadAppsAsync,
        FreeBytes = FreeBytesOf,
        ShowInExplorer = showInExplorer,
        OwnChanges = () =>
        {
            var ids = services.Store.Active().Select(b => b.TweakId).ToList();
            var numbers = services.Engine.ValuesOf(ids.Select(services.Catalog.Get).OfType<Optimizer.Core.Tweaks.TweakDefinition>());
            return [.. ids.Select(id => MediaChoices.EntryOf(id, numbers.TryGetValue(id, out var number) ? number : null))];
        },
        InstalledApps = () => Task.Run(() => TransferData.InstalledIdsAsync(services, null)),
        FindResumable = () => new MediaBuild(new MediaSteps()).FindResumable(),
        DiscardBuild = folder => new MediaBuild(new MediaSteps()).Discard(folder),
        // On the thread pool, as BuildAsync and for the same reason.
        ResumeBuild = (folder, request, progress, ct) => Task.Run(() => new MediaBuild(new MediaSteps()).ResumeAsync(folder, request, progress, ct), ct),
    };

    /// <summary>Microsoft's catalog as the page reads it: work folder on the Windows drive, expand.exe through the app's runner.</summary>
    public static IMediaCatalogSource CatalogSource(AppServices services) =>
        new MediaCatalogSource(new MediaSteps(), services.Context.Processes, Path.GetPathRoot(Environment.SystemDirectory)!);

    /// <summary>
    /// The real build (<see cref="MediaBuild.RunAsync"/>), with its own steps and log for each build. It runs on the thread
    /// pool: Core's awaits would otherwise come back to the window's thread for every block of a 6 GB download and run its
    /// file copies and deletes there. The page's progress still reports on the window's thread.
    /// </summary>
    public static Task<MediaBuildResult> BuildAsync(MediaRequest request, IProgress<MediaProgress> progress, CancellationToken ct) =>
        Task.Run(() => new MediaBuild(new MediaSteps()).RunAsync(request, progress, ct), ct);

    /// <summary>
    /// The real cleanup after earlier builds (<see cref="MediaBuild.CleanLeftoversAsync"/>). Without a work folder at a
    /// drive root no build left anything (its mounted image lies inside one), so a start without leftovers runs no DISM,
    /// and neither does one with only saved builds kept for Resume (<see cref="MediaBuild.HasLeftovers"/>).
    /// It runs on the thread pool, never on the window's thread: it may poll DISM through WMI for minutes (waiting for a
    /// DISM a killed build left running) and deletes gigabytes, and Core's awaits would come back to the dispatcher.
    /// With <paramref name="keepSaved"/> false (--build-media, which has no Resume) saved builds are deleted too.
    /// </summary>
    public static Task CleanLeftoversAsync(CancellationToken ct, bool keepSaved = true) => CleanLeftoversAsync(new MediaSteps(), ct, keepSaved);

    internal static Task CleanLeftoversAsync(IMediaSteps steps, CancellationToken ct, bool keepSaved = true) => Task.Run(async () =>
    {
        var build = new MediaBuild(steps);
        if (!build.HasLeftovers(keepSaved)) return;
        await build.CleanLeftoversAsync(ct, keepSaved);
    }, ct);

    /// <summary>The length of a file, or null when it is not there or cannot be read (the thread waits while a share answers).</summary>
    internal static long? LengthOf(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists ? file.Length : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static long? FreeBytesOf(string path)
    {
        try
        {
            return Path.GetPathRoot(Path.GetFullPath(path)) is { Length: > 0 } root ? new DriveInfo(root).AvailableFreeSpace : null;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }
}
