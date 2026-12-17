using System.Xml.Linq;

namespace Optimizer.Core.Media;

/// <summary>What the answer file should do. Architecture is "amd64" or "arm64"; InputLocale is like "0407:00000407".</summary>
public sealed record AnswerChoices(
    string Architecture,
    string UiLanguage,
    string InputLocale,
    string SystemLocale,
    string UserLocale,
    string? AccountName,
    bool SkipSetup,
    bool AllowUnsupported,
    bool FirstSignInTunero);

/// <summary>
/// Builds autounattend.xml for the changed install media. Never touches disks (no DiskConfiguration), so Setup always
/// asks where to install. Elements and values are from Microsoft's unattend reference
/// (learn.microsoft.com/windows-hardware/customize/desktop/unattend/):
/// microsoft-windows-shell-setup-oobe-protectyourpc (3 turns Express settings off),
/// microsoft-windows-shell-setup-firstlogoncommands (commands run elevated for an administrator, all start together),
/// microsoft-windows-shell-setup-autologon-logoncount (known issue: Windows adds 1 to LogonCount, so one automatic
/// logon needs LogonCount 1 plus the AutoLogonCount reg command),
/// microsoft-windows-setup-runsynchronous-runsynchronouscommand (windowsPE pass, Order and Path),
/// microsoft-windows-international-core-winpe and microsoft-windows-international-core (languages and locales),
/// microsoft-windows-securestartup-filterdriver-preventdeviceencryption (specialize pass; Microsoft's page for the component
/// calls its settings OEM manufacturing only and names Windows 8, so it is written only for Keep device encryption off,
/// which the page hides until a VM test shows that it works).
/// </summary>
public static class AnswerFile
{
    /// <summary>First sign-in command that starts the installed Tunero copy.</summary>
    public const string TuneroCommand = "\"%WINDIR%\\Setup\\Tunero\\Tunero.exe\" --first-sign-in";

    private static readonly XNamespace Ns = "urn:schemas-microsoft-com:unattend";
    private static readonly XNamespace Wcm = "http://schemas.microsoft.com/WMIConfig/2002/State";

    private static readonly string[] LabConfigValues = ["BypassTPMCheck", "BypassSecureBootCheck", "BypassCPUCheck", "BypassRAMCheck"];

    /// <summary>
    /// Whether the media needs an answer file: for skipped setup questions, unsupported PCs, the Tunero copy or
    /// <paramref name="preventDeviceEncryption"/>.
    /// </summary>
    public static bool Needed(AnswerChoices c, bool preventDeviceEncryption) =>
        c.SkipSetup || c.AllowUnsupported || c.FirstSignInTunero || preventDeviceEncryption;

    /// <summary>
    /// The answer file as text. The declaration says utf-8, so write the string to disk as UTF-8. With
    /// <paramref name="preventDeviceEncryption"/> it also sets PreventDeviceEncryption in the specialize pass; when that is
    /// all it has to do, it holds only that (no windowsPE settings, so Setup asks for its language as without a file).
    /// </summary>
    public static string Build(AnswerChoices c, bool preventDeviceEncryption = false)
    {
        ArgumentNullException.ThrowIfNull(c);
        // Any other value (like "x64") makes Setup ignore every component without a message.
        if (c.Architecture is not ("amd64" or "arm64"))
            throw new ArgumentException("Architecture must be amd64 or arm64.", nameof(c));
        if (c.SkipSetup)
        {
            var problem = c.AccountName is null ? "Media_NameEmpty" : AccountName.Problem(c.AccountName);
            if (problem is not null)
                throw new ArgumentException("Invalid account name: " + problem, nameof(c));
        }

        var root = new XElement(Ns + "unattend", new XAttribute(XNamespace.Xmlns + "wcm", Wcm.NamespaceName));

        if (c.SkipSetup || c.AllowUnsupported || c.FirstSignInTunero || !preventDeviceEncryption) root.Add(WindowsPe(c));
        if (preventDeviceEncryption)
        {
            root.Add(new XElement(Ns + "settings", new XAttribute("pass", "specialize"),
                Component(c, "Microsoft-Windows-SecureStartup-FilterDriver", new XElement(Ns + "PreventDeviceEncryption", "true"))));
        }
        AddOobe(root, c);
        return Text(root);
    }

    /// <summary>The windowsPE pass: Setup's language and locales, and the hardware checks it skips for unsupported PCs.</summary>
    private static XElement WindowsPe(AnswerChoices c)
    {
        var winPe = new XElement(Ns + "settings", new XAttribute("pass", "windowsPE"));
        winPe.Add(Component(c, "Microsoft-Windows-International-Core-WinPE",
            new XElement(Ns + "SetupUILanguage", new XElement(Ns + "UILanguage", c.UiLanguage)),
            new XElement(Ns + "InputLocale", c.InputLocale),
            new XElement(Ns + "SystemLocale", c.SystemLocale),
            new XElement(Ns + "UILanguage", c.UiLanguage),
            new XElement(Ns + "UserLocale", c.UserLocale)));
        if (c.AllowUnsupported)
        {
            var commands = new XElement(Ns + "RunSynchronous");
            for (var i = 0; i < LabConfigValues.Length; i++)
            {
                commands.Add(new XElement(Ns + "RunSynchronousCommand", new XAttribute(Wcm + "action", "add"),
                    new XElement(Ns + "Order", i + 1),
                    new XElement(Ns + "Path", $"reg add HKLM\\SYSTEM\\Setup\\LabConfig /v {LabConfigValues[i]} /t REG_DWORD /d 1 /f")));
            }
            winPe.Add(Component(c, "Microsoft-Windows-Setup", commands));
        }
        return winPe;
    }

    /// <summary>The oobeSystem pass: the account and setup questions and the first sign-in commands.</summary>
    private static void AddOobe(XElement root, AnswerChoices c)
    {
        if (c.SkipSetup || c.FirstSignInTunero)
        {
            var oobe = new XElement(Ns + "settings", new XAttribute("pass", "oobeSystem"));
            if (c.SkipSetup)
            {
                // Without this component OOBE stops at the region page.
                oobe.Add(Component(c, "Microsoft-Windows-International-Core",
                    new XElement(Ns + "InputLocale", c.InputLocale),
                    new XElement(Ns + "SystemLocale", c.SystemLocale),
                    new XElement(Ns + "UILanguage", c.UiLanguage),
                    new XElement(Ns + "UserLocale", c.UserLocale)));
            }

            var shell = Component(c, "Microsoft-Windows-Shell-Setup");
            // FirstLogonCommands start at the same time: nothing may rely on one command finishing before the next.
            var logon = new XElement(Ns + "FirstLogonCommands");
            var order = 0;
            if (c.SkipSetup)
            {
                var name = c.AccountName!;
                shell.Add(
                    new XElement(Ns + "OOBE",
                        new XElement(Ns + "HideEULAPage", "true"),
                        new XElement(Ns + "HideOnlineAccountScreens", "true"),
                        new XElement(Ns + "HideWirelessSetupInOOBE", "true"),
                        new XElement(Ns + "ProtectYourPC", 3)),
                    new XElement(Ns + "UserAccounts",
                        new XElement(Ns + "LocalAccounts",
                            new XElement(Ns + "LocalAccount", new XAttribute(Wcm + "action", "add"),
                                new XElement(Ns + "Name", name),
                                new XElement(Ns + "Group", "Administrators"),
                                EmptyPassword()))),
                    new XElement(Ns + "AutoLogon",
                        EmptyPassword(),
                        new XElement(Ns + "Enabled", "true"),
                        new XElement(Ns + "LogonCount", 1),
                        new XElement(Ns + "Username", name)));
                logon.Add(Synchronous(++order, "Stop automatic sign-in after the first one",
                    "reg add \"HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Winlogon\" /v AutoLogonCount /t REG_DWORD /d 0 /f"));
                logon.Add(Synchronous(++order, "Ask for a new password at the next sign-in",
                    $"net user \"{name}\" /logonpasswordchg:yes"));
            }
            if (c.FirstSignInTunero)
                logon.Add(Synchronous(++order, "Start Tunero", TuneroCommand));
            shell.Add(logon);
            oobe.Add(shell);
            root.Add(oobe);
        }
    }

    private static string Text(XElement root)
    {
        var doc = new XDocument(new XDeclaration("1.0", "utf-8", null), root);
        using var writer = new Utf8StringWriter();
        doc.Save(writer);
        return writer.ToString();
    }

    private static XElement Component(AnswerChoices c, string name, params object[] content) =>
        new(Ns + "component",
            new XAttribute("name", name),
            new XAttribute("processorArchitecture", c.Architecture),
            new XAttribute("publicKeyToken", "31bf3856ad364e35"),
            new XAttribute("language", "neutral"),
            new XAttribute("versionScope", "nonSxS"),
            content);

    private static XElement EmptyPassword() =>
        new(Ns + "Password", new XElement(Ns + "Value", ""), new XElement(Ns + "PlainText", "true"));

    private static XElement Synchronous(int order, string description, string commandLine) =>
        new(Ns + "SynchronousCommand", new XAttribute(Wcm + "action", "add"),
            new XElement(Ns + "Order", order),
            new XElement(Ns + "CommandLine", commandLine),
            new XElement(Ns + "Description", description));

    /// <summary>A StringWriter that reports UTF-8, so the XML declaration says utf-8.</summary>
    private sealed class Utf8StringWriter : StringWriter
    {
        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;
    }
}

/// <summary>Rules for the local account the answer file creates.</summary>
public static class AccountName
{
    private const string InvalidChars = "\"/\\[]:;|=,+*?<>@%&^";
    // Local user names share one namespace with local groups and built-in accounts. English: every local group and
    // account of Windows 11 Pro 26H2 in PCO-Test (Get-LocalGroup, Get-LocalUser, 2026-10-20, Hyper-V, IIS and OpenSSH
    // on), the Builtin groups (S-1-5-32-*) and IUSR of Microsoft's well-known SIDs (learn.microsoft.com/windows-server/
    // identity/ad-ds/manage/understand-security-identifiers; it calls Replicator "Replicators"). Names over 20 characters
    // are refused for their length anyway. German: the main groups. Other languages are not covered: the install image's
    // SAM hive is still empty (8 KB, no keys, in the 26H2 install.wim), Setup creates the groups later.
    // NONE is restricted (Microsoft: LocalAccount Name). defaultuser0 and defaultuser100000 are OOBE's own accounts.
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "NONE", "Administrator", "Guest", "DefaultAccount", "WDAGUtilityAccount", "SYSTEM", "IUSR",
        "Access Control Assistance Operators", "Account Operators", "Administrators", "Backup Operators",
        "Certificate Service DCOM Access", "Cryptographic Operators", "Device Owners", "Distributed COM Users",
        "Event Log Readers", "Guests", "Hyper-V Administrators", "IIS_IUSRS", "Incoming Forest Trust Builders",
        "Network Configuration Operators", "OpenSSH Users", "Performance Log Users", "Performance Monitor Users",
        "Power Users", "Pre-Windows 2000 Compatible Access", "Print Operators", "RDS Endpoint Servers",
        "RDS Management Servers", "RDS Remote Access Servers", "Remote Desktop Users", "Remote Management Users",
        "Replicator", "Replicators", "Server Operators", "System Managed Accounts Group", "Terminal Server License Servers",
        "User Mode Hardware Operators", "Users", "Windows Authorization Access Group",
        "defaultuser0", "defaultuser100000",
        "Gast", "Administratoren", "Benutzer", "Gäste", "Hauptbenutzer", "Remotedesktopbenutzer", "Sicherungs-Operatoren",
    };

    /// <summary>The Strings key naming the problem, or null when the name is fine.</summary>
    public static string? Problem(string name)
    {
        if (string.IsNullOrEmpty(name)) return "Media_NameEmpty";
        if (name.Length > 20) return "Media_NameTooLong";
        // Setup keeps its own copy of the answer file (Windows\Panther\unattend.xml) with letters outside ASCII turned
        // into "?", so creating the account fails (VM test with an umlaut: 0x8007089a).
        if (name.Any(ch => ch > '~')) return "Media_NameNotAscii";
        foreach (var ch in name)
            if (InvalidChars.Contains(ch) || char.IsControl(ch)) return "Media_NameInvalid";
        if (name.All(ch => ch is '.' or ' ') || name.EndsWith('.')) return "Media_NameInvalid";
        if (Reserved.Contains(name)) return "Media_NameReserved";
        return null;
    }
}
