using Optimizer.Core.Catalog;
using Optimizer.Core.Hardware;

namespace Optimizer.Core.Docs;

/// <summary>
/// Values every explanation page of a result can use besides those of its own check ({{board}}, "::: if encrypted"):
/// what this PC is, where its maker helps, and whether a change in the BIOS can end at Windows' recovery screen. The
/// finding engine puts them under every result, so a page needs no check that thinks of them.
/// </summary>
public static class CommonParams
{
    /// <summary>The mainboard as one name.</summary>
    public const string Board = "board";

    /// <summary>The maker's support page: the board's own one where its address is known, else the general one.</summary>
    public const string SupportUrl = "supportUrl";

    /// <summary>The key that opens the BIOS at the start, where the maker's manual names it.</summary>
    public const string BiosKey = "biosKey";

    /// <summary>The firmware is UEFI, so Tools can restart straight into the BIOS ("shared.openBios.md").</summary>
    public const string BiosRestart = "biosRestart";

    public const string Laptop = "laptop";

    /// <summary>The maker's control program of this laptop ("MSI Center"); empty on a desktop and for makers not confirmed.</summary>
    public const string LaptopApp = "laptopApp";

    /// <summary>The Windows drive is encrypted and the protection is on: a change in the BIOS can make Windows ask for the recovery key.</summary>
    public const string Encrypted = "encrypted";

    /// <summary>
    /// Whether it is encrypted could not be read (no administrator rights), or it is while the protection is paused or not
    /// finished: the page asks the reader to look. Neither this nor <see cref="Encrypted"/>: not encrypted.
    /// </summary>
    public const string EncryptionUnknown = "encryptionUnknown";

    /// <summary>
    /// This edition has the Control Panel page that pauses the protection. Windows Home encrypts drives too, but has no
    /// such page, and a step that sends its users there ends in nothing.
    /// </summary>
    public const string BitLockerPage = "bitLockerPage";

    /// <summary>The scan ran without administrator rights, so Windows kept some values back.</summary>
    public const string NotElevated = "notElevated";

    /// <summary>The update tool in the BIOS of this board ("M-Flash"); empty for a ready-made PC, a laptop and unknown makers.</summary>
    public const string FlashTool = "flashTool";

    /// <summary>
    /// The settings whose place in the BIOS a page can name for this board: "menuSecureBoot" holds the path, and
    /// "uncheckedSecureBoot" is set when the path comes from another series of the maker ("shared.menuPath.md").
    /// </summary>
    internal static readonly string[] MenuSettings = ["update", "csm", "secureBoot", "tpm", "virtualization", "iommu"];

    /// <summary>"menuSecureBoot" and "uncheckedSecureBoot" for "secureBoot".</summary>
    internal static (string Path, string Unchecked) MenuNames(string setting)
    {
        var name = char.ToUpperInvariant(setting[0]) + setting[1..];
        return ("menu" + name, "unchecked" + name);
    }

    /// <summary>Values that can be label keys ("@biosKeyDelF2"): a page shows their words in its own language.</summary>
    internal static readonly string[] Worded = [BiosKey, "missing", "optional", "unread"];

    /// <summary>All of them: the values a page can count on whatever its check found.</summary>
    internal static readonly string[] Names = [Board, SupportUrl, BiosKey, BiosRestart, Laptop, LaptopApp, Encrypted, EncryptionUnknown, BitLockerPage, NotElevated, FlashTool,
        .. MenuSettings.SelectMany(s => new[] { MenuNames(s).Path, MenuNames(s).Unchecked })];

    public static IReadOnlyDictionary<string, string> For(HardwareProfile p, CatalogData c)
    {
        static string Yes(bool value) => value ? "yes" : "";
        var maker = c.Systems.Find(p.System);
        var board = c.Systems.FindBoard(c.Bios.NormalizeVendor(p.Firmware?.BoardManufacturer));
        var encryption = p.Firmware?.SystemDriveEncryption ?? DriveEncryption.Unknown;
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Board] = p.Firmware?.Board ?? "",
            [SupportUrl] = SupportPage(p, c),
            [BiosKey] = MakerUnread(p) ? "" : (maker is null ? board?.BiosKey : maker.BiosKey) ?? "",
            [BiosRestart] = Yes(p.Firmware?.IsUefi == true),
            [Laptop] = Yes(p.IsLaptop),
            [LaptopApp] = p.IsLaptop ? maker?.App ?? "" : "",
            [Encrypted] = Yes(encryption == DriveEncryption.On),
            [EncryptionUnknown] = Yes(encryption is DriveEncryption.Unknown or DriveEncryption.NotProtected),
            [NotElevated] = Yes(p.Elevation?.IsElevated == false),
            // "Core" is Home, with its variants for one language or country.
            [BitLockerPage] = Yes(!p.Os.Edition.StartsWith("Core", StringComparison.OrdinalIgnoreCase)),
            [FlashTool] = Menu(p, c, "update")?.ProfileName ?? "",
        };
        foreach (var setting in MenuSettings)
        {
            var menu = Menu(p, c, setting);
            var (path, notChecked) = MenuNames(setting);
            values[path] = menu?.Path ?? "";
            values[notChecked] = Yes(menu is { Verified: false });
        }
        return values;
    }

    /// <summary>
    /// Where the BIOS of this board has a setting (a name in bios.json). Null for a laptop and a ready-made PC: their makers
    /// have menus of their own, also where the board in it comes from a maker the catalog knows.
    /// </summary>
    public static BiosMenu? Menu(HardwareProfile p, CatalogData c, string setting) =>
        MakerUnread(p) || p.IsLaptop || c.Systems.Find(p.System) is not null ? null
            : c.Bios.Find(c.Bios.NormalizeVendor(p.Firmware?.BoardManufacturer), setting == "rebar" ? Findings.Checks.RebarCheck.BiosPlatform(p.Cpu) : Platform(p), setting, p.Firmware?.BoardProduct);

    /// <summary>
    /// Who built the PC was not read (yet). The board in a laptop can come from a maker of boards, and its keys, menus and
    /// pages are not the laptop's: a page then says less instead of something wrong.
    /// </summary>
    private static bool MakerUnread(HardwareProfile p) => p.ProbeFailed(ScanPart.System);

    /// <summary>The platform as bios.json names it; for an AMD processor the memory tells the socket (no DDR5 on AM4).</summary>
    private static string Platform(HardwareProfile p) =>
        p.Memory?.Modules.FirstOrDefault()?.Type is { Length: > 0 } memory ? Findings.Checks.RamSpeed.Platform(p.Cpu, memory)
            : p.Cpu?.Vendor == Vendor.Intel ? "intel" : "*";

    /// <summary>
    /// Where the maker offers the BIOS: a ready-made PC's own support page, else the page of the board (ASUS builds its
    /// address from the board's name) or the board maker's general one. Empty for a maker the catalog does not know, or that was not read.
    /// </summary>
    public static string SupportPage(HardwareProfile p, CatalogData c)
    {
        if (MakerUnread(p)) return "";
        var board = c.Systems.FindBoard(c.Bios.NormalizeVendor(p.Firmware?.BoardManufacturer));
        if (c.Systems.Find(p.System) is { } maker) return maker.SupportUrl.Length > 0 ? maker.SupportUrl : board?.SupportUrl ?? "";
        if (board is null) return "";
        var product = p.Firmware?.BoardProduct.Trim() ?? "";
        return board.BoardUrl.Length > 0 && product.Length > 0 ? board.BoardUrl.Replace("{board}", Uri.EscapeDataString(product), StringComparison.Ordinal) : board.SupportUrl;
    }

    /// <summary>The check's own values over the common ones; an empty own value does not hide a common one.</summary>
    public static IReadOnlyDictionary<string, string> Under(IReadOnlyDictionary<string, string> common, IReadOnlyDictionary<string, string> own)
    {
        var all = new Dictionary<string, string>(common, StringComparer.Ordinal);
        foreach (var (name, value) in own)
            if (value.Length > 0 || !all.ContainsKey(name)) all[name] = value;
        return all;
    }
}
