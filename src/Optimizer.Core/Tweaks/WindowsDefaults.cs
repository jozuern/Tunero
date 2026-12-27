using Optimizer.Core.Actions;

namespace Optimizer.Core.Tweaks;

/// <summary>What a setting reads next to Windows' own default.</summary>
public enum DefaultMatch
{
    /// <summary>Windows ships it this way, or nothing is set at all.</summary>
    Same,
    Different,
    /// <summary>No source states the default.</summary>
    Unknown,
}

/// <summary>
/// "Set back to Windows default" for a setting that Windows, a policy or another tool set, so Tunero has no original
/// value to restore: the values as Windows ships them (<see cref="RegistryAction.WindowsDefault"/>), written as one
/// change with the normal confirmation and backup, undone on the Changes page like any other. Only a tweak whose every
/// action has a sourced default offers it: deleting a value is not the default for many settings.
/// </summary>
public static class WindowsDefaults
{
    public const string Prefix = "default.";

    public static string IdFor(string tweakId) => Prefix + tweakId;

    public static bool IsDefaultId(string id) => id.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>The tweak whose setting the change writes, whichever of the two it is.</summary>
    public static string TweakIdOf(string id) => IsDefaultId(id) ? id[Prefix.Length..] : id;

    /// <summary>Every action of the tweak has a Windows default with a source.</summary>
    public static bool Offers(TweakDefinition t) =>
        !t.Hidden && !IsDefaultId(t.Id) && t.Actions.Count > 0 && t.Actions.All(a => a is RegistryAction { WindowsDefault: not null });

    /// <summary>The change that writes the defaults of <paramref name="t"/>; null when it has none for some action.</summary>
    public static TweakDefinition? Build(TweakDefinition t)
    {
        if (!Offers(t)) return null;
        var actions = t.Actions.Cast<RegistryAction>().Select(a => a.ToWindowsDefault()!).ToList();
        return new TweakDefinition
        {
            Id = IdFor(t.Id),
            Docs = t.DocId,
            Category = t.Category,
            Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
            Risk = t.Risk,
            BootCritical = t.BootCritical,
            Restart = t.Restart,
            SignOut = t.SignOut,
            Scope = t.Scope,
            AppliesTo = t.AppliesTo,
            Hidden = true,
            Actions = [.. actions],
            Sources = [.. t.Actions.Cast<RegistryAction>().Select(a => a.WindowsDefault!.Source).Distinct(StringComparer.Ordinal)],
        };
    }

    /// <summary>
    /// The values <paramref name="actions"/> read now next to Windows' defaults. One that differs is enough: somebody set it.
    /// Only registry values can be compared; a service, a power plan or a boot option stays <see cref="DefaultMatch.Unknown"/>.
    /// </summary>
    public static DefaultMatch Compare(IEnumerable<TweakAction> actions, ActionContext c)
    {
        var all = actions.Select(a => a is RegistryAction r ? r.CompareWithDefault(c) : DefaultMatch.Unknown).ToList();
        return all.Contains(DefaultMatch.Different) ? DefaultMatch.Different : all.Contains(DefaultMatch.Unknown) ? DefaultMatch.Unknown : DefaultMatch.Same;
    }

    /// <summary>The sources of the defaults of <paramref name="t"/>, for the details pane.</summary>
    public static IReadOnlyList<string> SourcesOf(TweakDefinition t) =>
        [.. t.Actions.OfType<RegistryAction>().Select(a => a.WindowsDefault?.Source).OfType<string>().Distinct(StringComparer.Ordinal)];
}
