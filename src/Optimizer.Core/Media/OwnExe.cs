using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Media;

/// <summary>
/// Whether a file is the Tunero.exe that runs now, before it goes onto install media and runs elevated on another PC. The
/// running exe may lie in a folder the signed-in user can change (Downloads), where any program can rename it away and put
/// its own file at the path. So a signed Tunero copies only a file with its publisher's signature and its own version; a
/// local publish without a signature copies only what lay at the path when the build started.
/// </summary>
internal static class OwnExe
{
    /// <summary>
    /// Why <paramref name="file"/> is not the running exe, or null. The answer lasts only where the file cannot change any
    /// more (the locked work folder); for the running exe's own path it only tells early what the copy would fail later.
    /// </summary>
    public static string? Problem(string file, string startSha256) =>
        Problem(file, startSha256, HasSignature(NativeLibrary.GetMainProgramHandle()), AppInfo.Text, AppInstall.IsTrustedFile,
            path => FileVersionInfo.GetVersionInfo(path).ProductVersion);

    internal static string? Problem(string file, string startSha256, bool runningIsSigned, string runningVersion, Func<string, bool> isTrusted, Func<string, string?> versionOf)
    {
        if (runningIsSigned)
            return !isTrusted(file) ? "it is not signed by Tunero's publisher" : versionOf(file) != runningVersion ? $"it is not version {runningVersion}" : null;
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(stream)) == startSha256 ? null : "it changed since the build started";
    }

    /// <summary>
    /// Whether the exe loaded at <paramref name="image"/> has an embedded signature: its header names a certificate table.
    /// Read from memory, which holds the header of the exe that really runs; the file at its path may be another one by now.
    /// </summary>
    internal static bool HasSignature(IntPtr image)
    {
        const int peOffset = 0x3C, optionalHeader = 24, certificateTable = 4, entrySize = 8;
        var optional = Marshal.ReadInt32(image, peOffset) + optionalHeader;
        // The data directories follow the fixed fields: 112 bytes in a 64-bit header (magic 0x20B), 96 in a 32-bit one.
        var directories = optional + (Marshal.ReadInt16(image, optional) == 0x20B ? 112 : 96);
        return Marshal.ReadInt32(image, directories - 4) > certificateTable
            && Marshal.ReadInt32(image, directories + certificateTable * entrySize + 4) != 0;
    }
}
