using Optimizer.Core.Apps;
using Optimizer.Core.History;

namespace Optimizer.Core.Tests;

/// <summary>Which driver of Windows Update belongs to which device, and which ones are left alone. Nothing asks Windows Update here.</summary>
public sealed class DriverUpdatesTests
{
    private static DriverOffer Offer(string id, string hardware, string cls = "Networking", string title = "Contoso - net", int year = 2026) =>
        new(id, 1, title, hardware, cls, new DateTime(year, 3, 12), 4 << 20);

    private static readonly string[] Ids = [@"PCI\VEN_8086&DEV_15F3&SUBSYS_00001849", @"PCI\VEN_8086&DEV_15F3", @"PCI\VEN_8086&CC_0200"];

    [Fact]
    public void AnOfferBelongsToTheDeviceWhoseIdItNames()
    {
        Assert.Equal("a", DriverOffers.For(Ids, [Offer("b", @"PCI\VEN_10EC&DEV_8125"), Offer("a", @"pci\ven_8086&dev_15f3")])?.Id);
        Assert.Null(DriverOffers.For(Ids, [Offer("b", @"PCI\VEN_10EC&DEV_8125")]));
        Assert.Null(DriverOffers.For([], [Offer("b", "")]));
    }

    /// <summary>As Windows ranks them: the more exact id wins, and of two equally exact drivers the higher version, whatever its date says.</summary>
    [Fact]
    public void TheMostExactAndThenTheNewestOfferIsTaken()
    {
        Assert.Equal("exact", DriverOffers.For(Ids, [Offer("general", Ids[1], year: 2026), Offer("exact", Ids[0], year: 2024)])?.Id);
        Assert.Equal("new", DriverOffers.For(Ids, [Offer("old", Ids[1], year: 2023), Offer("new", Ids[1], year: 2025)])?.Id);
        Assert.Equal("new", DriverOffers.For(Ids, [Offer("old", Ids[1], title: "Intel - net - 23.150.0.4", year: 2025), Offer("new", Ids[1], title: "Intel net Driver Update (24.40.0.4)", year: 2016)])?.Id);
    }

    /// <summary>The titles are Windows Update's own (asked in the test VM on 2026-12-29).</summary>
    [Theory]
    [InlineData("Intel - net - 23.150.0.4", "23.150.0.4")]
    [InlineData("Intel net Driver Update (24.40.0.4)", "24.40.0.4")]
    [InlineData("Realtek - Net - 11.19.602.2025", "11.19.602.2025")]
    [InlineData("INTEL - System - 7/18/1968 12:00:00 AM - 10.1.16.6", "10.1.16.6")]
    [InlineData("Contoso 802.11 adapter", "802.11")]
    [InlineData("Contoso adapter 2", null)]
    public void TheVersionComesFromTheTitle(string title, string? version) => Assert.Equal(version, Offer("a", "x", title: title).Version?.ToString());

    [Fact]
    public void NothingOlderThanTheInstalledDriverIsShown()
    {
        var offer = Offer("a", Ids[0], title: "Intel - net - 23.150.0.4");
        Assert.True(DriverOffers.IsShown(offer, hasDriver: true, "23.60.1.2"));
        Assert.False(DriverOffers.IsShown(offer, hasDriver: true, "23.150.0.4"));
        Assert.False(DriverOffers.IsShown(offer, hasDriver: true, "24.40.0.4"));
        Assert.True(DriverOffers.IsShown(offer, hasDriver: true, null));
    }

    /// <summary>A driver that came with Windows carries Windows' version, 10.0: a maker's 2.1 for the same device is no step back.</summary>
    [Fact]
    public void TheVersionOfWindowsOwnDriversIsNotCompared()
    {
        var own = new DriverRow("Ethernet", "NET", "Microsoft", "Intel", "10.0.26100.1", null, "e2f.inf", @"PCI\VEN_8086&DEV_15F3\1");
        Assert.Null(DriverOffers.MakersVersion(own));
        Assert.True(DriverOffers.IsShown(Offer("a", Ids[0], title: "Intel - net - 2.1.4.3"), hasDriver: true, DriverOffers.MakersVersion(own)));
        Assert.Equal("1.0.2.6", DriverOffers.MakersVersion(own with { Inf = "oem7.inf", Version = "1.0.2.6" }));
    }

    /// <summary>An extension or a software component adds to another driver: alone it is none, and Windows brings it by itself.</summary>
    [Fact]
    public void PartsOfAnotherDriverAreNotShown()
    {
        Assert.False(DriverOffers.IsShown(Offer("e", Ids[0], "Extension", "Intel Corporation - Extension - 32.0.101.5768"), hasDriver: true));
        Assert.False(DriverOffers.IsShown(Offer("e", Ids[0], "OtherHardware", "Intel Corporation Extension Driver Update (32.0.101.7088)"), hasDriver: false));
        Assert.False(DriverOffers.IsShown(Offer("s", Ids[0], "OtherHardware", "Realtek - SoftwareComponent - 1.0.0.5"), hasDriver: false));
    }

    /// <summary>
    /// Firmware is Windows Update's own business, and a graphics card that works gets its driver from its maker: the one of
    /// Windows Update is mostly older. Without any driver it is better than none.
    /// </summary>
    [Fact]
    public void FirmwareIsNeverOfferedAndGraphicsOnlyWithoutADriver()
    {
        Assert.False(DriverOffers.IsShown(Offer("f", "UEFI\\RES_{1}", "Firmware"), hasDriver: true));
        Assert.False(DriverOffers.IsShown(Offer("f", "UEFI\\RES_{1}", "OtherHardware"), hasDriver: false));
        Assert.False(DriverOffers.IsShown(Offer("g", @"PCI\VEN_10DE", "Video"), hasDriver: true));
        Assert.True(DriverOffers.IsShown(Offer("g", @"PCI\VEN_10DE", "Video"), hasDriver: false));
        Assert.True(DriverOffers.IsShown(Offer("n", @"PCI\VEN_8086"), hasDriver: true));
    }

    /// <summary>What Windows Update says at the end of an installation, in the states the page tells apart.</summary>
    [Theory]
    [InlineData(2, false, DriverChange.Done)]
    [InlineData(2, true, DriverChange.Restart)]
    [InlineData(3, false, DriverChange.Failed)]
    [InlineData(4, true, DriverChange.Failed)]
    [InlineData(5, false, DriverChange.Failed)]
    public void OnlyACompleteInstallationCounts(int code, bool restart, DriverChange expected) =>
        Assert.Equal(expected, DriverOffers.StateOf(code, restart));

    /// <summary>Going back is for a maker's driver: Windows' own have none before them, and NVIDIA advises against it for graphics.</summary>
    [Fact]
    public void GoingBackIsNotOfferedForGraphicsAndWindowsOwnDrivers()
    {
        static DriverRow Row(string cls, string maker, string? inf, string id = @"PCI\VEN_8086&DEV_15F3\1") => new("Device", cls, maker, maker, "1.0", null, inf, id);
        Assert.True(DriverOffers.CanGoBack(Row("NET", "Intel", "oem2.inf")));
        Assert.False(DriverOffers.CanGoBack(Row("DISPLAY", "NVIDIA", "oem1.inf")));
        Assert.False(DriverOffers.CanGoBack(Row("NET", "Microsoft", "netrndis.inf")));
        Assert.False(DriverOffers.CanGoBack(Row("NET", "Intel", null)));
    }

    [Fact]
    public void ADriverIsAKindOfItsOwnInTheHistory()
    {
        var record = new DriverRecord { Device = "Ethernet", Back = true };
        Assert.Equal(HistoryKind.Driver, HistoryRuns.KindOf(record));
        var line = System.Text.Json.JsonSerializer.Serialize<HistoryRecord>(record);
        Assert.Contains("\"kind\":\"driver\"", line);
        var read = Assert.IsType<DriverRecord>(System.Text.Json.JsonSerializer.Deserialize<HistoryRecord>(line));
        Assert.Equal(("Ethernet", true), (read.Device, read.Back));
    }
}
