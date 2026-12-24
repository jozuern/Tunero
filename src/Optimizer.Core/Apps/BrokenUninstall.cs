using Optimizer.Core.Actions;
using Optimizer.Core.Platform;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Apps;

/// <summary>Why a program of the uninstall list cannot be uninstalled.</summary>
public enum UninstallProblem
{
    /// <summary>The entry names no uninstaller Windows can run.</summary>
    NoCommand,

    /// <summary>The uninstaller's file is not on this PC any more.</summary>
    FileGone,

    /// <summary>The uninstaller was started and crashed, or Windows could not start its file.</summary>
    Crashed,
}

/// <summary>
/// A program whose own uninstaller is missing or broken. Tunero then removes the one entry of the uninstall list, saved
/// first (<see cref="RemoveEntry"/>), and what is left of its files goes the usual way of a removed program
/// (<see cref="ProgramLeftovers"/>: reviewed, then the Recycle Bin). Only with clear evidence: an uninstaller that is
/// there and gave up, or was cancelled, is not broken. Programs of Windows Installer keep their own records beside the
/// entry, so they are never taken apart here; Microsoft says what helps with them (<see cref="InstallerHelp"/>).
/// </summary>
public static class BrokenUninstall
{
    /// <summary>The explanation page of <see cref="RemoveEntry"/>.</summary>
    public const string DocId = "program.entry";

    /// <summary>Microsoft's page about programs that cannot be installed or removed.</summary>
    public static string InstallerHelp(string lang) =>
        $"https://support.microsoft.com/{(lang == "de" ? "de-de" : "en-us")}/windows/deployment/install-upgrade/fix-problems-that-block-programs-from-being-installed-or-removed";

    /// <summary>What keeps the program from being uninstalled, told from its entry alone; null when its uninstaller is there, or when that cannot be told.</summary>
    /// <param name="isGone">Whether a file is gone for certain (<see cref="IsGone"/>); tests give their own.</param>
    public static UninstallProblem? Find(DesktopProgram p, PathExpander? user = null, Func<string, bool>? isGone = null)
    {
        if (p.SystemComponent || p.NoRemove || p.ProductCode is not null) return null;
        isGone ??= IsGone;
        // Only the text of the command counts here, not who may change the file: isAdminOnly is not asked.
        if (Programs.Command(p, _ => false, user: user) is not { } command)
            return NamesWindowsInstaller(p.UninstallString) ? null : UninstallProblem.NoCommand;
        if (IsWindowsInstaller(command)) return null;
        if (isGone(command.File)) return UninstallProblem.FileGone;
        // rundll32 is always there; the DLL it is to load is the uninstaller.
        var image = CommandLine.ImagePath((p.PerUser ? user ?? PathExpander.UnknownUser : PathExpander.Machine).Expand(p.UninstallString!.Trim()), s => s);
        return image is not null && isGone(image) ? UninstallProblem.FileGone : null;
    }

    /// <summary>
    /// The exit code of an uninstaller that crashed: an error status of Windows (0xC0000005 for a forbidden memory access,
    /// 0xC0000135 for a DLL that is missing) or an unhandled .NET or C++ error. A small number is the uninstaller's own
    /// answer, often "cancelled"; closing its console window (0xC000013A) is no crash either.
    /// </summary>
    public static bool IsCrash(int exitCode) => unchecked((uint)exitCode) switch
    {
        0xC000013A => false,
        >= 0xC0000000 and < 0xC1000000 => true,
        0xE0434352 or 0xE06D7363 => true,
        _ => false,
    };

    /// <summary>
    /// Windows could not start the uninstaller's file: it or its folder is gone (2, 3) or it is no program for this PC
    /// (193, 216). A refused question for administrator rights (1223) or access (5) says nothing about the file.
    /// </summary>
    public static bool CannotStart(int win32Error) => win32Error is 2 or 3 or 193 or 216;

    /// <summary>
    /// Windows Installer gave up on the product (its own records are damaged, or its package is gone): not when it is
    /// done, was cancelled (1602) or another installation was running (1618).
    /// </summary>
    public static bool InstallerFailed(DesktopProgram p, UninstallCommand command, int exitCode) =>
        (p.ProductCode is not null || IsWindowsInstaller(command)) && !Programs.Succeeded(exitCode) && exitCode is not (1602 or 1618);

    private static bool IsWindowsInstaller(UninstallCommand c) => NamesWindowsInstaller(c.File);

    private static bool NamesWindowsInstaller(string? command) => command?.Contains("msiexec", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// The file is gone for certain: its drive is there and Windows says that there is no such file. A drive that is not
    /// connected, a network place and a folder this process may not read tell nothing.
    /// </summary>
    internal static bool IsGone(string file)
    {
        if (!Path.IsPathFullyQualified(file) || file.StartsWith(@"\\", StringComparison.Ordinal)) return false;
        try
        {
            if (Path.GetPathRoot(file) is not { Length: > 0 } root || new DriveInfo(root) is not { IsReady: true, DriveType: DriveType.Fixed }) return false;
            _ = File.GetAttributes(file);
            return false;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // Windows adds ".exe" to a command that names its file without it.
            if (!Path.HasExtension(file) && File.Exists(file + ".exe")) return false;
            // A 32-bit installer that wrote System32 has its file in SysWOW64: Windows redirects such programs there.
            var system = Environment.GetFolderPath(Environment.SpecialFolder.System) + "\\";
            return !(file.StartsWith(system, StringComparison.OrdinalIgnoreCase)
                     && File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), file[system.Length..])));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Takes the program's entry out of the uninstall list, saved first with all its values, so Undo puts it back. Null
    /// for an entry of Windows Installer, a hidden component, and anything that is not exactly one key below an uninstall
    /// list.
    /// </summary>
    public static TweakDefinition? RemoveEntry(DesktopProgram p)
    {
        if (p.SystemComponent || p.NoRemove || p.ProductCode is not null || NamesWindowsInstaller(p.UninstallString) || Programs.EntryKey(p) is not var (hive, path)) return null;
        return new TweakDefinition
        {
            Id = $"program.entry.{TweakIds.Slug(p.RegistryKey)}",
            Docs = DocId,
            Subject = p.Name,
            Category = "Leftovers",
            Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
            Risk = Risk.Moderate,
            Hidden = true,
            Actions = [new RegistryKeyAction { Hive = hive, Path = path }],
            Sources = ["https://learn.microsoft.com/en-us/windows/win32/msi/uninstall-registry-key"],
        };
    }

    /// <summary>The startup entries that still run something from the program's folders: they keep the folder from being offered as a leftover.</summary>
    public static IReadOnlyList<string> StillStarting(DesktopProgram p, IEnumerable<StartupEntry> entries, PathExpander? user = null)
    {
        var folders = ProgramLeftovers.Folders(p, user: user);
        return entries.Where(e => e.ImagePath is { } image && folders.Any(f => image.StartsWith(f + "\\", StringComparison.OrdinalIgnoreCase)))
            .Select(e => e.Name).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}
