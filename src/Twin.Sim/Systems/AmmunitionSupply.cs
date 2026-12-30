using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Sim.Systems;

/// <summary>
/// Where a soldier gets more rounds (backlog 0029, part 2): the stock of the dug-in pit it is in (<see cref="FireSystem"/>
/// calls this before it fires) and, in a lull, its squad mates (<see cref="SquadSystem"/>). Nobody carries more than its
/// weapon's full load, and sharing neither makes nor loses rounds.
/// </summary>
internal static class AmmunitionSupply
{
    /// <summary>A soldier still in a dug-in pit fills up to its full load from the pit's stock (AM1).</summary>
    public static void TakeFromPit(Simulation simulation, Unit unit)
    {
        if (unit.Combatant is { } combatant && unit.Health != Health.OutOfAction && unit.Velocity == Vec3.Zero &&
            simulation.PitAt(unit.Position.Xy) is { } pit)
        {
            unit.RoundsLeft += pit.TakeRounds(combatant, Math.Max(0, combatant.Weapon.Rounds - unit.RoundsLeft), simulation.Config.Digging);
        }
    }

    /// <summary>
    /// Every member short of rounds, in squad order, takes from the squad mate beside it with the most rounds: all it can
    /// carry from a fallen one (AM6), and, if it is still short, half the difference from a living one (AM4).
    /// </summary>
    public static void Share(Simulation simulation, Squad squad)
    {
        var rules = simulation.Config.SquadDoctrine.AmmunitionSharing;
        foreach (var member in squad.Members)
        {
            var taker = simulation.GetUnit(member.UnitId);
            if (!IsShort(taker, rules) || !InLull(simulation, taker, rules))
            {
                continue;
            }

            if (Richest(simulation, squad, taker, rules, fallen: true) is { } fallen)
            {
                Give(fallen, taker, taker.Combatant!.Weapon.Rounds - taker.RoundsLeft);
            }

            if (IsShort(taker, rules) && Richest(simulation, squad, taker, rules, fallen: false) is { } mate)
            {
                Give(mate, taker, Math.Min((mate.RoundsLeft - taker.RoundsLeft) / 2, mate.RoundsLeft - ShortLevel(mate, rules)));
            }
        }
    }

    /// <summary>The squad mate beside <paramref name="taker"/> with the most rounds to give, the first in squad order of equals.</summary>
    private static Unit? Richest(Simulation simulation, Squad squad, Unit taker, AmmunitionSharingRules rules, bool fallen)
    {
        Unit? richest = null;
        foreach (var member in squad.Members)
        {
            var mate = simulation.GetUnit(member.UnitId);
            if (mate != taker && mate.Combatant!.Weapon.Class == taker.Combatant!.Weapon.Class &&
                mate.RoundsLeft > (richest?.RoundsLeft ?? 0) &&
                mate.Position.Xy.DistanceTo(taker.Position.Xy) <= rules.BesideMeters + Tolerance.Epsilon &&
                (fallen ? mate.Health == Health.OutOfAction : InLull(simulation, mate, rules)))
            {
                richest = mate;
            }
        }

        return richest;
    }

    private static void Give(Unit from, Unit to, int rounds)
    {
        var given = Math.Clamp(rounds, 0, from.RoundsLeft);
        from.RoundsLeft -= given;
        to.RoundsLeft += given;
    }

    private static bool IsShort(Unit unit, AmmunitionSharingRules rules) => unit.RoundsLeft < ShortLevel(unit, rules);

    private static int ShortLevel(Unit unit, AmmunitionSharingRules rules) =>
        (int)Math.Ceiling(rules.ShortShare * unit.Combatant!.Weapon.Rounds);

    /// <summary>True for a member able to hand over rounds: in action, still, not pinned or suppressed, and out of the fight.</summary>
    private static bool InLull(Simulation simulation, Unit unit, AmmunitionSharingRules rules) =>
        unit.Health is not (Health.OutOfAction or Health.Pinned) && unit.Velocity == Vec3.Zero && !unit.IsSuppressed &&
        simulation.TimeSeconds - Math.Max(unit.LastShotAt, unit.UnderFireAt) >= rules.LullSeconds - CombatQueries.TimeEpsilon;
}
