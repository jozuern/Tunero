using System.Globalization;
using Optimizer.Core.Actions;
using Optimizer.Core.Platform;
using Optimizer.Core.Startup;

namespace Optimizer.Core.Apps;

/// <summary>Where a program's icon is: a file (exe, dll or ico) and which of its icons (negative: a resource id).</summary>
public sealed record IconFile(string Path, int Index = 0)
{
    /// <summary>The icon of a program's own file; null without one.</summary>
    public static IconFile? Of(string? program) => string.IsNullOrWhiteSpace(program) ? null : new IconFile(program);

    /// <summary>
    /// The icon of an entry of the uninstall list: the one it names, for a Windows Installer product without one the icon
    /// Windows keeps for the product, and for an app of the Squirrel installer (Discord), which names none, the app.ico that
    /// installer keeps beside its Update.exe. Any other uninstaller has an icon of its own that would say nothing about the program.
    /// </summary>
    /// <param name="user">Expands the entries of the signed-in user's own list; null leaves their folder variables as they are.</param>
    public static IconFile? Of(DesktopProgram p, IRegistryRoots registry, PathExpander? user = null)
    {
        var paths = p.PerUser ? user ?? PathExpander.UnknownUser : PathExpander.Machine;
        if (Parse(p.DisplayIcon, paths) is { } named) return named;
        if (p.ProductCode is { } code && ProgramLeftovers.PackedGuid(code) is { } packed)
            return Parse(RegistryValue.Read(registry, Hive.Machine, $@"SOFTWARE\Classes\Installer\Products\{packed}", "ProductIcon").Data, PathExpander.Machine);
        return p.UninstallString is { } uninstall && uninstall.Contains("--uninstall", StringComparison.OrdinalIgnoreCase)
            && CommandLine.ImagePath(paths.Expand(uninstall), s => s) is { } file && System.IO.Path.GetFileName(file).Equals("Update.exe", StringComparison.OrdinalIgnoreCase)
            && System.IO.Path.GetDirectoryName(file) is { Length: > 0 } folder ? Parse(System.IO.Path.Combine(folder, "app.ico"), paths) : null;
    }

    /// <summary>
    /// A DisplayIcon value of an uninstall entry: a file, with or without quotes, and often the icon's number after a comma
    /// ("C:\App\app.exe",0). Null when it is no full path.
    /// </summary>
    public static IconFile? Parse(string? value, PathExpander paths)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var file = paths.Expand(value.Trim());
        var index = 0;
        var comma = file.LastIndexOf(',');
        if (comma > 0 && int.TryParse(file.AsSpan(comma + 1).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number))
            (file, index) = (file[..comma], number);
        file = file.Trim().Trim('"').Trim();
        return System.IO.Path.IsPathFullyQualified(file) ? new IconFile(file, index) : null;
    }

    /// <summary>
    /// May be opened just to show an icon: a file on a drive of this PC that is really there. Not a network place (it can be
    /// slow, and asking sends the account's name there), and not a file that is only online, which reading would download.
    /// </summary>
    public bool MayRead()
    {
        const FileAttributes recallOnOpen = (FileAttributes)0x40000, recallOnRead = (FileAttributes)0x400000;
        if (Path.StartsWith(@"\\", StringComparison.Ordinal) || Path.StartsWith("//", StringComparison.Ordinal) || !System.IO.Path.IsPathFullyQualified(Path)) return false;
        try
        {
            return System.IO.Path.GetPathRoot(Path) is { Length: > 0 } root && new DriveInfo(root).DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Ram
                && (File.GetAttributes(Path) & (FileAttributes.Directory | FileAttributes.Offline | recallOnOpen | recallOnRead)) == 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }
}
