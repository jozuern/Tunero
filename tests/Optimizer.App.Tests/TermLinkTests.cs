using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Optimizer.App.Services;
using Optimizer.Core.Docs;

namespace Optimizer.App.Tests;

/// <summary>The words an explanation page explains: which places are marked, and what the keyboard and a screen reader get. No tip opens here.</summary>
public sealed class TermLinkTests
{
    private const string Page = "## CSM and Secure Boot\nOpen **Boot > CSM** and turn off CSM. `TPM` is not text, and CSM stands here again.\n\n1. Turn on [Secure Boot](https://example.com/a) for the IOMMU.\n";

    [Fact]
    public void AWordIsExplainedAtItsFirstPlaceInTheText() => OnSta(() =>
    {
        var doc = MarkdownFlow.Render(Page, Brushes.Black, Brushes.Gray, Brushes.White, Brushes.Gray, _ => { },
            terms: new MarkdownFlow.PageTerms(TermCatalog.Current, "en", "G.access"));
        var links = Links(doc).ToList();
        // Not in the heading, not in the menu path, not in code, not inside a link, and only once.
        Assert.Equal(["CSM", "IOMMU"], links.Where(l => l.NavigateUri is null).Select(Text));
        var csm = links.First(l => Text(l) == "CSM");
        Assert.StartsWith("Open Boot > CSM and turn off CSM", new TextRange(doc.ContentStart, doc.ContentEnd).Text.Split('\n')[1], StringComparison.Ordinal);
        // Tab stops there, and a screen reader hears that the word has an explanation, and which.
        Assert.True(csm.Focusable);
        Assert.Contains("CSM", AutomationProperties.GetName(csm), StringComparison.Ordinal);
        Assert.NotEqual("CSM", AutomationProperties.GetName(csm));
        var text = TermCatalog.Current.Terms.Single(t => t.Id == "csm").Text["en"];
        Assert.Equal(text, AutomationProperties.GetHelpText(csm));
        Assert.Equal(text, ((TextBlock)((ToolTip)csm.ToolTip).Content).Text);
    });

    [Fact]
    public void WithoutTermsThePageIsPlainText() => OnSta(() =>
        Assert.DoesNotContain(Links(MarkdownFlow.Render(Page, Brushes.Black, Brushes.Gray, Brushes.White, Brushes.Gray, _ => { })), l => l.NavigateUri is null));

    private static string Text(Hyperlink link) => new TextRange(link.ContentStart, link.ContentEnd).Text;

    private static IEnumerable<Hyperlink> Links(System.Windows.FrameworkContentElement at) =>
        System.Windows.LogicalTreeHelper.GetChildren(at).OfType<System.Windows.FrameworkContentElement>().SelectMany(c => c is Hyperlink link ? [link] : Links(c));

    private static void OnSta(Action test)
    {
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                test();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        Assert.Null(error);
    }
}
