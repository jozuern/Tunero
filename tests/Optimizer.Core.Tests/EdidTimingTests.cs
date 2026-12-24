using Optimizer.Core.Catalog;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using static Optimizer.Core.Tests.FindingAssert;

namespace Optimizer.Core.Tests;

/// <summary>
/// The modes a monitor lists, from real EDIDs with the serial numbers set to zero, and what F2 makes of them at the
/// monitor's own resolution. The Dell and the AU Optronics dump are from github.com/linuxhw/EDID (CC BY 4.0).
/// </summary>
public class EdidTimingTests
{
    /// <summary>AOC 27G1G4: 144 Hz in the base block, a CTA extension block with TV modes.</summary>
    private const string Aoc =
        "00FFFFFFFFFFFF0005E3012700000000281E0104A53C22783B0CC1AF4F40AB25145054BFEF00D1C081803168317C4568457C6168617C023A801871382D40582C" +
        "450056502100001EFC7E8088703812401820350056502100001E000000FC003237473147340A202020202020000000FD003090A0A021010A2020202020200156" +
        "020328F14C0103051404131F120211903F230907078301000065030C001000681A00000101309000866F80A0703840403020350056502100001EFE5B80A07038" +
        "35403020350056502100001E011D007251D01E206E28550056502100001E7C2E90A0601A1E403020360056502100001A0000000000000000000000000000004A";

    /// <summary>Dell AW2725DF: 60 Hz in the base block, 360 Hz only in a DisplayID 1.2 block (Digital/Dell/DELA252/0C9D9CD7543D).</summary>
    private const string Dell =
        "00FFFFFFFFFFFF0010AC52A20000000034210104B53B21783BEFF5B04D3DB6240D5054A54B00714F8180A9C0D1C00101010101010101565E00A0A0A029503020" +
        "35004E4E2100001A000000FF00300A2020202020202020202020000000FC0041573237323544460A20202020000000FD0E3069FFFFA9010A202020202020024A" +
        "020334B14C3F2221201F13121004030201E305C301E60605018A4F02741A0000030330F000A08A024F0368010000008900E200EA40E7006AA0A0675008209804" +
        "4E4E2100001A6FC200A0A0A05550302035004E4E2100001AA0DD8078703850401C20980C4E4E2100001A000000000000000000000000000000000000000000C8" +
        "7012790300030128CA9C0108FF099F002F801F009F05B2000200040027940204FF099F002F801F009F051D010200040000000000000000000000000000000000" +
        "00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000890";

    /// <summary>Laptop panel AU Optronics B160QAN02.N: 165 Hz only in a DisplayID 2.0 block (Digital/AU Optronics/AUO28B2/598484914457).</summary>
    private const string Panel =
        "00FFFFFFFFFFFF0006AFB2280000000001220104A5221678034485AD5243B2260D5054000000010101010101010101010101010101016B6E00A0A04084603020" +
        "FA0C58D7100000180000000F0000000000000000000000000020000000FD0C30A51F1F4E010A202020202020000000FE004231363051414E30322E4E200A0244" +
        "702079020022001471DC0B85FF099F002F801F003F0683003E00090025010971DC0B71DC0B30A580810015741A0000035130A5000000000000A5000000000000" +
        "0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000A890" +
        "02030F00E3058000E606010160604900000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000008D";

    private static EdidInfo Parse(string hex) => DisplayProbe.ParseEdid(Convert.FromHexString(hex))!;

    [Theory]
    [InlineData(Aoc, 1920, 1080, 144.001)]
    [InlineData(Dell, 2560, 1440, 359.979)]
    [InlineData(Panel, 2560, 1600, 165.002)] // the clock unit of version 1 would give 1650
    public void FindsTheFastestModeWhereverItIsListed(string edid, int width, int height, double hz)
    {
        var info = Parse(edid);
        Assert.False(info.ExtensionsMissing);
        Assert.Equal((width, height), info.NativeSize);
        Assert.Equal(hz, info.MaxRefreshAt(width, height)!.Value, 2);
    }

    [Fact]
    public void ReadsTimingsAndTvModesOfTheCtaBlock()
    {
        var modes = Parse(Dell).Timings;
        Assert.Contains(modes, m => (m.Width, m.Height) == (1920, 1080) && Math.Abs(m.RefreshHz - 239.757) < 0.01); // detailed timing
        Assert.Contains(modes, m => (m.Width, m.Height, m.RefreshHz) == (1920, 1080, 120));                       // mode number 63
        Assert.Null(Parse(Dell).MaxRefreshAt(3840, 2160));
        Assert.True(Parse(Panel).Timings.Single(m => m.RefreshHz > 160).Preferred);
    }

    /// <summary>Windows can hold only the first 128 bytes of an EDID that announces more: what they say still counts.</summary>
    [Fact]
    public void AShortCopyIsReadAsFarAsItGoes()
    {
        var info = Parse(Dell[..256]);
        Assert.True(info.ExtensionsMissing);
        Assert.Equal(59.95, info.MaxRefreshAt(2560, 1440)!.Value, 2);
        Assert.Equal(360, info.MaxVHz);
    }

    [Fact]
    public void ADamagedBlockIsSkippedAndTheOthersCount()
    {
        var bytes = Convert.FromHexString(Dell);
        bytes[130] ^= 0x55; // in the CTA block: its checksum no longer fits
        var info = DisplayProbe.ParseEdid(bytes)!;
        Assert.True(info.ExtensionsMissing);
        Assert.Null(info.MaxRefreshAt(1920, 1080));
        Assert.Equal(359.98, info.MaxRefreshAt(2560, 1440)!.Value, 2);
    }

    /// <summary>Whatever an extension block holds, reading it ends and never fails.</summary>
    [Fact]
    public void RandomBlocksNeverBreakTheReader()
    {
        var random = new Random(7);
        for (var i = 0; i < 2000; i++)
        {
            var bytes = Convert.FromHexString(Dell);
            random.NextBytes(bytes.AsSpan(128));
            foreach (var (start, tag) in new[] { (128, (byte)0x02), (256, (byte)0x70) })
            {
                bytes[start] = tag;
                bytes[start + 127] = 0;
                bytes[start + 127] = (byte)-bytes.Skip(start).Take(128).Sum(b => b);
            }
            Assert.All(DisplayProbe.ParseEdid(bytes)!.Timings, t => Assert.True(t.Width > 0 && t.Height > 0 && double.IsFinite(t.RefreshHz)));
        }
    }

    // ---------------- F2 at the monitor's own resolution ----------------

    private static HardwareProfile Monitor(EdidInfo? edid, uint connection, params DisplayMode[] modes) => new()
    {
        Os = TestData.Os(),
        Displays = [TestData.Display("Monitor", 60, 60) with { Edid = edid, Modes = modes, OutputTechnology = connection, IsInternal = DisplayProbe.IsInternalOutput(connection) }],
    };

    private static DisplayMode Mode(int width, int height, int hz) => new(width, height, hz, 32);

    /// <summary>The Dell on a slow cable: 60 Hz at 1440p, 240 Hz at 1080p. Its own list has 360 Hz at 1440p: proof.</summary>
    [Fact]
    public void AListedRateThatWindowsDoesNotOfferIsAProblem()
    {
        var f = One(new EdidRefreshCheck(), Monitor(Parse(Dell) with { MaxVHz = null }, 5, Mode(2560, 1440, 60), Mode(1920, 1080, 240)));
        Assert.Equal((FindingStatus.Problem, "2560 × 1440", "360", "60"), (f.Status, f.Params["native"], f.Params["nativeListed"], f.Params["nativeOffered"]));
        AssertRenders(f);
        // No resolution gets the rate: the plain result, without naming one.
        var everywhere = One(new EdidRefreshCheck(), Monitor(Parse(Dell), 5, Mode(2560, 1440, 60), Mode(1920, 1080, 60)));
        Assert.Equal((FindingStatus.Problem, ""), (everywhere.Status, everywhere.Params["native"]));
        AssertRenders(everywhere);
    }

    private static readonly EdidInfo FourK = new("ABC", 1, "4K 144", 48, 144, 3840, 2160, 60) { Timings = [new EdidTiming(3840, 2160, 60)] };

    /// <summary>A 4K 144 Hz monitor on HDMI 2.0 lists only 60 Hz at 4K there. Nothing proves the limit, so it stays a note.</summary>
    [Fact]
    public void ARateOnlyAtALowerResolutionIsANote()
    {
        var f = One(new EdidRefreshCheck(), Monitor(FourK, 5, Mode(3840, 2160, 60), Mode(1920, 1080, 144)));
        Assert.Equal((FindingStatus.Info, "hdmi", "3840 × 2160"), (f.Status, f.Variant, f.Params["native"]));
        AssertRenders(f);
    }

    public static TheoryData<EdidInfo?, uint, DisplayMode[]> Fine => new()
    {
        { FourK, 10, [Mode(3840, 2160, 144), Mode(1920, 1080, 144)] },
        { FourK with { MaxVHz = 320 }, 10, [Mode(3840, 2160, 160), Mode(1920, 1080, 320)] },      // dual mode monitor
        { FourK with { MaxVHz = 60 }, 5, [Mode(3840, 2160, 60), Mode(1920, 1080, 75)] },          // 75 Hz modes of a 60 Hz monitor
        { FourK with { MaxVHz = 76 }, 10, [Mode(3840, 2160, 60), Mode(1280, 1024, 75)] },         // DELL P2417H: 75 Hz only at small sizes
        { FourK with { MaxVHz = 120 }, 11, [Mode(3840, 2160, 60), Mode(1920, 1080, 120)] },       // a built-in panel has no cable
        { FourK, 10, [Mode(2560, 1440, 144)] },                                                    // the resolution is not offered: nothing to compare
    };

    [Theory]
    [MemberData(nameof(Fine))]
    public void OtherMonitorsPass(EdidInfo? edid, uint connection, DisplayMode[] modes) =>
        Assert.Equal(FindingStatus.Ok, One(new EdidRefreshCheck(), Monitor(edid, connection, modes)).Status);

    [Fact]
    public void ColorFormatIsReadAndNamed()
    {
        Assert.Equal(new ColorFormat(ColorEncoding.YCbCr422, 8), DisplayProbe.Color(2, 8));
        Assert.Null(DisplayProbe.Color(9, 8));
        Assert.Null(DisplayProbe.Color(0, 0));
        Assert.Equal("RGB (full color), 10 bits per color", Optimizer.Core.Docs.Labels.Current.Value("en", FactValues.Color(new ColorFormat(ColorEncoding.Rgb, 10))));
        foreach (var encoding in Enum.GetValues<ColorEncoding>())
        foreach (var lang in Optimizer.Core.Docs.DocStore.Languages)
            Assert.True(Optimizer.Core.Docs.Labels.Current.Has(lang, $"value.color{encoding}"));
    }
}
