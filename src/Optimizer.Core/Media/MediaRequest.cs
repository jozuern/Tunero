using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Debloat;
using Optimizer.Core.Platform;
using AppLog = Optimizer.Core.Logging.Log;

namespace Optimizer.Core.Media;

/// <summary>The stages of a build in their order. Catalog is the page's own step before <see cref="MediaBuild.RunAsync"/>.</summary>
public enum MediaStage { Catalog, Download, Check, Unpack, Apps, Settings, Shrink, Compress, Files, Iso, Verify, Cleanup }

/// <summary>
/// How the install image is stored on the media. Wim: install.wim with maximum compression (the build is faster).
/// Recovery: install.esd with recovery compression (a smaller ISO; the build takes longer).
/// </summary>
public enum MediaCompression { Wim, Recovery }

/// <summary>Where the Windows image comes from: exactly one of a catalog file to download or the user's own ISO.</summary>
public sealed record MediaSource(EsdFile? Download, string? IsoPath);

/// <summary>
/// One build. <paramref name="Edition"/> is the EditionID (like "Professional"); for an own ISO it may also be the image
/// name. <paramref name="IsoIndex"/> picks the image of an own ISO (null: found by <paramref name="Edition"/>).
/// <paramref name="RemoveApps"/> are names from the appx.json allowlist, <see cref="RemoveUnreviewed"/> package names the
/// list does not cover (Expert, own ISO). <paramref name="TuneroExe"/>,
/// <paramref name="FirstSignIn"/> and <c>Answers.FirstSignInTunero</c> are given together or not at all.
/// </summary>
public sealed record MediaRequest(
    MediaSource Source,
    string Edition,
    int? IsoIndex,
    IReadOnlyList<string> RemoveApps,
    AnswerChoices Answers,
    string? TuneroExe,
    FirstSignInFile? FirstSignIn,
    string OutputIso)
{
    /// <summary>Package names outside the allowlist, removed only when the image holds exactly that name (<see cref="MediaChoices.UnreviewedApps"/>).</summary>
    public IReadOnlyList<string> RemoveUnreviewed { get; init; } = [];

    /// <summary>How the install image is stored on the media (<see cref="MediaCompression"/>).</summary>
    public MediaCompression Compression { get; init; } = MediaCompression.Wim;

    /// <summary>
    /// Own ISO: the scripts it adds to Windows stay on the media (<see cref="IsoAdditions"/>). Off by default: the build
    /// leaves them out.
    /// </summary>
    public bool KeepIsoScripts { get; init; }

    /// <summary>Registry values written into install.wim (Expert); none by default.</summary>
    public MediaImageSettings Settings { get; init; } = MediaImageSettings.None;
}

/// <summary>
/// Expert settings written into the registry of the mounted install.wim, so they apply to every PC installed from the ISO.
/// <paramref name="NoReservedStorage"/> keeps no space for updates;
/// <paramref name="AllowUnsupportedUpgrades"/> lets PCs installed from the ISO accept later upgrades without the hardware checks;
/// <see cref="MediaBuild.Validate"/> refuses it without <see cref="AnswerChoices.AllowUnsupported"/>.
/// </summary>
public sealed record MediaImageSettings(bool NoReservedStorage, bool AllowUnsupportedUpgrades)
{
    public static MediaImageSettings None { get; } = new(false, false);

    /// <summary>Whether any setting is on.</summary>
    public bool Any => NoReservedStorage || AllowUnsupportedUpgrades;

    /// <summary>
    /// The DWORD values of the settings that are on: the hive (SYSTEM or SOFTWARE), the key inside it, the name and the
    /// value. The one place for them. <paramref name="controlSet"/> is the image's ("ControlSet001"); an offline SYSTEM
    /// hive has no CurrentControlSet.
    /// </summary>
    internal static IReadOnlyList<(string Hive, string Key, string Name, int Value)> Values(MediaImageSettings s, string controlSet)
    {
        var values = new List<(string, string, string, int)>();
        // Microsoft does not document 0 for this value: Preview on the page until the test VM shows reserved storage Disabled.
        if (s.NoReservedStorage) values.Add(("SOFTWARE", @"Microsoft\Windows\CurrentVersion\ReserveManager", "ShippedWithReserves", 0));
        // Not documented by Microsoft any more (the 2021 page is gone) and not tested in the VM yet: Preview on the page.
        // Read by the running Windows when a newer setup.exe upgrades it; not under a ControlSet.
        if (s.AllowUnsupportedUpgrades) values.Add(("SYSTEM", @"Setup\MoSetup", "AllowUpgradesWithUnsupportedTPMOrCPU", 1));
        return values;
    }
}

/// <summary>
/// A finished build: the ISO at the output path, its size and its SHA-256 (upper-case hex, of the verified file before it
/// was moved there) and the build's log file.
/// </summary>
public sealed record MediaBuildResult(string Iso, long Bytes, string Sha256)
{
    public string? LogPath { get; init; }
}

/// <summary>A stage started (Percent null) or moved on (0 to 100). Detail names the file or package being worked on, or is null.</summary>
public sealed record MediaProgress(MediaStage Stage, double? Percent, string? Detail);

/// <summary>What a failed build left behind, so the page can say whether Build ISO starts over.</summary>
public enum MediaLeftover
{
    /// <summary>Not known (the failure came before the build ran, or from outside it).</summary>
    Unknown,

    /// <summary>The run made no work folder (it failed before, or a refused resume left the saved one as it was).</summary>
    NoWorkFolder,

    /// <summary>The work folder, with the download or the finished image, was deleted.</summary>
    Deleted,

    /// <summary>The work folder stays for Resume (a checkpoint after the download or the finished image).</summary>
    SavedBuild,

    /// <summary>As <see cref="SavedBuild"/>, but an image is still mounted in the folder: the next start of Tunero releases it, and only then is Resume offered.</summary>
    SavedBuildMounted,

    /// <summary>The work folder could not be deleted yet; the next start of Tunero removes it.</summary>
    UntilNextStart,
}

/// <summary>The user stopped the build; <paramref name="left"/> is what it left on the drive after its cleanup.</summary>
public sealed class MediaBuildStoppedException(MediaLeftover left, Exception inner, CancellationToken ct)
    : OperationCanceledException(inner.Message, inner, ct)
{
    public MediaLeftover Left { get; } = left;
}

/// <summary>
/// A build failed. <see cref="Key"/> is the Strings key of the reason when the build knows it (see <see cref="Keys"/>),
/// <see cref="Code"/> the DISM error or Win32 code when there is one; the message is for the log and names the log file.
/// </summary>
public sealed class MediaBuildException(MediaStage stage, string message, int? code = null, string? key = null, Exception? inner = null)
    : Exception(message, inner)
{
    public MediaStage Stage { get; } = stage;
    public int? Code { get; } = code;
    public string? Key { get; } = key;

    /// <summary>The build's log file, or null when the failure came before the build started logging.</summary>
    public string? LogPath { get; init; }

    /// <summary>What the failed build left on the drive, after its cleanup; <see cref="MediaLeftover.Unknown"/> outside a build run.</summary>
    public MediaLeftover Left { get; set; }

    /// <summary>The ISO is open in another program (mounted in Explorer, for example): the page can say so.</summary>
    public bool InUse => InnerException is IsoAttachException { InUse: true };

    /// <summary>Every <see cref="Key"/> the build uses (the constants of <see cref="MediaFailureKeys"/>); the page needs a text for each.</summary>
    public static IReadOnlyList<string> Keys { get; } = typeof(MediaFailureKeys).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToList();
}
