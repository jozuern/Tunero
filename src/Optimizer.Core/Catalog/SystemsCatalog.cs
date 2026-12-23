using Optimizer.Core.Hardware;

namespace Optimizer.Core.Catalog;

/// <summary>
/// Catalog/Data/systems.json: what the makers of mainboards, ready-made PCs and laptops call things (the key for the
/// BIOS, the support page, the control program), so a page can name it instead of "the manufacturer's app". Only values
/// read in the maker's own manual or page are in it; what is not confirmed is left out and the page keeps its general words.
/// </summary>
public sealed class SystemsCatalog
{
    public List<BoardMaker> Boards { get; init; } = [];

    /// <summary>
    /// Model names a self-built PC reports: its manufacturer is then the board's (ASUS with "System Product Name"), and it
    /// is no ready-made PC of that maker.
    /// </summary>
    public string SelfBuiltModels { get; init; } = "$^";

    /// <summary>First match wins: a gaming line stands before the maker's other PCs.</summary>
    public List<SystemMaker> Systems { get; init; } = [];

    /// <param name="vendor">The short name of <see cref="BiosCatalog.NormalizeVendor"/>.</param>
    public BoardMaker? FindBoard(string? vendor) => vendor is null ? null : Boards.FirstOrDefault(b => b.Vendor == vendor);

    /// <summary>The maker of a ready-made PC or laptop; null for a self-built PC, a virtual machine and makers not in the list.</summary>
    public SystemMaker? Find(SystemInfo? system)
    {
        if (system is null || system.IsVirtualMachine || RegexCache.Get(SelfBuiltModels).IsMatch(system.Model.Trim())) return null;
        return Systems.FirstOrDefault(s => RegexCache.Get(s.Manufacturer).IsMatch(system.Manufacturer.Trim())
            && (RegexCache.Get(s.Model).IsMatch(system.Model) || RegexCache.Get(s.Model).IsMatch(system.Family)));
    }
}

public sealed class BoardMaker
{
    public required string Vendor { get; init; }

    /// <summary>The key at the start ("F2"), or a label key where its name differs between keyboards ("@biosKeyDelF2").</summary>
    public string BiosKey { get; init; } = "";

    /// <summary>The page of one board; {board} is the name Windows reports for it.</summary>
    public string BoardUrl { get; init; } = "";
    public string SupportUrl { get; init; } = "";
    public List<string> Sources { get; init; } = [];
}

public sealed class SystemMaker
{
    public required string Id { get; init; }

    /// <summary>Pattern for the manufacturer the firmware reports.</summary>
    public required string Manufacturer { get; init; }

    /// <summary>Pattern for the model or the product family (Lenovo writes only a type code into the model); empty = every model.</summary>
    public string Model { get; init; } = "";
    public string BiosKey { get; init; } = "";
    public string SupportUrl { get; init; } = "";

    /// <summary>The control program with the performance modes and the charge limit.</summary>
    public string App { get; init; } = "";
    public List<string> Sources { get; init; } = [];
}
