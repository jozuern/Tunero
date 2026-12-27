using CommunityToolkit.Mvvm.ComponentModel;

namespace Optimizer.App.ViewModels;

/// <summary>One choice in a row of filters over a list ("Not set 181").</summary>
public sealed class Chip(string key) : ObservableObject
{
    public string Key { get; } = key;

    public string Name { get; private set; } = key;

    /// <summary>How many rows of the list it leaves; null while that is not known.</summary>
    public int? Count { get; private set; }

    public bool IsShown { get; private set; } = true;

    internal void Show(string name, int? count, bool shown)
    {
        if ((name, count, shown) == (Name, Count, IsShown)) return;
        (Name, Count, IsShown) = (name, count, shown);
        OnPropertyChanged("");
    }

    // What screen readers announce for this item in a list.
    public override string ToString() => Count is { } n ? $"{Name}, {n}" : Name;
}

/// <summary>
/// The filters over a list of which one is always chosen, each with how many rows it leaves (style ChipList). The chips stay
/// the same objects while their words and numbers change, so the choice and the keyboard focus stay where they are.
/// </summary>
public sealed class ChipRow : ObservableObject
{
    private readonly Action _chosen;
    private Chip _selected;

    /// <param name="keys">The filters from left to right; the first one is chosen.</param>
    /// <param name="chosen">Another one was chosen: the list shows other rows now.</param>
    public ChipRow(IEnumerable<string> keys, Action chosen)
    {
        All = [.. keys.Select(k => new Chip(k))];
        _selected = All[0];
        _chosen = chosen;
    }

    public IReadOnlyList<Chip> All { get; }

    /// <summary>Bound two-way to the list of the chips, which says null for a moment while it is built.</summary>
    public Chip? Selected
    {
        get => _selected;
        set
        {
            if (value is null || value == _selected) return;
            _selected = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Key));
            _chosen();
        }
    }

    /// <summary>What is chosen; set by a link that leads to one of them.</summary>
    public string Key
    {
        get => _selected.Key;
        set => Selected = this[value];
    }

    public Chip this[string key] => All.First(c => c.Key == key);

    /// <summary>
    /// The words and the number of one filter. One that leaves nothing can go (<paramref name="hideEmpty"/>), but not while it
    /// is the chosen one: the list would be empty without a reason.
    /// </summary>
    public void Show(string key, string name, int? count = null, bool hideEmpty = false) =>
        this[key].Show(name, count, !hideEmpty || count != 0 || key == Key);
}
