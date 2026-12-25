using System.Text.RegularExpressions;
using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;

namespace Optimizer.App.ViewModels;

/// <summary>Where the button of a result leads.</summary>
public enum StepKind { Page, Settings, Program, Link, Bios, Steps }

/// <summary>What the buttons depend on beside the result itself: which of the makers' programs are installed, and whether this PC can restart into its BIOS.</summary>
public sealed record StepFacts(Func<GuideProgram, ProgramStart?> FindProgram, bool CanOpenBios)
{
    public static readonly StepFacts None = new(_ => null, false);
}

/// <summary>
/// The guide's next step (Catalog/Data/findings.json) as a button of a result on this PC. An address is a page of Windows
/// Settings or a web page the catalog names, never something read from the PC. A step that is not possible here (the
/// program is not installed, no address is known) falls back to the steps on the result's page.
/// </summary>
/// <param name="RowText">The short text on the row, where the button has a narrow column; null: no button there.</param>
/// <param name="PaneText">The text in the details; null where the details already show what the button would open.</param>
/// <param name="Target">The address; empty for every other kind.</param>
public sealed partial record NextStepButton(StepKind Kind, string? RowText, string? PaneText, string Target = "", Page? Page = null, int? Tab = null, ProgramStart? Program = null)
{
    /// <summary>What the step is called in full.</summary>
    public string Label => PaneText ?? RowText ?? "";

    /// <summary>What a screen reader says for the row's button, before the row's title. Of a BIOS setting the row shows the steps, and only the details restart into it.</summary>
    public string RowLabel => Kind == StepKind.Bios ? RowText ?? "" : Label;

    public static NextStepButton? For(Finding finding, CatalogData catalog, StepFacts facts)
    {
        if (catalog.Guide.For(finding) is not { } entry) return finding.Status == FindingStatus.Problem ? Steps() : null;
        // "Show the steps" is for problems: on every note it would make a button of a line that is only worth a look.
        return entry.Next is { } next && Lead(next, finding, catalog, facts) is { } lead ? lead : finding.Status == FindingStatus.Problem ? Steps() : null;
    }

    private static NextStepButton Steps() => new(StepKind.Steps, Loc.Instance["Step_ShowSteps"], null);

    private static NextStepButton? Lead(NextStep next, Finding finding, CatalogData catalog, StepFacts facts)
    {
        var l = Loc.Instance;
        if (next.Page is { } name)
            return Views.PageRegistry.Named(name) is { } page
                ? new(StepKind.Page, l["Fix_OpenPage"], l["Fix_OpenPage"], Page: page.Id, Tab: next.Tab is { } tab ? page.Tabs?.TabOf(tab) : null) : null;
        if (next.Settings is { } settings)
            return SettingsAddress().IsMatch(settings) ? new(StepKind.Settings, l["Step_SettingsRow"], l["Step_Settings"], settings) : null;
        if (next.Program is { } program)
            return facts.FindProgram(program) is { } start ? new(StepKind.Program, l[$"Step_{program}Row"], l[$"Step_{program}"], Program: start) : null;
        if (next.Link is { } link)
            return Address(link, finding, catalog) is { } address
                ? new(StepKind.Link, l[link == Core.Docs.CommonParams.SupportUrl ? "Step_SupportRow" : "Step_LinkRow"], l[link == Core.Docs.CommonParams.SupportUrl ? "Step_Support" : "Step_Link"], address)
                : null;
        if (BiosVisit.Of(finding, catalog.Guide) is { Count: > 0 } settingsInBios)
        {
            var steps = finding.Status == FindingStatus.Problem ? l["Step_ShowSteps"] : null;
            // A new version is downloaded before the visit. Every other setting is changed in the BIOS itself: the row leads to
            // the steps first, because they name the setting and the BIOS shows no page of this app.
            return settingsInBios is ["update"]
                ? Address(Core.Docs.CommonParams.SupportUrl, finding, catalog) is { } downloads ? new(StepKind.Link, l["Step_SupportRow"], l["Step_BiosDownloads"], downloads) : null
                : new(StepKind.Bios, steps, facts.CanOpenBios ? l["Step_Bios"] : null);
        }
        return null;
    }

    /// <summary>
    /// The web address of a step: written in the guide, or a value of the result. A value is only taken when the catalog
    /// has an address on the same host, so nothing a file or a device of this PC says can be opened.
    /// </summary>
    internal static string? Address(string link, Finding finding, CatalogData catalog)
    {
        var fromResult = !link.StartsWith("https://", StringComparison.Ordinal);
        var address = fromResult ? finding.Params.GetValueOrDefault(link, "") : link;
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return null;
        return !fromResult || catalog.LinkHosts.Contains(uri.Host) ? uri.AbsoluteUri : null;
    }

    [GeneratedRegex("^ms-settings:[a-z-]+$")]
    private static partial Regex SettingsAddress();
}
