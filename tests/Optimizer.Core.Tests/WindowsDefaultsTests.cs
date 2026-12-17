using System.Text.Json;
using Optimizer.Core.Actions;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>"Set back to Windows default": the sourced defaults of a setting made outside Tunero, as one undoable change.</summary>
public class WindowsDefaultsTests
{
    private const string Path = @"SOFTWARE\TuneroTest\Defaults";
    private const string Source = "https://learn.microsoft.com/example";

    private static RegistryAction Value(string name, int value, WindowsDefault? d) =>
        new() { Hive = Hive.Machine, Path = Path, Name = name, Kind = "dword", Value = JsonSerializer.SerializeToElement(value), WindowsDefault = d };

    private static TweakDefinition T(params TweakAction[] actions) => new()
    {
        Id = "network.example",
        Category = "Network",
        Impact = new ImpactInfo { Gaming = 2, Basis = "situational", Effect = ["latency"] },
        Restart = true,
        Actions = [.. actions],
        Sources = ["https://learn.microsoft.com/tweak"],
    };

    /// <summary>Only a tweak whose every value has a default offers it; the change writes each default and keeps the restart.</summary>
    [Fact]
    public void TheChangeWritesEachDefault()
    {
        var withValue = Value("Throttle", -1, new WindowsDefault { Value = JsonSerializer.SerializeToElement(10), Source = Source });
        var absent = Value("Policy", 0, new WindowsDefault { Delete = true, Source = Source + "/policy" });
        var t = T(withValue, absent);

        var change = WindowsDefaults.Build(t)!;
        Assert.Equal("default.network.example", change.Id);
        Assert.Equal(t.DocId, change.DocId);
        Assert.True(change.Hidden);
        Assert.True(change.Restart);
        Assert.Equal([Source, Source + "/policy"], change.Sources);
        var actions = change.Actions.Cast<RegistryAction>().ToList();
        Assert.Equal("10", RegistryAction.Serialize("dword", actions[0].Value));
        Assert.False(actions[0].Delete);
        Assert.True(actions[1].Delete);
        Assert.All(actions, a => Assert.Null(a.WindowsDefault));

        Assert.Null(WindowsDefaults.Build(T(withValue, Value("Other", 1, null))));
        Assert.Null(WindowsDefaults.Build(T(withValue, new ServiceAction { Name = "Spooler", StartType = ServiceStart.Disabled })));
        Assert.False(WindowsDefaults.Offers(change));
    }

    /// <summary>A setting made by another tool goes back to the default, and undo brings the tool's values back.</summary>
    [Fact]
    public async Task UndoBringsBackWhatWasSetBefore()
    {
        using var fx = new EngineFixture();
        RegistryValue.Write(fx.Registry, Hive.Machine, Path, "Throttle", "dword", "4294967295");
        RegistryValue.Write(fx.Registry, Hive.Machine, Path, "Policy", "dword", "0");
        var t = T(Value("Throttle", -1, new WindowsDefault { Value = JsonSerializer.SerializeToElement(10), Source = Source }),
            Value("Policy", 0, new WindowsDefault { Delete = true, Source = Source }));
        var facts = new Facts().Set("os.build", 26300).Set("elevated", true);
        Assert.Equal(TweakState.Applied, fx.Engine.DetectState(t, facts));

        var result = await fx.Engine.ApplyAsync(WindowsDefaults.Build(t)!, facts, new ApplyOptions { ContinueWithoutRestorePoint = true });

        Assert.Equal(ApplyOutcome.Applied, result.Outcome);
        Assert.Equal("10", RegistryValue.Read(fx.Registry, Hive.Machine, Path, "Throttle").Data);
        Assert.False(RegistryValue.Read(fx.Registry, Hive.Machine, Path, "Policy").Existed);
        Assert.Equal(TweakState.NotApplied, fx.Engine.DetectState(t, facts));
        // Turning the tweak on now would write over a backed-up change: its undo comes first, and brings the old state back.
        Assert.Contains(fx.Engine.Detect(t, facts).Blocks, b => b.ReasonKey == "block.conflict" && b.Detail == WindowsDefaults.IdFor(t.Id));

        Assert.True(fx.Engine.Revert(fx.Engine.Resolve(WindowsDefaults.IdFor(t.Id))!).Success);
        Assert.Equal("4294967295", RegistryValue.Read(fx.Registry, Hive.Machine, Path, "Throttle").Data);
        Assert.Equal("0", RegistryValue.Read(fx.Registry, Hive.Machine, Path, "Policy").Data);
    }
}
