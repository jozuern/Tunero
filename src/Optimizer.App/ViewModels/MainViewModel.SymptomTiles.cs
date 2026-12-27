using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Wpf.Ui.Controls;
using Symptom = Optimizer.Core.Catalog.Symptom;

namespace Optimizer.App.ViewModels;

/// <summary>A tile of "Does something bother you?": what the user notices, in their words.</summary>
/// <param name="Id">The symptom in Data/symptoms.json it leads to.</param>
public sealed record BotherTile(string Id, SymbolRegular Symbol, string Title)
{
    // What screen readers announce for this item in a list.
    public override string ToString() => Title;
}

/// <summary>The six complaints on the Overview, for who comes with one and not with a check's name.</summary>
public sealed partial class MainViewModel
{
    /// <summary>Six of them, the everyday ones first; the one about games comes first where the PC is for games, and not at all elsewhere.</summary>
    internal static IReadOnlyList<string> SymptomsFor(string goal, bool laptop) => goal == "gaming"
        ? ["gamesStutter", "slowPc", "slowStart", "driveFull", "loudOrHot", "crashes"]
        : ["slowPc", "slowStart", "driveFull", "loudOrHot", "crashes", laptop ? "batteryEmptiesFast" : "tooManyPrompts"];

    public IReadOnlyList<BotherTile> SymptomTiles { get; private set; } = [];

    private void BuildSymptomTiles()
    {
        var tiles = SymptomsFor(_state.Usage.Goal, Profile?.IsLaptop == true).Select(CatalogData.Current.Symptoms.Get).OfType<Symptom>()
            .Select(s => new BotherTile(s.Id, Enum.Parse<SymbolRegular>(s.Icon), Loc.Instance[$"SymptomTile_{s.Id}"])).ToList();
        // The same ones stay: a tile that has the keyboard focus keeps it.
        if (tiles.SequenceEqual(SymptomTiles)) return;
        SymptomTiles = tiles;
        OnPropertyChanged(nameof(SymptomTiles));
    }
}
