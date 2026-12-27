using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;

namespace Optimizer.App.ViewModels;

/// <summary>
/// What the details pane calls the row it explains: in the simple view everyday words with what somebody will notice, in the
/// full view the exact name. The other name stands under it in both, so a row of a list, a search result and a guide on the
/// web are recognized as the same thing.
/// </summary>
/// <param name="Other">The second name; null when there is only one.</param>
/// <param name="Notice">What somebody will notice; the simple view only.</param>
public sealed record PaneName(string Title, string? Other = null, string? Notice = null)
{
    public static PaneName Of(InspectorItem item, bool fullView, string lang)
    {
        var plain = item switch
        {
            TweakItemViewModel t => PlainTexts.Of(t.Tweak.Id, lang),
            // The everyday name of a check says what is wrong ("Your monitor runs slower than it can"): not when nothing is.
            FindingItemViewModel f when CheckResults.Of(f.Finding, CatalogData.Current.Guide) is CheckResult.Problem or CheckResult.Note => PlainTexts.Of(f.Finding.Id, lang),
            _ => null,
        };
        return plain is null ? new PaneName(item.Title)
            : fullView ? new PaneName(item.Title, plain.Title)
            : new PaneName(plain.Title, item.Title, plain.Notice);
    }

    /// <summary>For the clipboard: both names.</summary>
    public string Text => Other is null ? Title : $"{Title}{Environment.NewLine}{Other}";
}
