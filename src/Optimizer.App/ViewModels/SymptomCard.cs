using CommunityToolkit.Mvvm.Input;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>One symptom in the list to choose from; an empty id: nothing chosen.</summary>
public sealed record SymptomEntry(string Id, string Title)
{
    // What screen readers announce for this item in a combo box.
    public override string ToString() => Title;
}

/// <summary>A test, a tool, a tweak or a page that has to do with a symptom.</summary>
public sealed record SymptomStepRow(SymbolRegular Icon, string Title, string? Detail, IRelayCommand Open)
{
    public override string ToString() => Title;
}

/// <summary>What Tunero has for a symptom: this PC's results first, then what can be measured, opened and changed. It names no cause.</summary>
/// <param name="Sentence">The symptom in one sentence, so the reader sees whether it is theirs.</param>
/// <param name="ResultsText">How the checks for it came out here; null when it has none or the scan is not done yet.</param>
/// <param name="Results">The results to look at, with their buttons.</param>
/// <param name="PassedText">How many of its checks found nothing; null for none.</param>
/// <param name="PassedNames">Which ones, behind the info button.</param>
/// <param name="UnreadText">The checks that could not answer; null for none.</param>
public sealed record SymptomCard(string Sentence, string? ResultsText, IReadOnlyList<FindingItemViewModel> Results, string? PassedText, string? PassedNames, string? UnreadText,
    IReadOnlyList<SymptomStepRow> Steps);
