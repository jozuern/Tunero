using System.Text.RegularExpressions;
using Optimizer.App.ViewModels;

namespace Optimizer.App.Views;

/// <summary>
/// WPF's binding messages as the smoke run counts them (App.Smoke.cs): without the hash codes, so a list's rows give one
/// message, and without those WPF also writes for bindings that work. Each exception is as narrow as it can be told:
/// everything else is a binding to something that is not there.
/// </summary>
internal static partial class BindingMessages
{
    /// <summary>
    /// Lists with rows of several types that reuse their containers. A container that gets a row of another type is asked with
    /// its old template once, before it takes the new one, and each binding of the old template finds nothing on the new row.
    /// Known only when another type of the same list has the property: one that is gone from all of them is an error.
    /// </summary>
    private static readonly Type[][] MixedLists =
    [
        [typeof(TweakGroupRow), typeof(TweakItemViewModel)],
        [typeof(AppRow), typeof(AppsListHead), typeof(AppsListFoot)],
        [typeof(PowerGroupRow), typeof(PowerSettingRow)],
        [typeof(StartGroup), typeof(StartLine)],
    ];

    /// <summary>The message to report, or null when the binding works.</summary>
    public static string? Problem(string message)
    {
        // An element that is not in the tree yet: a page laid out ahead of its first visit, an icon that sits in its button's
        // property until the button's template takes it, a reused container. WPF looks again when it is.
        if (AncestorMissing().IsMatch(message)) return null;
        // A transform inside a template (the bars that grow from their left end): it gets its data context with the element.
        if (message.StartsWith("Cannot find governing FrameworkElement", StringComparison.Ordinal) && message.Contains("target element is 'ScaleTransform'", StringComparison.Ordinal)) return null;
        if (PropertyMissing().Match(message) is { Success: true } missing && MixedLists.Any(list => list.Any(t => t.Name == missing.Groups["type"].Value)
                && list.Any(t => t.Name != missing.Groups["type"].Value && t.GetProperty(missing.Groups["name"].Value) is not null)))
            return null;
        if (ResourceMissing().Match(message) is { Success: true } resource && TableList.IsOwnResource(resource.Groups["key"].Value)) return null;
        return HashCode().Replace(message, "");
    }

    /// <summary>Only the containers every element of the window ends up in: any other ancestor can be missing for good.</summary>
    [GeneratedRegex(@"^Cannot find source for binding with reference 'RelativeSource FindAncestor, AncestorType='System\.Windows\.(Controls\.UserControl|Window)', AncestorLevel='1''")]
    private static partial Regex AncestorMissing();

    [GeneratedRegex(@"^BindingExpression path error: '(?<name>\w+)' property not found on 'object' ''(?<type>\w+)'")]
    private static partial Regex PropertyMissing();

    [GeneratedRegex(@"^Resource not found; ResourceKey='(?<key>\w+)'")]
    private static partial Regex ResourceMissing();

    [GeneratedRegex(@" \(HashCode=-?\d+\)")]
    private static partial Regex HashCode();
}
