using Optimizer.Core.Catalog;
using Optimizer.Core.Findings.Checks;

namespace Optimizer.Core.Tests;

/// <summary>
/// Real part numbers against the decoders in ram.json: from the memory lists of NZXT, ASUS and the module makers, and from
/// public hardware dumps (github.com/linuxhw/DMI), which hold the name Windows reads. A wrong speed would send someone into
/// the BIOS for nothing, so each decoder has several.
/// </summary>
public class RamDecoderTests
{
    private static readonly CatalogData C = CatalogData.Current;

    [Theory]
    [InlineData("FF3D532G6000HC38ADC01", 6000)]
    [InlineData("FLBD516G5200HC40CBK", 5200)]
    [InlineData("CTCED548G7200HC34ADC01", 7200)]
    [InlineData("CTCWD596G6800HC36DDC01", 6800)]
    [InlineData("FF3D516G6400HC40BBK", 6400)]
    [InlineData("UD5-6000", 6000)]
    [InlineData("UD5-5600", 5600)]
    [InlineData("UD5-8000", 8000)]
    [InlineData("TEAMGROUP-UD4-3600", 3600)]
    [InlineData("TEAMGROUP-UD4-3200", 3200)]
    [InlineData("TEAMGROUP-SD4-2666", 2666)]
    [InlineData("AX5U6000C3016G-DCLARWH", 6000)]
    [InlineData("AX5U7200C3416G-CLARBK", 7200)]
    [InlineData("AX5U6400C3224G-BLABK", 6400)]
    [InlineData("AX4U360038G17-ST60", 3600)]
    [InlineData("AX4U3200316G16-DB30", 3200)]
    [InlineData("AX4U413338G19-DT60", 4133)]
    [InlineData("AD5U480016G-B", 4800)]
    [InlineData("AD5U56008G-B", 5600)]
    [InlineData("AD5S560032G-SFW", 5600)]
    [InlineData("AD4S320038G22-BHYD", 3200)]
    [InlineData("AO1P24HC8T1-BSFS", 2400)]
    [InlineData("AO1P32NC8T1-BZ4SHD", 3200)]
    [InlineData("AO2P26KCST2", 2666)]
    [InlineData("AO1P21FC8T1-BSKS", 2133)]
    [InlineData("CT16G48C40U5.M8A1", 4800)]
    [InlineData("CT2K16G48C40U5", 4800)]
    [InlineData("CT16G56C46U5.M8G1", 5600)]
    [InlineData("CT32G52C42U5.M16G1", 5200)]
    [InlineData("CT16G56C46S5.M8G1", 5600)]
    [InlineData("CT8G48C40S8U5.C8B1", 4800)]
    [InlineData("CP16G60C36U5B.M8D1", 6000)]
    [InlineData("CT8G4DFS824A.C8FBD1", 2400)]
    [InlineData("CT16G4DFD832A.16FE1", 3200)]
    [InlineData("CT8G4DFS832A.8FE1", 3200)]
    [InlineData("CT8G4DFRA32A.C8FN", 3200)]
    [InlineData("CP16G4DFRA32A.M16FE", 3200)]
    [InlineData("CT8G4SFRA32A.M8FRS", 3200)]
    [InlineData("CT8G4DFS8213.8FB1", 2133)]
    [InlineData("CT16G4DFD8266.16FE1", 2666)]
    [InlineData("CT8G4DFS8266.M8FE", 2666)]
    [InlineData("CT8G4DFRA266.C8FN", 2666)]
    [InlineData("CT16G4SFD8266.M16FE", 2666)]
    [InlineData("BLS8G4D240FSBK.8FBD", 2400)]
    [InlineData("BLE8G4D30AEEA.K16FE", 3000)]
    [InlineData("BLS16G4D32AESB.M16FE", 3200)]
    [InlineData("BLS8G4D26BFSBK.8FD", 2666)]
    [InlineData("BLE8G4D36BEEAK.M8FE1", 3600)]
    [InlineData("BLM16G40C18U4B.M8FB1", 4000)]
    [InlineData("BLM8G40C18U4BL.M8FE1", 4000)]
    [InlineData("BLM8G44C19U4B.M8FE1", 4400)]
    [InlineData("LD5DU016G-R4800CS2A", 4800)]
    [InlineData("LD5EU016G-R6400GDGA", 6400)]
    [InlineData("LD5FU016G-R6000GD2A", 6000)]
    [InlineData("LD5BU016G-6000LA", 6000)]
    [InlineData("LD4AS016G-3200ST", 3200)]
    [InlineData("LD4AU008G-H2666GST", 2666)]
    [InlineData("LD5U16G72C34LA-RGD", 7200)]
    [InlineData("LD5U16G60C32LG-RUD", 6000)]
    [InlineData("LD5U16G56C36LG-RUD", 5600)]
    [InlineData("LD4S16G32C22ST", 3200)]
    [InlineData("KD5AGUA80-56K380Y", 5600)]
    [InlineData("KD5AGUA80-62E400S", 6200)]
    [InlineData("KD5AGUA80-72B360S", 7200)]
    [InlineData("KD5AGUA80-80D380G", 8000)]
    [InlineData("KD4AGU880-36A180X", 3600)]
    [InlineData("KD48GU880-32A160U", 3200)]
    [InlineData("KD44GU481-26N1600", 2666)]
    [InlineData("IM48GU88N24-FFFHMZ", 2400)]
    [InlineData("IM4AGU88A30-FGGHMZ", 3000)]
    [InlineData("IM48GU88N26-FFFHMZ", 2666)]
    [InlineData("IM48GU88N21-FFFHMB", 2133)]
    [InlineData("IM416U08N26", 2666)]
    [InlineData("MD8GD4320016XRGB", 3200)]
    [InlineData("MD32GK2D4320016XRGB", 3200)]
    [InlineData("MD32GK2D5600030XRGB", 6000)]
    [InlineData("MD32GK2D5600040MXRGB", 6000)]
    [InlineData("MD32GK2D5640032MXRGB", 6400)]
    [InlineData("SP008GXLZU320BSA", 3200)]
    [InlineData("SP008GBLFU266B02", 2666)]
    [InlineData("SP008GBLFU240B02", 2400)]
    [InlineData("SP032GXLWU560FDH", 5600)]
    [InlineData("SP016GILVU560FH0", 5600)]
    [InlineData("SP016GISVU480FH0", 4800)]
    [InlineData("TMXPL1666832KWK", 6600)]
    [InlineData("TMXPL2472834KWK", 7200)]
    [InlineData("TMXSO1666832WWK", 6600)]
    [InlineData("TMXPL1662836KWK", 6200)]
    [InlineData("TMXPL3260834SWK", 6000)]
    [InlineData("TL48G36S8BNRGB18", 3600)]
    [InlineData("TL48G30S816RGB", 3000)]
    [InlineData("TL8G41819D-E6PRAAK", 4133)]
    [InlineData("TL16G36818A-E6PRSWK", 3600)]
    [InlineData("TL48G32S8KGRGB16", 3200)]
    [InlineData("AH5U16G56C522MBAA", 5600)]
    [InlineData("AH5U32G52C502MBAA-2", 5200)]
    [InlineData("AH5U32G60C512MBAA", 6000)]
    [InlineData("AH4U08G32C08YNBAA", 3200)]
    [InlineData("AU16GHB48CTBBGH", 4800)]
    [InlineData("AU16GHB52CUBBGH", 5200)]
    [InlineData("AU08GGB24CEYBGH", 2400)]
    [InlineData("AHU08GGB26CDU7G", 2666)]
    [InlineData("AHU08GGB32CKU7M", 3200)]
    [InlineData("3200 C16 Series", 3200)]
    [InlineData("3600 C18 Series", 3600)]
    [InlineData("4400 C19 Series", 4400)]
    [InlineData("6000 C36 Series", 6000)]
    [InlineData("7600 C36 Series", 7600)]
    [InlineData("PSD532G4800K", 4800)]
    [InlineData("PSD532G56002", 5600)]
    [InlineData("PSD416G24002", 2400)]
    [InlineData("PSD48G266681", 2666)]
    [InlineData("PSD416G320081S", 3200)]
    [InlineData("PVXR532G80C38K", 8000)]
    [InlineData("PVX548G82C38K", 8200)]
    [InlineData("PVX532G76C36K", 7600)]
    [InlineData("F5-6000U4040E16GX2-TZ5RK", 6000)]
    [InlineData("F5-5600U4040C16GX2-TZ5RK", 5600)]
    [InlineData("F5-5200U3636C16GX2-TZ5RK", 5200)]
    public void ReadsTheRatedSpeed(string part, int expected) => Assert.Equal(expected, RamSpeed.DecodeRated(part, C));

    /// <summary>Names that hold no speed, placeholders, and DDR3 modules: a number in them must not pass for a rating.</summary>
    [Theory]
    [InlineData("M425R2GA3BB0-CWM")] // Samsung laptop module
    [InlineData("M471A1K43DB1-CTD")] // Samsung laptop module
    [InlineData("HMCG78AGBSA095N")] // SK hynix
    [InlineData("HMA81GS6DJR8N-XN")] // SK hynix
    [InlineData("MTC8C1084S1SC48BA1")] // Micron
    [InlineData("8GBF1X08QFHH38-135-K")] // PNY module name without a speed
    [InlineData("16GF2X08QFHH36-135-K")] // PNY module name without a speed
    [InlineData("D12.2324CH.002")] // Apacer OEM code, meaning not documented
    [InlineData("D22.27553S.001")] // Apacer OEM code
    [InlineData("78.C1GMS.4010B")] // Apacer OEM code
    [InlineData("AU08GGB13CDYBGH")] // Apacer code 13, would decode to 1300
    [InlineData("AHU08GGB13CGT7G")] // Apacer code 13
    [InlineData("EL.08G2V.GNH")] // Apacer letter code
    [InlineData("FL.16G2A.PTH")] // Apacer letter code
    [InlineData("CT51264BF160B.C16F")] // Crucial DDR3
    [InlineData("CT102464BF160B.M16")] // Crucial DDR3
    [InlineData("BLS8G3D1609DS1S00.")] // Ballistix DDR3
    [InlineData("SP008GLSTU160N02")] // Silicon Power DDR3
    [InlineData("SP008GBLTU160N02")] // Silicon Power DDR3
    [InlineData("AX3U1600W8G11")] // XPG DDR3
    [InlineData("AD73I1C1674EV")] // ADATA DDR3
    [InlineData("1600 CL9 Series")] // Patriot DDR3
    [InlineData("2133 CL11 Series")] // Patriot DDR3
    [InlineData("GKH800UD51208-1600")] // Kingmax or similar, contains UD5
    [InlineData("BKH400UD51208-1333")] // contains UD5
    [InlineData("KVR26N19S8/8")] // Kingston ValueRAM
    [InlineData("KVR56U46BS8-16")] // Kingston ValueRAM
    [InlineData("9905744-062.A00G")] // Kingston OEM
    [InlineData("202020202020202020202020202020202020")] // blank written as hex
    [InlineData("Unknown")] // placeholder
    [InlineData("Undefined")] // placeholder
    [InlineData("PartNum0")] // placeholder
    [InlineData("Array1_PartNumber0")] // placeholder
    [InlineData("")] // empty
    [InlineData("V-GeN D4H8GB26A8TS6")] // V-GeN
    public void LeavesTheRestAlone(string part) => Assert.Null(RamSpeed.DecodeRated(part, C));

    /// <summary>
    /// Standard modules have no profile to turn on. The same maker's kits do: CP is on both sides, told apart by the speed.
    /// </summary>
    [Theory]
    [InlineData("CT16G56C46U5.M8G1", true)]
    [InlineData("CP2K16G56C46U5", true)]
    [InlineData("CP16G60C36U5B.M8D1", false)]
    [InlineData("CT16G4DFRA32A.C8FN", true)]
    [InlineData("BL2K16G32C16U4B", false)]
    [InlineData("AD5U56008G-B", true)]
    [InlineData("AX5U6000C3016G-DCLARWH", false)]
    [InlineData("PSD532G56002", true)]
    [InlineData("6000 C36 Series", false)]
    [InlineData("TED416G3200C2201", true)]
    [InlineData("TF3D416G3200HC16F", false)]
    [InlineData("LD4AU016G-3200ST", true)]
    [InlineData("LD4AU008G-H2666GST", true)]
    [InlineData("LD5DU016G-B4800GSST", true)]
    [InlineData("LD4BU016G-3200XG", false)]
    [InlineData("LD5U16G56C36LG-RUD", false)]
    [InlineData("MD32GK2D5560046LP", true)]
    [InlineData("MD16GSD5560040MXRGB", false)]
    [InlineData("CMK16GX4M2A2666C16", false)]
    public void TellsStandardModulesFromKits(string part, bool standard)
    {
        var decoded = RamSpeed.Decode(part, C)!.Value;
        Assert.Equal((standard, false), (decoded.Jedec, decoded.MaybeJedec));
    }

    /// <summary>
    /// Names that prove neither: the speed and latency are those of the standard, and the same name stands on kits too or no
    /// page of the maker says that there is no profile.
    /// </summary>
    [Theory]
    [InlineData("TEAMGROUP-UD4-3200", 3200)]
    [InlineData("UD5-4800", 4800)]
    [InlineData("SD5-5600", 5600)]
    [InlineData("CTCCD416G3200HC22DC01", 3200)]
    [InlineData("MD16GSD54800-BLK", 4800)]
    [InlineData("MD16GSD43200-SI", 3200)]
    [InlineData("MD8GSD4320022", 3200)]
    [InlineData("KD48GU880-32N220A", 3200)]
    [InlineData("IM48GU88N24-FFFHA0", 2400)]
    [InlineData("CMV8GX4M1A2666C18", 2666)]
    [InlineData("CMSX32GX4M2A3200C22", 3200)]
    [InlineData("F4-2666C19-8GNT", 2666)]
    [InlineData("F5-5600S4040A32G", 5600)]
    [InlineData("KF548C38-16", 4800)]
    [InlineData("KF426C16BB1/16", 2666)]
    [InlineData("KF432S20IB/8", 3200)]
    public void LeavesDoubtfulNamesOpen(string part, int mts) => Assert.Equal((mts, false, true), RamSpeed.Decode(part, C));
}
