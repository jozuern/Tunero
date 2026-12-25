using Optimizer.Core.Platform;

namespace Optimizer.App.Services;

/// <summary>
/// What a PC is told that Tunero does not start on: which Windows runs there, which one it needs, and where to look, with a
/// button that opens that place. The way on from Windows 10 is Microsoft's own check of the PC; from an older Windows 11 it
/// is Windows Update.
/// </summary>
/// <param name="Text">The whole message, in paragraphs.</param>
/// <param name="Button">Opens <paramref name="Target"/>; null when there is no next step to offer.</param>
/// <param name="Target">The page of Microsoft or of Windows Settings.</param>
internal sealed record OsGateNotice(string Text, string? Button, string? Target)
{
    // Free, checked on 2026-12-25, as is the upgrade (support.microsoft.com, "Windows 10 support has ended on October 14, 2025").
    private const string HealthCheck = "https://support.microsoft.com/{0}/windows/how-to-use-the-pc-health-check-app-9c8abd9b-03ba-4e67-81ef-36f37caa7844";

    private const string WindowsUpdate = "ms-settings:windowsupdate";

    public static bool Blocks(OsGateResult gate) => gate is OsGateResult.BlockedTooOld or OsGateResult.BlockedArchitecture;

    public static OsGateNotice For(OsGateResult gate, BuildInfo os)
    {
        var l = Loc.Instance;
        if (gate == OsGateResult.BlockedArchitecture) return new(l["Gate_Arch"], null, null);
        var (step, button, target) = os.IsServer ? (null, null, null)
            : os.Build >= BuildInfo.Windows11 ? (l["Gate_StepUpdate"], l["Gate_OpenUpdate"], WindowsUpdate)
            : (l["Gate_StepCheck"], l["Gate_OpenCheck"], string.Format(HealthCheck, l.Language == "de" ? "de-de" : "en-us"));
        string?[] parts = [l.Format("Gate_TooOld", os.Name), step, l["Gate_Nothing"]];
        return new(string.Join("\n\n", parts.Where(p => p is not null)), button, target);
    }
}
