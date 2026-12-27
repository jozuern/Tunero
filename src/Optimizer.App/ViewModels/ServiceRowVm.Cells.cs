using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Actions;
using Optimizer.Core.Docs;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>What a service shows in the columns of the table (<see cref="StartTable"/>) and in its details.</summary>
public sealed partial class ServiceRowVm : IStartRow
{
    internal static string KeyOf(string service) => $"service:{service}";

    /// <summary>As the list of everything that starts has it, so a comparison with a snapshot finds the row.</summary>
    public string Key => KeyOf(Row.Name);

    public bool IsDimmed => IsTurnedOff;
    public bool IsWindows => Row.IsWindows;

    public bool IsFromOthers => Row.Signature is { IsMicrosoft: false } signature && !(signature.Status == SignatureStatus.NotFound && Row.IsWindows);

    public bool? IsRunning => Row.Running;
    public bool IsAutomatic => Row.Start is ServiceStart.Automatic or ServiceStart.AutomaticDelayed;
    public bool IsTurnedOff => Row.Start == ServiceStart.Disabled;
    public bool LacksSignature => Row.Signature?.Status is SignatureStatus.Unsigned or SignatureStatus.Invalid;
    public bool NeedsAttention => LacksSignature;
    public bool IsNew { get; set; }

    public string? File => Row.File;
    public string Location => $@"HKLM\{RegistryKey!.Value.Path}";
    public (Hive Hive, string Path)? RegistryKey => (Hive.Machine, $@"SYSTEM\CurrentControlSet\Services\{Row.Name}");

    public string SearchWords => string.Join(" ", new[] { Row.Name, Row.DisplayName == Row.Name ? null : Row.DisplayName, Maker }.Where(w => !string.IsNullOrWhiteSpace(w)));

    public string? LockReason => IsLocked ? LockTip : null;

    /// <summary>What the catalog knows about it; why a protected one stays is not what it is for.</summary>
    private string? CatalogNote => Row.Protection is null ? Note : null;

    /// <summary>A driver's maker signs through Microsoft: the certificate names Microsoft, which did not make the file.</summary>
    private string? Maker => Row.Signature is { IsDriverSigning: true } ? Company ?? StartupRow.Capital(Loc.Instance["Startup_HardwareVendorLine"]) : Row.Signature?.Publisher;

    /// <summary>Who made the file, by its own words: read only where Microsoft signed it for its maker.</summary>
    internal string? Company { get; init; }

    private string? _virusTotal;

    public string? ReportUrl { get; private set; }

    public void ShowVirusTotal(VirusTotalResult result, string lang) => (_virusTotal, ReportUrl) = (StartupRow.VirusTotalWords(result, lang), StartupRow.ReportOf(result));

    private string? SignatureCell => Row.Signature is { } signature && Row.File is not null ? Labels.Current.Get(Loc.Instance.Language, $"signature.{signature.Status}") : null;

    public string? Cell(StartColumn column) => column switch
    {
        StartColumn.Name => DisplayName,
        StartColumn.About => (CatalogNote ?? Description)?.ReplaceLineEndings(" "),
        StartColumn.Place => Row.Name,
        StartColumn.Start => Row.Start is { } start ? Labels.Current.Get(Loc.Instance.Language, $"serviceStart.{start}") : null,
        StartColumn.Publisher => Maker,
        StartColumn.State => StartupRow.Capital(Loc.Instance[Row.Running ? "Svc_Running" : "Svc_Stopped"]),
        StartColumn.Signature => SignatureCell,
        StartColumn.VirusTotal => _virusTotal,
        _ => null,
    };

    /// <summary>By start type from "with Windows" to "never", not by the alphabet.</summary>
    public object? SortValue(StartColumn column) => column == StartColumn.Start ? Row.Start is { } start ? ServiceManager.StartTypes.ToList().IndexOf(start) : null : Cell(column);

    public bool Matches(string words) =>
        DisplayName.Contains(words, StringComparison.CurrentCultureIgnoreCase) || Row.Name.Contains(words, StringComparison.OrdinalIgnoreCase)
        || Note?.Contains(words, StringComparison.CurrentCultureIgnoreCase) == true || Description?.Contains(words, StringComparison.CurrentCultureIgnoreCase) == true
        || Maker?.Contains(words, StringComparison.CurrentCultureIgnoreCase) == true || Row.File?.Contains(words, StringComparison.OrdinalIgnoreCase) == true;

    IEnumerable<string> IStartRow.Explanation
    {
        get
        {
            if (CatalogNote is { } note) yield return note;
            // Windows' own words, which the note does not repeat: named, because they are not Tunero's.
            if (Description is { Length: > 0 } description) yield return CatalogNote is null ? description : $"{Loc.Instance["Svc_FromWindows"]} {description}";
            if (ServiceDependencies.Text(Row.Dependents, Loc.Instance.Language) is { } dependents) yield return dependents;
            if (Row.HasStartTrigger) yield return Loc.Instance["Start_HasTrigger"];
            if (Row.PerUser) yield return Loc.Instance["Start_PerUser"];
            if (Row.KeepAdvised && Row.Protection is null) yield return Optimizer.Core.Catalog.CatalogData.Current.ProtectedServices.Advised.Text(Loc.Instance.Language);
        }
    }

    IEnumerable<StartFact> IStartRow.Facts
    {
        get
        {
            StartFact? Fact(string head, string? text, bool isCode = false) => text is { Length: > 0 } ? new StartFact(Loc.Instance[head], text, isCode) : null;
            return new[]
            {
                Fact("Start_HeadPublisher", Maker),
                Fact("Start_HeadSignature", SignatureCell),
                Fact("Start_HeadVirusTotal", _virusTotal),
                Fact("Start_HeadState", Cell(StartColumn.State)),
                Fact("Start_HeadStart", Cell(StartColumn.Start)),
                Fact("Start_HeadService", Row.Name, isCode: true),
                Fact("Start_HeadRuns", Row.ImagePath, isCode: true),
                Fact("Start_HeadFile", Row.File, isCode: true),
                Fact("Start_Location", Location, isCode: true),
            }.OfType<StartFact>();
        }
    }
}
