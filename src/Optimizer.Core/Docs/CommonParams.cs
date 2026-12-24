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

    /// <summary>Values that can be label keys ("@biosKeyDelF2"): a page shows their words in its own language.</summary>
    internal static readonly string[] Worded = [BiosKey, "missing", "optional", "unread"];

    /// <summary>All of them: the values a page can count on whatever its check found.</summary>
    internal static readonly string[] Names = [Board, SupportUrl, BiosKey, Laptop, LaptopApp, Encrypted, EncryptionUnknown, BitLockerPage, NotElevated];

    public static IReadOnlyDictionary<string, string> For(HardwareProfile p, CatalogData c)
    {
        static string Yes(bool value) => value ? "yes" : "";
        var maker = c.Systems.Find(p.System);
        var board = c.Systems.FindBoard(c.Bios.NormalizeVendor(p.Firmware?.BoardManufacturer));
        var encryption = p.Firmware?.SystemDriveEncryption ?? DriveEncryption.Unknown;
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Board] = p.Firmware?.Board ?? "",
            [SupportUrl] = SupportPage(p, c),
            [BiosKey] = (maker is null ? board?.BiosKey : maker.BiosKey) ?? "",
            [Laptop] = Yes(p.IsLaptop),
            [LaptopApp] = p.IsLaptop ? maker?.App ?? "" : "",
            [Encrypted] = Yes(encryption == DriveEncryption.On),
            [EncryptionUnknown] = Yes(encryption is DriveEncryption.Unknown or DriveEncryption.NotProtected),
            [NotElevated] = Yes(p.Elevation?.IsElevated == false),
            // "Core" is Home, with its variants for one language or country.
            [BitLockerPage] = Yes(!p.Os.Edition.StartsWith("Core", StringComparison.OrdinalIgnoreCase)),
        };
    }

    /// <summary>
    /// Where the maker offers the BIOS: a ready-made PC's own support page, else the page of the board (ASUS builds its
    /// address from the board's name) or the board maker's general one. Empty for a maker the catalog does not know.
    /// </summary>
    public static string SupportPage(HardwareProfile p, CatalogData c)
    {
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
