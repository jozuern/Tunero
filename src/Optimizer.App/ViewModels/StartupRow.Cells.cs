using System.IO;
using Optimizer.App.Services;
using Optimizer.Core.Actions;
using Optimizer.Core.Docs;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>What an entry shows in the columns of its table (<see cref="StartTable"/>) and in its details.</summary>
public sealed partial class StartupRow : IStartRow
{
    /// <summary>The whole task, on the table of the tasks; null in every other table, where a task at sign-in stands beside the programs.</summary>
    internal TaskRow? Task { get; init; }

    /// <summary>What Windows knows about the entry right now beside its registration; read with the list.</summary>
    /// <param name="Running">Null when it cannot be told: a launcher that ended long ago says nothing about the program it started.</param>
    /// <param name="Start">A driver's start type.</param>
    /// <param name="Company">Who made the file, by its own words: only where Microsoft signed a driver for its maker, and as a guess until the signature is read.</param>
    internal sealed record Live(bool? Running = null, ServiceStart? Start = null, StartImpact? Impact = null, string? Company = null);

    internal Live Now { get; init; } = new();

    private StartupTab Table => Task is null ? Tab : StartupTab.Tasks;

    string IStartRow.Key => Entry.Key;

    /// <summary>
    /// Windows' own and Microsoft's, by the signature. Among the programs only what belongs to Windows itself: OneDrive or
    /// Teams are programs like any other to somebody who looks for what to turn off.
    /// </summary>
    public bool IsWindows => _signatureStatus is null ? GuessWindows() : IsMicrosoftBootDriver || IsPlainMicrosoft && (Table != StartupTab.SignIn || IsPartOfWindows);

    /// <summary>
    /// Defender's own boot driver: its certificate is the one of every antivirus program, so the file has to say whose it is.
    /// Not for drivers of hardware, which anybody can send in with any name in the file.
    /// </summary>
    private bool IsMicrosoftBootDriver => _isEarlyLaunch && Now.Company == "Microsoft Corporation";

    /// <summary>Until the signature is read: the folder of a task, the place of a file and the maker it names.</summary>
    private bool GuessWindows() => !Entry.Suspicious && (Entry.Kind == StartupKind.LogonTask ? StartupScanner.IsWindowsTask(Entry.Target)
        : ServiceRow.IsWindowsService(null, Entry.ImagePath) && Now.Company?.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) != false);

    private bool IsPartOfWindows => Entry.ImagePath is null || StartupScanner.IsWindowsTask(Entry.Target) || ServiceRow.IsWindowsService(null, Entry.ImagePath);

    public bool IsFromOthers => _signatureStatus is not null && !IsMicrosoft && !IsPlainMicrosoft && !IsMicrosoftBootDriver;

    public bool? IsRunning => Task is { } task ? task.Task.State == ScheduledTaskState.Running : Now.Running;

    public bool IsAutomatic => Table switch
    {
        StartupTab.SignIn => Entry.Enabled is null || IsOn,
        StartupTab.Tasks => IsOn && Task?.Task.Triggers.Any(t => t.Enabled) == true,
        // Every driver of the list loads with Windows, and what the other places do is not one thing.
        _ => false,
    };

    public bool IsTurnedOff => Entry.Enabled is not null && !IsOn;

    public bool LacksSignature => _signatureStatus is SignatureStatus.Unsigned or SignatureStatus.Invalid;

    public string? File => Entry.ImagePath;

    string IStartRow.SearchWords => SearchWords;

    public string? ReportUrl => VirusTotalUrl;

    public (Hive Hive, string Path)? RegistryKey => Location.Split('\\', 2) switch
    {
        ["HKLM", var path] => (Hive.Machine, path),
        ["HKCU", var path] => (Hive.User, path),
        // What Windows shows as HKEY_CLASSES_ROOT is mostly the machine's list.
        ["HKCR", var path] => (Entry.Hive == Hive.User ? Hive.User : Hive.Machine, @"SOFTWARE\Classes\" + path),
        _ => null,
    };

    /// <summary>Why there is no switch. Drivers and most of the other places have none at all, which the line over their table says once.</summary>
    public string? LockReason => IsOwnTask ? Loc.Instance["Startup_OwnTaskTip"] : CanToggle || Entry.Enabled is null ? null : ReadOnlyTip;

    /// <summary>The kind of place, or for the programs what starts them.</summary>
    private string StartedBy => Entry.Kind == StartupKind.RunKey ? Loc.Instance["Start_FromRunKey"] : SimpleKindText.Length > 0 ? SimpleKindText : KindText;

    private string? Maker => _signatureStatus is null ? null
        : _publisher ?? (IsHardwareSigned ? Now.Company ?? Capital(Loc.Instance["Startup_HardwareVendorLine"]) : null);

    public string? Cell(StartColumn column) => column switch
    {
        StartColumn.Name => DisplayName,
        StartColumn.Publisher => Maker,
        StartColumn.Signature => SignatureCell,
        StartColumn.VirusTotal => VirusTotalText,
        StartColumn.About => Table switch
        {
            StartupTab.SignIn => AboutText,
            StartupTab.Tasks => AboutText ?? Task?.Task.Description ?? Command,
            StartupTab.Advanced => Command,
            _ => null,
        } is { Length: > 0 } about ? about.ReplaceLineEndings(" ") : null,
        StartColumn.Place => Table switch
        {
            // As Task Scheduler writes it: \ alone for the top folder.
            StartupTab.Tasks => Task?.Folder.TrimEnd('\\') is { } folder ? folder.Length == 0 ? @"\" : folder : null,
            StartupTab.Drivers => Path.GetFileName(File),
            StartupTab.Advanced => KindText,
            _ => null,
        },
        StartColumn.Start => Table switch
        {
            StartupTab.SignIn => StartedBy,
            StartupTab.Tasks => Task?.TriggerText(Loc.Instance.Language, DateText.Region),
            StartupTab.Drivers => Now.Start is { } start ? Labels.Current.Get(Loc.Instance.Language, $"serviceStart.{start}") : null,
            _ => null,
        },
        StartColumn.Last => Date(Task?.Task.LastRun),
        StartColumn.Next => Date(Task?.Task.NextRun),
        StartColumn.State => IsRunning switch
        {
            true => Capital(Loc.Instance["Svc_Running"]),
            false when Table == StartupTab.Drivers => Capital(Loc.Instance["Svc_Stopped"]),
            _ => null,
        },
        StartColumn.Impact => Now.Impact is { } impact ? Loc.Instance[$"Impact_{impact}"] : null,
        _ => null,
    };

    private string? SignatureCell => _signatureStatus is null || Entry.ImagePath is null ? null : ExportSignatureText;

    private static string? Date(DateTime? at) => at is { } time ? DateText.DateAndClock(time) : null;

    public object? SortValue(StartColumn column) => column switch
    {
        StartColumn.Impact => Now.Impact,
        StartColumn.Last => Task?.Task.LastRun,
        StartColumn.Next => Task?.Task.NextRun,
        StartColumn.On => Entry.Enabled is null ? null : IsOn,
        _ => Cell(column),
    };

    public bool Matches(string words) =>
        Name.Contains(words, StringComparison.CurrentCultureIgnoreCase) || DisplayName.Contains(words, StringComparison.CurrentCultureIgnoreCase)
        || Command?.Contains(words, StringComparison.OrdinalIgnoreCase) == true || File?.Contains(words, StringComparison.OrdinalIgnoreCase) == true
        || Location.Contains(words, StringComparison.OrdinalIgnoreCase)
        || Task?.Actions.Any(a => a.Command?.Contains(words, StringComparison.OrdinalIgnoreCase) == true) == true
        || KindText.Contains(words, StringComparison.CurrentCultureIgnoreCase) || PublisherText.Contains(words, StringComparison.CurrentCultureIgnoreCase)
        || Maker?.Contains(words, StringComparison.CurrentCultureIgnoreCase) == true
        || AboutText?.Contains(words, StringComparison.CurrentCultureIgnoreCase) == true
        || Task?.Task.Description?.Contains(words, StringComparison.CurrentCultureIgnoreCase) == true
        || AttentionTags.Any(t => t.Text.Contains(words, StringComparison.CurrentCultureIgnoreCase));

    IEnumerable<string> IStartRow.Explanation
    {
        get
        {
            if (AboutText is { } about) yield return about;
            else if (IsUnknown) yield return Loc.Instance["Startup_NoDescription"];
            // What the task's author wrote about it says more than nothing, and beside the catalog's words nothing new.
            if (AboutText is null && Task?.Task.Description is { Length: > 0 } description) yield return description;
            foreach (var tag in AttentionTags) yield return $"{tag.Text}: {tag.Tip}";
            if (Table == StartupTab.Drivers) yield return Loc.Instance["Startup_DriversHint"];
        }
    }

    IEnumerable<StartFact> IStartRow.Facts
    {
        get
        {
            StartFact? Fact(string head, string? text, bool isCode = false) => text is { Length: > 0 } ? new StartFact(Loc.Instance[head], text, isCode) : null;
            return new[]
            {
                Fact("Start_HeadPublisher", Maker ?? (_signatureStatus is null ? null : PublisherText)),
                Fact("Start_HeadSignature", SignatureCell),
                Fact("Start_HeadVirusTotal", VirusTotalText),
                Fact("Start_HeadImpact", Cell(StartColumn.Impact) is { } impact ? Loc.Instance.Format("Start_ImpactMeasured", impact) : null),
                Fact("Start_HeadFrom", Table is StartupTab.SignIn or StartupTab.Advanced ? KindText : null),
                Fact(Table == StartupTab.Drivers ? "Start_HeadStart" : "Start_HeadWhen", Table is StartupTab.Drivers or StartupTab.Tasks ? Cell(StartColumn.Start) : null),
                Fact("Start_HeadState", Cell(StartColumn.State)),
                Fact("Start_HeadLast", Cell(StartColumn.Last)),
                Fact("Start_HeadNext", Cell(StartColumn.Next)),
                Fact("Start_FactAuthor", Task?.Task.Author),
                Fact("Start_HeadRuns", Command, isCode: true),
                // A task with several actions runs each of them, and only the one that needs a look stands in the row.
                Fact("Start_FactAlsoRuns", Task is { Actions.Count: > 1 } task ? string.Join("; ", task.Actions.Select(a => a.Command).Where(c => c is not null && c != Command)) : null, isCode: true),
                Fact("Start_HeadFile", File, isCode: true),
                Fact("Start_Location", LocationShown ?? Location, isCode: true),
            }.OfType<StartFact>();
        }
    }
}
