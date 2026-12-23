using System.Text.RegularExpressions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Debloat;
using AppLog = Optimizer.Core.Logging.Log;

namespace Optimizer.Core.Media;

/// <summary>
/// The Strings keys of the reasons a build can fail with (<see cref="MediaBuildException.Key"/>). The build raises them only
/// through these constants, so a key it raises or a rule matches (<see cref="MediaBuild.KeepsSavedBuild"/>) is in
/// <see cref="MediaBuildException.Keys"/> by construction, and a typo does not compile.
/// </summary>
public static class MediaFailureKeys
{
    public const string OutputInvalid = "Media_OutputInvalid";
    public const string OutputLink = "Media_OutputLink";
    public const string OutputReadOnly = "Media_OutputReadOnly";
    public const string OutputInUse = "Media_OutputInUse";
    public const string OutputNotLocal = "Media_OutputNotLocal";
    public const string OutputMoveFailed = "Media_OutputMoveFailed";
    public const string SourceMissing = "Media_SourceMissing";
    public const string WorkFolderFailed = "Media_WorkFolderFailed";
    public const string NotEnoughSpace = "Media_NotEnoughSpace";
    public const string DownloadFailed = "Media_DownloadFailed";
    public const string NotWindows11 = "Media_NotWindows11";
    public const string NotX64 = "Media_NotX64";
    public const string NoUefiBoot = "Media_NoUefiBoot";
    public const string EditionMissing = "Media_EditionMissing";
    public const string ImageCheckFailed = "Media_ImageCheckFailed";
    public const string Unhealthy = "Media_Unhealthy";
    public const string FilesCheckFailed = "Media_FilesCheckFailed";
    public const string TuneroCopyFailed = "Media_TuneroCopyFailed";
    public const string BootImageAnswerFile = "Media_BootImageAnswerFile";
    public const string IsoInUse = "Media_IsoInUse";
    public const string VerifyFailed = "Media_VerifyFailed";
    public const string SettingsFailed = "Media_SettingsFailed";
    public const string ResumeInvalid = "Media_ResumeInvalid";
}

/// <summary>
/// Builds the changed install media: download or own ISO, unpack with DISM, remove apps, add the answer file (inside
/// boot.wim) and Tunero, write the ISO and read it back. The ISO is written and verified inside the locked work folder
/// and only then moved to the output path, so that path only ever holds a verified ISO and an older file there survives
/// every failure. Every safety check fails the build with a <see cref="MediaBuildException"/>; on any failure or Stop a
/// mounted image is discarded and the work folder deleted. A folder whose image cannot be unmounted is kept (deleting it
/// would reach into the mounted image) and removed by <see cref="CleanLeftoversAsync"/> at the next start. After the
/// download and once the install image is final a checkpoint is saved (<see cref="MediaCheckpoint"/>): a failure or Stop
/// after one keeps the folder, without a mount, for <see cref="ResumeAsync"/> or <see cref="Discard"/>.
/// </summary>
public sealed partial class MediaBuild(IMediaSteps steps)
{
    public const string WorkFolderPrefix = "TuneroMedia.";

    /// <summary>Held open without sharing for the whole build: a work folder whose lock file cannot be opened belongs to a running build.</summary>
    internal const string LockFileName = "build.lock";

    /// <summary>The folders of a work folder that DISM mounts install.wim and boot.wim into.</summary>
    private const string MountFolder = "mount", BootMountFolder = "bootmount";

    private const int Attempts = 3;
    private const long Gigabyte = 1L << 30;
    internal const string TuneroOnMedia = @"sources\$OEM$\$$\Setup\Tunero";
    private static readonly Version MinimumVersion = new(10, 0, 22000);
    private static readonly Regex WorkFolderName = new(@"^TuneroMedia\.[0-9a-fA-F]{8}$", RegexOptions.Compiled);

    /// <summary>The pause before a cleanup step is tried again (a stopped DISM may still hold its files for a moment).</summary>
    internal TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// How long the cleanup waits for a DISM that a killed build left running in its work folder. In PCO-Test such a mount
    /// ended within about 3 minutes; 15 leaves room for a slow disk and a commit, while a DISM still busy after that is
    /// more likely hung than slow. Its folder is then left for the next start.
    /// </summary>
    internal TimeSpan DismWaitLimit { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>The pause between two looks at the running DISM processes.</summary>
    internal TimeSpan DismPollDelay { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Free space the build needs on the output drive. Download: the ESD, 2.2 times its size for the media and the ISO, and
    /// 1 GB to spare. Own ISO (<paramref name="esdSize"/> is then the ISO's size): 2.5 times the ISO and 1 GB.
    /// Recovery compression adds the size once more: install.wim and install.esd exist side by side during the export.
    /// </summary>
    public static long NeededBytes(MediaSource s, long esdSize, MediaCompression compression = MediaCompression.Wim) =>
        (s.Download is not null ? esdSize + esdSize * 22 / 10 + Gigabyte : esdSize * 25 / 10 + Gigabyte)
        + (compression == MediaCompression.Recovery ? esdSize : 0);

    internal static bool IsWorkFolderName(string name) => WorkFolderName.IsMatch(name);

    /// <summary>The work folder (X:\TuneroMedia.0123abcd) that <paramref name="path"/> is or lies in, or null.</summary>
    internal static string? WorkFolderOf(string path)
    {
        if (path.Length < 4 || path[1] != ':' || path[2] != '\\' || !char.IsAsciiLetter(path[0])) return null;
        var first = path[3..].Split('\\')[0];
        return IsWorkFolderName(first) ? path[..3] + first : null;
    }

    /// <summary>
    /// The stages a run of <paramref name="r"/> begins, in order: what the page lists while the build runs. Without Catalog
    /// (the page's own step) and Cleanup (shown only when a build fails or is stopped). Mirrors <c>Run.ExecuteAsync</c>;
    /// a test keeps the two equal, so a stage added there is added here.
    /// </summary>
    public static IReadOnlyList<MediaStage> PlannedStages(MediaRequest r)
    {
        List<MediaStage> stages = r.Source.Download is not null ? [MediaStage.Download, MediaStage.Check, MediaStage.Unpack] : [MediaStage.Unpack];
        if (ChangesInstallImage(r))
        {
            if (ChangesApps(r)) stages.Add(MediaStage.Apps);
            if (r.Settings.Any) stages.Add(MediaStage.Settings);
            stages.Add(MediaStage.Shrink);
        }
        if (r.Compression == MediaCompression.Recovery) stages.Add(MediaStage.Compress);
        stages.AddRange([MediaStage.Files, MediaStage.Iso, MediaStage.Verify]);
        return stages;
    }

    /// <summary>Whether install.wim is mounted for changes: when apps are removed or settings are written.</summary>
    private static bool ChangesInstallImage(MediaRequest r) => ChangesApps(r) || r.Settings.Any;

    private static bool ChangesApps(MediaRequest r) => r.RemoveApps.Count > 0 || r.RemoveUnreviewed.Count > 0;

    /// <summary>Runs the build and returns the verified ISO with its size and SHA-256. A wrong request throws <see cref="ArgumentException"/> before any step.</summary>
    public Task<MediaBuildResult> RunAsync(MediaRequest r, IProgress<MediaProgress> p, CancellationToken ct)
    {
        Validate(r);
        return new Run(steps, r, p, RetryDelay, ct).ExecuteAsync();
    }

    /// <summary>
    /// Goes on with the build saved in <paramref name="workFolder"/> (<see cref="FindResumable"/>) from its checkpoint, with
    /// <paramref name="r"/>, which must be the request it was saved for (<see cref="MediaCheckpoint.HashOf"/>; only the output
    /// path may differ, on the same drive). Before anything runs the folder must be a work folder by name (else
    /// <see cref="ArgumentException"/>), trusted (<see cref="IMediaSteps.IsTrustedWorkFolder"/>), its lock free, its
    /// checkpoint readable and not expired, and the saved files must hash as the checkpoint says; otherwise the resume is
    /// refused with Media_ResumeInvalid and the folder is left as it is, for Discard. Downloaded runs from Check on (the
    /// unpacked files of the earlier run are deleted first), ImageReady puts the untouched boot.wim back, deletes the Tunero
    /// folder on the media and runs Files, Iso, Verify and Publish. Failures and Stop then behave as in
    /// <see cref="RunAsync"/>.
    /// </summary>
    public Task<MediaBuildResult> ResumeAsync(string workFolder, MediaRequest r, IProgress<MediaProgress> p, CancellationToken ct)
    {
        Validate(r);
        ArgumentException.ThrowIfNullOrEmpty(workFolder);
        if (!IsWorkFolderName(Path.GetFileName(workFolder.TrimEnd('\\')))) throw new ArgumentException($"{workFolder} is not a Tunero work folder.", nameof(workFolder));
        return new Run(steps, r, p, RetryDelay, ct).ExecuteAsync(workFolder.TrimEnd('\\'));
    }

    /// <summary>
    /// The saved builds at the roots of the local fixed drives that can be resumed, the newest first: trusted work folders
    /// (<see cref="IMediaSteps.IsTrustedWorkFolder"/>) that no running build holds, with no image left in a mount folder
    /// (the next start's cleanup discards it first) and a checkpoint that reads and has not expired. Reads only; never throws.
    /// </summary>
    public IReadOnlyList<ResumableBuild> FindResumable()
    {
        var found = new List<ResumableBuild>();
        try
        {
            foreach (var folder in LeftoverFolders())
            {
                if (IsHeldByABuild(folder) || HasMountContent(folder)) continue;
                if (SavedBuild(folder) is { } checkpoint) found.Add(new ResumableBuild(folder, checkpoint) { Bytes = SizeOf(folder), Download = MediaCheckpoint.ReadDownload(folder) });
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            AppLog.Warn("media", "saved builds could not be listed: " + ex.Message);
        }
        return found.OrderByDescending(b => b.Checkpoint.Saved).ToList();
    }

    /// <summary>
    /// Deletes a saved build (<see cref="FindResumable"/>) through <see cref="IMediaSteps.DeleteWorkFolder"/>, which refuses
    /// a folder that is not locked to administrators. Refused with IOException while a build holds it or an image is still
    /// mounted in it (the next start's cleanup discards that first), with ArgumentException for a path that is no work folder.
    /// </summary>
    public void Discard(string workFolder)
    {
        var folder = Path.GetFullPath(workFolder).TrimEnd('\\');
        if (!IsWorkFolderName(Path.GetFileName(folder))) throw new ArgumentException($"{workFolder} is not a Tunero work folder.", nameof(workFolder));
        if (IsHeldByABuild(folder)) throw new IOException($"{folder} belongs to a build that is running.");
        if (HasMountContent(folder)) throw new IOException($"An image is still mounted in {folder}; the next start of Tunero cleans it up.");
        steps.DeleteWorkFolder(folder);
        steps.Log("Discarded the saved build in " + folder);
    }

    /// <summary>
    /// Whether <see cref="CleanLeftoversAsync"/> has anything to do: a work folder at a drive root that is not a saved build
    /// it keeps (with <paramref name="keepSaved"/>: trusted, a checkpoint that reads and has not expired, nothing in a mount
    /// folder), or only saved builds while a dism.exe runs (a killed build's DISM may still export into one; the cleanup
    /// waits for it). Runs no DISM: while only saved builds are kept, a start does not run the cleanup's DISM calls every time.
    /// </summary>
    public bool HasLeftovers(bool keepSaved = true)
    {
        var folders = LeftoverFolders();
        if (folders.Count == 0) return false;
        if (!keepSaved || folders.Any(f => HasMountContent(f) || SavedBuild(f) is null)) return true;
        return steps.DismCommandLines() is not { Count: 0 };
    }

    /// <summary>
    /// The work folders at the roots of the local fixed drives, without a trailing backslash and each once: the one list that
    /// <see cref="FindResumable"/>, <see cref="HasLeftovers"/>, the cleanup and its wait for DISM agree on.
    /// </summary>
    private List<string> LeftoverFolders() =>
        steps.LocalDrives().SelectMany(steps.LeftoverWorkFolders).Select(f => f.TrimEnd('\\'))
            .Where(f => IsWorkFolderName(Path.GetFileName(f))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The checkpoint of a leftover folder that is kept for a resume: trusted, readable and not expired; else null.</summary>
    private MediaCheckpoint? SavedBuild(string folder) =>
        steps.IsTrustedWorkFolder(folder) && MediaCheckpoint.Read(folder) is { } checkpoint && !checkpoint.IsExpired(DateTimeOffset.Now) ? checkpoint : null;

    /// <summary>The bytes of the files in a trusted work folder, links not followed; what cannot be read counts as nothing.</summary>
    private static long SizeOf(string folder) =>
        new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true })
            .Sum(f => f.Length);

    /// <summary>
    /// The engine's check of a request, which <see cref="RunAsync"/> runs first; --build-media calls it before the build
    /// to tell a refused request from a failure inside the build. Throws <see cref="ArgumentException"/>.
    /// </summary>
    public static void Validate(MediaRequest r)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(r.Source);
        ArgumentNullException.ThrowIfNull(r.Answers);
        ArgumentNullException.ThrowIfNull(r.RemoveApps);
        var s = r.Source;
        if ((s.Download is null) == (s.IsoPath is null)) throw new ArgumentException("Give exactly one source: a download or an ISO file.", nameof(r));
        // x64 only in this version: ARM64 media cannot be tested here.
        if (s.Download is { } d && !Same(d.Architecture, "x64")) throw new ArgumentException("Only x64 media can be built.", nameof(r));
        if (r.Answers.Architecture != "amd64") throw new ArgumentException("Only x64 media can be built: the answer file needs amd64.", nameof(r));
        if (s.IsoPath is { } iso && !Path.IsPathFullyQualified(iso)) throw new ArgumentException("The ISO path must be absolute.", nameof(r));
        if (s.Download is not null && r.IsoIndex is not null) throw new ArgumentException("An image index belongs to an own ISO only.", nameof(r));
        if (r.IsoIndex is < 1) throw new ArgumentException("Image indexes start at 1.", nameof(r));
        if (string.IsNullOrWhiteSpace(r.Edition)) throw new ArgumentException("No edition.", nameof(r));
        var apps = CatalogData.Current.Appx.Apps;
        foreach (var name in r.RemoveApps)
            if (!apps.Any(a => Same(a.Name, name))) throw new ArgumentException($"{name} is not in the app list.", nameof(r));
        ArgumentNullException.ThrowIfNull(r.RemoveUnreviewed);
        // The same rules as Remove apps for apps nobody reviewed: never protected, a part of Windows or what games need.
        var appx = CatalogData.Current.Appx;
        foreach (var name in r.RemoveUnreviewed)
            if (!DebloatService.IsSafeName(name) || apps.Any(a => a.Matches(name)) || appx.IsProtected(name) || appx.IsUnreviewedExcluded(name))
                throw new ArgumentException($"{name} cannot be removed as an app nobody reviewed.", nameof(r));
        ArgumentNullException.ThrowIfNull(r.Settings);
        // Later upgrades without the hardware checks only belong to media that skips them at the installation too.
        if (r.Settings.AllowUnsupportedUpgrades && !r.Answers.AllowUnsupported)
            throw new ArgumentException("Allowing unsupported upgrades needs Allow unsupported PCs.", nameof(r));
        // Only keyboards and locales Windows knows reach the answer file (Setup ignores or stops at others).
        if (!MediaLocales.IsInputLocale(r.Answers.InputLocale)) throw new ArgumentException($"{r.Answers.InputLocale} is not an input profile.", nameof(r));
        foreach (var locale in new[] { r.Answers.UiLanguage, r.Answers.SystemLocale, r.Answers.UserLocale })
            if (!MediaLocales.IsLocaleName(locale)) throw new ArgumentException($"{locale} is not a locale Windows knows.", nameof(r));
        AnswerFile.Build(r.Answers);   // throws ArgumentException for an invalid account name
        var tunero = r.TuneroExe is not null;
        if (tunero != (r.FirstSignIn is not null) || tunero != r.Answers.FirstSignInTunero)
            throw new ArgumentException("The Tunero copy, its first sign-in file and the answer file entry go together.", nameof(r));
        if (r.TuneroExe is { } exe && (!Path.IsPathFullyQualified(exe) || !File.Exists(exe)))
            throw new ArgumentException("The Tunero exe must be an existing file with an absolute path.", nameof(r));
        if (r.FirstSignIn is { } first && !FirstSignIn.IsValid(first))
            throw new ArgumentException("The first sign-in file names an unknown profile, language or theme.", nameof(r));
    }

    /// <summary>
    /// The exception or a cause inside it is Windows' "disk full" (ERROR_DISK_FULL, ERROR_HANDLE_DISK_FULL), or DISM's report of
    /// it, which is no Windows exception: the build writes only to the output drive.
    /// </summary>
    internal static bool IsDiskFull(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
            if ((uint)e.HResult is 0x80070070 or 0x80070027
                || e is DismException dism && (uint)(DismOutput.ErrorCode(dism.Output) ?? dism.ExitCode) is 112 or 39 or 0x80070070 or 0x80070027) return true;
        return false;
    }

    /// <summary>
    /// Whether a build that failed with <paramref name="failure"/> in <paramref name="stage"/> keeps its saved build (when it
    /// has one): only when a retry can fix the failure. The one place for this rule.
    /// <para>
    /// Deleted: what the saved files themselves fail and would fail again on every resume: Media_NotWindows11,
    /// Media_NotX64, Media_NoUefiBoot, Media_EditionMissing, Media_Unhealthy, Media_BootImageAnswerFile, and
    /// Media_ImageCheckFailed when Check or Unpack raised it (the ESD or the unpacked images).
    /// </para>
    /// <para>
    /// Kept: a Stop, errors without a key (an I/O or access error, a DISM or IMAPI code), a drive that filled up (an I/O
    /// error here, Media_NotEnoughSpace once <c>Run.Wrap</c> has named it), Media_TuneroCopyFailed, the output and space keys (Media_NotEnoughSpace, Media_IsoInUse, Media_OutputInUse, Media_OutputReadOnly,
    /// Media_OutputMoveFailed, Media_OutputInvalid), Media_WorkFolderFailed, Media_VerifyFailed, Media_FilesCheckFailed,
    /// Media_ImageCheckFailed raised in Files (a commit of boot.wim that went wrong; the resume puts the untouched copy
    /// back), and any other key. A crash or a kill never reaches this: its folder keeps its checkpoint.
    /// </para>
    /// </summary>
    internal static bool KeepsSavedBuild(Exception failure, MediaStage stage) => failure switch
    {
        MediaBuildException { Key: MediaFailureKeys.NotWindows11 or MediaFailureKeys.NotX64 or MediaFailureKeys.NoUefiBoot or MediaFailureKeys.EditionMissing or MediaFailureKeys.Unhealthy or MediaFailureKeys.BootImageAnswerFile } => false,
        MediaBuildException { Key: MediaFailureKeys.ImageCheckFailed } => stage is not (MediaStage.Check or MediaStage.Unpack),
        _ => true,
    };

    /// <summary>The names Setup looks for in its implicit search (Autounattend.xml, Unattend.xml), without case.</summary>
    private static bool IsAnswerFileName(string fileName) => Same(fileName, "autounattend.xml") || Same(fileName, "unattend.xml");

    /// <summary>
    /// Answer files of the media at <paramref name="media"/>: at its root and in sources (<see cref="Run.WriteBootWimAsync"/>),
    /// and those that $OEM$ copies into Panther, Sysprep and the root of the Windows drive ($1), where Setup also picks them
    /// up. Names compare without case.
    /// </summary>
    internal static List<string> OldAnswerFiles(string media)
    {
        var sources = Path.Combine(media, "sources");
        var windows = Path.Combine(sources, "$OEM$", "$$");
        return
        [
            .. Named(media, IsAnswerFileName),
            .. Named(sources, IsAnswerFileName),
            .. Named(Path.Combine(windows, "Panther"), IsAnswerFileName),
            .. Named(Path.Combine(windows, @"Panther\Unattend"), IsAnswerFileName),
            .. Named(Path.Combine(windows, @"System32\Sysprep"), n => Same(n, "unattend.xml")),
            .. Named(Path.Combine(sources, "$OEM$", "$1"), IsAnswerFileName),
        ];
    }

    /// <summary>
    /// The files and folders directly in <paramref name="folder"/> whose name matches, hidden and system ones included. A
    /// folder that cannot be listed throws instead of reading as empty: the checks that use it fail closed.
    /// </summary>
    private static IEnumerable<string> Named(string folder, Func<string, bool> match) =>
        Directory.Exists(folder)
            ? Directory.EnumerateFileSystemEntries(folder, "*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }).Where(e => match(Path.GetFileName(e))).ToList()
            : [];

    private static void Warn(IMediaSteps steps, string message)
    {
        steps.Log(message);
        AppLog.Warn("media", message);
    }

    /// <summary>DISM error: the image has pending operations that only finish at its first start.</summary>
    internal const int PendingOperations = unchecked((int)0x800F0806);

    private sealed class Relay<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
