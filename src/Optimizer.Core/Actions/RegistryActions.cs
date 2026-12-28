using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Actions;

/// <summary>Sets or deletes one registry value. Hive "user" writes to the session user's hive, never the elevated account's.</summary>
public sealed class RegistryAction : TweakAction
{
    public RegistryAction()
    {
    }

    /// <summary>A copy with every property; the copies below change only what differs.</summary>
    private RegistryAction(RegistryAction other)
    {
        Hive = other.Hive;
        Path = other.Path;
        Name = other.Name;
        Kind = other.Kind;
        Value = other.Value;
        Delete = other.Delete;
        Notify = other.Notify;
        MissingMeans = other.MissingMeans;
        RemoveKeyOnUndo = other.RemoveKeyOnUndo;
        Stricter = other.Stricter;
        WindowsDefault = other.WindowsDefault;
    }

    public Hive Hive { get; init; } = Hive.Machine;
    public string Path { get; init; } = "";

    /// <summary>A path with "{nic}" stands for the same value under every active network interface.</summary>
    public override IEnumerable<TweakAction> Expand(ExpansionContext x) =>
        !Path.Contains("{nic}", StringComparison.Ordinal) ? [this]
        : x.NetworkInterfaces.Select(id => new RegistryAction(this) { Path = Path.Replace("{nic}", id), RemoveKeyOnUndo = RemoveKeyOnUndo?.Replace("{nic}", id) });

    /// <summary>Value name; empty = the key's default value.</summary>
    public string Name { get; init; } = "";

    /// <summary>dword, qword, string, expandString, multiString, binary.</summary>
    public string Kind { get; init; } = "dword";

    /// <summary>
    /// Number, string, hex string (binary) or string array (multiString). A delete action has none: the empty element is
    /// left out when the action is stored with a backup (it cannot be written as JSON).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Value { get; init; }

    /// <summary>true = the tweak removes the value.</summary>
    public bool Delete { get; init; }

    /// <summary>Optional live refresh after writing: "mouse", "settings".</summary>
    public string? Notify { get; init; }

    /// <summary>What Windows assumes when the value is absent (e.g. Game Mode is on by default). Used for state only.</summary>
    public JsonElement? MissingMeans { get; init; }

    /// <summary>
    /// Documented values that go further than <see cref="Value"/> in the direction of the tweak ("send nothing" where it
    /// writes "send the minimum"). Set by the user, a script or another tool they count as in place and stay: writing
    /// <see cref="Value"/> over one would weaken it.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<JsonElement>? Stricter { get; init; }

    /// <summary>
    /// For tweaks where the key's existence matters: on undo, when the value did not exist before, the keys from
    /// <see cref="Path"/> up to this key (relative to the hive) are removed, each only if it is empty by then. Keys that
    /// held other values or subkeys before the change stay.
    /// </summary>
    public string? RemoveKeyOnUndo { get; init; }

    /// <summary>
    /// The value as Windows ships it, with the page that says so: "Set back to Windows default" writes it for a setting
    /// that Windows, a policy or another tool set (<see cref="Tweaks.WindowsDefaults"/>). Null when no source states it.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public WindowsDefault? WindowsDefault { get; init; }

    /// <summary>This value set back to <see cref="WindowsDefault"/>; null without one.</summary>
    public RegistryAction? ToWindowsDefault() => WindowsDefault is not { } d ? null : new RegistryAction(this)
    {
        Kind = d.Kind ?? Kind,
        Value = d.Delete ? default : d.Value,
        Delete = d.Delete,
        Stricter = null,
        WindowsDefault = null,
    };

    /// <summary>
    /// The value is as Windows ships it. Where a fresh Windows does not have it, a value that says what its absence means
    /// (<see cref="MissingMeans"/>) counts too: Windows behaves the same. Null without a sourced default or when it is not readable.
    /// </summary>
    public bool? IsWindowsDefault(ActionContext c)
    {
        if (WindowsDefault is not { } d || ToWindowsDefault() is not { } original) return null;
        using var hold = c.Registry.Hold(Hive);
        if (Read(c) is not { } current) return null;
        return original.State(c) == ActionState.Applied
            || d.Delete && MissingMeans is { } m && current.SameAs(new StoredValue(true, Kind, Serialize(Kind, m)));
    }

    /// <summary>
    /// The value there now next to Windows' default: the stated one (<see cref="WindowsDefault"/>), else no value at all or the
    /// one Windows assumes without it (<see cref="MissingMeans"/>). A policy is never set by Windows itself.
    /// </summary>
    public Tweaks.DefaultMatch CompareWithDefault(ActionContext c)
    {
        if (Read(c) is not { } current) return Tweaks.DefaultMatch.Unknown;
        if (ToWindowsDefault() is { } shipped && (shipped.Delete ? !current.Existed : current.SameAs(new StoredValue(true, shipped.Kind, Serialize(shipped.Kind, shipped.Value)))))
            return Tweaks.DefaultMatch.Same;
        if (!current.Existed) return Tweaks.DefaultMatch.Same;
        if (MissingMeans is { } m && current.SameAs(new StoredValue(true, Kind, Serialize(Kind, m)))) return Tweaks.DefaultMatch.Same;
        return WindowsDefault is not null || MissingMeans is not null || Path.Contains(@"\Policies\", StringComparison.OrdinalIgnoreCase)
            ? Tweaks.DefaultMatch.Different : Tweaks.DefaultMatch.Unknown;
    }

    internal override TweakAction WithNumber(long value) => new RegistryAction(this)
    {
        Value = Kind is "dword" or "qword" ? JsonSerializer.SerializeToElement(value) : JsonSerializer.SerializeToElement(value.ToString(CultureInfo.InvariantCulture)),
    };

    /// <summary>The same value in another hive (the Default profile for accounts created later); no live refresh there.</summary>
    public RegistryAction ForHive(Hive hive) => new(this) { Hive = hive, Notify = null };

    /// <summary>The value is written (not deleted) and Windows assumes exactly it when the value is absent.</summary>
    private bool MissingCountsAsWritten => !Delete && MissingMeans is { } m && Serialize(Kind, m) == Serialize(Kind, Value);

    public override ActionState State(ActionContext c)
    {
        using var hold = c.Registry.Hold(Hive);
        var current = Read(c);
        if (current is null) return ActionState.Unsupported;
        if (!current.Existed && MissingCountsAsWritten) return ActionState.Applied;
        return current.SameAs(Desired(c)) ? ActionState.Applied : ActionState.NotApplied;
    }

    // Frozen (backups): the same string as SharedTarget.RegistryValueKey, so a value overlaps the bits and tokens of it.
    public override string TargetKey => SharedTarget.RegistryValueKey(Hive, Path, Name);

    public override TargetText TargetLabel(ActionContext c) => TargetText.Verbatim($"{c.Registry.DisplayRoot(Hive)}\\{Path}\\{(Name.Length == 0 ? "(Default)" : Name)}");

    /// <summary>
    /// Also still applied when Windows removed the value and its absence means what was written (Game Mode is on by
    /// default): the setting did not change, so undo still brings back the original.
    /// </summary>
    public override bool IsStillApplied(ActionContext c, StoredValue applied)
    {
        using var hold = c.Registry.Hold(Hive);
        if (Read(c) is not { } current || current.SameAs(applied)) return true;
        return !current.Existed && MissingCountsAsWritten && applied.SameAs(Desired(c));
    }

    /// <summary>The value to write, or the one that is there when it goes further (<see cref="Stricter"/>).</summary>
    public override StoredValue Desired(ActionContext c)
    {
        if (Delete) return StoredValue.Missing;
        return Stricter is not null && Read(c) is { Existed: true } current && Stricter.Any(v => current.SameAs(new StoredValue(true, Kind, Serialize(Kind, v))))
            ? current : new StoredValue(true, Kind, Serialize(Kind, Value));
    }

    public override StoredValue? Read(ActionContext c)
    {
        using var hold = c.Registry.Hold(Hive);
        return RegistryValue.Read(c.Registry, Hive, Path, Name);
    }

    public override void Apply(ActionContext c)
    {
        using var hold = c.Registry.Hold(Hive);
        if (Delete) RegistryValue.Delete(c.Registry, Hive, Path, Name);
        else RegistryValue.Write(c.Registry, Hive, Path, Name, Kind, Desired(c).Data!);
        if (Notify is not null) c.Notify?.Invoke(Notify);
    }

    /// <summary>
    /// Where the key itself is the setting (<see cref="RemoveKeyOnUndo"/>), a value that is gone while the key the change
    /// created is still there has put nothing back: the undo then removes the key instead of leaving it as changed since.
    /// </summary>
    public override RestoreOutcome RestoreIfUnchanged(ActionContext c, StoredValue original, StoredValue? applied)
    {
        using var hold = c.Registry.Hold(Hive);
        var keyLeft = RemoveKeyOnUndo is { Length: > 0 } && !original.Existed && RegistryValue.CreatedKeys(original) is not 0
            && Read(c) is { Existed: false } now && RegistryValue.CreatedKeys(now) == 0;
        return base.RestoreIfUnchanged(c, original, keyLeft ? null : applied);
    }

    public override void Restore(ActionContext c, StoredValue original)
    {
        using var hold = c.Registry.Hold(Hive);
        if (!original.Existed)
        {
            RegistryValue.Delete(c.Registry, Hive, Path, Name);
            // Keys the apply created (recorded with the original) go again when they are empty; a key that existed
            // before, even empty, stays. Backups from older versions know only RemoveKeyOnUndo.
            var keyMatters = RemoveKeyOnUndo is { Length: > 0 };
            if (RegistryValue.CreatedKeys(original) is { } created)
            {
                if (created > 0) RegistryValue.DeleteEmptyKeys(c.Registry, Hive, Path, RegistryValue.Ancestor(Path, created - 1), keyMatters);
            }
            else if (keyMatters)
            {
                RegistryValue.DeleteEmptyKeys(c.Registry, Hive, Path, RemoveKeyOnUndo!, keyMatters);
            }
        }
        else
        {
            RegistryValue.Write(c.Registry, Hive, Path, Name, original.Kind ?? Kind, original.Data ?? "");
        }
        if (Notify is not null) c.Notify?.Invoke(Notify);
    }

    internal static string Serialize(string kind, JsonElement value) => kind switch
    {
        "multiString" when value.ValueKind == JsonValueKind.Array => string.Join("\n", value.EnumerateArray().Select(v => v.GetString())),
        "dword" when value.ValueKind == JsonValueKind.Number => value.GetUInt32().ToString(CultureInfo.InvariantCulture),
        "qword" when value.ValueKind == JsonValueKind.Number => value.GetUInt64().ToString(CultureInfo.InvariantCulture),
        "dword" or "qword" when value.ValueKind == JsonValueKind.String => ParseNumber(value.GetString()!).ToString(CultureInfo.InvariantCulture),
        _ => value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText(),
    };

    private static ulong ParseNumber(string s) =>
        s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? Convert.ToUInt64(s[2..], 16) : ulong.Parse(s, CultureInfo.InvariantCulture);
}

/// <summary>Sets and/or clears bits in a DWORD (e.g. Tcpip6 DisabledComponents shared by several tweaks).</summary>
public sealed class RegistryBitsAction : TweakAction
{
    public Hive Hive { get; init; } = Hive.Machine;
    public string Path { get; init; } = "";
    public string Name { get; init; } = "";
    public uint Set { get; init; }
    public uint Clear { get; init; }

    public override string TargetKey => $"regbits:{Hive}:{Path}\\{Name}:{Set:X}:{Clear:X}".ToLowerInvariant();

    /// <summary>One part per bit it sets or clears: tweaks that own other bits of the value do not conflict.</summary>
    public override IEnumerable<SharedTarget> SharedTargets()
    {
        var value = SharedTarget.RegistryValueKey(Hive, Path, Name);
        var mask = Set | Clear;
        if (mask == 0) return [new(value)];
        return Enumerable.Range(0, 32).Where(bit => (mask & (1u << bit)) != 0).Select(bit => new SharedTarget(value, $"bit{bit}"));
    }

    public override TargetText TargetLabel(ActionContext c) => TargetText.Of("target.registryBits", $"{c.Registry.DisplayRoot(Hive)}\\{Path}\\{Name}");

    private uint Current(ActionContext c) =>
        RegistryValue.Read(c.Registry, Hive, Path, Name) is { Existed: true, Data: { } d } && uint.TryParse(d, out var v) ? v : 0;

    public override StoredValue Desired(ActionContext c) =>
        new(true, "dword", ((Current(c) | Set) & ~Clear).ToString(CultureInfo.InvariantCulture));

    public override StoredValue? Read(ActionContext c) => RegistryValue.Read(c.Registry, Hive, Path, Name);

    public override ActionState State(ActionContext c)
    {
        var v = Current(c);
        return (v & Set) == Set && (v & Clear) == 0 ? ActionState.Applied : ActionState.NotApplied;
    }

    public override void Apply(ActionContext c) => RegistryValue.Write(c.Registry, Hive, Path, Name, "dword", Desired(c).Data!);

    /// <summary>Other tweaks may own other bits of the same value; only our bits count.</summary>
    public override bool IsStillApplied(ActionContext c, StoredValue applied) => State(c) == ActionState.Applied;

    /// <summary>Only our bits go back: other tweaks may own other bits of the same value.</summary>
    public override void Restore(ActionContext c, StoredValue original)
    {
        var originalBits = original is { Existed: true, Data: { } d } && uint.TryParse(d, out var o) ? o : 0u;
        var mask = Set | Clear;
        var restored = (Current(c) & ~mask) | (originalBits & mask);
        if (!original.Existed && restored == 0)
        {
            RegistryValue.Delete(c.Registry, Hive, Path, Name);
            RegistryValue.DeleteCreatedKeys(c.Registry, Hive, Path, original);
        }
        // The value as it was, with the type another program gave it, unless other bits of it changed since.
        else if (original is { Existed: true, Kind: { } kind, Data: { } data } && restored == originalBits) RegistryValue.Write(c.Registry, Hive, Path, Name, kind, data);
        else RegistryValue.Write(c.Registry, Hive, Path, Name, "dword", restored.ToString(CultureInfo.InvariantCulture));
    }
}

/// <summary>
/// Clears and/or sets bits in a REG_BINARY value byte by byte (e.g. UserPreferencesMask, where visual effects share
/// the value with accessibility options). Only the bits in the masks are written or compared; the rest of the value
/// stays as Windows or the user set it.
/// </summary>
public sealed class RegistryBinaryBitsAction : TweakAction
{
    public Hive Hive { get; init; } = Hive.User;
    public string Path { get; init; } = "";
    public string Name { get; init; } = "";

    /// <summary>Hex bytes, byte 0 first: bits to turn on.</summary>
    public string Set { get; init; } = "";

    /// <summary>Hex bytes, byte 0 first: bits to turn off.</summary>
    public string Clear { get; init; } = "";

    public override string TargetKey => $"regbinbits:{Hive}:{Path}\\{Name}:{Set}:{Clear}".ToLowerInvariant();

    /// <summary>One part per bit it sets or clears, numbered across the bytes (bit 8 is bit 0 of byte 1).</summary>
    public override IEnumerable<SharedTarget> SharedTargets()
    {
        var value = SharedTarget.RegistryValueKey(Hive, Path, Name);
        var set = Mask(Set);
        var clear = Mask(Clear);
        var parts = new List<SharedTarget>();
        for (var i = 0; i < Math.Max(set.Length, clear.Length); i++)
            for (var bit = 0; bit < 8; bit++)
                if (((At(set, i) | At(clear, i)) & (1 << bit)) != 0) parts.Add(new SharedTarget(value, $"bit{i * 8 + bit}"));
        return parts.Count > 0 ? parts : [new(value)];
    }

    public override TargetText TargetLabel(ActionContext c) => TargetText.Of("target.registryBits", $"{c.Registry.DisplayRoot(Hive)}\\{Path}\\{Name}");

    private byte[]? Current(ActionContext c) =>
        RegistryValue.Read(c.Registry, Hive, Path, Name) is { Existed: true, Kind: "binary", Data: { } d } ? Convert.FromHexString(d) : null;

    private static byte[] Mask(string hex) => hex.Length == 0 ? [] : Convert.FromHexString(hex);

    private static byte At(byte[] bytes, int i) => i < bytes.Length ? bytes[i] : (byte)0;

    private byte[] Combine(byte[] current)
    {
        var set = Mask(Set);
        var clear = Mask(Clear);
        var result = new byte[Math.Max(current.Length, Math.Max(set.Length, clear.Length))];
        for (var i = 0; i < result.Length; i++) result[i] = (byte)((At(current, i) | At(set, i)) & ~At(clear, i));
        return result;
    }

    /// <summary>A value that does not exist or is not binary is not changed (Unsupported).</summary>
    public override StoredValue? Read(ActionContext c) => Current(c) is { } bytes ? new StoredValue(true, "binary", Convert.ToHexString(bytes)) : null;

    public override StoredValue Desired(ActionContext c) =>
        new(true, "binary", Convert.ToHexString(Combine(Current(c) ?? [])));

    public override ActionState State(ActionContext c)
    {
        if (Current(c) is not { } bytes) return ActionState.Unsupported;
        var set = Mask(Set);
        var clear = Mask(Clear);
        for (var i = 0; i < Math.Max(set.Length, clear.Length); i++)
            if ((At(bytes, i) & At(set, i)) != At(set, i) || (At(bytes, i) & At(clear, i)) != 0) return ActionState.NotApplied;
        return ActionState.Applied;
    }

    public override void Apply(ActionContext c)
    {
        if (Current(c) is not { } bytes) throw new InvalidOperationException($"\"{Describe(c)}\" does not exist");
        RegistryValue.Write(c.Registry, Hive, Path, Name, "binary", Convert.ToHexString(Combine(bytes)));
    }

    /// <summary>Only our bits count: Windows or the user may have changed other bits of the same value since.</summary>
    public override bool IsStillApplied(ActionContext c, StoredValue applied) => State(c) == ActionState.Applied;

    /// <summary>
    /// Bit by bit: one visual effect the user turned back on since keeps its state, and the others, which are still as this
    /// app wrote them, go back. Nothing is written when none of them is.
    /// </summary>
    public override RestoreOutcome RestoreIfUnchanged(ActionContext c, StoredValue original, StoredValue? applied)
    {
        if (applied is null || IsStillApplied(c, applied)) return base.RestoreIfUnchanged(c, original, applied);
        if (Current(c) is not { } bytes || original is not { Existed: true, Data: { } data }) return RestoreOutcome.ChangedSince;
        var before = Convert.FromHexString(data);
        var set = Mask(Set);
        var clear = Mask(Clear);
        // The bits this app changed (the original had them the other way) that still are the way it wrote them, and the
        // bits that were the same before and were changed since.
        var ours = new byte[bytes.Length];
        var theirs = false;
        for (var i = 0; i < ours.Length; i++)
        {
            ours[i] = (byte)((At(set, i) & bytes[i] & ~At(before, i)) | (At(clear, i) & ~bytes[i] & At(before, i)));
            theirs |= ((At(set, i) | At(clear, i)) & ~ours[i] & (bytes[i] ^ At(before, i))) != 0;
        }
        if (ours.All(b => b == 0)) return RestoreOutcome.ChangedSince;
        PutBack(c, bytes, before, ours);
        return theirs ? RestoreOutcome.PartlyRestored : RestoreOutcome.Restored;
    }

    /// <summary>Puts back only the masked bits from the original; every other bit keeps its current state.</summary>
    public override void Restore(ActionContext c, StoredValue original)
    {
        if (Current(c) is not { } bytes || original is not { Existed: true, Data: { } data }) return;
        var set = Mask(Set);
        var clear = Mask(Clear);
        PutBack(c, bytes, Convert.FromHexString(data), [.. Enumerable.Range(0, bytes.Length).Select(i => (byte)(At(set, i) | At(clear, i)))]);
    }

    private void PutBack(ActionContext c, byte[] current, byte[] before, byte[] mask)
    {
        var result = new byte[current.Length];
        for (var i = 0; i < result.Length; i++) result[i] = (byte)((current[i] & ~mask[i]) | (At(before, i) & mask[i]));
        RegistryValue.Write(c.Registry, Hive, Path, Name, "binary", Convert.ToHexString(result));
    }
}

/// <summary>Sets one "Key=Value;" token in a semicolon list (e.g. DirectXUserGlobalSettings), keeping the other tokens.</summary>
public sealed class RegistryTokenAction : TweakAction
{
    public Hive Hive { get; init; } = Hive.User;
    public string Path { get; init; } = "";
    public string Name { get; init; } = "";
    public string Token { get; init; } = "";
    public string Value { get; init; } = "";

    public override string TargetKey => $"regtoken:{Hive}:{Path}\\{Name}:{Token}".ToLowerInvariant();

    /// <summary>Its token of the value: tweaks that set other tokens of it do not conflict.</summary>
    public override IEnumerable<SharedTarget> SharedTargets() => [new(SharedTarget.RegistryValueKey(Hive, Path, Name), "token:" + Token.ToLowerInvariant())];

    public override TargetText TargetLabel(ActionContext c) => TargetText.Of("target.registryToken", $"{c.Registry.DisplayRoot(Hive)}\\{Path}\\{Name}", Token);

    public static Dictionary<string, string> Parse(string? s) =>
        (s ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.Split('=', 2))
            .Where(p => p.Length == 2)
            .GroupBy(p => p[0], StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Last()[1], StringComparer.OrdinalIgnoreCase);

    private string? CurrentString(ActionContext c) => RegistryValue.Read(c.Registry, Hive, Path, Name) is { Existed: true } v ? v.Data : null;

    public override StoredValue? Read(ActionContext c)
    {
        var stored = RegistryValue.Read(c.Registry, Hive, Path, Name);
        // Without the value the answer says how many of its keys are missing, so an undo removes the ones the apply creates.
        if (!stored.Existed) return stored;
        return Parse(stored.Data).TryGetValue(Token, out var v) ? new StoredValue(true, "token", v) : StoredValue.Missing;
    }

    public override StoredValue Desired(ActionContext c) => new(true, "token", Value);

    public override void Apply(ActionContext c) =>
        RegistryValue.Write(c.Registry, Hive, Path, Name, "string", WithToken(CurrentString(c), Token, Value));

    public override void Restore(ActionContext c, StoredValue original)
    {
        var current = CurrentString(c);
        var restored = WithToken(current, Token, original.Existed ? original.Data ?? "" : null);
        // Nothing left in the value (only this token was in it): removed, as before the first apply.
        if (restored.Length == 0)
        {
            RegistryValue.Delete(c.Registry, Hive, Path, Name);
            RegistryValue.DeleteCreatedKeys(c.Registry, Hive, Path, original);
        }
        else RegistryValue.Write(c.Registry, Hive, Path, Name, "string", restored);
    }

    /// <summary>
    /// The value with only this token set (null: removed); every other part stays as it was, also parts this app cannot
    /// read (no "="), so undo gives back what Windows or another program stored.
    /// </summary>
    public static string WithToken(string? raw, string token, string? value)
    {
        var parts = new List<string>();
        var found = false;
        foreach (var part in (raw ?? "").Split(';').Select(p => p.Trim()).Where(p => p.Length > 0))
        {
            var eq = part.IndexOf('=');
            if (eq > 0 && part[..eq].Trim().Equals(token, StringComparison.OrdinalIgnoreCase))
            {
                if (!found && value is not null) parts.Add($"{part[..eq].Trim()}={value}");
                found = true;
                continue;
            }
            parts.Add(part);
        }
        if (!found && value is not null) parts.Add($"{token}={value}");
        return string.Concat(parts.Select(p => p + ";"));
    }
}

/// <summary>Typed registry read/write shared by the registry actions.</summary>
public static class RegistryValue
{
    /// <summary>
    /// The value, or a missing value whose kind records how many keys of the path do not exist ("missingKeys:2", or
    /// "missingKeys:0" in an existing key), so an undo removes exactly the keys the change created.
    /// </summary>
    public static StoredValue Read(IRegistryRoots roots, Hive hive, string path, string name)
    {
        using var key = roots.Open(hive, path, writable: false);
        if (key is null) return new StoredValue(false, $"{MissingKeysPrefix}{MissingKeyCount(roots, hive, path).ToString(CultureInfo.InvariantCulture)}");
        var value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value is null)
        {
            // .NET returns null for some types it does not name (REG_LINK, REG_RESOURCE_LIST and the other resource
            // lists): such a value exists, so it is kept with its type and bytes instead of read as missing.
            return RawValue(key, name) is { } stored ? stored : new StoredValue(false, $"{MissingKeysPrefix}0");
        }
        var kind = key.GetValueKind(name);
        return kind switch
        {
            RegistryValueKind.DWord => new StoredValue(true, "dword", unchecked((uint)(int)value).ToString(CultureInfo.InvariantCulture)),
            RegistryValueKind.QWord => new StoredValue(true, "qword", unchecked((ulong)(long)value).ToString(CultureInfo.InvariantCulture)),
            RegistryValueKind.ExpandString => new StoredValue(true, "expandString", (string)value),
            RegistryValueKind.MultiString => new StoredValue(true, "multiString", string.Join("\n", (string[])value)),
            RegistryValueKind.Binary => new StoredValue(true, "binary", Convert.ToHexString((byte[])value)),
            // REG_NONE: keep the bytes, not the text "System.Byte[]".
            RegistryValueKind.None when value is byte[] none => new StoredValue(true, "none", Convert.ToHexString(none)),
            // Types .NET does not name but returns as bytes (REG_DWORD_BIG_ENDIAN): the type number with the bytes, so undo
            // writes back the same type, not REG_NONE. The ones it returns as null are read by RawValue above.
            _ when value is byte[] raw && RawType(key, name) is { } type => new StoredValue(true, $"{RawPrefix}{type.ToString(CultureInfo.InvariantCulture)}", Convert.ToHexString(raw)),
            _ when value is byte[] raw => new StoredValue(true, "none", Convert.ToHexString(raw)),
            _ => new StoredValue(true, "string", value.ToString()),
        };
    }

    private const string MissingKeysPrefix = "missingKeys:";

    /// <summary>Kind of a value with a type .NET does not name: "raw:" and the registry type number.</summary>
    private const string RawPrefix = "raw:";

    private static uint? RawType(RegistryKey key, string name) =>
        RegQueryValueExW(key.Handle, name, IntPtr.Zero, out var type, null, IntPtr.Zero) == 0 ? type : null;

    private const int ErrorMoreData = 234;

    /// <summary>A value .NET reads as null although it exists: its type number and bytes; null when there is no such value.</summary>
    private static StoredValue? RawValue(RegistryKey key, string name)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var size = 0;
            if (RegQueryValueExW(key.Handle, name, IntPtr.Zero, out _, null, ref size) != 0) return null;
            var data = new byte[size];
            var result = RegQueryValueExW(key.Handle, name, IntPtr.Zero, out var type, data, ref size);
            if (result == ErrorMoreData) continue; // the value grew between the two reads
            if (result != 0) return null;
            return new StoredValue(true, $"{RawPrefix}{type.ToString(CultureInfo.InvariantCulture)}", Convert.ToHexString(data, 0, size));
        }
        return null;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegQueryValueExW(SafeRegistryHandle key, string name, IntPtr reserved, out uint type, byte[]? data, IntPtr size);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegQueryValueExW(SafeRegistryHandle key, string name, IntPtr reserved, out uint type, byte[]? data, ref int size);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegSetValueExW(SafeRegistryHandle key, string name, int reserved, uint type, byte[] data, int size);

    /// <summary>How many keys the change created, from an original read by <see cref="Read"/>; null when not recorded.</summary>
    public static int? CreatedKeys(StoredValue original)
    {
        if (original.Existed) return null;
        if (original.Kind is null) return null;
        return original.Kind.StartsWith(MissingKeysPrefix, StringComparison.Ordinal) &&
               int.TryParse(original.Kind.AsSpan(MissingKeysPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    /// <summary>
    /// After an undo deleted the value: removes the keys the change created, as <paramref name="original"/> recorded them, each
    /// only while it is empty. Nothing when it records none (a backup of an older version).
    /// </summary>
    public static void DeleteCreatedKeys(IRegistryRoots roots, Hive hive, string path, StoredValue original)
    {
        if (CreatedKeys(original) is > 0 and var created) DeleteEmptyKeys(roots, hive, path, Ancestor(path, created - 1));
    }

    /// <summary>The path without its last <paramref name="levels"/> keys.</summary>
    public static string Ancestor(string path, int levels)
    {
        var p = path.TrimEnd('\\');
        for (var i = 0; i < levels; i++)
        {
            var cut = p.LastIndexOf('\\');
            if (cut <= 0) break;
            p = p[..cut];
        }
        return p;
    }

    private static int MissingKeyCount(IRegistryRoots roots, Hive hive, string path)
    {
        var count = 0;
        var p = path.TrimEnd('\\');
        while (p.Length > 0)
        {
            using (var k = roots.Open(hive, p, writable: false))
                if (k is not null) break;
            count++;
            var cut = p.LastIndexOf('\\');
            p = cut > 0 ? p[..cut] : "";
        }
        return count;
    }

    public static void Write(IRegistryRoots roots, Hive hive, string path, string name, string kind, string data)
    {
        using var key = roots.Open(hive, path, writable: true, create: true)
                        ?? throw new InvalidOperationException($"Cannot open \"{roots.DisplayRoot(hive)}\\{path}\" for writing");
        try
        {
            SetValue(key, name, kind, data);
        }
        catch (UnauthorizedAccessException ex)
        {
            // The key opened for writing, so the value itself is protected (build 26300 denies Dsh\AllowNewsAndInterests
            // to administrators while other values in the same key can be written).
            throw new UnauthorizedAccessException(
                $"Windows denied writing {roots.DisplayRoot(hive)}\\{path}\\{name}, also with administrator rights. Windows protects this value on this PC.", ex);
        }
    }

    private static void SetValue(RegistryKey key, string name, string kind, string data)
    {
        switch (kind)
        {
            case "dword":
                key.SetValue(name, unchecked((int)uint.Parse(data, CultureInfo.InvariantCulture)), RegistryValueKind.DWord);
                break;
            case "qword":
                key.SetValue(name, unchecked((long)ulong.Parse(data, CultureInfo.InvariantCulture)), RegistryValueKind.QWord);
                break;
            case "expandString":
                key.SetValue(name, data, RegistryValueKind.ExpandString);
                break;
            case "multiString":
                key.SetValue(name, data.Split('\n'), RegistryValueKind.MultiString);
                break;
            case "binary":
                key.SetValue(name, Convert.FromHexString(data.Replace(" ", "")), RegistryValueKind.Binary);
                break;
            case "none":
                key.SetValue(name, Convert.FromHexString(data), RegistryValueKind.None);
                break;
            case not null when kind.StartsWith(RawPrefix, StringComparison.Ordinal) && uint.TryParse(kind.AsSpan(RawPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var type):
                var bytes = Convert.FromHexString(data);
                var result = RegSetValueExW(key.Handle, name, 0, type, bytes, bytes.Length);
                if (result != 0) throw new System.ComponentModel.Win32Exception(result, $"RegSetValueEx \"{name}\" failed");
                break;
            default:
                key.SetValue(name, data, RegistryValueKind.String);
                break;
        }
    }

    /// <summary>
    /// Deletes <paramref name="path"/> and its parents up to <paramref name="stopAt"/> (inclusive), each only while it
    /// has no values and no subkeys. <paramref name="stopAt"/> must be <paramref name="path"/> or one of its parents.
    /// Windows' protection driver for user choices (UCPD) keeps some keys from being deleted, also by an administrator who
    /// created them (Policies\Microsoft\Dsh, seen on build 26300). Without a value such a key does nothing, so it stays and is
    /// only logged, unless <paramref name="keyMatters"/>: there the key itself is the setting, and the undo has to fail.
    /// </summary>
    public static void DeleteEmptyKeys(IRegistryRoots roots, Hive hive, string path, string stopAt, bool keyMatters = false)
    {
        var current = path.TrimEnd('\\');
        var stop = stopAt.TrimEnd('\\');
        if (!current.Equals(stop, StringComparison.OrdinalIgnoreCase) && !current.StartsWith(stop + "\\", StringComparison.OrdinalIgnoreCase)) return;
        while (current.Length >= stop.Length)
        {
            using (var key = roots.Open(hive, current, writable: false))
            {
                if (key is not null && (key.ValueCount > 0 || key.SubKeyCount > 0)) return;
            }
            var i = current.LastIndexOf('\\');
            if (i <= 0) return;
            try
            {
                using var parent = roots.Open(hive, current[..i], writable: true);
                parent?.DeleteSubKey(current[(i + 1)..], throwOnMissingSubKey: false);
            }
            catch (Exception ex) when (!keyMatters && ex is UnauthorizedAccessException or System.Security.SecurityException)
            {
                Log.Warn("registry", $"the empty key {roots.DisplayRoot(hive)}\\{current} stays: {ex.Message}");
                return;
            }
            current = current[..i];
        }
    }

    public static void Delete(IRegistryRoots roots, Hive hive, string path, string name)
    {
        using var key = roots.Open(hive, path, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }
}

/// <summary>A registry value as Windows ships it: absent (<see cref="Delete"/>) or <see cref="Value"/>, with its source.</summary>
public sealed class WindowsDefault
{
    /// <summary>Windows has no such value (a policy that is not configured).</summary>
    public bool Delete { get; init; }

    /// <summary>The value Windows ships with, as the action's own value is written; none when <see cref="Delete"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Value { get; init; }

    /// <summary>The registry type of <see cref="Value"/> when it differs from the action's own.</summary>
    public string? Kind { get; init; }

    /// <summary>The page that states this default (opened and checked, as every catalog source).</summary>
    public string Source { get; init; } = "";
}
