using Optimizer.Core.Actions;
using Optimizer.Core.Docs;

namespace Optimizer.Core.Services;

/// <summary>Windows' own services that are never changed here, and why (Catalog/Data/protected-services.json).</summary>
public sealed class ProtectedServiceCatalog
{
    public List<ServiceGroup> Groups { get; init; } = [];

    /// <summary>Not protected: services Microsoft advises to keep, named before a change.</summary>
    public ServiceGroup Advised { get; init; } = new();

    /// <summary>The group that protects the service, by the name of its template for a per-user service.</summary>
    public ServiceGroup? Find(string name) => Groups.FirstOrDefault(g => g.Has(ServiceManager.BaseName(name)));
}

public sealed class ServiceGroup : IBilingual
{
    public string Id { get; init; } = "";
    public string En { get; init; } = "";
    public string De { get; init; } = "";
    public List<string> Services { get; init; } = [];
    public List<string> Sources { get; init; } = [];

    public bool Has(string service) => Services.Contains(service, StringComparer.OrdinalIgnoreCase);
}

/// <summary>Why a service is not changed here.</summary>
/// <param name="Group">A group of protected-services.json, or null when this PC gives the reason.</param>
/// <param name="Reason">The reason read from this PC: a label key and the names in it.</param>
public sealed record ServiceProtection(ServiceGroup? Group, TargetText? Reason = null)
{
    public string Text(string lang) => Group?.Text(lang) ?? Labels.Current.Render(lang, Reason!);
}

/// <summary>A service that needs another one (<see cref="ServiceDependencies.Of"/>).</summary>
public sealed record ServiceDependent(string Name, string DisplayName, ServiceStart Start, bool Running)
{
    public bool StartsByItself => Start is ServiceStart.Boot or ServiceStart.System or ServiceStart.Automatic or ServiceStart.AutomaticDelayed;
}

/// <summary>Which services are protected on this PC.</summary>
public static class ServiceProtections
{
    /// <summary>
    /// The protected services by name: the ones of the catalog, the ones Windows itself does not let other programs
    /// change, the ones whose failure makes Windows start again, and everything one of these needs to start, read from
    /// the dependencies this PC has (a VPN or an antivirus can add one of its own to the network's services).
    /// </summary>
    public static IReadOnlyDictionary<string, ServiceProtection> Of(IReadOnlyList<ServiceConfig> configs, ProtectedServiceCatalog catalog)
    {
        var result = new Dictionary<string, ServiceProtection>(StringComparer.OrdinalIgnoreCase);
        var byName = configs.DistinctBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
        var open = new Queue<string>();
        void Protect(string name, ServiceProtection why)
        {
            if (result.TryAdd(name, why)) open.Enqueue(name);
        }
        foreach (var group in catalog.Groups)
            foreach (var name in group.Services) Protect(name, new ServiceProtection(group));
        foreach (var c in configs.Where(c => !c.IsDriver && !c.IsPerUserInstance))
        {
            if (c.LaunchProtected != 0) Protect(c.Name, new ServiceProtection(null, TargetText.Of("protected.byWindows")));
            else if (c.ErrorControl >= 2) Protect(c.Name, new ServiceProtection(null, TargetText.Of("protected.startup")));
        }
        while (open.TryDequeue(out var name))
        {
            if (!byName.TryGetValue(name, out var config)) continue;
            foreach (var needed in config.DependsOn ?? [])
                Protect(needed, new ServiceProtection(null, TargetText.Of("protected.neededBy", config.DisplayName ?? config.Name)));
        }
        return result;
    }
}

/// <summary>Which services need which, as this PC has them registered.</summary>
/// <param name="isRunning">Whether a service runs, by its name.</param>
public sealed class ServiceDependencies(IReadOnlyList<ServiceConfig> configs, Func<string, bool> isRunning)
{
    private readonly ILookup<string, ServiceConfig> _users = configs.Where(c => !c.IsPerUserInstance)
        .SelectMany(c => (c.DependsOn ?? []).Select(needed => (Needed: needed, User: c))).ToLookup(x => x.Needed, x => x.User, StringComparer.OrdinalIgnoreCase);

    private readonly ILookup<string, string> _instances = configs.Where(c => c.IsPerUserInstance).ToLookup(c => ServiceManager.BaseName(c.Name), c => c.Name, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Every service that needs <paramref name="service"/>, directly or through another one: those running now first, then
    /// those Windows starts by itself, then the rest, each part by name. Drivers in between count, but are not listed. A
    /// per-user service goes by its template: it runs when an instance of it does.
    /// </summary>
    public IReadOnlyList<ServiceDependent> Of(string service)
    {
        var found = new Dictionary<string, ServiceConfig>(StringComparer.OrdinalIgnoreCase);
        var open = new Queue<string>([service]);
        while (open.TryDequeue(out var next))
            foreach (var user in _users[next])
                if (!user.Name.Equals(service, StringComparison.OrdinalIgnoreCase) && found.TryAdd(user.Name, user)) open.Enqueue(user.Name);
        return found.Values.Where(c => !c.IsDriver)
            .Select(c => new ServiceDependent(c.Name, c.DisplayName ?? c.Name, c.Start, isRunning(c.Name) || _instances[c.Name].Any(isRunning)))
            .OrderByDescending(d => d.Running).ThenByDescending(d => d.StartsByItself).ThenBy(d => d.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>"These services need it and do not work without it: A, B, C and 4 more."; null when none does.</summary>
    public static string? Text(IReadOnlyList<ServiceDependent> dependents, string lang, int shown = 5)
    {
        if (dependents.Count == 0) return null;
        // One more than fits is named too: "and 1 more" takes as much room as the name.
        var named = dependents.Count <= shown + 1 ? dependents : dependents.Take(shown).ToList();
        var names = string.Join(", ", named.Select(d => d.DisplayName));
        return named.Count == dependents.Count
            ? Labels.Current.Render(lang, TargetText.Of("dependents.all", names))
            : Labels.Current.Render(lang, TargetText.Of("dependents.some", names, (dependents.Count - named.Count).ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }
}
