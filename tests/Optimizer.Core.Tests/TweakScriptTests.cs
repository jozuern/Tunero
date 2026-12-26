using System.Text.Json;
using Optimizer.Core.Actions;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>"Copy as PowerShell" and "Different from Windows' default": what the engine reads from the registry for both.</summary>
public class TweakScriptTests
{
    private static readonly Facts Pc = new Facts().Set("os.build", 26300).Set("os.edition", "Professional").Set("elevated", true)
        .Set("anticheat.strict", false).Set("device.managed", false);

    private static readonly ApplyOptions Options = new() { ContinueWithoutRestorePoint = true };

    private static RegistryAction Value(string name, object value, string kind = "dword", Hive hive = Hive.User) => new()
    {
        Hive = hive, Path = @"Software\Test\Script", Name = name, Kind = kind, Value = JsonSerializer.SerializeToElement(value),
    };

    private static TweakDefinition Tweak(params TweakAction[] actions) =>
        new() { Id = "test.script", Category = "Test", Impact = new ImpactInfo { Effect = ["none"] }, Actions = [.. actions] };

    private static string Script(IReadOnlyList<ScriptValue>? values) => TweakScript.Write(values!, ["Title", "Line one\r\nline two"])!;

    [Fact]
    public void EveryTypeIsWrittenAsPowerShellReadsIt()
    {
        using var fx = new EngineFixture();
        var t = Tweak(Value("D", 4294967295u), Value("Q", 5ul, "qword"), Value("S", "it's \u2019", "string"), Value("E", "%TEMP%", "expandString"),
            Value("M", new[] { "a", "b" }, "multiString"), Value("B", "0AFF", "binary"));
        var script = Script(fx.Engine.ScriptValues(t)!.Apply);
        Assert.StartsWith("# Title\r\n# Line one line two\r\n\r\n", script);
        Assert.Contains(@"[Microsoft.Win32.Registry]::SetValue('HKEY_CURRENT_USER\Software\Test\Script', 'D', [int](-1), 'DWord')", script);
        Assert.Contains("'Q', [long](5), 'QWord')", script);
        Assert.Contains("'S', 'it''s \u2019\u2019', 'String')", script);
        Assert.Contains("'E', '%TEMP%', 'ExpandString')", script);
        Assert.Contains("'M', ([string[]]@('a', 'b')), 'MultiString')", script);
        Assert.Contains("'B', ([byte[]]@(0x0A, 0xFF)), 'Binary')", script);
        Assert.DoesNotContain("#Requires", script);
    }

    [Fact]
    public async Task UndoWritesTheOriginalsOfTheBackup()
    {
        using var fx = new EngineFixture();
        var t = Tweak(Value("Kept", 1), Value("New", 1, hive: Hive.Machine));
        RegistryValue.Write(fx.Registry, Hive.User, @"Software\Test\Script", "Kept", "dword", "7");
        // Off: what is there now is what undo has to bring back.
        Assert.Contains("'Kept', [int](7), 'DWord')", Script(fx.Engine.ScriptValues(t)!.Undo));
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(t, Pc, Options)).Outcome);
        var undo = Script(fx.Engine.ScriptValues(t)!.Undo);
        Assert.StartsWith("#Requires -RunAsAdministrator\r\n", undo);
        Assert.Contains("'Kept', [int](7), 'DWord')", undo);
        Assert.Contains(@"$key = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey('Software\Test\Script', $true)", undo);
        Assert.Contains("$key.DeleteValue('New', $false)", undo);
    }

    [Fact]
    public void WithoutAnOriginalThereIsNoUndo()
    {
        using var fx = new EngineFixture();
        RegistryValue.Write(fx.Registry, Hive.User, @"Software\Test\Script", "D", "dword", "1");
        var scripts = fx.Engine.ScriptValues(Tweak(Value("D", 1)))!;
        Assert.Single(scripts.Apply);
        Assert.Null(scripts.Undo);
    }

    /// <summary>The Windows 10 context menu follows a key that exists, not a value: undo has to take the empty keys away too.</summary>
    [Fact]
    public void UndoTakesAwayTheKeysThatCount()
    {
        using var fx = new EngineFixture();
        // As in every Windows: the change creates only the two keys of each class.
        fx.Registry.Open(Hive.User, @"Software\Classes\CLSID", writable: true, create: true)!.Dispose();
        var undo = Script(fx.Engine.ScriptValues(TweakCatalog.Current.Get("explorer.classicContextMenu")!)!.Undo);
        Assert.Contains(@"InprocServer32', $false) }", undo);
        Assert.Equal(4, undo.Split("DeleteSubKey").Length - 1); // two classes with a key and a subkey each
    }

    [Fact]
    public void OnlyPlainRegistryValuesBecomeAScript()
    {
        using var fx = new EngineFixture();
        Assert.Null(fx.Engine.ScriptValues(Tweak(Value("D", 1), new ServiceAction { Name = "Spooler" })));
        Assert.Null(fx.Engine.ScriptValues(Tweak(Value("D", 1, hive: Hive.DefaultUser))));
        Assert.Null(TweakScript.Write([new ScriptValue(Hive.User, "Software", "X", new StoredValue(true, "raw:5", "00"))], []));
        Assert.Null(TweakScript.Write([new ScriptValue(Hive.User, "Software", "X", new StoredValue(true, "string", "a\nb"))], []));
    }

    /// <summary>No tweak of the catalog has a value the script cannot write.</summary>
    [Fact]
    public void EveryRegistryTweakHasAScript()
    {
        using var fx = new EngineFixture("{11111111-2222-3333-4444-555555555555}");
        var tweaks = TweakCatalog.Current.Tweaks.Where(t => !t.Hidden && TweakScript.Offers(t)).ToList();
        Assert.True(tweaks.Count > 100, $"only {tweaks.Count} tweaks have a script");
        Assert.All(tweaks, t => Assert.NotNull(TweakScript.Write(fx.Engine.ScriptValues(t)!.Apply, [])));
    }

    // ---------- different from Windows' default

    private static TweakDefinition WithDefault(object value, object? windows, object? missingMeans = null) => Tweak(new RegistryAction
    {
        Hive = Hive.User, Path = @"Software\Test\Script", Name = "D", Value = JsonSerializer.SerializeToElement(value),
        MissingMeans = missingMeans is null ? null : JsonSerializer.SerializeToElement(missingMeans),
        WindowsDefault = windows is null ? new WindowsDefault { Delete = true, Source = "https://example.com" }
            : new WindowsDefault { Value = JsonSerializer.SerializeToElement(windows), Source = "https://example.com" },
    });

    [Theory]
    [InlineData(null, null, null, false)] // not there, as on a fresh Windows
    [InlineData("1", null, null, true)]   // what the tweak writes
    [InlineData("5", null, null, true)]   // a value of somebody else
    [InlineData("0", null, 0, false)]     // written out, but it says what its absence means
    [InlineData("0", 0, null, false)]
    [InlineData(null, 0, null, true)]     // Windows ships a value, and it is gone
    [InlineData(null, 0, 0, false)]
    public void DiffersFromTheDefaultWhoeverChangedIt(string? now, int? windows, int? missingMeans, bool differs)
    {
        using var fx = new EngineFixture();
        if (now is not null) RegistryValue.Write(fx.Registry, Hive.User, @"Software\Test\Script", "D", "dword", now);
        var t = WithDefault(1, windows, missingMeans);
        Assert.Equal(differs, fx.Engine.Detect(t, Pc).DiffersFromDefault);
        Assert.Equal(differs, Assert.Single(fx.Engine.DetectAll([t], Pc)).DiffersFromDefault);
    }

    [Fact]
    public void WithoutASourcedDefaultNothingIsSaid()
    {
        using var fx = new EngineFixture();
        Assert.Null(fx.Engine.Detect(Tweak(Value("D", 1)), Pc).DiffersFromDefault);
    }
}
