using CommunityToolkit.Mvvm.ComponentModel;

namespace Optimizer.App.ViewModels;

/// <summary>A row of a table, or a heading in it, as a screen reader says it; the list finds a row by its name when somebody types.</summary>
public interface ITableRow
{
    string RowName { get; }

    /// <summary>What the columns say, in one sentence each; null for nothing.</summary>
    string? RowHelp { get; }
}

/// <summary>A row with a box, for doing something with several rows at once.</summary>
public interface IPickRow : ITableRow
{
    /// <summary>False: the box is off, and its tooltip (<see cref="PickNote"/>) says why.</summary>
    bool CanPick { get; }

    bool IsPicked { get; set; }

    string? PickNote { get; }

    /// <summary>"Select Steam": the name of the box for screen readers.</summary>
    string PickLabel { get; }
}

/// <summary>The heading of a group in a list; it opens and closes the group.</summary>
public interface IGroupRow : ITableRow
{
    bool IsExpanded { get; }
}

/// <summary>
/// The order of a table: by one column up or down, or by none, which is the list's own order with its groups. One click on a
/// column's head sorts, the next turns the order round, the third goes back.
/// </summary>
public sealed class TableSort : ObservableObject
{
    public string? Key { get; private set; }

    public bool Descending { get; private set; }

    /// <summary>The order is another one now.</summary>
    public event EventHandler? Changed;

    public void By(string key, bool largestFirst = false)
    {
        if (Key != key) (Key, Descending) = (key, largestFirst);
        else if (Descending == largestFirst) Descending = !Descending;
        else (Key, Descending) = (null, false);
        OnPropertyChanged("");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        if (Key is null) return;
        (Key, Descending) = (null, false);
        OnPropertyChanged("");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The rows in this order. Rows that are equal keep the order they had, in both directions.</summary>
    /// <param name="value">What a column sorts by; null sorts last in both directions (no date, no size).</param>
    public IReadOnlyList<T> Order<T>(IEnumerable<T> rows, Func<T, string, object?> value)
    {
        if (Key is not { } key) return [.. rows];
        var keyed = rows.Select(r => (Row: r, Value: value(r, key))).ToList();
        var known = keyed.Where(k => k.Value is not null);
        var ordered = Descending ? known.OrderByDescending(k => k.Value, ByValue) : known.OrderBy(k => k.Value, ByValue);
        return [.. ordered.Concat(keyed.Where(k => k.Value is null)).Select(k => k.Row)];
    }

    private static readonly IComparer<object?> ByValue = Comparer<object?>.Create((a, b) =>
        a is string x && b is string y ? string.Compare(x, y, StringComparison.CurrentCultureIgnoreCase) : Comparer<object?>.Default.Compare(a, b));
}

/// <summary>
/// The picked rows of a list by their key: a search, a filter or a new read of the list builds new rows, and they take their
/// tick back. (The Tweaks page keeps its own, which also says what each pick is for.)
/// </summary>
public sealed class PickSet
{
    private readonly HashSet<string> _keys = new(StringComparer.OrdinalIgnoreCase);

    public int Count => _keys.Count;

    public bool Has(string key) => _keys.Contains(key);

    public event EventHandler? Changed;

    /// <summary>From a row's setter.</summary>
    public void Set(string key, bool on)
    {
        if (on ? _keys.Add(key) : _keys.Remove(key)) Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>After a new read: keys no row has any more are dropped (an uninstalled program, a deleted task).</summary>
    public void KeepOnly(IEnumerable<string> keys)
    {
        var before = _keys.Count;
        _keys.IntersectWith(keys);
        if (_keys.Count != before) Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear() => KeepOnly([]);
}
