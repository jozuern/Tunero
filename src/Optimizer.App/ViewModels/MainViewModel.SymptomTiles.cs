using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>A tile of "Does something bother you?": what the user notices, in their words.</summary>
/// <param name="Id">The symptom in Data/symptoms.json it leads to.</param>
public sealed record SymptomTile(string Id, SymbolRegular Symbol, string Title)
{
    // What screen readers announce for this item in a list.
    public override string ToString() => Title;
}

/// <summary>The six complaints on the Overview, for who comes with one and not with a check's name.</summary>
public sealed partial class MainViewModel
{
    private static readonly Dictionary<string, SymbolRegular> SymptomSymbols = new()
    {
        ["gamesStutter"] = SymbolRegular.Games24, ["slowPc"] = SymbolRegular.TopSpeed24, ["slowStart"] = SymbolRegular.Power24, ["driveFull"] = SymbolRegular.HardDrive20,
        ["loudOrHot"] = SymbolRegular.Temperature24, ["crashes"] = SymbolRegular.ErrorCircle24, ["batteryEmptiesFast"] = SymbolRegular.Battery524, ["tooManyPrompts"] = SymbolRegular.Alert24,
    };

    /// <summary>Six of them, the everyday ones first; the one about games comes first where the PC is for games, and not at all elsewhere.</summary>
    internal static IReadOnlyList<string> SymptomsFor(string goal, bool laptop) => goal == "gaming"
        ? ["gamesStutter", "slowPc", "slowStart", "driveFull", "loudOrHot", "crashes"]
        : ["slowPc", "slowStart", "driveFull", "loudOrHot", "crashes", laptop ? "batteryEmptiesFast" : "tooManyPrompts"];

    public IReadOnlyList<SymptomTile> SymptomTiles { get; private set; } = [];

    private void BuildSymptomTiles()
    {
        var known = CatalogData.Current.Symptoms.Symptoms.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var tiles = SymptomsFor(_state.Usage.Goal, Profile?.IsLaptop == true).Where(known.Contains).Select(id => new SymptomTile(id, SymptomSymbols[id], Loc.Instance[$"SymptomTile_{id}"])).ToList();
        // The same ones stay: a tile that has the keyboard focus keeps it.
        if (tiles.SequenceEqual(SymptomTiles)) return;
        SymptomTiles = tiles;
        OnPropertyChanged(nameof(SymptomTiles));
    }

    /// <summary>A tile: the place where problems are fixed, with this one chosen.</summary>
    public IRelayCommand<string> OpenSymptomsCommand => field ??= new RelayCommand<string>(_ => OpenPlace(Views.Place.Fix));
}
