using System.Collections.ObjectModel;
using System.IO;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Actions;
using Optimizer.Core.Apps;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

public sealed partial class StartupRow : SwitchRow
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => DisplayName;

    private readonly AppServices _services;
    private readonly ChangeRunner _runner;
    private readonly Action<bool>? _switched;

    /// <param name="switched">Called with the new state once a switch was written (a page that rebuilds its rows from its own list keeps that list current).</param>
    /// <param name="expertMode">Expert mode is on: a switch that makes an Expert change is shown (<see cref="SetExpertMode"/> follows it).</param>
    public StartupRow(StartupEntry entry, string lang, AppServices services, ChangeRunner runner, Action<bool>? switched = null, bool expertMode = false) : base(entry.Enabled ?? true)
    {
        _services = services;
        _runner = runner;
        _switched = switched;
        _expertMode = expertMode;
        Entry = entry;
        Tab = StartupViewModel.TabOf(entry);
        Icon = IconFile.Of(entry.ImagePath);
        IsOwnTask = entry.Kind == StartupKind.LogonTask && ReapplyTask.IsOwnTask(entry.Target ?? "");
        _displayName = IsOwnTask ? Loc.Instance["Startup_OwnTaskName"] : HasTitle(entry.Kind) ? TaskTitle(entry.Name) : entry.Name;
        // A task on Apps at sign-in names its trigger: next to the tab of the other tasks it would look misfiled.
        KindText = Tab == StartupTab.SignIn && entry.Kind == StartupKind.LogonTask ? SignInTaskText(entry)
            : Labels.Current.Get(lang, $"startupKind.{entry.Kind}");
        SimpleKindText = SimpleKind();
        // A service has start types instead of a switch, on the table of the services.
        var change = entry.Enabled is null || entry.Kind == StartupKind.Service ? null : StartupTweaks.Set(entry, !(entry.Enabled ?? true));
        _switchable = change is not null;
        NeedsExpertMode = change?.EffectiveRisk == Risk.Expert;
        _protection = entry.Kind == StartupKind.LogonTask ? CatalogData.Current.ProtectedTasks.Find(entry.Target)?.Text(lang) : null;
        UpdateCanToggle();
    }

    private readonly bool _switchable;

    /// <summary>Why one of Windows' own tasks stays as it is.</summary>
    private readonly string? _protection;

    /// <summary>The switch makes an Expert change (removing a program redirect, one of Windows' own tasks): hidden while Expert mode is off, with a note why.</summary>
    public bool NeedsExpertMode { get; }

    private bool _expertMode;

    /// <summary>Expert mode was turned on or off: an Expert switch shows or hides at once.</summary>
    public void SetExpertMode(bool on)
    {
        if (_expertMode == on) return;
        _expertMode = on;
        UpdateCanToggle();
    }

    /// <summary>
    /// Tunero's own task (Apply my changes again): named in words instead of its task path with the account's SID, and
    /// turned on and off in Settings, which the row links to (<see cref="ReapplyTask.IsOwnTask"/>).
    /// </summary>
    public bool IsOwnTask { get; }

    /// <summary>
    /// The name on the card: a task's path without the account's SID and install id, an app's own name once its file is
    /// read (<see cref="SetSignature"/>). <see cref="Name"/> stays the entry's real name for the search, the export and
    /// the snapshot, and Technical details show it in the location line (<see cref="LocationShown"/>).
    /// </summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(LocationShown))] private string _displayName;

    /// <summary>
    /// A task path's last words that only tell installs apart: the signed-in account's SID and a 16 digit install id
    /// (Mozilla\Firefox Background Update S-1-5-21-...-1000 308046B0AF4A39CB) or a GUID after a dash or underscore
    /// (NvDriverUpdateCheckDaily_{B2FE1952-...}), before the number of a second action. Only at the end, so a task that
    /// merely has a SID inside its name keeps it. A Run value can have the install id too (Mozilla-Firefox-308046B0AF4A39CB).
    /// </summary>
    [GeneratedRegex(@"^(?<name>.+?)(?:\s+S-1-5-21(?:-\d+){4})?(?:[\s_-]+[0-9A-Fa-f]{16})?(?:(?<!\\)[-_]\{[0-9A-Fa-f]{8}(?:-[0-9A-Fa-f]{4}){3}-[0-9A-Fa-f]{12}\})?(?<action>\s\(\d+\))?$",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex TaskSuffix();

    /// <summary>A folder of a task's path that is only the account's SID (SoftLanding\S-1-5-21-...-1000\Task), with something after it.</summary>
    [GeneratedRegex(@"(?<=^|\\)S-1-5-21(?:-\d+){4}\\(?=.)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex AccountFolder();

    /// <summary>The kinds whose names can end with an id that only tells installs apart.</summary>
    internal static bool HasTitle(StartupKind kind) => kind is StartupKind.LogonTask or StartupKind.RunKey or StartupKind.StartupFolder;

    /// <summary>A task's or sign-in entry's title on the card: its path or name without the account's SID and the install id or GUID at the end.</summary>
    internal static string TaskTitle(string name)
    {
        try
        {
            return AccountFolder().Replace(TaskSuffix().Match(name) is { Success: true } m ? m.Groups["name"].Value + m.Groups["action"].Value : name, "");
        }
        catch (RegexMatchTimeoutException)
        {
            return name;
        }
    }

    /// <summary>The entries of a list whose titles would be the same without what <see cref="TaskTitle"/> leaves out: they keep their whole names.</summary>
    internal static HashSet<string> SameTitles(IEnumerable<string> names) =>
        names.Distinct(StringComparer.OrdinalIgnoreCase).GroupBy(TaskTitle, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).SelectMany(g => g)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Another task has the same title: the card shows the whole name.</summary>
    internal void ShowFullName()
    {
        if (!IsOwnTask) DisplayName = Name;
    }

    /// <summary>On the table of the tasks, where the folder has a column of its own.</summary>
    internal void ShowTaskName(string name)
    {
        if (!IsOwnTask) DisplayName = name;
    }

    /// <summary>Registered for 32-bit programs (WOW6432Node).</summary>
    internal bool IsFor32Bit => Location.Contains(@"\WOW6432Node\", StringComparison.OrdinalIgnoreCase);

    /// <summary>The same entry is listed for 64-bit and for 32-bit programs: the name says which one this is.</summary>
    internal void ShowBitness() => DisplayName = Loc.Instance.Format(IsFor32Bit ? "Startup_Name32" : "Startup_Name64", Name);

    /// <summary>
    /// The program's own name from its file (the description Task Manager shows) in place of a registry value's or a
    /// shortcut's name, but only where it is that name written another way: with spaces ("SimplySignDesktop" becomes
    /// "SimplySign Desktop") or without an app id in front ("electron.app.Twinkle Tray" becomes "Twinkle Tray"). A file
    /// cannot give itself another program's name this way, a launcher shared by many apps (Update.exe of Discord) does
    /// not rename the entry, and a description that is only part of the name ("Download" for "Logitech Download
    /// Assistant") does not shorten it. Null to keep the name.
    /// </summary>
    internal static string? FriendlierName(string name, string? description)
    {
        var shown = description?.Trim();
        if (shown is not { Length: > 1 } || shown == name) return null;
        var plainShown = Plain(shown);
        // After any dot, not only the last one: the app's own name can hold one ("electron.app.Tracker.gg").
        return plainShown.Length > 1 && (plainShown == Plain(name) || Enumerable.Range(0, name.Length).Any(i => name[i] == '.' && plainShown == Plain(name[(i + 1)..]))) ? shown : null;

        static string Plain(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    }

    /// <summary>The file's description for <see cref="FriendlierName"/>, for a Run key value or a Startup folder entry only (read in the background).</summary>
    internal static string? FileDescription(StartupEntry e) =>
        e.Kind is StartupKind.RunKey or StartupKind.StartupFolder ? StartupScanner.FileDescription(e.ImagePath) : null;

    private static string SignInTaskText(StartupEntry e) => Loc.Instance[e.AtBootOnly ? "Startup_PlainTaskAtBoot" : "Startup_PlainTask"];

    /// <summary>
    /// An Expert switch shows only in Expert mode. Without a switch the row still says whether the entry runs, in the
    /// switch's words, and below why there is no switch.
    /// </summary>
    private void UpdateCanToggle()
    {
        CanToggle = _switchable && (!NeedsExpertMode || _expertMode);
        var service = Entry.Kind == StartupKind.Service;
        ReadOnlyState = CanToggle || service || Entry.Enabled is null ? null : Loc.Instance[IsOn ? "Startup_Enabled" : "Startup_Disabled"];
        ReadOnlyTip = _protection ?? Loc.Instance[_switchable ? "Startup_NeedsExpertTip" : "Startup_ReadOnlyTip"];
    }

    /// <summary>On or Off where a row has no switch but a state; null otherwise.</summary>
    [ObservableProperty] private string? _readOnlyState;

    public StartupEntry Entry { get; }
    public string Name => Entry.Name;

    /// <summary>A registry value Autoruns-style Delete can remove, with a backup (<see cref="StartupTweaks.Delete"/>).</summary>
    public bool CanDelete => StartupTweaks.Delete(Entry) is not null;

    /// <summary>The tab the entry is listed on; fixed by its kind (and for a task, its trigger).</summary>
    public StartupTab Tab { get; }

    public string KindText { get; }

    /// <summary>
    /// The kind in plain words for the simple view: where an app at sign-in is registered, the location's name on the
    /// Advanced tab, and nothing on the tabs that hold one kind only (services, drivers, other tasks). Nothing for the Run
    /// key either: "Registry" told a newcomer nothing, and the technical view names the key.
    /// </summary>
    public string SimpleKindText { get; }

    private string SimpleKind() => Tab switch
    {
        StartupTab.SignIn => Entry.Kind switch
        {
            StartupKind.RunKey => "",
            StartupKind.StartupFolder => Loc.Instance["Startup_PlainFolder"],
            StartupKind.LogonTask => SignInTaskText(Entry),
            StartupKind.PolicyRun => Loc.Instance["Startup_PlainPolicy"],
            StartupKind.RunOnce => Loc.Instance["Startup_PlainRunOnce"],
            _ => "",
        },
        StartupTab.Advanced => KindText,
        _ => "",
    };
    public string Location => Entry.Location;

    /// <summary>
    /// Where the entry is registered, with Technical details: null where it only repeats the title (a task's path is its
    /// name), so the row has no line that says nothing new. Where the title is not the entry's own name, the line names
    /// it: the Run key with its value, the Startup folder's file, a task's whole path.
    /// </summary>
    public string? LocationShown =>
        string.Equals(Location.TrimStart('\\'), DisplayName, StringComparison.OrdinalIgnoreCase) ? null
        : DisplayName == Name ? Location
        : Entry.Kind switch
        {
            StartupKind.RunKey => $@"{Location}\{Name}",
            StartupKind.StartupFolder when Entry.Target?.Split('|') is [_, var file] => Path.Combine(Location, file),
            _ => Location,
        };

    public string? Command => Entry.Command;

    /// <summary>
    /// Why there is no switch: an Expert one says Expert mode brings it, a protected task why it stays, every other row that
    /// Tunero does not switch it at all.
    /// </summary>
    [ObservableProperty] private string _readOnlyTip = "";

    /// <summary>One of Windows' own tasks that never gets a switch.</summary>
    internal bool IsProtected => _protection is not null;

    /// <summary>
    /// <see cref="StartupEntry.RunsScriptHost"/> parses the command line and checks its paths: read once per row, in the
    /// background with the signature (<see cref="SetSignature"/>), and only here if something asks before that.
    /// </summary>
    private bool? _runsScriptHost;

    private bool RunsScriptHost => _runsScriptHost ??= Entry.RunsScriptHost;

    /// <summary>Signed by Microsoft does not mean harmless here: the command line decides what the script host runs.</summary>
    public string? ScriptHostNote => RunsScriptHost ? Loc.Instance["Startup_ScriptHost"] : null;

    /// <summary>
    /// Hidden unless "Show Windows entries" is on: signed by Microsoft, or one of Windows' own entries whose file is not
    /// on this PC (<see cref="IsWindowsWithoutFile"/>), and nothing else needs a look.
    /// </summary>
    public bool IsPlainMicrosoft =>
        (Entry.Kind == StartupKind.LogonTask ? IsWindowsTaskFile(IsMicrosoft, _signatureStatus, Entry.Target) : IsMicrosoft || IsWindowsWithoutFile)
        && !Entry.Suspicious && !RunsScriptHost;

    /// <summary>
    /// A task's file is Windows' own: signed by Microsoft, or the file of a task below \Microsoft\Windows\ that this PC
    /// does not have (ReconcileLanguageResources). Services &amp; tasks hides tasks by this rule too
    /// (<see cref="ServicesViewModel.CheckTask"/>), so both pages hide the same ones.
    /// </summary>
    internal static bool IsWindowsTaskFile(bool isMicrosoft, SignatureStatus? status, string? taskPath) =>
        isMicrosoft || (status == SignatureStatus.NotFound && StartupScanner.IsWindowsTask(taskPath));

    /// <summary>
    /// A place only Windows and administrators write to, naming a file this PC does not have: a Known DLL of another
    /// architecture (_wowarmhw) or an Active Setup component of the machine whose stub is no path at all ("U",
    /// "/UserInstall"), or Windows' own shell service object WebCheck without its COM server (tasks:
    /// <see cref="IsWindowsTaskFile"/>). Nothing of another program runs from it; a missing file of another program (a
    /// path in Program Files) still shows.
    /// </summary>
    private bool IsWindowsWithoutFile => _signatureStatus == SignatureStatus.NotFound && Entry.Kind switch
    {
        StartupKind.KnownDll => true,
        StartupKind.ActiveSetup => Entry.Hive == Hive.Machine && Entry.Command is { } stub && stub.IndexOfAny(['\\', '.', ':']) < 0,
        StartupKind.ExplorerAddOn => StartupScanner.IsWindowsShellServiceObjectWithoutServer(Entry),
        _ => false,
    };

    private SignatureStatus? _signatureStatus;

    /// <summary>The signature in words for every result, also Not signed and Invalid (the export has no tags column).</summary>
    public string ExportSignatureText { get; private set; } = "";

    /// <summary>The publisher as the certificate names it, for the export and the search.</summary>
    public string PublisherText { get; private set; } = "";

    /// <summary>Microsoft signed a driver for its maker: the certificate names Microsoft, which did not make the file.</summary>
    private bool IsHardwareSigned { get; set; }

    private bool _isEarlyLaunch;

    [ObservableProperty] private bool _isMicrosoft;

    /// <summary>Kind, publisher and signature in a line, for the search over all pages; parts not known yet are left out.</summary>
    public string MetaText => string.Join(", ", new[] { KindText, _makerLine, _signatureLine }.Where(x => x.Length > 0));

    /// <summary>The same words as in the columns, written to stand inside a line.</summary>
    private string _makerLine = "", _signatureLine = "";

    internal static string Capital(string text) => text.Length == 0 ? text : char.ToUpper(text[0], System.Globalization.CultureInfo.CurrentCulture) + text[1..];

    /// <summary>
    /// The publisher as the pages name it, null without one. The name Microsoft signs other vendors' drivers with would read
    /// as if Microsoft had made the file.
    /// </summary>
    internal static string? PublisherName(SignatureInfo? signature) =>
        signature?.IsDriverSigning == true ? Loc.Instance["Startup_HardwareVendorLine"] : signature?.Publisher;

    [ObservableProperty] private bool _needsAttention;

    /// <summary>
    /// Why the row needs attention, as short tags ("Not signed", "Runs a script") with a tooltip that says what each means:
    /// the warning icon alone says only that.
    /// </summary>
    [ObservableProperty] private IReadOnlyList<AttentionTag> _attentionTags = [];

    /// <summary>
    /// What the program does and what is missing while it does not start on its own, from the list of known programs
    /// (<see cref="StartupProgramCatalog"/>). Null when Tunero does not know it.
    /// </summary>
    [ObservableProperty] private string? _aboutText;

    /// <summary>Whether the automatic start can go; null without an entry in the list, and where there is nothing to switch.</summary>
    [ObservableProperty] private AdviceTag? _advice;

    /// <summary>A program of somebody else that Tunero has no description for: the row says so and offers a web search.</summary>
    [ObservableProperty] private bool _isUnknown;

    /// <summary>What the web search asks for: the file's name and its publisher, never the path. The link's tooltip shows it before the click.</summary>
    internal string SearchWords => SearchWordsFor(Entry, _publisher);

    private string? _publisher;

    internal static string SearchWordsFor(StartupEntry e, string? publisher) =>
        string.Join(" ", new[] { e.ImagePath is { } path ? Path.GetFileName(path) : TaskTitle(e.Name).Split('\\')[^1], publisher }.Where(w => !string.IsNullOrWhiteSpace(w)));

    public string SearchTip => Loc.Instance.Format("Startup_SearchWebTip", SearchWords);
    public string SearchLabel => Loc.Instance.Format("Startup_SearchWebName", DisplayName);

    /// <summary>The programs people turn off: apps at sign-in and tasks. Services have their own catalog, and the Advanced places are no programs.</summary>
    private bool IsProgram => Tab is StartupTab.SignIn or StartupTab.Tasks && !IsOwnTask;

    private void Describe(StartupProgram? program, string lang)
    {
        AboutText = null;
        Advice = null;
        IsUnknown = false;
        if (!IsProgram) return;
        // A Windows entry needs no search: its folder and signature say whose it is. A script host's name says nothing either.
        IsUnknown = program is null && !IsMicrosoft;
        if (program is null) return;
        var about = program.What(lang);
        if (program.Covers(Entry)) about += " " + Loc.Instance.Format("Startup_WhenOff", program.Off(lang));
        // Its file is not signed, so anything can carry this name.
        AboutText = program.IsSigned ? about : Loc.Instance.Format("Startup_IfReally", program.Name, about);
        // No advice beside a warning: whether the file is what it says comes first.
        if (program.Covers(Entry) && !NeedsAttention && Entry.Enabled is not null) Advice = AdviceTag.Of(program.Advice);
    }

    /// <summary>The program's own icon, read when the row comes on screen; a file without one leaves the neutral symbol.</summary>
    public IconFile? Icon { get; }

    /// <summary>Off: its icon is paler, as the switch says.</summary>
    public bool IsDimmed => Entry.Enabled is not null && !IsOn;

    [ObservableProperty] private string? _virusTotalText;
    [ObservableProperty] private string? _virusTotalUrl;

    /// <summary>Added or changed since the saved snapshot (set after a comparison).</summary>
    [ObservableProperty] private bool _isNew;

    /// <summary>The program's own name from its file, where it is the entry's name written another way (<see cref="FriendlierName"/>).</summary>
    internal void ShowFileName(string? fileDescription)
    {
        if (!IsOwnTask && FriendlierName(Name, fileDescription) is { } friendlier) DisplayName = friendlier;
    }

    /// <param name="fileDescription">The file's description (<see cref="FileDescription"/>), read with the signature; null leaves the name.</param>
    /// <param name="program">What Tunero knows about the program (<see cref="StartupProgramCatalog.Find(SignatureInfo, StartupEntry)"/>).</param>
    public void SetSignature(SignatureInfo s, bool runsScriptHost, string lang, string? fileDescription = null, StartupProgram? program = null)
    {
        ShowFileName(fileDescription);
        _runsScriptHost = runsScriptHost;
        _signatureStatus = s.Status;
        IsMicrosoft = s.IsMicrosoft;
        // A task whose COM handler is registered in a way Tunero does not know: no file was looked for, so none is missing.
        var unknown = Entry.Kind == StartupKind.LogonTask && Entry.ImagePath is null && s.Status == SignatureStatus.NotFound;
        PublisherText = s.Publisher ?? (unknown ? Capital(Loc.Instance["Startup_UnknownProgramLine"]) : Loc.Instance["Startup_NoPublisher"]);
        IsHardwareSigned = s.IsDriverSigning;
        _isEarlyLaunch = s is { IsEarlyLaunchSigning: true, Status: SignatureStatus.Signed } && s.MicrosoftRoot != false;
        ExportSignatureText = Labels.Current.Get(lang, $"signature.{(unknown ? SignatureStatus.Error : s.Status)}");
        NeedsAttention = Entry.Suspicious || runsScriptHost || s.Status is SignatureStatus.Unsigned or SignatureStatus.Invalid;
        var tags = new List<AttentionTag>();
        if (s.Status == SignatureStatus.Invalid) tags.Add(AttentionTag.Of("Startup_TagBadSignature"));
        else if (s.Status == SignatureStatus.Unsigned) tags.Add(AttentionTag.Of("Startup_TagUnsigned"));
        if (runsScriptHost) tags.Add(AttentionTag.Of("Startup_TagScript"));
        if (Entry.Suspicious) tags.Add(AttentionTag.Of("Startup_TagUnusual"));
        AttentionTags = tags;
        _publisher = s.IsDriverSigning ? null : (_isEarlyLaunch ? Now.Company : null) ?? s.Publisher;
        _makerLine = _publisher ?? (s.IsDriverSigning ? Now.Company ?? Loc.Instance["Startup_HardwareVendorLine"] : Loc.Instance[unknown ? "Startup_UnknownProgramLine" : "Startup_NoPublisherLine"]);
        // Without a publisher "not signed" says it a second time.
        _signatureLine = unknown || LacksSignature ? "" : Labels.Current.Get(lang, $"signatureLine.{s.Status}");
        Describe(program, lang);
    }

    /// <summary>The result of a VirusTotal lookup in words, with the link to its report.</summary>
    public void ShowVirusTotal(VirusTotalResult result, string lang)
    {
        VirusTotalText = VirusTotalWords(result, lang);
        VirusTotalUrl = ReportOf(result);
    }

    internal static string VirusTotalWords(VirusTotalResult result, string lang) => Labels.Current.Get(lang, $"vt.{result.Verdict}")
        + (result.Verdict is VirusTotalVerdict.Malicious or VirusTotalVerdict.Suspicious ? $" ({result.Malicious + result.Suspicious}/{result.Total})" : "");

    internal static string? ReportOf(VirusTotalResult result) => result.Verdict is VirusTotalVerdict.NotFound or VirusTotalVerdict.Error ? null : result.ReportUrl;

    protected override async Task<bool> ToggleAsync(bool on)
    {
        if (!await Switching.SetAsync(_services, _runner, enabled => StartupTweaks.Set(Entry, enabled), on)) return false;
        // Before the callback: a page that counts what is turned off reads the new state.
        IsOn = on;
        OnPropertyChanged(nameof(IsDimmed));
        _switched?.Invoke(on);
        return true;
    }
}

/// <summary>A reason a row needs attention: the tag's words and what they mean (its tooltip, and a screen reader's help text).</summary>
public sealed record AttentionTag(string Text, string Tip)
{
    /// <summary>The tag of a string key, its tip under the key with "Tip" added.</summary>
    public static AttentionTag Of(string key) => new(Loc.Instance[key], Loc.Instance[key + "Tip"]);

    // What screen readers announce for the tag.
    public override string ToString() => Text;
}

/// <summary>Whether a program's automatic start can go, as a tag in the row ("Can be off") with what that means in its tooltip.</summary>
public sealed record AdviceTag(StartupAdvice Level, string Text, string Tip)
{
    public static AdviceTag Of(StartupAdvice level) => new(level, Loc.Instance[$"Startup_Advice{level}"], Loc.Instance[$"Startup_Advice{level}Tip"]);

    // What screen readers announce for the tag.
    public override string ToString() => Text;
}

public sealed record FilterOption(string Key, string Text)
{
    // What screen readers announce for this item in a list or combo box.
    public override string ToString() => Text;
}
