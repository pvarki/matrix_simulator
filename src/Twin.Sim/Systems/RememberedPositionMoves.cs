using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Sim.Systems;

/// <summary>
/// A member's move to a spot it remembers (backlog 0013's walks back, backlog 0023's sectors and withdrawal). In contact
/// the squad leader may send it in a hurry (backlog 0023): it then moves crouched at
/// <see cref="DefenceFightRules.HurrySpeedFactor"/> times its upright walking speed, whatever its posture.
/// </summary>
internal static class RememberedPositionMoves
{
    /// <summary>
    /// True when the squad's moves to remembered spots hurry: the fight of the defence is on and the leader or any member
    /// in action knows of an enemy in action. The leader decides it once, when it gives the command.
    /// </summary>
    internal static bool InContact(Simulation simulation, Squad squad) =>
        simulation.Config.SquadDoctrine.DefenceFight.Enabled &&
        squad.Members.Any(m => simulation.GetUnit(m.UnitId) is { Health: not Health.OutOfAction } unit &&
            DefendPositionImprovement.KnowsOfAnEnemy(simulation, unit));

    /// <summary>
    /// The factor on a hurried fighter's segment speed: <see cref="DefenceFightRules.HurrySpeedFactor"/>, times the
    /// wounded factor if it is wounded. Posture and the squad leader's speed factor do not count, as in a rush.
    /// </summary>
    internal static double HurryFactor(Simulation simulation, Unit unit) =>
        simulation.Config.SquadDoctrine.DefenceFight.HurrySpeedFactor *
        (unit.Health == Health.Wounded ? (unit.CombatRules ?? simulation.Config.Combat).WoundedSpeedFactor : 1);

    /// <summary>
    /// Sends the fighter to the spot of <paramref name="kind"/> it remembers, to hold it, crouching, observing the sector it
    /// remembers. It does not look for a better spot there: the spot stays the one it remembers. In a hurry it crouches
    /// and moves at <see cref="HurryFactor"/>; otherwise it walks upright if it knows of no enemy. A fighter in the contact
    /// drill stays in the drill (callers whose command answers the fire end the drill first), and one that remembers no
    /// such spot stays where it is.
    /// </summary>
    internal static void Take(Simulation simulation, Unit unit, PositionKind kind, bool hurry)
    {
        if (unit.Drill is not null || !unit.Remembered.TryGetValue(kind, out var remembered))
        {
            return;
        }

        var grid = simulation.Config.Combat.Doctrine.Drill.SearchGridMeters;
        var order = new DefendPosition(DefenceArea.Circle(remembered.Spot, grid), remembered.Sector);
        CombatQueries.EndOrder(unit);
        OrderSystem.StandDown(unit);
        unit.CurrentOrder = order;
        var route = RouteTo(simulation, unit, remembered.Spot, grid);
        var moves = route.Count > 1;
        unit.Defence = new DefenceState(remembered.Sector, route, DefendPositionImprovement.StartThreshold)
        {
            Settled = true,
            FromSquad = true,
            Hurried = hurry && moves,
        };
        if (moves && hurry)
        {
            CombatQueries.WantPosture(unit, Posture.Crouching); // a hurried move in contact (backlog 0023)
        }
        else if (moves && !DefendPositionImprovement.KnowsOfAnEnemy(simulation, unit))
        {
            CombatQueries.WantPosture(unit, Posture.Standing); // a walk back, upright as to any position (0009 D3)
        }
    }

    /// <summary>
    /// The way to <paramref name="spot"/>: through the reachable point nearest it (0007's walk), then onto the spot itself.
    /// A fighter standing there already, or one that can reach no point near it, holds where it stands.
    /// </summary>
    private static List<Vec2> RouteTo(Simulation simulation, Unit unit, Vec2 spot, double grid)
    {
        var here = unit.Position.Xy;
        if (here.DistanceTo(spot) <= Tolerance.Epsilon)
        {
            return [here];
        }

        if (DefendPositionSearch.RouteInto(simulation, unit, DefenceArea.Circle(spot, grid), DefencePreparation.Permits(simulation, unit)) is not { Count: > 0 } route)
        {
            return [here];
        }

        if (route[^1].DistanceTo(spot) > Tolerance.Epsilon)
        {
            route.Add(spot);
        }

        return route;
    }
}
