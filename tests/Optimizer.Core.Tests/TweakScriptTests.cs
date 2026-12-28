using System.Text.Json;
using Optimizer.Core.Actions;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>One change as a PowerShell script and "Different from Windows' default": what the engine reads from the registry for both.</summary>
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

    private static ScriptFile Script(EngineFixture fx, TweakDefinition t, bool undo = false) =>
        fx.Engine.ScriptsFor([t]).Write(ScriptFormat.PowerShell, undo, "en", _ => "Title\r\nline two", "2.0.0");

    [Fact]
    public void EveryTypeIsWrittenAsPowerShellReadsIt()
    {
        using var fx = new EngineFixture();
        var t = Tweak(Value("D", 4294967295u), Value("Q", 5ul, "qword"), Value("S", "it's \u2019", "string"), Value("E", "%TEMP%", "expandString"),
            Value("M", new[] { "a", "b" }, "multiString"), Value("B", "0AFF", "binary"));
        var script = Script(fx, t).Text;
        Assert.Contains("\r\n# Title line two\r\n", script);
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
        Assert.Contains("'Kept', [int](7), 'DWord')", Script(fx, t, undo: true).Text);
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(t, Pc, Options)).Outcome);
        var undo = Script(fx, t, undo: true).Text;
        Assert.StartsWith("#Requires -RunAsAdministrator\r\n", undo);
        Assert.Contains("'Kept', [int](7), 'DWord')", undo);
        Assert.Contains(@"$key = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey('Software\Test\Script', $true)", undo);
        Assert.Contains("$key.DeleteValue('New', $false)", undo);
    }

    /// <summary>A service or task that this PC does not have is left out of the change, and of its undo: there was no undo script for the whole change.</summary>
    [Fact]
    public void WhatThisPcDoesNotHaveDoesNotTakeTheUndoAway()
    {
        using var fx = new EngineFixture();
        fx.Services.Start["DiagTrack"] = ServiceStart.Automatic;
        ServiceAction Off(string name) => new() { Name = name, StartType = ServiceStart.Disabled };
        var undo = Script(fx, Tweak(Off("DiagTrack"), Off("NotHere")), undo: true).Text;
        Assert.Contains("DiagTrack", undo);
        Assert.DoesNotContain("NotHere", undo);
        // With none of it here there is nothing to bring back.
        Assert.Null(Assert.Single(fx.Engine.ScriptsFor([Tweak(Off("NotHere"))]).Changes).Undo);
    }

    [Fact]
    public void WithoutAnOriginalThereIsNoUndo()
    {
        using var fx = new EngineFixture();
        RegistryValue.Write(fx.Registry, Hive.User, @"Software\Test\Script", "D", "dword", "1");
        var t = Tweak(Value("D", 1));
        Assert.Equal((1, 0), (Script(fx, t).Written, Script(fx, t, undo: true).Written));
    }

    /// <summary>The Windows 10 context menu follows a key that exists, not a value: undo has to take the empty keys away too.</summary>
    [Fact]
    public void UndoTakesAwayTheKeysThatCount()
    {
        using var fx = new EngineFixture();
        // As in every Windows: the change creates only the two keys of each class.
        fx.Registry.Open(Hive.User, @"Software\Classes\CLSID", writable: true, create: true)!.Dispose();
        var undo = Script(fx, TweakCatalog.Current.Get("explorer.classicContextMenu")!, undo: true).Text;
        Assert.Contains(@"InprocServer32', $false) }", undo);
        Assert.Equal(4, undo.Split("DeleteSubKey").Length - 1); // two classes with a key and a subkey each
    }

    /// <summary>What the button is shown for is what a script then holds.</summary>
    [Fact]
    public void AScriptIsOfferedForWhatItCanHold()
    {
        using var fx = new EngineFixture();
        Assert.True(ScriptSet.Offers(Tweak(Value("D", 1), new ServiceAction { Name = "Spooler" })));
        Assert.False(ScriptSet.Offers(Tweak()));
        var others = Tweak(Value("D", 1, hive: Hive.DefaultUser));
        Assert.False(ScriptSet.Offers(others));
        Assert.Equal(0, Script(fx, others).Written);
        Assert.False(ScriptSet.Offers(TweakCatalog.Current.Get("power.gamingPlan")!));
        Assert.Null(new ScriptValue(Hive.User, "Software", "X", new StoredValue(true, "raw:5", "00")).PowerShell());
        Assert.Null(new ScriptValue(Hive.User, "Software", "X", new StoredValue(true, "string", "a\nb")).PowerShell());
    }

    /// <summary>No tweak of the catalog that offers a script has a value the script cannot write.</summary>
    [Fact]
    public void EveryTweakThatOffersAScriptHasOne()
    {
        using var fx = new EngineFixture("{11111111-2222-3333-4444-555555555555}");
        var tweaks = TweakCatalog.Current.Tweaks.Where(t => !t.Hidden && ScriptSet.Offers(t)).ToList();
        Assert.True(tweaks.Count > 100, $"only {tweaks.Count} tweaks have a script");
        // Null steps are what no script can write; a change with nothing to do on this PC has no steps at all.
        Assert.Empty(fx.Engine.ScriptsFor(tweaks).Changes.Where(c => c.Apply.Any(p => p.Step?.PowerShell() is null)).Select(c => c.Tweak.Id));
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
