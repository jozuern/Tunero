using Optimizer.Core.Actions;
using Optimizer.Core.Docs;
using Optimizer.Core.Interop;
using Optimizer.Core.Search;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>How values and targets read in the confirmation, the details and the change log.</summary>
public sealed class ValueTextTests
{
    /// <summary>A large number also in hex, as guides write it; small numbers and other text stay as they are.</summary>
    [Fact]
    public void LargeNumbersShowTheirHex()
    {
        var labels = Labels.Current;
        Assert.Equal("4294967295 (0xFFFFFFFF)", labels.Display("en", "4294967295"));
        Assert.Equal("65536 (0x10000)", labels.Display("en", "65536"));
        Assert.Equal("10", labels.Display("en", "10"));
        Assert.Equal("65535", labels.Display("en", "65535"));
        Assert.Equal("-1", labels.Display("en", "-1"));
    }

    /// <summary>
    /// Bytes read as the Registry Editor shows them. The bytes of UserPreferencesMask with the visual effects off have only
    /// decimal digits and were taken for a number: "9012038010000000 (0x2004669C49D280)" stood in the confirmation.
    /// </summary>
    [Theory]
    [InlineData("binary", "9012038010000000", "90 12 03 80 10 00 00 00")]
    [InlineData("binary", "9E1E078012000000", "9E 1E 07 80 12 00 00 00")]
    [InlineData("none", "00000001", "00 00 00 01")]
    [InlineData("raw:7", "0A", "0A")]
    [InlineData("string", "9012038010000000", "9012038010000000 (0x2004669C49D280)")]
    // The switch of a startup program keeps its bytes in the kind and the word for people in the data: "Di sa bl ed".
    [InlineData("raw:030000007F91BA6A6496DD01", "Disabled", "Disabled")]
    [InlineData("raw:", "Enabled", "Enabled")]
    public void BytesReadAsInTheRegistryEditor(string kind, string data, string shown) =>
        Assert.Equal(shown, Labels.Current.Display("en", new StoredValue(true, kind, data).Display));

    /// <summary>A whole registry key reads with its counts in singular or plural, in both languages.</summary>
    [Fact]
    public void RegistryKeyCountsUseSingularAndPlural()
    {
        var labels = Labels.Current;
        Assert.Equal("key with 1 value and 0 subkeys", labels.Display("en", "@regkey:1:0"));
        Assert.Equal("key with 2 values and 1 subkey", labels.Display("en", "@regkey:2:1"));
        Assert.Equal("Schlüssel mit 1 Wert und 0 Unterschlüsseln", labels.Display("de", "@regkey:1:0"));
        Assert.Equal("Schlüssel mit 2 Werten und 1 Unterschlüssel", labels.Display("de", "@regkey:2:1"));
    }

    /// <summary>An NVIDIA setting without a value of the profile falls back to the driver's default, not Windows'.</summary>
    [Fact]
    public void NvidiaSettingsSayDriverDefault()
    {
        var labels = Labels.Current;
        Assert.Equal("(driver default)", NvidiaDrsAction.DriverDefault.Display);
        Assert.Equal("(not set)", StoredValue.Missing.Display);
        Assert.Equal(labels.Get("de", "value.driverDefault"), labels.Display("de", NvidiaDrsAction.DriverDefault.Display));
        Assert.True(NvidiaDrsAction.DriverDefault.SameAs(StoredValue.Missing));
    }

    /// <summary>
    /// A registry value that exists without data reads "empty", not as nothing: "from not set to ****" stood in the
    /// details, and an empty New column in the confirmation. A line without a current value keeps its empty text.
    /// </summary>
    [Fact]
    public void AnEmptyValueSaysSo()
    {
        var labels = Labels.Current;
        var empty = new StoredValue(true, "string", "").Display;
        Assert.Equal(("empty", "leer"), (labels.Display("en", empty), labels.Display("de", empty)));
        Assert.Equal("", labels.Display("en", ""));

        using var fx = new EngineFixture();
        var menu = TweakCatalog.Current.Tweaks.First(t => t.Id == "explorer.classicContextMenu");
        var page = DocStore.GetOrEnglish(menu.DocId, "en")!;
        Assert.Contains("from not set (Windows default) to **empty**", DocStore.RenderTweak(page, fx.Engine.Preview(menu), [], ""));
        foreach (var a in menu.Actions) a.Restore(fx.Context, a.Desired(fx.Context));
        Assert.Contains("already **empty**", DocStore.RenderTweak(page, fx.Engine.Preview(menu), [], ""));
    }

    /// <summary>The target names the setting as NVIDIA does, in the UI language, and keeps the ID to look it up.</summary>
    [Fact]
    public void NvidiaTargetsNameTheSetting()
    {
        using var fx = new EngineFixture();
        var labels = Labels.Current;
        var global = new NvidiaDrsAction { SettingId = Nvapi.SettingPreRenderLimit, Value = 1 }.TargetLabel(fx.Context);
        Assert.Equal("NVIDIA global profile: Maximum pre-rendered frames (0x007BA09E)", labels.Render("en", global));
        Assert.Equal("NVIDIA, globales Profil: Maximale Anzahl vorgerenderter Bilder (0x007BA09E)", labels.Render("de", global));
        var unnamed = new NvidiaDrsAction { SettingId = 0x12345678, Value = 1 }.TargetLabel(fx.Context);
        Assert.Equal("NVIDIA global profile: setting 0x12345678", labels.Render("en", unnamed));
    }

    /// <summary>The Tweaks page's own search finds a tweak by the registry value it writes, as the title bar search does.</summary>
    [Fact]
    public void TweakWordsHoldTheValueNames()
    {
        var hags = TweakCatalog.Current.Tweaks.First(t => t.Actions.OfType<RegistryAction>().Any(a => a.Name == "HwSchMode"));
        Assert.Contains("HwSchMode", SearchEngine.TweakWords(hags));
    }
}
