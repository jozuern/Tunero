using Optimizer.App.Services;
using Optimizer.Core.Catalog;

namespace Optimizer.App.ViewModels;

/// <summary>
/// The details of a popular tweak Tunero leaves out: why, with the page that lists the sources. The search finds it. A click
/// opened the list on GitHub, where nobody saw which of its many rows was the answer.
/// </summary>
public sealed class LeftOutDetails : InspectorItem
{
    internal LeftOutDetails(NotIncludedEntry entry, string url)
    {
        var lang = Loc.Instance.Language;
        Id = entry.Id;
        Title = entry.TitleIn(lang);
        (Status, StatusText) = ("Info", Loc.Instance["Search_NotIncluded"]);
        MarkdownFactory = () => $"{entry.ReasonIn(lang)}\n\n[{Loc.Instance["LeftOut_Sources"]}]({url})";
    }

    public string Id { get; }

    public override string Key => "leftout:" + Id;

    /// <summary>The entry with this id in the language of the window now; null for one that is not in the list.</summary>
    internal static LeftOutDetails? Of(string? id) =>
        CatalogData.Current.NotIncluded is var list && list.Entries.FirstOrDefault(e => e.Id == id) is { } entry ? new LeftOutDetails(entry, list.Url) : null;
}
