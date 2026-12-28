using Optimizer.Core.Catalog;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;

namespace Optimizer.Core.Games;

/// <summary>The answer to "Will my games start?" for one anti-cheat. Not known: Windows did not report something it requires.</summary>
public enum ReadinessState { Ready, NeedsStep, NotKnown }

/// <summary>A game that asks for more than its anti-cheat asks of every game.</summary>
/// <param name="Missing">What it does not start without and this PC has off.</param>
public sealed record GameNeed(string Game, IReadOnlyList<string> Missing);

/// <summary>
/// What one anti-cheat asks of a PC (anticheat.json, from its maker's own pages), against what the scan read. Only what the
/// maker requires decides the state; what it asks for in some games, accounts or modes stands beside it. Parts are the ids of
/// <see cref="GameAccessCheck.Parts"/>.
/// </summary>
/// <param name="Missing">Required and off, in the order to turn them on.</param>
/// <param name="TurnOff">Windows features that are on and keep it from starting (<see cref="AntiCheatSignature.BlockedBy"/>).</param>
/// <param name="Unread">Required, by it or by one of its games, but Windows did not report it.</param>
/// <param name="SometimesMissing">Off, and asked for only sometimes.</param>
/// <param name="SometimesUnread">Asked for only sometimes, and not reported.</param>
public sealed record AntiCheatReadiness(AntiCheatSignature AntiCheat, ReadinessState State, IReadOnlyList<string> Missing, IReadOnlyList<string> TurnOff,
    IReadOnlyList<string> Unread, IReadOnlyList<string> SometimesMissing, IReadOnlyList<string> SometimesUnread)
{
    /// <summary>Its driver or service is on this PC.</summary>
    public bool Installed { get; init; }

    /// <summary>This Windows is older than <see cref="AntiCheatSignature.MinBuild"/>.</summary>
    public bool WindowsTooOld { get; init; }

    /// <summary>The version of a PawnIO driver that is too old to run beside it; null for none.</summary>
    public string? OldPawnIo { get; init; }

    /// <summary>The board's BIOS is from before its maker fixed a fault for which the anti-cheat restricts PCs. Only a hint: the maker's list names the models.</summary>
    public bool OldBoardBios { get; init; }

    /// <summary>The games of the catalog that use it, as their makers write them.</summary>
    public IReadOnlyList<string> Games { get; init; } = [];

    /// <summary>Those of <see cref="Games"/> that do not start here because they ask for more.</summary>
    public IReadOnlyList<GameNeed> GamesNotReady { get; init; } = [];

    /// <summary>What it asks of every PC, on or off here; empty for one that leaves that to each game.</summary>
    public IReadOnlyList<string> Required => AntiCheat.Required;

    /// <summary>Every anti-cheat of the catalog: the installed ones first, then those that need a step, so that what concerns the reader is on top.</summary>
    public static IReadOnlyList<AntiCheatReadiness> For(HardwareProfile p, CatalogData c) =>
        [.. c.AntiCheat.AntiCheats.Select(a => Of(p, a, c)).OrderByDescending(r => r.Installed).ThenBy(r => r.State == ReadinessState.NeedsStep ? 0 : 1)];

    public static AntiCheatReadiness Of(HardwareProfile p, AntiCheatSignature a, CatalogData c)
    {
        var r = OfParts(p.Firmware, a);
        var pawnIo = a.Id == Faceit ? GameAccessCheck.OldPawnIo(p) : null;
        // Without a build that was read there is nothing to compare.
        var old = p.Os is { Build: > 0 and var build } && build < a.MinBuild;
        var games = c.Games.Games.Where(g => g.AntiCheat == a.Id).ToList();
        List<string> More(KnownGame g, TriState state) => [.. g.Needs.Except(a.Required).Where(part => GameAccessCheck.PartState(p.Firmware, part) == state)];
        var notReady = games.Select(g => new GameNeed(g.Name, More(g, TriState.No))).Where(g => g.Missing.Count > 0).ToList();
        var unread = games.SelectMany(g => More(g, TriState.Unknown)).Except(r.Unread).Distinct().ToList();
        return r with
        {
            State = pawnIo is not null || old || notReady.Count > 0 ? ReadinessState.NeedsStep
                : r.State == ReadinessState.Ready && unread.Count > 0 ? ReadinessState.NotKnown : r.State,
            Unread = [.. r.Unread, .. unread],
            Installed = p.Software?.AntiCheats.Any(x => x.Id == a.Id) == true,
            WindowsTooOld = old,
            OldPawnIo = pawnIo,
            OldBoardBios = GameAccessCheck.BoardFirmwareOutdated(p, a, c),
            Games = [.. games.Select(g => g.Name)],
            GamesNotReady = notReady,
        };
    }

    /// <summary>The part that only the firmware decides, as the result about game access shows it too.</summary>
    internal static AntiCheatReadiness OfParts(FirmwareInfo? fw, AntiCheatSignature a)
    {
        List<string> In(IEnumerable<string> parts, TriState state) => [.. parts.Where(x => GameAccessCheck.PartState(fw, x) == state)];
        List<string> missing = In(a.Required, TriState.No), unread = In(a.Required, TriState.Unknown), off = In(a.BlockedBy, TriState.Yes);
        return new AntiCheatReadiness(a, missing.Count + off.Count > 0 ? ReadinessState.NeedsStep : unread.Count > 0 ? ReadinessState.NotKnown : ReadinessState.Ready,
            missing, off, unread, In(a.Sometimes, TriState.No), In(a.Sometimes, TriState.Unknown));
    }

    /// <summary>Refuses to run beside an older PawnIO (<see cref="GameAccessCheck.PawnIoForFaceit"/>).</summary>
    private const string Faceit = "faceit";
}
