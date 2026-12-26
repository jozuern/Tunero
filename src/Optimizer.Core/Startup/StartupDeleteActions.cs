using System.Security.AccessControl;
using System.Xml.Linq;
using Optimizer.Core.Actions;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Startup;

/// <summary>What the exported XML of a scheduled task says about how it runs.</summary>
public static class ScheduledTaskXml
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    // taskschd.h TASK_LOGON_TYPE
    private const int S4U = 2, InteractiveToken = 3, Group = 4, ServiceAccount = 5;

    private static readonly HashSet<string> ServiceAccounts = new(StringComparer.OrdinalIgnoreCase)
    {
        "S-1-5-18", "S-1-5-19", "S-1-5-20", "SYSTEM", "LOCAL SERVICE", "NETWORK SERVICE", @"NT AUTHORITY\SYSTEM",
        @"NT AUTHORITY\LOCAL SERVICE", @"NT AUTHORITY\NETWORK SERVICE",
    };

    private static XElement? Root(string xml)
    {
        try
        {
            return XDocument.Parse(xml).Root is { } r && r.Name.Namespace == Ns ? r : null;
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
    }

    /// <summary>
    /// The logon type and account to register the task with again (Task Scheduler's TASK_LOGON_TYPE). Null when the
    /// task keeps a password (Password, InteractiveTokenOrPassword) or the XML cannot be read: such a task cannot be put
    /// back without the password, so it is never deleted here.
    /// </summary>
    public static (int LogonType, string? User)? Principal(string xml)
    {
        if (Root(xml) is not { } root) return null;
        var principal = root.Element(Ns + "Principals")?.Element(Ns + "Principal");
        if (principal is null) return (InteractiveToken, null);
        var logon = principal.Element(Ns + "LogonType")?.Value.Trim();
        if (logon is "Password" or "InteractiveTokenOrPassword") return null;
        if (principal.Element(Ns + "GroupId")?.Value.Trim() is { Length: > 0 } group) return (Group, group);
        var user = principal.Element(Ns + "UserId")?.Value.Trim() is { Length: > 0 } u ? u : null;
        return logon switch
        {
            "S4U" => (S4U, user),
            "ServiceAccount" => (ServiceAccount, user),
            _ when user is not null && ServiceAccounts.Contains(user) => (ServiceAccount, user),
            _ => (InteractiveToken, user),
        };
    }

    /// <summary>The permissions stored in the XML (RegistrationInfo\SecurityDescriptor) as SDDL; null when it has none.</summary>
    public static string? Security(string xml) =>
        Root(xml)?.Element(Ns + "RegistrationInfo")?.Element(Ns + "SecurityDescriptor")?.Value.Trim() is { Length: > 0 } sddl ? sddl : null;

    /// <summary>
    /// The XML with the task's permissions (<paramref name="descriptor"/>, owner and DACL as SDDL) for registering it again.
    /// The owner's full access is written out as an entry: it comes from being the task's creator, and the elevated app
    /// that registers it again would be that. Inherited entries become the task's own. Unchanged when the XML names
    /// permissions already or the descriptor cannot be read.
    /// </summary>
    public static string WithSecurity(string xml, string? descriptor)
    {
        if (descriptor is null || Root(xml) is null || Security(xml) is not null) return xml;
        RawSecurityDescriptor read;
        try
        {
            read = new RawSecurityDescriptor(descriptor);
        }
        catch (Exception ex) when (ex is ArgumentException or OverflowException)
        {
            return xml;
        }
        if (read.DiscretionaryAcl is not { } acl) return xml;
        foreach (var ace in acl) ace.AceFlags &= ~AceFlags.Inherited;
        const int full = 0x1F01FF; // FILE_ALL_ACCESS, "FA"
        if (read.Owner is { } owner && !acl.OfType<CommonAce>().Any(a => a.AceQualifier == AceQualifier.AccessAllowed && a.SecurityIdentifier == owner && a.AccessMask == full))
            acl.InsertAce(acl.Count, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, full, owner, isCallback: false, opaque: null));
        var sddl = new RawSecurityDescriptor(ControlFlags.DiscretionaryAclPresent, null, null, null, acl).GetSddlForm(AccessControlSections.Access);

        var doc = XDocument.Parse(xml, LoadOptions.PreserveWhitespace);
        if (doc.Root!.Element(Ns + "RegistrationInfo") is not { } info) doc.Root.AddFirst(info = new XElement(Ns + "RegistrationInfo"));
        info.Elements(Ns + "SecurityDescriptor").Remove();
        info.Add(new XElement(Ns + "SecurityDescriptor", sddl));
        return doc.Declaration + doc.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>The same definition, whatever permissions either XML names.</summary>
    public static bool SameTask(string? a, string? b)
    {
        return Definition(a) is { } x && Definition(b) is { } y && XNode.DeepEquals(x, y);

        static XElement? Definition(string? xml)
        {
            if (xml is null || Root(xml) is not { } root) return null;
            var info = root.Element(Ns + "RegistrationInfo");
            info?.Elements(Ns + "SecurityDescriptor").Remove();
            if (info is { HasElements: false }) info.Remove();
            return root;
        }
    }

    /// <summary>The program the task's first Exec action starts, without its arguments; null when it has none.</summary>
    public static string? Program(string xml) =>
        Root(xml)?.Element(Ns + "Actions")?.Element(Ns + "Exec")?.Element(Ns + "Command")?.Value is { Length: > 0 } command ? command : null;

    /// <summary>
    /// The first program the task runs with its arguments, for the confirmation, written as the Startup page shows it
    /// (<see cref="StartupScanner.TaskCommand"/>: quoted once, also when the task stores it quoted); null for a COM handler.
    /// </summary>
    public static string? Command(string xml)
    {
        var exec = Root(xml)?.Element(Ns + "Actions")?.Element(Ns + "Exec");
        return StartupScanner.TaskCommand(exec?.Element(Ns + "Command")?.Value, exec?.Element(Ns + "Arguments")?.Value);
    }
}

/// <summary>
/// Deletes a scheduled task of another program, as Autoruns does, after its XML and its permissions went into the backup:
/// undo registers it again under the same path and account. Tasks that keep a password are left alone (they could not come back).
/// </summary>
public sealed class ScheduledTaskDeleteAction : TweakAction
{
    /// <summary>The task's full path, "\Vendor\Updater".</summary>
    public string Path { get; init; } = "";

    public override string TargetKey => $"taskdelete:{Path}".ToLowerInvariant();
    public override TargetText TargetLabel(ActionContext c) => TargetText.Of("target.taskDelete", (Path.StartsWith('\\') ? "" : "\\") + Path);

    public override StoredValue Desired(ActionContext c) => StoredValue.Removed("taskXml");

    /// <summary>The XML as data; null (unsupported) when the task keeps a password and so could not be registered again.</summary>
    public override StoredValue? Read(ActionContext c)
    {
        if (c.Tasks.ExportXml(Path) is not { } xml) return Desired(c);
        return ScheduledTaskXml.Principal(xml) is null ? null : new StoredValue(true, "taskXml", ScheduledTaskXml.WithSecurity(xml, c.Tasks.SecurityDescriptor(Path)));
    }

    public override void Apply(ActionContext c) => c.Tasks.Delete(Path);

    public override void Restore(ActionContext c, StoredValue original)
    {
        if (original is { Existed: true, Data: { } xml }) c.Tasks.Register(Path, xml);
        else if (c.Tasks.ExportXml(Path) is not null) c.Tasks.Delete(Path);
    }

    // The preview shows what the task runs, not its XML.
    protected override string Show(ActionContext c, StoredValue value) =>
        !value.Existed ? value.Display : value.Data is { } xml ? ScheduledTaskXml.Command(xml) ?? Path : Path;
}

/// <summary>
/// Deletes a file from a Startup folder (a shortcut, or a program or script placed there), as Autoruns does: it moves into a
/// folder of the app's data that only administrators can change (<see cref="ActionContext.KeptFolder"/>), and undo moves
/// it back, whatever its size, with its times, attributes and permissions. The backup says what the file was like.
/// </summary>
public sealed class StartupFileMoveAction : TweakAction
{
    /// <summary>The stored value of a file that is kept beside the backup: what it was like (<see cref="KeptFile"/>).</summary>
    public const string FileKind = "keptFile";

    public string Path { get; init; } = "";

    /// <summary>The kept file's name: a GUID of this deletion, without the file's own name and ending, so nothing there can be started by mistake.</summary>
    public string KeptAs { get; init; } = "";

    public override string TargetKey => StartupFileDeleteAction.KeyOf(Path);

    public override TargetText TargetLabel(ActionContext c) => TargetText.Verbatim(Path);

    public override StoredValue Desired(ActionContext c) => StoredValue.Removed(FileKind);

    /// <summary>What the file is like; null (unsupported) for a path outside a Startup folder and for one that a link leads to.</summary>
    public override StoredValue? Read(ActionContext c)
    {
        if (!StartupFileDeleteAction.IsStartupFile(Path)) return null;
        if (!File.Exists(Path)) return StoredValue.Removed(FileKind);
        return KeptFiles.Look(Path) is { } file ? new StoredValue(true, FileKind, file.ToJson()) : null;
    }

    public override void Apply(ActionContext c)
    {
        Check();
        KeptFiles.Keep(Path, c.KeptFolder, KeptAs);
    }

    public override void Restore(ActionContext c, StoredValue original)
    {
        Check();
        if (KeptFile.Parse(original.Data) is not { } file)
        {
            if (original.Existed) throw new InvalidOperationException($"the backup does not say what \"{Path}\" was like");
            if (File.Exists(Path)) SafeDelete.DeleteFile(Path);
            return;
        }
        // Never moved (a program held it), or back since: the file itself is there.
        if (!KeptFiles.Has(c.KeptFolder, KeptAs) && Read(c) is { } now && now.SameAs(original)) return;
        KeptFiles.PutBack(Path, c.KeptFolder, KeptAs, file);
    }

    /// <summary>
    /// A file that has the name by now stops the undo with a reason instead of ending it: the kept file is the only one
    /// there is, and the backup must stay as long as it does.
    /// </summary>
    public override RestoreOutcome RestoreIfUnchanged(ActionContext c, StoredValue original, StoredValue? applied)
    {
        Restore(c, original);
        return RestoreOutcome.Restored;
    }

    public override void Forget(ActionContext c)
    {
        if (IsName(KeptAs)) KeptFiles.Forget(c.KeptFolder, KeptAs);
    }

    // Before every write, so a changed backup cannot make undo write or read somewhere else.
    private void Check()
    {
        if (!StartupFileDeleteAction.IsStartupFile(Path)) throw new InvalidOperationException($"\"{Path}\" is not in a Startup folder");
        if (!IsName(KeptAs)) throw new InvalidOperationException($"\"{KeptAs}\" is not the name of a kept file");
    }

    private static bool IsName(string name) => Guid.TryParseExact(name, "N", out _);
}

/// <summary>
/// The deletion of a file in a Startup folder up to version 1.x, which put the file's bytes into the backup (up to
/// <see cref="MaxBytes"/>): only its undo is still used, a new deletion is a <see cref="StartupFileMoveAction"/>. The folder
/// may belong to the signed-in user, so delete and restore go through <see cref="SafeDelete"/>, which refuses a path that
/// was redirected by a link.
/// </summary>
public sealed class StartupFileDeleteAction : TweakAction
{
    /// <summary>A larger file was not copied into the backup.</summary>
    public const long MaxBytes = 4 * 1024 * 1024;

    public string Path { get; init; } = "";

    public override string TargetKey => KeyOf(Path);

    /// <summary>A file in a user's Startup folder is that account's (its backup too); one in the machine's folder is the PC's.</summary>
    internal static string KeyOf(string path) => (IsMachineStartupFile(path) ? $"startupfile:{path}" : $"startupfile:user:{path}").ToLowerInvariant();

    private static bool IsMachineStartupFile(string path) =>
        System.IO.Path.GetDirectoryName(path) is { } folder && Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup) is { Length: > 0 } common
        && string.Equals(System.IO.Path.TrimEndingDirectorySeparator(folder), System.IO.Path.TrimEndingDirectorySeparator(common), StringComparison.OrdinalIgnoreCase);
    public override TargetText TargetLabel(ActionContext c) => TargetText.Verbatim(Path);

    public override StoredValue Desired(ActionContext c) => StoredValue.Missing;

    /// <summary>Base64 of the file; null (unsupported) for a path outside a Startup folder or a file too large to back up.</summary>
    public override StoredValue? Read(ActionContext c)
    {
        if (!IsStartupFile(Path)) return null;
        if (!File.Exists(Path)) return StoredValue.Missing;
        // Read only a real file at this very path, through the handle that was checked: through a link the elevated app
        // would copy some other file into the backup, and undo would then write it into the user's folder.
        return SafeDelete.ReadFile(Path, MaxBytes) is { } bytes ? new StoredValue(true, "file", Convert.ToBase64String(bytes)) : null;
    }

    public override void Apply(ActionContext c)
    {
        if (!IsStartupFile(Path)) throw new InvalidOperationException($"\"{Path}\" is not in a Startup folder");
        SafeDelete.DeleteFile(Path);
    }

    public override void Restore(ActionContext c, StoredValue original)
    {
        if (!IsStartupFile(Path)) throw new InvalidOperationException($"\"{Path}\" is not in a Startup folder");
        if (original is not { Existed: true, Data: { } data })
        {
            if (File.Exists(Path)) SafeDelete.DeleteFile(Path);
            return;
        }
        using var stream = SafeDelete.CreateNew(Path);
        stream.Write(Convert.FromBase64String(data));
    }

    // The preview names the file, not its bytes.
    protected override string Show(ActionContext c, StoredValue value) => value.Existed ? System.IO.Path.GetFileName(Path) : value.Display;

    /// <summary>
    /// A file directly in a Startup folder: the machine's (ProgramData) or a user's (AppData\Roaming). Checked again before
    /// every write, so a changed backup cannot make undo write somewhere else.
    /// </summary>
    public static bool IsStartupFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !System.IO.Path.IsPathFullyQualified(path) || path.Contains("..", StringComparison.Ordinal)) return false;
        var folder = System.IO.Path.GetDirectoryName(path);
        return folder is not null && System.IO.Path.GetFileName(path) is { Length: > 0 } name && !name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)
               && folder.EndsWith(@"\Microsoft\Windows\Start Menu\Programs\Startup", StringComparison.OrdinalIgnoreCase);
    }
}
