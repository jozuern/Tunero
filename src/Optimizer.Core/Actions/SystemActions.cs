using System.Globalization;

namespace Optimizer.Core.Actions;

/// <summary>Service start type by short name (never display name). Per-user services: use the template name.</summary>
public sealed class ServiceAction : TweakAction
{
    public string Name { get; init; } = "";
    public ServiceStart StartType { get; init; } = ServiceStart.Manual;

    /// <summary>
    /// Stops the service as well, so that turning it off counts now. Left alone when another running service needs it or it
    /// does not stop: Windows does not start it again at the next restart. Left out of backups and files when not set.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool StopNow { get; init; }

    public override string TargetKey => $"svc:{Name}".ToLowerInvariant();
    public override TargetText TargetLabel(ActionContext c) => TargetText.Of("target.service", Name);
    protected override bool UnreadIsMissing => true;

    private const string Kind = "service", RunningPart = "running", DelayedPart = "delayed";

    public override StoredValue Desired(ActionContext c) => new(true, Kind, StartType.ToString());

    /// <summary>
    /// The start type is the value. Whether the service ran and its delayed flag (which Windows keeps also for one on
    /// Manual) go along in the kind, "service;running=1;delayed=0": undo needs both, and neither makes a change of the
    /// start type look like another one.
    /// </summary>
    public override StoredValue? Read(ActionContext c)
    {
        if (c.Services.GetStartType(Name) is not { } start) return null;
        var kind = Kind;
        if (c.Services.IsRunning(Name) is { } running) kind += $";{RunningPart}={(running ? 1 : 0)}";
        if (c.Services.IsDelayed(Name) is { } delayed) kind += $";{DelayedPart}={(delayed ? 1 : 0)}";
        return new StoredValue(true, kind, start.ToString());
    }

    /// <summary>What the kind of a stored value says; null in backups of versions that did not record it.</summary>
    internal static bool? Part(StoredValue value, string name) =>
        value.Kind?.Split(';').FirstOrDefault(p => p.StartsWith(name + "=", StringComparison.Ordinal)) is { } part ? part.EndsWith('1') : null;

    public override void Apply(ActionContext c)
    {
        c.Services.SetStartType(Name, StartType);
        if (StopNow && c.Services.IsRunning(Name) != false && !c.Services.TryStop(Name))
            Logging.Log.Info("services", $"{Name} still runs; it is not started again at the next restart");
    }

    /// <summary>
    /// The start type, the delayed flag and whether it ran. Only what the change can have caused: a service that did not
    /// run is stopped only when Windows started it because it was set to Automatic since. Starting and stopping can fail
    /// for reasons of the service (a device is gone), and the start type is back then all the same. A service that was
    /// uninstalled since has nothing to restore (undo would otherwise fail on every attempt).
    /// </summary>
    public override void Restore(ActionContext c, StoredValue original)
    {
        if (c.Services.GetStartType(Name) is not { } changed) return;
        if (!original.Existed || !Enum.TryParse<ServiceStart>(original.Data, out var start)) return;
        c.Services.SetStartType(Name, start);
        if (Part(original, DelayedPart) is { } delayed && c.Services.IsDelayed(Name) is { } now && now != delayed) c.Services.SetDelayed(Name, delayed);
        var done = Part(original, RunningPart) switch
        {
            true when c.Services.IsRunning(Name) == false => c.Services.TryStart(Name),
            false when IsAutomatic(changed) && !IsAutomatic(start) && c.Services.IsRunning(Name) == true => c.Services.TryStop(Name),
            _ => true,
        };
        if (done) return;
        var ran = Part(original, RunningPart) == true;
        if (ran) c.NotStarted.Add(Name);
        Logging.Log.Info("services", $"{Name}: the start type is back, but it did not {(ran ? "start" : "stop")}");
    }

    private static bool IsAutomatic(ServiceStart start) => start is ServiceStart.Automatic or ServiceStart.AutomaticDelayed;
}

/// <summary>
/// A power setting on the active scheme, by GUID or powercfg alias (localization-safe). The engine fills in
/// <see cref="Scheme"/> with the active scheme when it expands the tweak, so each scheme gets its own backup entry:
/// applying the tweak again after switching plans backs up the new plan's original instead of losing it.
/// </summary>
public sealed class PowerSettingAction : TweakAction
{
    /// <summary>Without a plan of its own the setting goes to the active plan (unchanged when that cannot be read).</summary>
    public override IEnumerable<TweakAction> Expand(ExpansionContext x) => [Scheme is null && x.ActiveScheme is { } scheme ? For(scheme) : this];

    public string Subgroup { get; init; } = "";
    public string Setting { get; init; } = "";
    public uint? Ac { get; init; }
    public uint? Dc { get; init; }

    /// <summary>The scheme this action reads and writes; null in the catalog (the active scheme at expansion).</summary>
    public Guid? Scheme { get; init; }

    private Guid Sub => PowerAliases.Resolve(Subgroup);
    private Guid Set => PowerAliases.Resolve(Setting);

    [System.Text.Json.Serialization.JsonIgnore]
    internal Guid GroupId => Sub;

    [System.Text.Json.Serialization.JsonIgnore]
    internal Guid SettingId => Set;

    // Backups written before schemes were part of the key have no scheme; their key stays the same.
    public override string TargetKey => Scheme is { } s ? $"pwr:{s}:{Sub}:{Set}" : $"pwr:{Sub}:{Set}";

    /// <summary>
    /// The sides it writes (mains, battery) of the setting on its plan: a mains-only and a battery-only tweak of one
    /// setting do not conflict. Without a plan (an older backup, or the plan could not be read) it stands for every plan.
    /// </summary>
    public override IEnumerable<SharedTarget> SharedTargets()
    {
        var key = $"pwr:{Sub}:{Set}:{Scheme}".ToLowerInvariant();
        var sides = new[] { Ac is null ? null : "ac", Dc is null ? null : "dc" }.OfType<string>().ToList();
        return sides.Count == 0 ? [new(key, IsPrefix: Scheme is null)] : sides.Select(side => new SharedTarget(key, side, IsPrefix: Scheme is null));
    }
    // The plan by the name Windows shows (its GUID only when it has none), as in the active-plan preview, and so a setting
    // that is named by its GUID (the page with every setting) and not by its alias.
    public override TargetText TargetLabel(ActionContext c)
    {
        var plan = SchemeOf(c) is var scheme && c.Power.Schemes().FirstOrDefault(s => s.Id == scheme).Name is { Length: > 0 } name ? name : scheme.ToString();
        return Guid.TryParse(Setting, out _) && Described(c) is { Name.Length: > 0 } info
            ? TargetText.Of("target.powerSettingNamed", plan, info.Name, Setting)
            : TargetText.Of("target.powerSetting", plan, Setting, Subgroup);
    }

    /// <summary>What Windows says about the setting, in the language of the app where Windows has it.</summary>
    private Power.PowerSettingInfo? Described(ActionContext c) => c.PowerSettings?.Describe(Sub, Set, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

    /// <summary>A Group Policy overrides a side this action writes: the plan's value does not count.</summary>
    internal bool IsHeldByPolicy(ActionContext c) =>
        c.PowerSettings is { } reader && ((Ac is not null && reader.SetByPolicy(Set, battery: false)) || (Dc is not null && reader.SetByPolicy(Set, battery: true)));

    /// <summary>
    /// The target key leaves out the sides, so a stored mains-only action can meet a later version that also writes the
    /// battery value: the battery side gets the value read now as its original, the mains side keeps the first one.
    /// </summary>
    public override StoredValue? WidenOriginal(TweakAction stored, StoredValue original, StoredValue current)
    {
        if (stored is not PowerSettingAction s) return null;
        bool addsAc = Ac is not null && s.Ac is null, addsDc = Dc is not null && s.Dc is null;
        if (!addsAc && !addsDc) return null;
        if (!original.Existed || original.Data?.Split(';') is not { Length: >= 3 } o || current.Data?.Split(';') is not { Length: >= 3 } n) return null;
        return new StoredValue(true, "power", $"{o[0]};{(addsAc ? n[1] : o[1])};{(addsDc ? n[2] : o[2])}");
    }

    /// <summary>
    /// The times and buttons of Windows Settings in words ("after 10 minutes", "sleep"), every other value as Windows names it
    /// ("Aggressive", "15 Milliseconds"); only the side that is written.
    /// </summary>
    protected override string Show(ActionContext c, StoredValue value)
    {
        if (value.Data?.Split(';') is not { Length: >= 3 } parts) return base.Show(c, value);
        if (PowerAliases.UserSettings.FirstOrDefault(s => PowerAliases.Resolve(s.Setting) == Set) is not { Setting: not null } known)
        {
            if (Described(c) is not { } info) return base.Show(c, value);
            string Named(string side) => uint.TryParse(side, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? info.Text(v) : side;
            return Dc is null || parts[1] == parts[2] ? Named(parts[1]) : Ac is null ? Named(parts[2]) : Docs.Labels.Compose("onBattery", Named(parts[1]), Named(parts[2]));
        }
        var pair = Dc is null ? $"{parts[1]};{parts[1]}" : Ac is null ? $"{parts[2]};{parts[2]}" : $"{parts[1]};{parts[2]}";
        return $"{(known.IsTime ? "@after" : "@button")}:{pair}";
    }

    public PowerSettingAction For(Guid scheme) => new() { Subgroup = Subgroup, Setting = Setting, Ac = Ac, Dc = Dc, Scheme = scheme };

    private Guid SchemeOf(ActionContext c) => Scheme ?? c.Power.ActiveScheme();

    // Data = "<scheme>;<ac>;<dc>" so undo writes back to the scheme that was changed, even if another plan is active now.
    private static string Format(Guid scheme, uint? ac, uint? dc) => $"{scheme};{ac?.ToString(CultureInfo.InvariantCulture)};{dc?.ToString(CultureInfo.InvariantCulture)}";

    public override StoredValue Desired(ActionContext c)
    {
        var scheme = SchemeOf(c);
        return new StoredValue(true, "power", Format(scheme, Ac ?? c.Power.ReadAc(scheme, Sub, Set), Dc ?? c.Power.ReadDc(scheme, Sub, Set)));
    }

    public override StoredValue? Read(ActionContext c)
    {
        var scheme = SchemeOf(c);
        var ac = c.Power.ReadAc(scheme, Sub, Set);
        return ac is null ? null : new StoredValue(true, "power", Format(scheme, ac, c.Power.ReadDc(scheme, Sub, Set)));
    }

    public override void Apply(ActionContext c)
    {
        var scheme = SchemeOf(c);
        if (Ac is { } ac) c.Power.WriteAc(scheme, Sub, Set, ac);
        if (Dc is { } dc) c.Power.WriteDc(scheme, Sub, Set, dc);
        if (c.Power.ActiveScheme() == scheme) c.Power.SetActive(scheme); // re-activating applies the new values
    }

    /// <summary>The plan and the sides it writes: the other side belongs to another change, or to the user.</summary>
    internal override bool HoldsSame(StoredValue a, StoredValue b)
    {
        if (a.Data?.Split(';') is not { Length: >= 3 } x || b.Data?.Split(';') is not { Length: >= 3 } y) return base.HoldsSame(a, b);
        return x[0].Equals(y[0], StringComparison.OrdinalIgnoreCase) && (Ac is null || x[1] == y[1]) && (Dc is null || x[2] == y[2]);
    }

    /// <summary>
    /// Compared on the scheme that was changed, not on whatever plan is active now. Mains and battery are compared and
    /// restored on their own: when the user changed only the mains value since, the
    /// battery value still goes back (and the mains value stays as the user set it).
    /// </summary>
    public override RestoreOutcome RestoreIfUnchanged(ActionContext c, StoredValue original, StoredValue? applied)
    {
        if (applied is null) return base.RestoreIfUnchanged(c, original, applied);
        var a = applied.Data?.Split(';') ?? [];
        var o = original.Data?.Split(';') ?? [];
        if (!original.Existed || a.Length < 3 || o.Length < 3 || !Guid.TryParse(a[0], out var scheme) || !c.Power.SchemeExists(scheme))
            return RestoreOutcome.ChangedSince;
        int wanted = 0, restored = 0;
        if (Ac is not null)
        {
            wanted++;
            if (c.Power.ReadAc(scheme, Sub, Set)?.ToString(CultureInfo.InvariantCulture) == a[1] && uint.TryParse(o[1], out var ac))
            {
                c.Power.WriteAc(scheme, Sub, Set, ac);
                restored++;
            }
        }
        if (Dc is not null)
        {
            wanted++;
            if (c.Power.ReadDc(scheme, Sub, Set)?.ToString(CultureInfo.InvariantCulture) == a[2] && uint.TryParse(o[2], out var dc))
            {
                c.Power.WriteDc(scheme, Sub, Set, dc);
                restored++;
            }
        }
        if (restored > 0 && c.Power.ActiveScheme() == scheme) c.Power.SetActive(scheme);
        return restored == 0 ? RestoreOutcome.ChangedSince : restored == wanted ? RestoreOutcome.Restored : RestoreOutcome.PartlyRestored;
    }

    /// <summary>
    /// Writes back only the values this action changed: a mains-only tweak and a battery-only tweak on the same setting
    /// (for example processor boost) are undone independently.
    /// </summary>
    public override void Restore(ActionContext c, StoredValue original)
    {
        if (!original.Existed || original.Data is null) return;
        var parts = original.Data.Split(';');
        if (!Guid.TryParse(parts[0], out var scheme) || !c.Power.SchemeExists(scheme)) return;
        if (Ac is not null && parts.Length > 1 && uint.TryParse(parts[1], out var ac)) c.Power.WriteAc(scheme, Sub, Set, ac);
        if (Dc is not null && parts.Length > 2 && uint.TryParse(parts[2], out var dc)) c.Power.WriteDc(scheme, Sub, Set, dc);
        if (c.Power.ActiveScheme() == scheme) c.Power.SetActive(scheme);
    }
}

/// <summary>Activates a scheme, optionally creating it first as a copy of a template (e.g. High performance -> "Tunero Gaming").</summary>
public sealed class PowerSchemeAction : TweakAction
{
    /// <summary>Scheme to activate: "balanced", "highPerformance", "powerSaver" or a GUID.</summary>
    public string? Activate { get; init; }

    /// <summary>Template to duplicate (GUID or alias); the copy gets <see cref="Name"/>.</summary>
    public string? DuplicateFrom { get; init; }

    public string? Name { get; init; }

    /// <summary>
    /// Names the plan had before (the app was called PCOptimizer up to 0.7.3): a plan an earlier version created is found
    /// and used again instead of a second copy.
    /// </summary>
    public List<string> FormerNames { get; init; } = [];

    public override string TargetKey => "pwr:activescheme";
    public override TargetText TargetLabel(ActionContext c) => TargetText.Of("target.activePowerPlan");

    private Guid? Target(ActionContext c)
    {
        if (DuplicateFrom is not null && Name is not null)
        {
            var schemes = c.Power.Schemes();
            foreach (var name in FormerNames.Prepend(Name))
                if (schemes.FirstOrDefault(s => s.Name == name).Id is var id && id != Guid.Empty) return id;
            return null;
        }
        return Activate is null ? null : PowerAliases.Resolve(Activate);
    }

    public override StoredValue Desired(ActionContext c) =>
        new(true, "scheme", Target(c)?.ToString() ?? $"new:{Name}");

    public override StoredValue? Read(ActionContext c) => new(true, "scheme", c.Power.ActiveScheme().ToString());

    /// <summary>
    /// The plan's name, not its GUID: Windows' own plans by a label key ("@plan.powerSaver"), which the app shows in its
    /// language (Windows names them in the language of Windows: "Energiesparmodus" in an English app), other plans as
    /// Windows shows them, and a plan still to be created by the name it gets.
    /// </summary>
    protected override string Show(ActionContext c, StoredValue value)
    {
        if (value.Data is { } data && data.StartsWith("new:", StringComparison.Ordinal)) return data[4..];
        if (Guid.TryParse(value.Data, out var builtIn) && PowerAliases.BuiltInName(builtIn) is { } alias) return "@plan." + alias;
        return Guid.TryParse(value.Data, out var id) && c.Power.Schemes().FirstOrDefault(s => s.Id == id).Name is { Length: > 0 } name ? name : value.Display;
    }

    /// <summary>
    /// What a plan created now takes over from the active one. Nothing when the plan already exists: it keeps the values it
    /// has, which the user may have set since.
    /// </summary>
    public override IEnumerable<ChangeLine> Kept(ActionContext c)
    {
        if (DuplicateFrom is null || Name is null || Target(c) is not null) yield break;
        var from = c.Power.ActiveScheme();
        foreach (var (subgroup, setting, isTime) in PowerAliases.UserSettings)
        {
            Guid sub = PowerAliases.Resolve(subgroup), set = PowerAliases.Resolve(setting);
            if (c.Power.ReadAc(from, sub, set) is not { } ac) continue;
            var value = FormattableString.Invariant($"{(isTime ? "@after" : "@button")}:{ac};{c.Power.ReadDc(from, sub, set) ?? ac}");
            var label = TargetText.Of("target.keptFromPlan", "@power.kept." + setting);
            yield return new ChangeLine(Docs.Labels.Current.Render("en", label), value, value, label) { Kept = true };
        }
    }

    /// <summary>
    /// A value Windows refuses (a policy sets the times, and then it holds in every plan) is not a reason to give up the plan:
    /// it is logged.
    /// </summary>
    private static void TakeOver(ActionContext c, Guid from, Guid to)
    {
        foreach (var (subgroup, setting, _) in PowerAliases.UserSettings)
        {
            Guid sub = PowerAliases.Resolve(subgroup), set = PowerAliases.Resolve(setting);
            try
            {
                if (c.Power.ReadAc(from, sub, set) is { } ac && ac != c.Power.ReadAc(to, sub, set)) c.Power.WriteAc(to, sub, set, ac);
                if (c.Power.ReadDc(from, sub, set) is { } dc && dc != c.Power.ReadDc(to, sub, set)) c.Power.WriteDc(to, sub, set, dc);
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                Logging.Log.Warn("power", $"{setting} not taken over into the new plan: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// The plans that existed before <see cref="Apply"/> ran on this instance, and the plan it activated: a rollback
    /// removes only newer plans, and switches back when the activated plan is still active.
    /// </summary>
    private HashSet<Guid>? _schemesBeforeApply;
    private Guid? _activated;
    private bool _created;

    /// <summary>Kind of the applied value: the plan was created by this apply (undo removes it) or already existed (kept).</summary>
    public const string CreatedKind = "scheme-created", ExistingKind = "scheme-existing";

    public override void Apply(ActionContext c)
    {
        if (DuplicateFrom is not null && Name is not null) _schemesBeforeApply = c.Power.Schemes().Select(s => s.Id).ToHashSet();
        var target = Target(c);
        _created = false;
        if (target is null && DuplicateFrom is not null && Name is not null)
        {
            var before = c.Power.ActiveScheme();
            target = c.Power.Duplicate(PowerAliases.Resolve(DuplicateFrom), Name);
            _created = true;
            TakeOver(c, before, target.Value);
        }
        if (target is { } t)
        {
            _activated = t;
            c.Power.SetActive(t);
        }
    }

    /// <summary>
    /// The active plan, marked as created by this apply or found: a plan with the app's name that existed before (left by
    /// an earlier run, or the user's own) is switched away from on undo but never deleted.
    /// </summary>
    public override StoredValue? AppliedValue(ActionContext c) =>
        Read(c) is { } value && DuplicateFrom is not null && Name is not null ? value with { Kind = _created ? CreatedKind : ExistingKind } : Read(c);

    /// <summary>
    /// Applied again after the user picked another plan: the plan is found by its name now, but it is still the one the
    /// first apply created, and undo must remove it.
    /// </summary>
    public override StoredValue? MergeApplied(StoredValue? earlier, StoredValue? now) =>
        earlier is { Kind: CreatedKind } && now is { Kind: ExistingKind } && string.Equals(earlier.Data, now.Data, StringComparison.OrdinalIgnoreCase)
            ? now with { Kind = CreatedKind }
            : now;

    /// <summary>
    /// Undo always runs: when the user picked another plan since, the active plan stays as it is, but a plan this action
    /// created is still removed (otherwise it would be left behind for good). The plan this action activated (its GUID)
    /// identifies a created plan even after the user renamed it.
    /// </summary>
    public override RestoreOutcome RestoreIfUnchanged(ActionContext c, StoredValue original, StoredValue? applied)
    {
        // Backups from before the kind was recorded say "scheme": the plan counts as created, as it did then.
        RestoreCore(c, original, applied is { Existed: true } && Guid.TryParse(applied.Data, out var id) ? id : null, applied?.Kind != ExistingKind);
        return RestoreOutcome.Restored;
    }

    public override void Restore(ActionContext c, StoredValue original) => RestoreCore(c, original, null, true);

    private void RestoreCore(ActionContext c, StoredValue original, Guid? appliedPlan, bool appliedPlanCreated)
    {
        var active = c.Power.ActiveScheme();
        List<Guid> created = [];
        if (DuplicateFrom is not null && Name is not null)
        {
            // The plan this action created and activated, found by its GUID (the name may have been changed since). Only
            // that plan is removed, and only when this apply created it (a plan with the name that already existed was
            // only activated): another plan with the same name may be the user's own copy. Without the GUID (a
            // rollback right after a failed apply) the plans with the name that did not exist before this apply are the
            // ones just created; a plan an earlier apply created (and the user may have customized) stays.
            if (appliedPlan is { } plan)
            {
                if (appliedPlanCreated && c.Power.SchemeExists(plan) && !PowerAliases.IsBuiltIn(plan) && (!Guid.TryParse(original.Data, out var before) || before != plan))
                    created.Add(plan);
            }
            else if (_schemesBeforeApply is { } before)
            {
                created = c.Power.Schemes().Where(s => s.Name == Name && !before.Contains(s.Id)).Select(s => s.Id).ToList();
            }
            // Neither the plan's id nor the plans from before this apply are known (an action read back from a backup
            // without its applied value): a plan with the name may be the user's own copy, so none is deleted.
        }
        var ours = created.Contains(active) || (Activate is not null && active == PowerAliases.Resolve(Activate)) ||
                   (appliedPlan is { } activated ? activated == active : _activated == active);
        if (ours)
        {
            // The previous plan may have been deleted in the meantime: Balanced exists on every PC.
            var previous = Guid.TryParse(original.Data, out var p) && c.Power.SchemeExists(p) && !created.Contains(p) ? p : PowerAliases.Resolve("balanced");
            if (previous != active) c.Power.SetActive(previous);
        }
        // Schemes this action created are removed again on undo.
        foreach (var id in created.Where(id => id != c.Power.ActiveScheme()))
            c.Power.Delete(id);
    }
}

/// <summary>A BCD element on {current}. Presence-based (bcdedit values are localized, element names are not). Boot-critical.</summary>
public sealed class BcdAction : TweakAction
{
    public string Element { get; init; } = "";
    public string? Value { get; init; }
    public bool Delete { get; init; }

    public override EarlyRead EarlyRead => EarlyRead.WithScan;

    /// <summary>
    /// Only for backups written before values were read (they stored "set"): the value written back on undo when the
    /// element existed before.
    /// </summary>
    public string RestoreValue { get; init; } = "yes";

    private const string LegacyPresent = "set";

    /// <summary>The elements that are a yes or no, as Microsoft documents them (others hold words of their own, like bootmenupolicy).</summary>
    private static readonly HashSet<string> Switches = new(StringComparer.OrdinalIgnoreCase) { "useplatformclock", "useplatformtick", "disabledynamictick", "testsigning", "nointegritychecks" };

    /// <summary>A yes or no in a language this app cannot read (they are printed in the display language).</summary>
    private bool IsUnreadable(string value) => Switches.Contains(Element) && Normalize(value) is not ("yes" or "no");

    public override bool IsBootCritical => true;
    public override string TargetKey => $"bcd:{Element}".ToLowerInvariant();
    public override TargetText TargetLabel(ActionContext c) => TargetText.Of("target.boot", Element);

    public override StoredValue Desired(ActionContext c) => Delete ? StoredValue.Missing : new StoredValue(true, "bcd", Normalize(Value ?? "yes"));

    /// <summary>The element's value ("yes", "no", numbers): so "useplatformclock No" is not mistaken for "Yes".</summary>
    public override StoredValue? Read(ActionContext c) =>
        c.Bcd.CurrentValues().TryGetValue(Element, out var v) ? new StoredValue(true, "bcd", Normalize(v)) : StoredValue.Missing;

    public override void Apply(ActionContext c)
    {
        // Before the write: afterwards the original could not be restored.
        if (c.Bcd.CurrentValues().TryGetValue(Element, out var now) && IsUnreadable(now))
            throw new InvalidOperationException($"BCD {Element}: the current value \"{now}\" is not one Tunero can read, so an undo could not restore it. Nothing was changed.");
        if (Delete) c.Bcd.Delete(Element);
        else c.Bcd.Set(Element, Value ?? "yes");
    }

    public override void Restore(ActionContext c, StoredValue original)
    {
        if (!original.Existed)
        {
            c.Bcd.Delete(Element);
            return;
        }
        var value = original.Data == LegacyPresent ? (Delete ? RestoreValue : Value ?? "yes") : original.Data;
        // Only plain tokens go back to bcdedit; anything else (a yes or no in another language, a device path) is not guessed at.
        if (string.IsNullOrEmpty(value) || IsUnreadable(value) || !value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '-'))
            throw new InvalidOperationException($"BCD {Element}: original value \"{value}\" cannot be written back automatically");
        c.Bcd.Set(Element, value);
    }

    /// <summary>
    /// bcdedit prints booleans as Yes/No in the display language (Ja/Nein on German Windows, the app's two languages);
    /// numbers and other tokens are kept as printed (lower case).
    /// </summary>
    public static string Normalize(string value) => value.Trim().ToLowerInvariant() switch
    {
        "yes" or "true" or "on" or "1" or "ja" => "yes",
        "no" or "false" or "off" or "0" or "nein" => "no",
        var other => other,
    };
}

/// <summary>Enables or disables a scheduled task by full path.</summary>
public sealed class ScheduledTaskAction : TweakAction
{
    public string Path { get; init; } = "";
    public bool Enabled { get; init; }

    public override string TargetKey => $"task:{Path}".ToLowerInvariant();
    public override TargetText TargetLabel(ActionContext c) => TargetText.Of("target.task", Path);
    protected override bool UnreadIsMissing => true;
    public override StoredValue Desired(ActionContext c) => new(true, "task", Enabled ? "Enabled" : "Disabled");

    public override StoredValue? Read(ActionContext c) =>
        c.Tasks.IsEnabled(Path) is { } e ? new StoredValue(true, "task", e ? "Enabled" : "Disabled") : null;

    public override void Apply(ActionContext c) => Set(c, Enabled);

    /// <summary>A task that was removed since (by an update or its app) has nothing to restore.</summary>
    public override void Restore(ActionContext c, StoredValue original)
    {
        if (original.Existed && c.Tasks.IsEnabled(Path) is not null) Set(c, original.Data == "Enabled");
    }

    /// <summary>Read back: a task Windows keeps as it is would otherwise pass as changed.</summary>
    private void Set(ActionContext c, bool enabled)
    {
        c.Tasks.SetEnabled(Path, enabled);
        if (c.Tasks.IsEnabled(Path) is { } now && now != enabled) throw new ChangeRefusedException(TargetText.Of("refused.taskStays"));
    }
}

/// <summary>
/// Hibernation on/off via powercfg (removes or recreates hiberfil.sys). State read from the registry. Unsupported when
/// the firmware has no S4 (VMs, some firmware): powercfg /hibernate on fails there, so an applied change could not be undone.
/// A hibernation file with a size of its own or of the reduced type is part of the original, because turning hibernation on
/// again makes one of the default size.
/// </summary>
public sealed class HibernationAction : TweakAction
{
    public bool Enabled { get; init; }

    public override string TargetKey => "power:hibernation";
    public override TargetText TargetLabel(ActionContext c) => TargetText.Of("target.hibernation");
    public override StoredValue Desired(ActionContext c) => new(true, "bool", Enabled ? "On" : "Off");

    private const string PowerKey = @"SYSTEM\CurrentControlSet\Control\Power";

    /// <summary>Kind of a value that also holds the hibernation file: "On;size=75;type=2". Versions before 2.0 read it as on.</summary>
    internal const string FileKind = "hibernation";

    /// <summary>
    /// HiberFileType as powercfg writes it; 0 stands for a value that is not there. Microsoft documents the option, not the
    /// numbers: after a restore the value is read again and a difference is reported.
    /// </summary>
    internal const int Reduced = 1, Full = 2;

    public override StoredValue? Read(ActionContext c)
    {
        if (c.Power.HibernationSupported() == false) return null;
        if (RegistryValue.Read(c.Registry, Hive.Machine, PowerKey, "HibernateEnabled") is { Existed: true, Data: "0" }) return new StoredValue(true, "bool", "Off");
        var (size, type) = ReadFile(c);
        return size == 0 && type == 0 ? new StoredValue(true, "bool", "On")
            : new StoredValue(true, FileKind, FormattableString.Invariant($"On;size={size};type={type}"));
    }

    /// <summary>On with any file is on: only the first part of the value decides.</summary>
    public override ActionState State(ActionContext c) =>
        Read(c) is not { } current ? ActionState.Unsupported : IsOff(current) != Enabled ? ActionState.Applied : ActionState.NotApplied;

    private static bool IsOff(StoredValue value) => value.Data == "Off";

    /// <summary>The file's size in percent of the memory (0: Windows decides, as Microsoft documents it) and its type.</summary>
    private static (int Size, int Type) ReadFile(ActionContext c)
    {
        int Get(string name) => int.TryParse(RegistryValue.Read(c.Registry, Hive.Machine, PowerKey, name).Data, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0;
        int size = Get("HiberFileSizePercent"), type = Get("HiberFileType");
        return (size <= 100 ? size : 0, type is Reduced or Full ? type : 0);
    }

    internal static (int Size, int Type) ParseFile(string? data)
    {
        var parts = data?.Split(';') ?? [];
        int Get(string name) => parts.FirstOrDefault(p => p.StartsWith(name, StringComparison.Ordinal)) is { } p
            && int.TryParse(p.AsSpan(name.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0;
        return (Get("size="), Get("type="));
    }

    /// <summary>"@hibernation:75", "@hibernation:reduced" or "On" (<see cref="StoredValue.Display"/>).</summary>
    internal static string Display(string data) => ParseFile(data) switch
    {
        ( > 0 and var size, _) => FormattableString.Invariant($"@hibernation:{size}"),
        (_, Reduced) => "@hibernation:reduced",
        _ => "On",
    };

    public override void Apply(ActionContext c) => Run(c, Enabled);

    public override void Restore(ActionContext c, StoredValue original)
    {
        // Without S4 there is no hibernation to turn back on (backups from before this check): nothing to restore.
        if (!IsOff(original) && c.Power.HibernationSupported() == false) return;
        Run(c, !IsOff(original));
        if (!IsOff(original)) RestoreFile(c, ParseFile(original.Data));
    }

    /// <summary>
    /// Gives the hibernation file its size or type back where turning hibernation on did not. A reduced file needs the size
    /// left to Windows first (Microsoft's powercfg page). Hibernation itself is on again at this point, so an error names only
    /// what is missing.
    /// </summary>
    private static void RestoreFile(ActionContext c, (int Size, int Type) file)
    {
        bool Matches((int Size, int Type) now) => file.Size > 0 ? now.Size == file.Size : file.Type == 0 || now.Type == file.Type;

        var now = ReadFile(c);
        if (Matches(now)) return;
        if (file.Size > 0)
        {
            Powercfg(c, FormattableString.Invariant($"/hibernate /size {file.Size}"));
        }
        else
        {
            if (file.Type == Reduced && now.Size != 0) Powercfg(c, "/hibernate /size 0");
            Powercfg(c, file.Type == Reduced ? "/hibernate /type reduced" : "/hibernate /type full");
        }
        if (Matches(ReadFile(c))) return;
        var missing = file.Size > 0 ? FormattableString.Invariant($"{file.Size} % of the memory") : file.Type == Reduced ? "the reduced type" : "the full type";
        throw new InvalidOperationException($"Hibernation is on again, but its file has the size Windows gives it instead of {missing}.");
    }

    private static void Run(ActionContext c, bool on) => Powercfg(c, on ? "/hibernate on" : "/hibernate off");

    private static void Powercfg(ActionContext c, string arguments)
    {
        var (code, output) = c.Processes.Run("powercfg.exe", arguments);
        if (code != 0) throw new InvalidOperationException($"powercfg {arguments} failed ({code}): {output}");
    }
}

/// <summary>Memory compression: read like Get-MMAgent (<see cref="IMemoryAgent"/>), changed with the MMAgent cmdlets (logged).</summary>
public sealed class MemoryCompressionAction : TweakAction
{
    public bool Enabled { get; init; }

    public override string TargetKey => "mmagent:memorycompression";
    public override TargetText TargetLabel(ActionContext c) => TargetText.Of("target.memoryCompression");
    public override StoredValue Desired(ActionContext c) => new(true, "bool", Enabled ? "True" : "False");

    // Enable-MMAgent and Disable-MMAgent change the setting for the next start; Get-MMAgent shows the running state.
    public override bool TakesEffectAfterRestart => true;

    public override EarlyRead EarlyRead => EarlyRead.WithScan;

    public override StoredValue? Read(ActionContext c) => ReadCache.Get(c, TargetKey, () =>
        c.MemoryAgent.MemoryCompression() is { } on ? new StoredValue(true, "bool", on ? "True" : "False") : null);

    public override void Apply(ActionContext c) => Run(c, Enabled);

    public override void Restore(ActionContext c, StoredValue original) => Run(c, original.Data == "True");

    private void Run(ActionContext c, bool on) => ReadCache.Writing(c, TargetKey, () =>
    {
        var verb = on ? "Enable-MMAgent" : "Disable-MMAgent";
        var (code, output) = c.Processes.Run(Platform.PowerShellScript.Exe, Platform.PowerShellScript.Command($"{verb} -MemoryCompression"));
        if (code != 0) throw new InvalidOperationException($"{verb} failed ({code}): {output}");
    });
}

/// <summary>Display mode (refresh rate) for one display; used by the one-click fix for F1.</summary>
public sealed class DisplayModeAction : TweakAction
{
    public string GdiName { get; init; } = "";
    public int Width { get; init; }
    public int Height { get; init; }
    public int RefreshHz { get; init; }

    /// <summary>
    /// The monitor the change was made for. Windows hands out the names \\.\DISPLAY1, 2, ... again when monitors are
    /// connected in another order, so the name alone can mean another monitor later. Null in backups made before it was
    /// recorded: there the name is all there is.
    /// </summary>
    public string? MonitorDevicePath { get; init; }

    public override string TargetKey => $"display:{MonitorDevicePath ?? GdiName}".ToLowerInvariant();

    /// <summary>The name the monitor has now; null when it is not connected.</summary>
    private string? CurrentName(ActionContext c) => MonitorDevicePath is { } monitor ? c.Displays.NameOf(monitor) : GdiName;

    public override TargetText TargetLabel(ActionContext c) => TargetText.Of("target.refreshRate", GdiName, $"{Width}×{Height}");
    public override StoredValue Desired(ActionContext c) => new(true, "hz", RefreshHz.ToString(CultureInfo.InvariantCulture));

    public override StoredValue? Read(ActionContext c) =>
        CurrentName(c) is { } name && c.Displays.CurrentRefresh(name) is { } hz ? new StoredValue(true, "hz", hz.ToString(CultureInfo.InvariantCulture)) : null;

    /// <summary>
    /// Only the refresh rate, at the resolution the display has now: the first time that is the one the scan just read, and
    /// when the change is applied again later, the user may have chosen another one.
    /// </summary>
    public override void Apply(ActionContext c) =>
        c.Displays.SetRefresh(CurrentName(c) ?? throw new InvalidOperationException($"The monitor of {GdiName} is not connected"), RefreshHz);

    /// <summary>
    /// Only the refresh rate goes back, at the resolution the display has now: the user may have changed it since. A
    /// display that is no longer connected has nothing to restore (it keeps its own mode for the next time).
    /// </summary>
    public override void Restore(ActionContext c, StoredValue original)
    {
        if (CurrentName(c) is not { } name || c.Displays.CurrentRefresh(name) is null) return;
        if (int.TryParse(original.Data, out var hz)) c.Displays.SetRefresh(name, hz);
    }
}

/// <summary>powercfg aliases and well-known scheme names -> GUIDs (never localized names).</summary>
public static class PowerAliases
{
    /// <summary>"balanced", "highPerformance", "powerSaver" or "ultimatePerformance" for one of Windows' own plans, else null.</summary>
    public static string? BuiltInName(Guid scheme) =>
        new[] { "balanced", "highPerformance", "powerSaver", "ultimatePerformance" }.FirstOrDefault(a => Resolve(a) == scheme);

    /// <summary>
    /// The times and buttons a user chooses in Windows Settings. They belong to the plan, so a copy of High performance would
    /// replace them with that plan's own (on a fresh 26H2 it turns the screen off later and never goes to sleep).
    /// </summary>
    internal static readonly (string Subgroup, string Setting, bool IsTime)[] UserSettings =
    [
        ("SUB_VIDEO", "VIDEOIDLE", true), ("SUB_SLEEP", "STANDBYIDLE", true), ("SUB_SLEEP", "HIBERNATEIDLE", true),
        ("SUB_BUTTONS", "PBUTTONACTION", false), ("SUB_BUTTONS", "SBUTTONACTION", false), ("SUB_BUTTONS", "LIDACTION", false),
    ];

    /// <summary>"Turn off hard disk after" (DISKIDLE): https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/disk-settings-disk-idle-timeout</summary>
    private static readonly Guid DiskIdle = new("6738e2c4-e8a5-4a42-b16a-e040e769756e");

    /// <summary>One of the times of Windows Settings or the one of the hard disks: seconds without use, and 0 for never.</summary>
    public static bool IsTimeout(Guid setting) => setting == DiskIdle || UserSettings.Any(s => s.IsTime && Resolve(s.Setting) == setting);

    private static readonly Dictionary<string, Guid> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SUB_PROCESSOR"] = new("54533251-82be-4824-96c1-47b60b740d00"),
        ["PROCTHROTTLEMAX"] = new("bc5038f7-23e0-4960-96da-33abaf5935ec"),
        ["PROCTHROTTLEMIN"] = new("893dee8e-2bef-41e0-89c6-b55d0929964c"),
        ["PERFBOOSTMODE"] = new("be337238-0d82-4146-a960-4f3749d470c7"),
        ["CPMINCORES"] = new("0cc5b647-c1df-4637-891a-dec35c318583"),
        ["SUB_USB"] = new("2a737441-1930-4402-8d77-b2bebba308a3"),
        ["USBSELECTIVESUSPEND"] = new("48e6b7a6-50f5-4782-a5d4-53bb8f07e226"),
        ["SUB_PCIEXPRESS"] = new("501a4d13-42af-4429-9fd1-a8218c268e20"),
        ["ASPM"] = new("ee12f906-d277-404b-b6da-e5fa1a576df5"),
        // Checked with "powercfg /qh" on Windows 11 26H2 (Balanced defaults in brackets: mains / battery).
        ["SUB_WIRELESS"] = new("19cbb8fa-5279-450e-9fac-8a3d5fedd0c1"),        // no Windows alias
        ["WIRELESSPOWERSAVE"] = new("12bbebe6-58d6-4636-95bb-3217ef867c1a"),    // 0 Max performance .. 3 Max saving [0 / 2]
        ["SUB_SLEEP"] = new("238c9fa8-0aad-41ed-83f4-97be242c8f20"),
        ["RTCWAKE"] = new("bd3b718a-0680-4d9d-8ab2-e1d2b4ac806d"),             // allow wake timers: 0 off, 1 on, 2 important only [1 / 0]
        ["STANDBYIDLE"] = new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da"),         // seconds, 0 never
        ["HIBERNATEIDLE"] = new("9d7815a6-7ee4-497e-8888-515a05f02364"),       // seconds, 0 never
        ["SUB_VIDEO"] = new("7516b95f-f776-4464-8c53-06167f40cc99"),
        ["VIDEOIDLE"] = new("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e"),           // seconds, 0 never
        ["SUB_BUTTONS"] = new("4f971e89-eebd-4455-a8de-9e59040e7347"),
        ["PBUTTONACTION"] = new("7648efa3-dd9c-4e3e-b566-50f929386280"),       // 0 nothing, 1 sleep, 2 hibernate, 3 shut down, 4 display off
        ["SBUTTONACTION"] = new("96996bc0-ad50-47ec-923b-6f41874dd9eb"),
        ["LIDACTION"] = new("5ca83367-6e45-459f-a27b-476b1d01c936"),
        ["balanced"] = new("381b4222-f694-41f0-9685-ff5bb260df2e"),
        ["highPerformance"] = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"),
        ["powerSaver"] = new("a1841308-3541-4fab-bc81-f71556f20b4a"),
        ["ultimatePerformance"] = new("e9a42b02-d5df-448d-aa00-03f14749eb61"),
    };

    public static Guid Resolve(string aliasOrGuid) =>
        Map.TryGetValue(aliasOrGuid, out var g) ? g
        : Guid.TryParse(aliasOrGuid, out var parsed) ? parsed
        : throw new ArgumentException($"Unknown power alias '{aliasOrGuid}'");

    public static bool IsKnown(string aliasOrGuid) => Map.ContainsKey(aliasOrGuid) || Guid.TryParse(aliasOrGuid, out _);

    /// <summary>The plans Windows ships (never deleted by an undo).</summary>
    public static bool IsBuiltIn(Guid scheme) =>
        scheme == Map["balanced"] || scheme == Map["highPerformance"] || scheme == Map["powerSaver"] || scheme == Map["ultimatePerformance"];
}
