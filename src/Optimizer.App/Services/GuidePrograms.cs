using System.IO;
using Microsoft.Win32;
using Optimizer.Core.Findings;

namespace Optimizer.App.Services;

/// <summary>What starts a program of the next steps: the file, and arguments where it is opened through Explorer.</summary>
public sealed record ProgramStart(string File, string? Arguments = null);

/// <summary>
/// The makers' programs a result can lead to, when they are installed. Read only, from the folders and the machine-wide
/// entries their setups write; started as the signed-in user, never elevated, so a folder that a user may write to
/// (Steam's) gives nothing any rights it did not have.
/// </summary>
public static class GuidePrograms
{
    /// <summary>The package of the NVIDIA Control Panel, which the driver installs from the Store.</summary>
    private const string ControlPanelPackage = "NVIDIACorp.NVIDIAControlPanel";
    private const string ControlPanelApp = @"shell:AppsFolder\NVIDIACorp.NVIDIAControlPanel_56jybvy8sckqj!NVIDIACorp.NVIDIAControlPanel";
    private const string StorePackages = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Appx\AppxAllUserStore\Applications";

    public static ProgramStart? Find(GuideProgram program) =>
        Find(program, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), File.Exists, Value, StoreAppInstalled);

    /// <param name="programFiles">The Program Files folder.</param>
    /// <param name="exists">Whether a file is there.</param>
    /// <param name="value">A machine-wide registry value (key, name); null when it is not there.</param>
    /// <param name="storeApp">Whether a Store package with this name is installed.</param>
    internal static ProgramStart? Find(GuideProgram program, string programFiles, Func<string, bool> exists, Func<string, string, string?> value, Func<string, bool> storeApp)
    {
        ProgramStart? At(params string[] path) => Path.Combine(path) is var file && exists(file) ? new(file) : null;
        return program switch
        {
            // The NVIDIA App has the settings the pages name first; older drivers have only the Control Panel.
            GuideProgram.Nvidia => At(programFiles, "NVIDIA Corporation", "NVIDIA App", "CEF", "NVIDIA App.exe")
                ?? At(programFiles, "NVIDIA Corporation", "Control Panel Client", "nvcplui.exe")
                ?? (storeApp(ControlPanelPackage) ? new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), ControlPanelApp) : null),
            GuideProgram.AmdSoftware => At(programFiles, "AMD", "CNext", "CNext", "RadeonSoftware.exe"),
            GuideProgram.Steam => value(@"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath") is { Length: > 0 } folder && Path.IsPathFullyQualified(folder) ? At(folder, "steam.exe") : null,
            _ => null,
        };
    }

    private static string? Value(string key, string name)
    {
        using var k = Registry.LocalMachine.OpenSubKey(key);
        return k?.GetValue(name) as string;
    }

    private static bool StoreAppInstalled(string package)
    {
        using var k = Registry.LocalMachine.OpenSubKey(StorePackages);
        return k?.GetSubKeyNames().Any(n => n.StartsWith(package + "_", StringComparison.OrdinalIgnoreCase)) == true;
    }
}
