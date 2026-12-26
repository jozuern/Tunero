using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Optimizer.Core.Power;
using Optimizer.Core.Tweaks;
using Xunit.Abstractions;

namespace Optimizer.Core.Tests;

/// <summary>The active power plan of this PC as Tunero reads it, next to what powercfg says (Category=Hardware, reading only).</summary>
public partial class PowerSettingsHardwareTests(ITestOutputHelper output)
{
    private sealed record Listed(Guid Group, Guid Setting, uint Mains, uint Battery);

    [Fact]
    [Trait("Category", "Hardware")]
    public void ThePlanIsWhatPowercfgLists()
    {
        var context = ReadOnlyContext.Create(null);
        var watch = Stopwatch.StartNew();
        var plan = PowerSettings.Read(context.Power, context.PowerSettings!, TweakCatalog.Current, "en")!;
        var first = watch.ElapsedMilliseconds;
        watch.Restart();
        var again = PowerSettings.WithValues(plan, context.Power, context.PowerSettings!)!;
        output.WriteLine($"{plan.Name}: {plan.Settings.Count()} settings in {plan.Groups.Count} groups, read in {first} ms, values again in {watch.ElapsedMilliseconds} ms");
        foreach (var g in plan.Groups)
        {
            output.WriteLine($"[{g.Name}]");
            foreach (var s in g.Settings)
                output.WriteLine($"  {s.Info.Name}{(s.Info.Hidden ? " (hidden)" : "")}: {Side(s, false)} | {Side(s, true)}{(s.Writers.Count > 0 ? $" <- {string.Join(", ", s.Writers.Select(w => w.TweakId))}" : "")}");
        }

        var every = ByPowercfg(context, "/qh");
        Assert.True(every.Count > 100, "powercfg /qh was not understood");
        Assert.Equal(every.OrderBy(l => l.Group).ThenBy(l => l.Setting),
            plan.Settings.Select(s => new Listed(s.Info.Group, s.Info.Id, s.Mains.Now!.Value, s.Battery.Now!.Value)).OrderBy(l => l.Group).ThenBy(l => l.Setting));
        // Without the "h" powercfg leaves out what Windows hides.
        Assert.Equal(ByPowercfg(context, "/q").Select(l => l.Setting).Order(), plan.Settings.Where(s => !s.Info.Hidden).Select(s => s.Info.Id).Order());

        Assert.All(plan.Settings, s => Assert.NotEmpty(s.Info.Name));
        // Every value in use is one the setting accepts, so choosing it again is never refused.
        Assert.All(plan.Settings.Where(s => s.Info.Range is not null || s.Info.Options.Count > 0), s =>
        {
            Assert.True(s.Info.Accepts(s.Mains.Now!.Value), $"{s.Info.Name}: {s.Mains.Now}");
            Assert.True(s.Info.Accepts(s.Battery.Now!.Value), $"{s.Info.Name}: {s.Battery.Now}");
        });
        // Records compare lists by reference: the values are what counts.
        Assert.Equal(plan.Settings.Select(s => (s.Info.Id, s.Mains, s.Battery)), again.Settings.Select(s => (s.Info.Id, s.Mains, s.Battery)));
    }

    /// <summary>What a caution says is about the value with that number: this Windows still names it the way its page does.</summary>
    [Fact]
    [Trait("Category", "Hardware")]
    public void TheCautionsNameValuesThisWindowsHas()
    {
        var context = ReadOnlyContext.Create(null);
        var plan = PowerSettings.Read(context.Power, context.PowerSettings!, TweakCatalog.Current, "en")!;
        foreach (var s in plan.Settings.Where(s => s.Cautions.Count > 0))
            foreach (var c in s.Cautions)
            {
                output.WriteLine($"{s.Info.Name} = {s.Info.Text(c.Value)} ({s.Info.Options.FirstOrDefault(o => o.Index == c.Value)?.Description}) {c.TextKey}");
                Assert.True(s.Info.Accepts(c.Value), s.Info.Name);
            }
    }

    private static string Side(PowerSetting s, bool battery) =>
        s.Side(battery) is var side && side.Now is { } now
            ? s.Info.Text(now) + (side.DiffersFromDefault ? $" (default {s.Info.Text(side.Default!.Value)})" : side.Default is null ? " (no default)" : "") + (side.ByPolicy ? " (policy)" : "") : "?";

    /// <summary>By the ids and numbers only: the words are in the language of Windows. A setting's last two numbers are its values.</summary>
    private static List<Listed> ByPowercfg(Actions.ActionContext context, string argument)
    {
        var (_, text) = context.Processes.Run("powercfg.exe", argument);
        var list = new List<Listed>();
        Guid group = default, setting = default;
        var numbers = new List<uint>();
        void Done()
        {
            if (setting != default) list.Add(new Listed(group, setting, numbers[^2], numbers[^1]));
            setting = default;
            numbers.Clear();
        }
        foreach (var line in text.Split('\n'))
        {
            if (Id().Match(line) is { Success: true } id)
            {
                Done();
                if (id.Groups[1].Length == 2) group = Guid.Parse(id.Groups[2].Value);
                else if (id.Groups[1].Length == 4) setting = Guid.Parse(id.Groups[2].Value);
            }
            else if (Number().Match(line) is { Success: true } number) numbers.Add(uint.Parse(number.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }
        Done();
        return list;
    }

    [GeneratedRegex(@"^( *)\S.*\b([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})\b")]
    private static partial Regex Id();

    [GeneratedRegex(@": 0x([0-9a-f]{8})\s*$")]
    private static partial Regex Number();
}
