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
        // A service has the box with the start types instead of a switch (Service).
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
        if (Service is { } service && ServicePage is { } page) Service = new ServiceRowVm(service.Row, Loc.Instance.Language, page, on);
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
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DeleteLabel), nameof(MoreOptionsLabel), nameof(LocationShown))] private string _displayName;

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
    internal static string? FileDescription(StartupEntry e)
    {
        if (e.Kind is not (StartupKind.RunKey or StartupKind.StartupFolder) || e.ImagePath is not { } path) return null;
        try
        {
            return File.Exists(path) ? System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static string SignInTaskText(StartupEntry e) => Loc.Instance[e.AtBootOnly ? "Startup_PlainTaskAtBoot" : "Startup_PlainTask"];

    /// <summary>
    /// A service's start type, in the same box as on Services &amp; tasks and by the same rule (<see cref="ServiceRow.EditFor"/>):
    /// Windows' own services only when the service catalog explains that Manual is fine, so Dhcp or the firewall cannot be
    /// switched off here. Null for every other entry, and until the signature is read.
    /// </summary>
    [ObservableProperty] private ServiceRowVm? _service;

    /// <summary>The page that changes a service's start type.</summary>
    internal IServiceStartPage? ServicePage { get; init; }

    /// <summary>The words of the row's switch.</summary>
    public string OnText { get; } = Loc.Instance["Startup_Enabled"];
    public string OffText { get; } = Loc.Instance["Startup_Disabled"];

    /// <summary>
    /// An Expert switch shows only in Expert mode. Without a switch the row still says whether the entry runs, in the
    /// switch's words, and below why there is no switch.
    /// </summary>
    private void UpdateCanToggle()
    {
        CanToggle = _switchable && (!NeedsExpertMode || _expertMode);
        var service = Entry.Kind == StartupKind.Service;
        ReadOnlyState = CanToggle || service || Entry.Enabled is null ? null : Loc.Instance[IsOn ? "Startup_Enabled" : "Startup_Disabled"];
        ReadOnlyNote = CanToggle || service || IsOwnTask ? null : Loc.Instance[_switchable ? "Startup_NeedsExpert" : "Startup_ReadOnly"];
        ReadOnlyTip = _protection ?? Loc.Instance[_switchable ? "Startup_NeedsExpertTip" : "Startup_ReadOnlyTip"];
    }

    /// <summary>On or Off where a row has no switch but a state; null otherwise.</summary>
    [ObservableProperty] private string? _readOnlyState;

    public StartupEntry Entry { get; }
    public string Name => Entry.Name;

    /// <summary>A registry value Autoruns-style Delete can remove, with a backup (<see cref="StartupTweaks.Delete"/>).</summary>
    public bool CanDelete => StartupTweaks.Delete(Entry) is not null;

    public string DeleteLabel => Loc.Instance.Format("Startup_DeleteName", DisplayName);
    public string MoreOptionsLabel => Loc.Instance.Format("Startup_MoreOptionsName", DisplayName);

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

    /// <summary>A task's trigger in words (Services &amp; tasks shows it instead of the path); empty for other entries.</summary>
    public string TriggerText => Entry.Kind != StartupKind.LogonTask ? ""
        : Loc.Instance[!Entry.StartsWithWindows ? "Task_Other" : Entry.AtBootOnly ? "Task_AtBoot" : "Task_AtLogon"];
    public string? Command => Entry.Command;
    [ObservableProperty] private string? _readOnlyNote;

    /// <summary>
    /// The note's tooltip, in step with it: an Expert switch says Expert mode brings it, a protected task why it stays,
    /// every other row that Tunero does not switch it at all.
    /// </summary>
    [ObservableProperty] private string _readOnlyTip = "";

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

    /// <summary>The publisher as the certificate names it, for the export and the search (the row's line: <see cref="PublisherLine"/>).</summary>
    public string PublisherText { get; private set; } = "";

    /// <summary>The publisher in the row's line: its name, or Tunero's own words for none, for an unknown program and for Microsoft's driver signing.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(MetaText), nameof(SimpleMetaText), nameof(TriggerMetaText), nameof(HelpText))] private string _publisherLine = "";

    /// <summary><see cref="PublisherLine"/> is not a name: it takes a capital letter where it starts the line.</summary>
    private bool _publisherInWords;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(MetaText), nameof(SimpleMetaText), nameof(TriggerMetaText), nameof(HelpText))] private string _signatureText = "";
    [ObservableProperty] private bool _isMicrosoft;

    /// <summary>Kind, publisher and signature (technical view); parts not known yet (signatures load after the list) are left out.</summary>
    public string MetaText => Line(KindText);

    /// <summary>The same line in the simple view, with the kind in plain words or left out.</summary>
    public string SimpleMetaText => Line(SimpleKindText);

    /// <summary>A task's trigger, publisher and signature (Services &amp; tasks): what the Startup page's line says, with the trigger for the kind.</summary>
    public string TriggerMetaText => Line(TriggerText);

    /// <summary>What comes first, the publisher and the signature on one line. Only Tunero's own words are raised at its start: a publisher may write itself small (voidtools).</summary>
    private string Line(string start)
    {
        var line = string.Join(", ", new[] { start, PublisherLine, SignatureText }.Where(x => x.Length > 0));
        return start.Length == 0 && _publisherInWords ? Capital(line) : line;
    }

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
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HelpText))] private IReadOnlyList<AttentionTag> _attentionTags = [];

    /// <summary>
    /// What a screen reader adds to the switch's name: why the row needs attention and the row's line, as the eye reads
    /// them beside it: the advice and what the program does, then the publisher.
    /// </summary>
    public string HelpText => string.Join(". ", new[]
    {
        AttentionTags.Count > 0 ? Loc.Instance.Format("Startup_AttentionSpoken", string.Join(", ", AttentionTags.Select(t => t.Text))) : "",
        Advice?.Text ?? "",
        AboutText?.TrimEnd('.') ?? "",
        SimpleMetaText,
    }.Where(x => x.Length > 0));

    /// <summary>
    /// What the program does and what is missing while it does not start on its own, from the list of known programs
    /// (<see cref="StartupProgramCatalog"/>); for a service what the service catalog says. Null when Tunero does not know it.
    /// </summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HelpText))] private string? _aboutText;

    /// <summary>Whether the automatic start can go; null without an entry in the list, and where there is nothing to switch.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HelpText))] private AdviceTag? _advice;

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
        if (Service is { } service) AboutText = service.Note;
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

    /// <summary>The place in the list by the advice: what can be off first, what is better left on last.</summary>
    internal int AdviceOrder => Advice?.Level switch
    {
        StartupAdvice.CanBeOff => 0,
        StartupAdvice.YourChoice => 1,
        StartupAdvice.BetterOn => 3,
        _ => 2,
    };

    /// <summary>The program's own icon, read when the row comes on screen; a file without one leaves the neutral symbol.</summary>
    public IconFile? Icon { get; }

    /// <summary>Off: its icon is paler, as the switch says.</summary>
    public bool IsDimmed => Entry.Enabled is not null && !IsOn;

    [ObservableProperty] private string? _virusTotalText;
    [ObservableProperty] private string? _virusTotalUrl;

    /// <summary>Added or changed since the saved snapshot (set after a comparison).</summary>
    [ObservableProperty] private bool _isNew;

    /// <param name="fileDescription">The file's description (<see cref="FileDescription"/>), read with the signature; null leaves the name.</param>
    /// <param name="program">What Tunero knows about the program (<see cref="StartupProgramCatalog.Find(SignatureInfo, StartupEntry)"/>).</param>
    /// <param name="start">A service's exact start type (the scan tells only automatic from the others).</param>
    /// <param name="facts">What this PC has registered about the services: a protected one says why it stays.</param>
    public void SetSignature(SignatureInfo s, bool runsScriptHost, string lang, string? fileDescription = null, StartupProgram? program = null, ServiceStart? start = null,
        ServiceFacts? facts = null)
    {
        if (!IsOwnTask && FriendlierName(Name, fileDescription) is { } friendlier) DisplayName = friendlier;
        _runsScriptHost = runsScriptHost;
        _signatureStatus = s.Status;
        IsMicrosoft = s.IsMicrosoft;
        if (Entry is { Kind: StartupKind.Service, Target: { } service } && ServicePage is { } page)
        {
            var row = new ServiceRow(service, Entry.Name, null, start ?? (Entry.Enabled == true ? ServiceStart.Automatic : null), Running: false, Entry.Command,
                Entry.ImagePath, CatalogData.Current.Services.Find(ServiceManager.BaseName(service))) { Signature = s };
            Service = new ServiceRowVm(facts?.AddTo(row) ?? row, lang, page, _expertMode);
        }
        // A task whose COM handler is registered in a way Tunero does not know: no file was looked for, so none is missing.
        var unknown = Entry.Kind == StartupKind.LogonTask && Entry.ImagePath is null && s.Status == SignatureStatus.NotFound;
        PublisherText = s.Publisher ?? (unknown ? Capital(Loc.Instance["Startup_UnknownProgramLine"]) : Loc.Instance["Startup_NoPublisher"]);
        _publisherInWords = s.Publisher is null || s.IsDriverSigning;
        PublisherLine = PublisherName(s) ?? Loc.Instance[unknown ? "Startup_UnknownProgramLine" : "Startup_NoPublisherLine"];
        // Not signed and a bad signature are tags under the name: the line does not say it a second time.
        ExportSignatureText = Labels.Current.Get(lang, $"signature.{(unknown ? SignatureStatus.Error : s.Status)}");
        SignatureText = unknown || s.Status is SignatureStatus.Unsigned or SignatureStatus.Invalid ? "" : Labels.Current.Get(lang, $"signatureLine.{s.Status}");
        NeedsAttention = Entry.Suspicious || runsScriptHost || s.Status is SignatureStatus.Unsigned or SignatureStatus.Invalid;
        var tags = new List<AttentionTag>();
        if (s.Status == SignatureStatus.Invalid) tags.Add(AttentionTag.Of("Startup_TagBadSignature"));
        else if (s.Status == SignatureStatus.Unsigned) tags.Add(AttentionTag.Of("Startup_TagUnsigned"));
        if (runsScriptHost) tags.Add(AttentionTag.Of("Startup_TagScript"));
        if (Entry.Suspicious) tags.Add(AttentionTag.Of("Startup_TagUnusual"));
        AttentionTags = tags;
        _publisher = s.IsDriverSigning ? null : s.Publisher;
        Describe(program, lang);
    }

    /// <summary>The result of a VirusTotal lookup in words, with the link to its report.</summary>
    internal void ShowVirusTotal(VirusTotalResult result, string lang)
    {
        VirusTotalText = Labels.Current.Get(lang, $"vt.{result.Verdict}")
            + (result.Verdict is VirusTotalVerdict.Malicious or VirusTotalVerdict.Suspicious ? $" ({result.Malicious + result.Suspicious}/{result.Total})" : "");
        VirusTotalUrl = result.Verdict is VirusTotalVerdict.NotFound or VirusTotalVerdict.Error ? null : result.ReportUrl;
    }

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

/// <summary>The Startup page's tabs, in their order on the page.</summary>
public enum StartupTab
{
    SignIn, Tasks, Services, Drivers, Advanced,
}

/// <summary>A tab header: its name and, once the signatures are checked, how many entries it shows under the filters.</summary>
public sealed partial class StartupTabItem(StartupTab tab) : ObservableObject
{
    public StartupTab Tab { get; } = tab;
    [ObservableProperty] private string _header = StartupViewModel.TabName(tab);

    // What screen readers announce for the tab.
    public override string ToString() => Header;
}

public sealed partial class StartupViewModel(IPageHost owner, AppServices services, ChangeRunner runner) : PageViewModel(owner), IServiceStartPage
{
    protected override IReadOnlyList<Page> ShownOn => [Page.Startup];

    protected override bool AffectedBy(TweakDefinition? change) => ChangesStart(change);

    /// <summary>A change of what starts with Windows, for this page and Services &amp; tasks: made on either of them, or a tweak that sets a service or a task.</summary>
    internal static bool ChangesStart(TweakDefinition? change) => change is null or { Category: "Startup" or "Services" }
        || change.Actions.Any(a => a is ServiceAction or ScheduledTaskAction or ScheduledTaskDeleteAction);

    private List<StartupRow> _all = [];
    private CancellationTokenSource? _vtCancel;

    public ObservableCollection<StartupRow> Rows { get; } = [];

    internal static int TabCount { get; } = Enum.GetValues<StartupTab>().Length;

    public IReadOnlyList<StartupTabItem> Tabs { get; } = [.. Enum.GetValues<StartupTab>().Select(t => new StartupTabItem(t))];

    /// <summary>The open tab, kept for the session: first the apps at sign-in, as Task Manager lists them.</summary>
    [ObservableProperty] private int _selectedTab;

    /// <summary>The Advanced tab's kind filter: All, then the kinds found on this PC.</summary>
    public ObservableCollection<FilterOption> AdvancedKinds { get; } = [];

    [ObservableProperty] private FilterOption? _selectedAdvancedKind;
    private bool _updatingKinds;

    /// <summary>Windows' own entries are hidden until this is on, as on Services &amp; tasks.</summary>
    [ObservableProperty] private bool _showMicrosoft;
    [ObservableProperty] private string _summaryText = "";

    /// <summary>The open tab has entries that need attention: the line under the summary says what that means and what to do.</summary>
    [ObservableProperty] private bool _showAttentionHelp;
    [ObservableProperty] private string _virusTotalStatus = "";
    [ObservableProperty] private bool _isCheckingVirusTotal;

    /// <summary>The running check has enough files that the free key's pace (4 lookups a minute) makes it take minutes.</summary>
    [ObservableProperty] private bool _virusTotalTakesMinutes;

    /// <summary>
    /// The lookups are spaced by <paramref name="spacing"/>, so the check of <paramref name="files"/> files takes at least
    /// (files - 1) times that: from two minutes on, the status line says it can take several minutes.
    /// </summary>
    public static bool VirusTotalTakesMinutesFor(int files, TimeSpan spacing) => files > 1 && (files - 1) * spacing >= TimeSpan.FromMinutes(2);
    [ObservableProperty] private string _snapshotText = "";
    [ObservableProperty] private bool _hasComparison;
    [ObservableProperty] private bool _onlyNew;
    [ObservableProperty] private string _search = "";
    private bool _compareAfterLoad;

    partial void OnSearchChanged(string value) => Filter();
    partial void OnOnlyNewChanged(bool value) => Filter();

    /// <summary>Only entries that need attention (not signed, unusual place, a script host).</summary>
    [ObservableProperty] private bool _onlyAttention;

    partial void OnOnlyAttentionChanged(bool value) => Filter();
    partial void OnShowMicrosoftChanged(bool value) => Filter();
    partial void OnSelectedTabChanged(int value) => Filter();

    partial void OnSelectedAdvancedKindChanged(FilterOption? value)
    {
        if (!_updatingKinds) Filter();
    }

    private IReadOnlyList<StartupEntry>? _entries;

    /// <summary>Every autostart entry of this PC; tests read only the places they filled.</summary>
    internal Func<StartupScanner, IEnumerable<StartupEntry>> ReadEntries { get; init; } = scanner => scanner.ScanAll();

    /// <summary>Who signed an entry's file (the verifier remembers the files); tests give their own.</summary>
    internal Func<string?, SignatureInfo> VerifySignature { get; init; } = SignatureVerifier.VerifyRemembered;

    /// <summary>Looks one file up at VirusTotal; null when it is left out (not readable for the signed-in user, or in use). Tests give their own.</summary>
    internal Func<string, CancellationToken, Task<VirusTotalResult?>>? LookUpFile { get; init; }

    private async Task<VirusTotalResult?> LookUpFileAsync(VirusTotalClient client, string path, CancellationToken ct)
    {
        string hash;
        try
        {
            var userSid = Owner.Services.UserSid;
            if (!await Task.Run(() => VirusTotalClient.UserCanRead(path, userSid), ct)) return null;
            hash = await Task.Run(() => VirusTotalClient.Sha256(path), ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null; // locked or removed meanwhile: the other files are still checked
        }
        return await client.LookupAsync(hash, ct);
    }

    protected override async Task LoadAsync()
    {
        var scanner = new StartupScanner(services.Context.Registry, services.Context.Tasks, services.ProfilePath);
        _entries = await Task.Run(() => ReadEntries(scanner).Concat(TurnedOffServices(scanner)).ToList());
        (_bootTimes, AppsComeBack) = await Task.Run(() => (ReadBootTimes(), RestartApps.IsOn(services.Context.Registry)));
        await ShowBootTimesAsync();
        await ShowAsync(_entries);
    }

    /// <summary>How long Windows took to start, by its own log; tests give their own.</summary>
    internal Func<BootTimes> ReadBootTimes { get; init; } = () => Optimizer.Core.Startup.BootTimes.Read(new Optimizer.Core.Stability.WindowsEventLog());

    private BootTimes? _bootTimes;

    /// <summary>The card with the last starts of Windows, on the tab Apps at sign-in.</summary>
    public BootTimesViewModel BootTimes { get; } = new();

    /// <summary>Windows opens the apps of the last session again (<see cref="RestartApps"/>): an app without an entry here can still come back.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowAppsComeBack))] private bool _appsComeBack;

    public bool ShowAppsComeBack => AppsComeBack && IsSignInTab;

    public bool IsSignInTab => CurrentTab == StartupTab.SignIn;

    private async Task ShowBootTimesAsync()
    {
        if (_bootTimes is { } times) BootTimes.Show(times, await Task.Run(() => services.Store.All().Where(TurnedOff).Select(b => b.Created).ToList()));
    }

    /// <summary>A change that takes something off the start: an entry turned off or deleted, a service that no longer starts with Windows.</summary>
    private static bool TurnedOff(TweakBackup b) => b.TweakId.StartsWith("startup.off.", StringComparison.Ordinal)
        || b.TweakId.StartsWith("startup.delete.", StringComparison.Ordinal) || WasAutomatic(b);

    /// <summary>The start type of a service that started with Windows was changed.</summary>
    private static bool WasAutomatic(TweakBackup b) => b.TweakId.StartsWith("service.start.", StringComparison.Ordinal)
        && b.Entries.FirstOrDefault()?.Original.Data is nameof(ServiceStart.Automatic) or nameof(ServiceStart.AutomaticDelayed);

    /// <summary>The page of Windows Settings with the switch for apps that come back.</summary>
    [RelayCommand]
    private void OpenRestartApps()
    {
        try
        {
            if (DeElevatedLauncher.Open(RestartApps.SettingsPage, null, services.Elevation) != DeElevatedLauncher.Path.Failed) return;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Log.Warn("startup", $"{RestartApps.SettingsPage}: {ex.Message}");
        }
        Owner.ShowResult(Loc.Instance.Format("Result_Error", RestartApps.SettingsPage), Wpf.Ui.Controls.InfoBarSeverity.Warning);
    }

    /// <summary>
    /// Services that started with Windows until Tunero set them to Manual or Disabled: the scan does not list them any more,
    /// and without them here there would be no way back on this page (the backups of their changes name them).
    /// </summary>
    private IEnumerable<StartupEntry> TurnedOffServices(StartupScanner scanner) =>
        services.Store.All().Where(b => b.TweakId.StartsWith("startup.off.service.", StringComparison.Ordinal) || WasAutomatic(b))
            .Select(b => services.Engine.Resolve(b)?.Actions.OfType<ServiceAction>().FirstOrDefault()?.Name).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(scanner.AnyService).OfType<StartupEntry>().Where(e => e.Enabled == false);

    public async Task<bool> ChangeStartAsync(ServiceRowVm row, ServiceStart start)
    {
        bool changed;
        using (OwnChange()) changed = await new ServiceStartChanges(Owner, services, runner).ChangeAsync(row.Row, start);
        if (changed) await ReloadAsync();
        return changed;
    }

    // A language switch builds the rows from the entries already read; the signatures come from the verifier's cache.
    protected override async Task RelabelAsync()
    {
        if (_entries is not { } entries)
        {
            await LoadAsync();
            return;
        }
        await ShowBootTimesAsync();
        await ShowAsync(entries);
    }

    private async Task ShowAsync(IReadOnlyList<StartupEntry> entries)
    {
        var lang = Lang;
        WatchExpertMode();
        var expert = Owner.ExpertMode;
        // A switch changes what the summary counts as turned off: it follows at once, without building the rows again.
        _all = entries.Select(e => new StartupRow(e, lang, services, runner, _ =>
            {
                UpdateSummary();
                ShowBootTimesAsync().Forget("start times");
            }, expert) { OwnChange = OwnChange, ServicePage = this }).ToList();
        TellApart(_all);
        // Services and drivers are found on Services & tasks; here only what the Startup page is for.
        services.Search.UpdateRuntime(Optimizer.Core.Search.SearchKind.StartupEntry,
            _all.Where(r => r.Entry.Kind is not (StartupKind.Service or StartupKind.Driver)).Select(r => ("Startup", r.Name, r.Name, r.MetaText)));
        if (_compareAfterLoad && await Task.Run(() => StartupSnapshot.Load(StartupSnapshot.DefaultFile)) is { } snapshot)
            ShowComparison(StartupSnapshot.Compare(snapshot, entries));
        UpdateAdvancedKinds();
        // Signatures in the background, shown together: Microsoft entries are hidden once verified. Until then the counts
        // in the tabs and of what needs attention would be wrong (every entry still unverified): they wait.
        _checkingSignatures = true;
        Filter();
        var rows = _all.ToList();
        var looked = new Dictionary<string, (VirusTotalResult Result, FileState File)>(_virusTotal, StringComparer.OrdinalIgnoreCase);
        try
        {
            ServiceFacts? facts = null;
            var signatures = await Task.Run(() =>
            {
                if (rows.Any(r => r.Entry.Kind == StartupKind.Service)) facts = new ServiceFacts(services.Context.Services.Configs(), []);
                var read = rows.AsParallel().AsOrdered().WithDegreeOfParallelism(SignatureVerifier.Parallelism)
                    .Select(row =>
                    {
                        var signature = VerifySignature(row.Entry.ImagePath);
                        return (Signature: signature, ScriptHost: row.Entry.RunsScriptHost, Description: StartupRow.FileDescription(row.Entry),
                            Program: CatalogData.Current.StartupPrograms.Find(signature, row.Entry),
                            Start: row.Entry is { Kind: StartupKind.Service, Target: { } service } ? services.Context.Services.GetStartType(service) : null,
                            VirusTotal: Remembered(row.Entry.ImagePath));
                    })
                    .ToList();
                SignatureVerifier.SaveRemembered();
                return read;
            });
            for (var i = 0; i < rows.Count; i++)
            {
                rows[i].SetSignature(signatures[i].Signature, signatures[i].ScriptHost, lang, signatures[i].Description, signatures[i].Program, signatures[i].Start, facts);
                if (signatures[i].VirusTotal is { } result) rows[i].ShowVirusTotal(result, lang);
            }
        }
        finally
        {
            _checkingSignatures = false;
        }
        Filter();

        VirusTotalResult? Remembered(string? path) => path is not null && looked.TryGetValue(path, out var known) && FileState.Of(path) == known.File ? known.Result : null;
    }

    /// <summary>
    /// The VirusTotal results of this session by file: a check takes 15 seconds a file, and the rows are built again after a
    /// delete, Refresh or a language switch. A result counts while the file is the one that was looked up.
    /// </summary>
    private readonly Dictionary<string, (VirusTotalResult Result, FileState File)> _virusTotal = new(StringComparer.OrdinalIgnoreCase);

    private readonly record struct FileState(DateTime Written, long Size)
    {
        /// <summary>Null for a file that is not there.</summary>
        public static FileState? Of(string path)
        {
            try
            {
                return new FileInfo(path) is { Exists: true } file ? new FileState(file.LastWriteTimeUtc, file.Length) : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return null;
            }
        }
    }

    /// <summary>Rows that would carry the same name, and so the same button names for a screen reader: tasks, and entries listed for 64-bit and 32-bit programs.</summary>
    private static void TellApart(IReadOnlyList<StartupRow> rows)
    {
        var titled = rows.Where(r => StartupRow.HasTitle(r.Entry.Kind)).ToList();
        var same = StartupRow.SameTitles(titled.Select(r => r.Name));
        foreach (var r in titled.Where(r => same.Contains(r.Name))) r.ShowFullName();
        foreach (var g in rows.Where(r => r.Tab == StartupTab.Advanced).GroupBy(r => (r.Entry.Kind, r.Name.ToUpperInvariant())).Where(g => g.DistinctBy(r => r.IsFor32Bit).Count() > 1))
            foreach (var r in g) r.ShowBitness();
    }

    private bool _watchingExpertMode;

    /// <summary>Expert mode turned on or off in Settings: the rows' Expert switches (program redirects) follow without a new scan.</summary>
    private void WatchExpertMode()
    {
        if (_watchingExpertMode || Owner is not System.ComponentModel.INotifyPropertyChanged host) return;
        _watchingExpertMode = true;
        host.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(IPageHost.ExpertMode)) return;
            var expert = Owner.ExpertMode;
            foreach (var r in _all) r.SetExpertMode(expert);
        };
    }

    /// <summary>Shows these rows as a finished load does, with their signatures already set (tests).</summary>
    internal void ShowRows(IEnumerable<StartupRow> rows)
    {
        WatchExpertMode();
        _all = [.. rows];
        UpdateAdvancedKinds();
        Filter();
    }

    /// <summary>The Advanced tab's kinds, built again after a load or a language switch; the chosen kind stays selected.</summary>
    private void UpdateAdvancedKinds()
    {
        var selectedKey = SelectedAdvancedKind?.Key ?? "";
        _updatingKinds = true;
        try
        {
            AdvancedKinds.Clear();
            AdvancedKinds.Add(new FilterOption("", Loc.Instance["Startup_AllKinds"]));
            foreach (var kind in _all.Where(r => r.Tab == StartupTab.Advanced).Select(r => (Key: r.Entry.Kind.ToString(), Text: r.KindText)).Distinct()
                         .OrderBy(k => k.Text, StringComparer.CurrentCultureIgnoreCase))
                AdvancedKinds.Add(new FilterOption(kind.Key, kind.Text));
            SelectedAdvancedKind = AdvancedKinds.FirstOrDefault(k => k.Key == selectedKey) ?? AdvancedKinds[0];
        }
        finally
        {
            _updatingKinds = false;
        }
    }

    private bool _checkingSignatures;

    /// <summary>
    /// The tab an entry is listed on: what starts at sign-in (Run keys, the Startup folder, tasks at sign-in or boot,
    /// policy and RunOnce entries), the other tasks, services, drivers, and every other location under Advanced.
    /// </summary>
    public static StartupTab TabOf(StartupEntry e) => e.Kind switch
    {
        StartupKind.RunKey or StartupKind.StartupFolder or StartupKind.PolicyRun or StartupKind.RunOnce => StartupTab.SignIn,
        StartupKind.LogonTask => e.StartsWithWindows ? StartupTab.SignIn : StartupTab.Tasks,
        StartupKind.Service => StartupTab.Services,
        StartupKind.Driver => StartupTab.Drivers,
        _ => StartupTab.Advanced,
    };

    public static string TabName(StartupTab tab) => tab switch
    {
        StartupTab.SignIn => Loc.Instance["Startup_SignInKinds"],
        StartupTab.Tasks => Loc.Instance["Startup_TabTasks"],
        StartupTab.Services => Loc.Instance["Startup_TabServices"],
        StartupTab.Drivers => Loc.Instance["Startup_TabDrivers"],
        _ => Loc.Instance["Startup_TabAdvanced"],
    };

    private StartupTab CurrentTab => (StartupTab)Math.Clamp(SelectedTab, 0, Tabs.Count - 1);

    /// <summary>Entries of the open tab (and on Advanced, of the chosen kind), shown or not: what the summary counts.</summary>
    private int _tabTotal;

    /// <summary>The search, Show Windows entries, Only new and Only attention; the tab and the Advanced kind are not part of it.</summary>
    private bool Passes(StartupRow r, string q) =>
        (ShowMicrosoft || !r.IsPlainMicrosoft) && (!OnlyNew || r.IsNew) && (!OnlyAttention || r.NeedsAttention) && Found(r, q);

    private static bool Found(StartupRow r, string q) =>
        (q.Length == 0 || r.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || r.DisplayName.Contains(q, StringComparison.CurrentCultureIgnoreCase)
            || r.Command?.Contains(q, StringComparison.OrdinalIgnoreCase) == true || r.Location.Contains(q, StringComparison.OrdinalIgnoreCase)
            || r.MetaText.Contains(q, StringComparison.CurrentCultureIgnoreCase) || r.PublisherText.Contains(q, StringComparison.CurrentCultureIgnoreCase)
            || r.AboutText?.Contains(q, StringComparison.CurrentCultureIgnoreCase) == true
            || r.AttentionTags.Any(t => t.Text.Contains(q, StringComparison.CurrentCultureIgnoreCase)));

    private StartupKind? AdvancedKind => CurrentTab == StartupTab.Advanced && Enum.TryParse<StartupKind>(SelectedAdvancedKind?.Key, out var k) ? k : null;

    /// <summary>On the open tab, and on Advanced of the chosen kind: what the list and the summary are about.</summary>
    private static bool InOpenTab(StartupRow r, StartupTab tab, StartupKind? kind) => r.Tab == tab && (kind is not { } only || r.Entry.Kind == only);

    private void Filter()
    {
        var tab = CurrentTab;
        var kind = AdvancedKind;
        var q = Search.Trim();
        var shownPerTab = new int[Tabs.Count];
        var shown = new List<StartupRow>();
        var hidden = 0;
        foreach (var r in _all)
        {
            var passes = Passes(r, q);
            if (passes) shownPerTab[(int)r.Tab]++;
            if (!InOpenTab(r, tab, kind)) continue;
            if (passes) shown.Add(r);
            else if (q.Length > 0 && Found(r, q)) hidden++;
        }
        HiddenMatches = hidden > 0 ? Loc.Instance.Format("List_HiddenMatches", hidden) : null;
        Rows.Clear();
        // What starts comes first, the entries that are off after it: people come to turn something off, and three
        // warnings on entries that were off already filled the first screen. Then what can go first, by the advice.
        foreach (var r in shown.OrderByDescending(r => r.IsNew).ThenByDescending(r => r.IsOn).ThenByDescending(r => r.NeedsAttention).ThenBy(r => r.AdviceOrder).ThenBy(r => r.Entry.Kind).ThenBy(r => r.DisplayName, StringComparer.CurrentCultureIgnoreCase))
            Rows.Add(r);
        // The counts wait for the signatures, as the summary does: until then Windows' own entries are not hidden yet.
        foreach (var t in Tabs)
            t.Header = _checkingSignatures || _all.Count == 0 ? TabName(t.Tab) : $"{TabName(t.Tab)} ({shownPerTab[(int)t.Tab]})";
        UpdateSummary();
        OnPropertyChanged(nameof(ServicesHintTab));
        OnPropertyChanged(nameof(ServicesHintText));
        OnPropertyChanged(nameof(ServicesHintLink));
        OnPropertyChanged(nameof(ShowServicesHint));
        OnPropertyChanged(nameof(IsAdvancedTab));
        OnPropertyChanged(nameof(IsSignInTab));
        OnPropertyChanged(nameof(ShowAppsComeBack));
        OnPropertyChanged(nameof(TabHintText));
    }

    /// <summary>
    /// The summary of the open tab. Turned off is the switch's state (<see cref="SwitchRow.IsOn"/>), not the one of the
    /// last read: a switch changed here counts at once.
    /// </summary>
    private void UpdateSummary()
    {
        var tab = CurrentTab;
        var kind = AdvancedKind;
        int total = 0, off = 0, attention = 0;
        foreach (var r in _all.Where(r => InOpenTab(r, tab, kind)))
        {
            total++;
            if (r.Entry.Enabled is not null && !r.IsOn) off++;
            if (r.NeedsAttention) attention++;
        }
        _tabTotal = total;
        ShowAttentionHelp = _all.Count > 0 && !_checkingSignatures && attention > 0;
        OnPropertyChanged(nameof(NoMatch));
        SummaryText = _all.Count == 0 ? "" : Summary(tab, total, off, attention, total - Rows.Count, _checkingSignatures);
    }

    /// <summary>
    /// What the open tab holds, in sentences: how many of its entries the search and filters leave of how many (the number
    /// in the tab's header), or with none hidden what the entries are, then how many are turned off and how many need
    /// attention.
    /// While the signatures are checked, a note instead of the first and the last.
    /// </summary>
    internal static string Summary(StartupTab tab, int total, int off, int attention, int hidden, bool checking)
    {
        var one = total == 1;
        var count = Loc.Instance.Format(tab switch
        {
            StartupTab.SignIn => one ? "Startup_CountSignInOne" : "Startup_CountSignIn",
            StartupTab.Tasks => one ? "Startup_CountTasksOne" : "Startup_CountTasks",
            StartupTab.Services => one ? "Startup_CountServicesOne" : "Startup_CountServices",
            StartupTab.Drivers => one ? "Startup_CountDriversOne" : "Startup_CountDrivers",
            _ => one ? "Startup_CountAdvancedOne" : "Startup_CountAdvanced",
        }, total);
        List<string> parts = [];
        // Leads with what the list shows, so it matches the header, and then names the total only there:
        // "Showing 4 of 51. Of all 51, 16 are turned off." instead of "51 apps start at sign-in" a second time. Turned
        // off counts the whole tab, also entries the filters hide, and says so.
        if (!checking && hidden > 0)
        {
            parts.Add(Loc.Instance.Format("Startup_Showing", total - hidden, total));
            if (off > 0) parts.Add(off == 1 ? Loc.Instance.Format("Startup_OffOne", total) : Loc.Instance.Format("Startup_Off", off, total));
        }
        else
            parts.Add(off == 0 ? Loc.Instance.Format("Startup_SummaryCount", count)
                : one ? Loc.Instance.Format("Startup_SummaryCountOff", count)
                : Loc.Instance.Format("Startup_SummaryCountSomeOff", count, off));
        if (checking) parts.Add(Loc.Instance["Startup_SummaryChecking"]);
        else if (attention > 0) parts.Add(Loc.Instance.Format(attention == 1 ? "Startup_AttentionOne" : "Startup_Attention", attention));
        return string.Join(" ", parts);
    }

    /// <summary>
    /// A search result: its tab, with every filter off that could hide it and its name in the search box (search results
    /// exist only after the page read its entries).
    /// </summary>
    public void Reveal(string name)
    {
        ShowMicrosoft = true;
        OnlyAttention = false;
        OnlyNew = false;
        if (_all.FirstOrDefault(r => r.Name == name) is { } row) SelectedTab = (int)row.Tab;
        if (AdvancedKinds.Count > 0) SelectedAdvancedKind = AdvancedKinds[0];
        Search = name;
    }

    public bool IsAdvancedTab => CurrentTab == StartupTab.Advanced;

    /// <summary>
    /// The info line under the card on the tabs whose entries are listed only: what the Advanced places are, and why
    /// drivers have no switch. Null on the other tabs.
    /// </summary>
    public string? TabHintText => CurrentTab switch
    {
        StartupTab.Advanced => Loc.Instance["Startup_AdvancedHint"],
        StartupTab.Drivers => Loc.Instance["Startup_DriversHint"],
        _ => null,
    };

    public bool ShowServicesHint => ServicesHintTab >= 0;

    /// <summary>What the search finds on the open tab while a filter hides it ("Show matches outside the filters (2)"); null when nothing.</summary>
    [ObservableProperty] private string? _hiddenMatches;

    [RelayCommand]
    private void ShowHiddenMatches() => (ShowMicrosoft, OnlyAttention, OnlyNew) = (true, false, false);

    /// <summary>The open tab has entries, but the search and filters leave none: the page says so.</summary>
    public bool NoMatch => _tabTotal > 0 && Rows.Count == 0;

    /// <summary>
    /// Services and scheduled tasks are listed here too (everything that starts), but their own page has the start types
    /// with explanations and every task: on those tabs, the tab of Services &amp; tasks to point to, else -1.
    /// </summary>
    public int ServicesHintTab => CurrentTab switch
    {
        StartupTab.Services => 0,
        StartupTab.Tasks => 1,
        _ => -1,
    };

    /// <summary>What the other section adds for the open one: start types and explanations, or every task.</summary>
    public string ServicesHintText => Loc.Instance[ServicesHintTab == 1 ? "Startup_TasksHint" : "Startup_ServicesHint"];

    /// <summary>The button beside it: the name of the section it opens.</summary>
    public string ServicesHintLink => Loc.Instance[ServicesHintTab == 1 ? "Startup_TasksLink" : "Startup_ServicesLink"];

    /// <summary>Looks up the hashes of shown entries that are not signed by Microsoft (opt-in, own API key).</summary>
    [RelayCommand]
    private async Task CheckVirusTotalAsync()
    {
        if (Owner.VirusTotalKey is not { Length: > 0 } key)
        {
            VirusTotalStatus = Loc.Instance["Vt_NoKey"];
            return;
        }
        // Until the signatures are read every entry counts as not Microsoft's: the lookup would send Windows' own files too.
        if (IsLoading || _checkingSignatures || _all.Count == 0)
        {
            VirusTotalStatus = Loc.Instance["Startup_SnapshotWait"];
            return;
        }
        _vtCancel = new CancellationTokenSource();
        IsCheckingVirusTotal = true;
        try
        {
            using var client = new VirusTotalClient(key);
            var targets = Rows.Where(r => !r.IsMicrosoft && r.Entry.ImagePath is { } p && File.Exists(p))
                .GroupBy(r => r.Entry.ImagePath!, StringComparer.OrdinalIgnoreCase).ToList();
            VirusTotalTakesMinutes = VirusTotalTakesMinutesFor(targets.Count, client.Spacing);
            var done = 0;
            foreach (var g in targets)
            {
                _vtCancel.Token.ThrowIfCancellationRequested();
                VirusTotalStatus = Loc.Instance.Format("Vt_Progress", ++done, targets.Count);
                var file = await Task.Run(() => FileState.Of(g.Key));
                var lookUp = LookUpFile?.Invoke(g.Key, _vtCancel.Token) ?? LookUpFileAsync(client, g.Key, _vtCancel.Token);
                if (await lookUp is not { } result) continue;
                if (file is { } state && result.Verdict is not (VirusTotalVerdict.RateLimited or VirusTotalVerdict.InvalidKey or VirusTotalVerdict.Error))
                    _virusTotal[g.Key] = (result, state);
                // The rows of now: the list may have been built again since the check started.
                foreach (var row in _all.Where(r => string.Equals(r.Entry.ImagePath, g.Key, StringComparison.OrdinalIgnoreCase))) row.ShowVirusTotal(result, Lang);
                if (result.Verdict is VirusTotalVerdict.InvalidKey)
                {
                    VirusTotalStatus = Loc.Instance["Vt_InvalidKey"];
                    return;
                }
            }
            VirusTotalStatus = Loc.Instance["Vt_Done"];
        }
        catch (OperationCanceledException) when (_vtCancel?.IsCancellationRequested == true)
        {
            VirusTotalStatus = Loc.Instance["Vt_Stopped"];
        }
        finally
        {
            IsCheckingVirusTotal = false;
            VirusTotalTakesMinutes = false;
            _vtCancel?.Dispose();
            _vtCancel = null;
        }
    }

    [RelayCommand]
    private void StopVirusTotal() => _vtCancel?.Cancel();

    /// <summary>The More options menu of the rows: show the file, copy the location, delete the entry.</summary>
    public StartupEntryActions EntryActions => _entryActions ??= new StartupEntryActions(Owner, services, runner, ReloadAsync);

    private StartupEntryActions? _entryActions;

    /// <summary>Saves the current list, so a later comparison shows what an installer or update added.</summary>
    [RelayCommand]
    private async Task SaveSnapshotAsync()
    {
        // While the list loads it is empty or partial: saving it would replace a good snapshot.
        if (IsLoading || _all.Count == 0)
        {
            SnapshotText = Loc.Instance["Startup_SnapshotWait"];
            return;
        }
        var entries = _all.Select(r => r.Entry).ToList();
        try
        {
            await Task.Run(() => StartupSnapshot.Save(StartupSnapshot.DefaultFile, StartupSnapshot.Take(entries, DateTimeOffset.Now)));
            SnapshotText = Loc.Instance.Format("Startup_SnapshotSaved", entries.Count);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SnapshotText = Loc.Instance.Format("Result_Error", ex.Message);
            return;
        }
        _compareAfterLoad = false;
        HasComparison = false;
        OnlyNew = false;
        foreach (var r in _all) r.IsNew = false;
        Filter();
    }

    /// <summary>Saves every entry (not only the filtered ones) as a CSV file, in the UI language.</summary>
    [RelayCommand]
    private async Task ExportListAsync()
    {
        if (IsLoading || _all.Count == 0)
        {
            SnapshotText = Loc.Instance["Startup_SnapshotWait"];
            return;
        }
        var name = $"Tunero-Startup-{Environment.MachineName}-{DateTime.Now:yyyy-MM-dd}.csv";
        if (Owner.PickSaveFile(name, Loc.Instance["Startup_ExportFileType"], ".csv") is not { } path) return;
        // The state of the switch, also after a change on this page; the signature in words, also Not signed.
        var rows = _all.Select(r => new StartupExportRow(r.Name, r.KindText,
            r.Entry.Enabled is null ? Loc.Instance["Startup_ReadOnly"] : r.IsOn ? Loc.Instance["Startup_ExportOn"] : Loc.Instance["Startup_ExportOff"],
            r.PublisherText, r.ExportSignatureText, r.Command, r.Entry.ImagePath, r.Location)).ToList();
        string[] headers = [.. Loc.Instance["Startup_ExportHeaders"].Split('|')];
        try
        {
            var csv = StartupExport.ToCsv(rows, headers, StartupExport.SeparatorFor(Loc.Regional));
            await Task.Run(() => SafeDelete.WriteReplacing(path, csv, byteOrderMark: true));
            Owner.ShowResult(Loc.Instance.Format("Startup_Exported", rows.Count, Path.GetFileName(path)), Wpf.Ui.Controls.InfoBarSeverity.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Owner.ShowResult(ex is LinkedFolderException linked ? Loc.Instance.Format("Export_LinkedFolder", linked.Folder) : Loc.Instance.Format("Result_Error", ex.Message),
                Wpf.Ui.Controls.InfoBarSeverity.Error);
        }
    }

    [RelayCommand]
    private async Task CompareSnapshotAsync()
    {
        if (IsLoading || _all.Count == 0)
        {
            SnapshotText = Loc.Instance["Startup_SnapshotWait"];
            return;
        }
        if (await Task.Run(() => StartupSnapshot.Load(StartupSnapshot.DefaultFile)) is not { } snapshot)
        {
            SnapshotText = Loc.Instance["Startup_NoSnapshot"];
            return;
        }
        _compareAfterLoad = true;
        ShowComparison(StartupSnapshot.Compare(snapshot, _all.Select(r => r.Entry)));
        Filter();
    }

    private void ShowComparison(SnapshotDiff diff)
    {
        foreach (var r in _all) r.IsNew = diff.NewKeys.Contains(r.Entry.Key);
        var text = Loc.Instance.Format("Startup_SnapshotDiff", DateText.DateAndClock(diff.TakenAt.LocalDateTime), diff.NewKeys.Count, diff.Removed.Count);
        if (diff.Removed.Count > 0)
            text += "\n" + Loc.Instance.Format("Startup_SnapshotRemoved", string.Join(", ", diff.Removed.Take(10).Select(e => e.Name)) + (diff.Removed.Count > 10 ? $" (+{diff.Removed.Count - 10})" : ""));
        SnapshotText = text;
        HasComparison = true;
    }

    [RelayCommand]
    private void OpenReport(string? url)
    {
        if (url is not null) Owner.OpenLink(url);
    }
}
