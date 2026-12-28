using System.Globalization;
using Optimizer.Core.Actions;

namespace Optimizer.Core.Tweaks;

/// <summary>One thing a script writes, as the engine writes it: in PowerShell, and in a .reg file where that can say it.</summary>
public abstract record ScriptStep
{
    /// <summary>It changes the PC and not only the account that runs the script.</summary>
    internal virtual bool NeedsAdmin => true;

    /// <summary>A function the lines call, written once at the top of the script.</summary>
    internal virtual string? Function => null;

    /// <summary>The lines; null when PowerShell cannot write it this way.</summary>
    internal abstract IReadOnlyList<string>? PowerShell();

    /// <summary>The lines of a .reg file; null when it depends on what is there, or is no registry value.</summary>
    internal virtual IReadOnlyList<string>? Reg() => null;

    /// <summary>The hives a script reaches: the Default profile is a file that is not loaded.</summary>
    internal static bool Reaches(Hive hive) => hive is Hive.Machine or Hive.User or Hive.SignInScreen;

    /// <summary>The path below the root key: the sign-in screen's settings are in HKEY_USERS\.DEFAULT.</summary>
    private protected static string PathOf(Hive hive, string path) => hive == Hive.SignInScreen ? $@".DEFAULT\{path}" : path;

    private protected static string Root(Hive hive) => hive switch { Hive.Machine => "HKEY_LOCAL_MACHINE", Hive.SignInScreen => "HKEY_USERS", _ => "HKEY_CURRENT_USER" };

    private protected static string RootKey(Hive hive) =>
        $"[Microsoft.Win32.Registry]::{hive switch { Hive.Machine => "LocalMachine", Hive.SignInScreen => "Users", _ => "CurrentUser" }}";

    /// <summary>Removes the path and its parents up to <paramref name="top"/>, each only while it is empty, the deepest first.</summary>
    private protected static bool AddEmptyKeys(List<string> lines, Hive hive, string path, string? top)
    {
        foreach (var empty in KeysUpTo(path, top))
        {
            if (TweakScript.Quote(PathOf(hive, empty)) is not { } sub) return false;
            lines.Add($"$key = {RootKey(hive)}.OpenSubKey({sub})");
            lines.Add($"if ($key) {{ $empty = $key.ValueCount -eq 0 -and $key.SubKeyCount -eq 0; $key.Close(); if ($empty) {{ {RootKey(hive)}.DeleteSubKey({sub}, $false) }} }}");
        }
        return true;
    }

    /// <summary>The path and its parents up to <paramref name="top"/>; none when it is not one of them.</summary>
    private static List<string> KeysUpTo(string path, string? top)
    {
        var keys = new List<string>();
        if (top is null) return keys;
        for (var key = path.TrimEnd('\\'); key.Length > 0; key = key[..Math.Max(key.LastIndexOf('\\'), 0)])
        {
            keys.Add(key);
            if (key.Equals(top.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return keys;
        }
        return [];
    }

    /// <summary>powercfg says nothing when it worked; a setting or plan this PC does not have is a warning, and the script goes on.</summary>
    private protected const string Powercfg = """
        function Invoke-Powercfg {
            powercfg.exe $args | Out-Null
            if ($LASTEXITCODE -ne 0) { Write-Warning "powercfg $($args -join ' '): $LASTEXITCODE" }
        }
        """;

    private protected static string Number(uint value) => unchecked((int)value).ToString(CultureInfo.InvariantCulture);
}

/// <summary>One registry value a script writes; a missing <paramref name="Value"/> is deleted.</summary>
/// <param name="RemoveKeyUpTo">
/// Deleting the value also removes the empty keys from its path up to this one: those the change created, and those where the
/// key itself is the setting.
/// </param>
public sealed record ScriptValue(Hive Hive, string Path, string Name, StoredValue Value, string? RemoveKeyUpTo = null) : ScriptStep
{
    /// <summary>
    /// The key that is the setting itself (<see cref="RegistryAction.RemoveKeyOnUndo"/>): an undo that leaves it has undone
    /// nothing. Null where only the value counts.
    /// </summary>
    public string? SettingKey { get; init; }

    internal override bool NeedsAdmin => Hive != Hive.User;

    internal override IReadOnlyList<string>? PowerShell()
    {
        if (!Reaches(Hive) || TweakScript.Quote(Name) is not { } name) return null;
        if (Value.Existed)
            return TweakScript.Literal(Value) is (var kind, var data) && TweakScript.Quote($@"{Root(Hive)}\{PathOf(Hive, Path)}") is { } key
                ? [$"[Microsoft.Win32.Registry]::SetValue({key}, {name}, {data}, '{kind}')"] : null;
        if (TweakScript.Quote(PathOf(Hive, Path)) is not { } path) return null;
        var lines = new List<string>
        {
            $"$key = {RootKey(Hive)}.OpenSubKey({path}, $true)",
            $"if ($key) {{ $key.DeleteValue({name}, $false); $key.Close() }}",
        };
        return AddEmptyKeys(lines, Hive, Path, RemoveKeyUpTo) ? lines : null;
    }

    internal override IReadOnlyList<string>? Reg()
    {
        if (!Reaches(Hive) || RegFile.Key($@"{Root(Hive)}\{PathOf(Hive, Path)}") is not { } key || RegFile.Name(Name) is not { } name) return null;
        if (Value.Existed) return RegFile.Data(Value) is { } data ? [key, $"{name}={data}"] : null;
        if (SettingKey is not { } setting || RemoveKeyUpTo is null) return [key, $"{name}=-"];
        // A .reg file can only delete a key with everything in it: so only this one key, never one above it, and only when
        // it was not there before the change.
        return KeyIsNew(setting) && RegFile.Key($@"-{Root(Hive)}\{PathOf(Hive, setting)}") is { } whole ? [whole] : null;
    }

    /// <summary>The original says how many keys of the path were missing: the setting's key was one of them.</summary>
    private bool KeyIsNew(string setting) => RegistryValue.CreatedKeys(Value) is { } created
        && (Path.Equals(setting, StringComparison.OrdinalIgnoreCase) || Path.StartsWith(setting + '\\', StringComparison.OrdinalIgnoreCase))
        && created > Path.AsSpan(setting.Length).Count('\\');
}

/// <summary>Bits of a DWORD whose other bits belong to somebody else, so the script reads the value first.</summary>
/// <param name="RemoveZero">The value did not exist before the change: with no bit left it goes.</param>
internal sealed record ScriptBits(Hive Hive, string Path, string Name, uint Mask, uint Bits, bool RemoveZero = false, string? RemoveKeyUpTo = null) : ScriptStep
{
    internal override bool NeedsAdmin => Hive != Hive.User;

    internal override string Function => """
        function Set-RegistryBits($root, $path, $name, [int]$mask, [int]$bits, [bool]$removeZero) {
            $key = $root.CreateSubKey($path)
            $now = $key.GetValue($name, 0)
            if ($now -isnot [int]) { $now = 0 }
            $new = ($now -band (-bnot $mask)) -bor $bits
            if ($removeZero -and $new -eq 0) { $key.DeleteValue($name, $false) } else { $key.SetValue($name, [int]$new, 'DWord') }
            $key.Close()
        }
        """;

    internal override IReadOnlyList<string>? PowerShell()
    {
        if (!Reaches(Hive) || TweakScript.Quote(PathOf(Hive, Path)) is not { } path || TweakScript.Quote(Name) is not { } name) return null;
        var lines = new List<string> { $"Set-RegistryBits ({RootKey(Hive)}) {path} {name} ({Number(Mask)}) ({Number(Bits)}) {(RemoveZero ? "$true" : "$false")}" };
        return AddEmptyKeys(lines, Hive, Path, RemoveKeyUpTo) ? lines : null;
    }
}

/// <summary>One "Key=Value;" part of a text that holds others too, so the script reads the text first.</summary>
/// <param name="Value">Null: the part is removed, and the value with it when nothing is left.</param>
internal sealed record ScriptToken(Hive Hive, string Path, string Name, string Token, string? Value, string? RemoveKeyUpTo = null) : ScriptStep
{
    internal override bool NeedsAdmin => Hive != Hive.User;

    // The same as RegistryTokenAction.WithToken: the part stays where it is, and what cannot be read stays too.
    internal override string Function => """
        function Set-RegistryToken($root, $path, $name, $token, $value) {
            $key = $root.CreateSubKey($path)
            $text = [string]$key.GetValue($name, '', 'DoNotExpandEnvironmentNames')
            $found = $false
            $parts = @(foreach ($part in $text.Split(';')) {
                $part = $part.Trim()
                if ($part.Length -eq 0) { continue }
                $at = $part.IndexOf('=')
                if ($at -gt 0 -and $part.Substring(0, $at).Trim() -eq $token) {
                    if (-not $found -and $null -ne $value) { $part.Substring(0, $at).Trim() + '=' + $value }
                    $found = $true
                } else { $part }
            })
            if (-not $found -and $null -ne $value) { $parts += $token + '=' + $value }
            if ($parts.Count -eq 0) { $key.DeleteValue($name, $false) }
            else { $key.SetValue($name, (($parts | ForEach-Object { $_ + ';' }) -join ''), 'String') }
            $key.Close()
        }
        """;

    internal override IReadOnlyList<string>? PowerShell()
    {
        if (!Reaches(Hive) || TweakScript.Quote(PathOf(Hive, Path)) is not { } path || TweakScript.Quote(Name) is not { } name || TweakScript.Quote(Token) is not { } token) return null;
        if ((Value is null ? "$null" : TweakScript.Quote(Value)) is not { } value) return null;
        var lines = new List<string> { $"Set-RegistryToken ({RootKey(Hive)}) {path} {name} {token} {value}" };
        return AddEmptyKeys(lines, Hive, Path, RemoveKeyUpTo) ? lines : null;
    }
}

/// <summary>
/// The start type of a service. Not in a .reg file: Windows would learn of it only at the next start. A service this PC does
/// not have needs no warning: Tunero skips it as well.
/// </summary>
internal sealed record ScriptService(string Name, ServiceStart Start) : ScriptStep
{
    /// <summary>ERROR_SERVICE_DOES_NOT_EXIST, the exit code of sc.exe.</summary>
    private const int NoSuchService = 1060;

    internal override IReadOnlyList<string>? PowerShell()
    {
        if (TweakScript.Quote(Name) is not { } name) return null;
        var type = Start switch
        {
            ServiceStart.Boot => "boot", ServiceStart.System => "system", ServiceStart.Automatic => "auto",
            ServiceStart.AutomaticDelayed => "delayed-auto", ServiceStart.Manual => "demand", ServiceStart.Disabled => "disabled", _ => null,
        };
        return type is null ? null : [$"sc.exe config {name} start= {type} | Out-Null", $"if ($LASTEXITCODE -notin 0, {NoSuchService}) {{ Write-Warning ({name} + ': sc.exe ' + $LASTEXITCODE) }}"];
    }
}

/// <summary>A scheduled task on or off. A change names the tasks of every Windows version, so one that is not there is skipped.</summary>
internal sealed record ScriptTask(string Path, bool Enabled) : ScriptStep
{
    internal override IReadOnlyList<string>? PowerShell()
    {
        var cut = Path.LastIndexOf('\\');
        // The cmdlet reads these as wildcards and would change other tasks too.
        if (cut < 0 || Path.AsSpan().ContainsAny("*?[]") || TweakScript.Quote(Path[..(cut + 1)]) is not { } folder || TweakScript.Quote(Path[(cut + 1)..]) is not { } name) return null;
        return [$"Get-ScheduledTask -TaskPath {folder} -TaskName {name} -ErrorAction Ignore | {(Enabled ? "Enable" : "Disable")}-ScheduledTask | Out-Null"];
    }
}

/// <summary>
/// A setting of a power plan with powercfg, by ids that are the same in every language of Windows. As in the engine, a change
/// goes to the active plan, and an undo to the plan it was made in.
/// </summary>
/// <param name="Plan">The plan; null for the one that is active when the script runs.</param>
internal sealed record ScriptPower(Guid? Plan, Guid Group, Guid Setting, uint? Mains, uint? Battery) : ScriptStep
{
    /// <summary>Null when a side the change writes has no value.</summary>
    internal static ScriptPower? Of(Guid? plan, Guid group, Guid setting, string? mains, string? battery)
    {
        uint ac = 0, dc = 0;
        if (mains is not null && !uint.TryParse(mains, NumberStyles.None, CultureInfo.InvariantCulture, out ac)) return null;
        if (battery is not null && !uint.TryParse(battery, NumberStyles.None, CultureInfo.InvariantCulture, out dc)) return null;
        return mains is null && battery is null ? null : new ScriptPower(plan, group, setting, mains is null ? null : ac, battery is null ? null : dc);
    }

    internal override string Function => Powercfg;

    internal override IReadOnlyList<string> PowerShell()
    {
        var plan = Plan?.ToString() ?? "SCHEME_CURRENT";
        var lines = new List<string>();
        if (Mains is { } ac) lines.Add(FormattableString.Invariant($"Invoke-Powercfg /setacvalueindex {plan} {Group} {Setting} {ac}"));
        if (Battery is { } dc) lines.Add(FormattableString.Invariant($"Invoke-Powercfg /setdcvalueindex {plan} {Group} {Setting} {dc}"));
        // Windows takes over new values of the active plan when it is activated again.
        lines.Add("Invoke-Powercfg /setactive SCHEME_CURRENT");
        return lines;
    }
}

/// <summary>Hibernation on or off with powercfg; on also with the size or type its file had.</summary>
internal sealed record ScriptHibernation(bool On, (int Size, int Type) File) : ScriptStep
{
    internal override string Function => Powercfg;

    internal override IReadOnlyList<string> PowerShell() =>
        !On ? ["Invoke-Powercfg /hibernate off"]
        : File.Size > 0 ? ["Invoke-Powercfg /hibernate on", FormattableString.Invariant($"Invoke-Powercfg /hibernate /size {File.Size}")]
        // A reduced file needs the size left to Windows first (Microsoft's powercfg page).
        : File.Type == HibernationAction.Reduced ? ["Invoke-Powercfg /hibernate on", "Invoke-Powercfg /hibernate /size 0", "Invoke-Powercfg /hibernate /type reduced"]
        : File.Type == HibernationAction.Full ? ["Invoke-Powercfg /hibernate on", "Invoke-Powercfg /hibernate /type full"]
        : ["Invoke-Powercfg /hibernate on"];
}
