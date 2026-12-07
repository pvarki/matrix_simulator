using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Sim.Systems;

/// <summary>
/// A defending squad prepares its defence (backlog 0011). Once the leader is happy with the primary positions (its last
/// report on the placement, <see cref="SquadDefenceReady"/>, and every member settled in 0008's calm improvement, or
/// <see cref="DefencePreparationRules.SettleWaitSeconds"/> after the report) it tells the members to remember them. It
/// then places the squad for the exchange positions on the left flank, with the threat turned toward it, as it placed the
/// primary positions (backlog 0009); is happy with them, has them remembered, and sends the squad back to its primary
/// positions. The right flank follows. A flank that friendly troops hold is skipped. An enemy seen stops the preparation
/// for good: the squad fights where it stands. Runs as part of <see cref="SquadSystem"/>, after the leader reconsiders.
/// </summary>
internal static class DefencePreparation
{
    /// <summary>The steps after the primary positions, in order.</summary>
    private static readonly PositionKind[] Steps = [PositionKind.LeftExchange, PositionKind.RightExchange];

    /// <summary>
    /// Once the preparation has begun (the leader stayed in its primary place), an enemy the leader knows of stops it for
    /// good (decided 2026-12-07). Positions remembered so far are kept; commands already on their way still arrive.
    /// </summary>
    public static void WatchForTheEnemy(Simulation simulation, Squad squad, Unit leader, SquadDefence defence)
    {
        if (!Preparing(simulation, defence) || (defence.Kind == PositionKind.Primary && defence.ReadyAt is null && defence.Remembered.Count == 0))
        {
            return; // not begun: 0009's own rules hold the leader while it knows of an enemy
        }

        // What the leader knows as the rest of the simulation judges it (CombatQueries.Knows, as 0008 does): what it knows
        // with observation modelled, what it sees without.
        if (!DefendPositionImprovement.KnowsOfAnEnemy(simulation, leader))
        {
            return;
        }

        defence.Stage = PreparationStage.Stopped;
        if (defence.Slices is null)
        {
            // Stopped before the leader placed the squad for its next positions: the squad holds its primary positions,
            // so its defence stands in its primary place, as after a walk back.
            StandInPrimary(defence);
        }
    }

    /// <summary>One tick of the preparation, for a squad the leader has placed.</summary>
    public static void Update(Simulation simulation, Squad squad, Unit leader, SquadDefence defence)
    {
        if (!Preparing(simulation, defence))
        {
            return;
        }

        var inAction = squad.Members.Select(m => simulation.GetUnit(m.UnitId)).Where(u => u.Health != Health.OutOfAction).ToList();
        switch (defence.Stage)
        {
            case PreparationStage.Placing when defence.Reconsidered:
                // The leader reported on the place and stayed (a move would have cleared Reconsidered). It waits for the
                // members to settle, so that the spot remembered is the one they keep.
                defence.ReadyAt ??= simulation.TimeSeconds;
                var waited = simulation.TimeSeconds >= defence.ReadyAt.Value + Rules(simulation).SettleWaitSeconds - CombatQueries.TimeEpsilon;
                if (waited || inAction.All(u => u.Defence is null or { Occupied: true, Settled: true }))
                {
                    Remember(simulation, squad, leader, defence, inAction);
                }

                break;
            case PreparationStage.Remembering when inAction.All(u => defence.Acted.Contains(u.Id)):
                if (defence.Kind == PositionKind.Primary)
                {
                    Next(simulation, squad, leader, defence);
                }
                else
                {
                    ReturnToPrimary(simulation, squad, leader, defence);
                }

                break;
            case PreparationStage.Returning when inAction.All(u => defence.Acted.Contains(u.Id) && u is { CurrentOrder: DefendPosition, Defence.Occupied: true }):
                Next(simulation, squad, leader, defence);
                break;
        }
    }

    /// <summary>
    /// A member acts on the command to remember: it stores the spot and sector the leader listed for it, and stops looking
    /// for a better spot (0008), so that it keeps the one it remembers.
    /// </summary>
    public static void Remember(Squad squad, Unit unit, SquadRememberPositions command)
    {
        if (command.Spots.FirstOrDefault(s => s.AgentId == unit.Id) is { } spot)
        {
            unit.Remembered[command.Kind] = new RememberedPosition(spot.Spot, spot.Sector);
        }

        if (unit.Defence is { } defence)
        {
            defence.Settled = true;
        }

        Acted(squad, unit);
    }

    /// <summary>
    /// A member acts on the command to go back: it walks to the spot it remembers, upright if it knows of no enemy, and
    /// holds it, crouching, observing the sector it remembers. It does not look for a better spot there: the spot stays the
    /// one it remembers. A member in the contact drill stays in the drill.
    /// </summary>
    public static void GoBack(Simulation simulation, Squad squad, Unit unit, SquadReturnToPositions command)
    {
        Acted(squad, unit);
        if (unit.Drill is not null || !unit.Remembered.TryGetValue(command.Kind, out var remembered))
        {
            return;
        }

        var grid = simulation.Config.Combat.Doctrine.Drill.SearchGridMeters;
        var order = new DefendPosition(DefenceArea.Circle(remembered.Spot, grid), remembered.Sector);
        CombatQueries.EndOrder(unit);
        OrderSystem.StandDown(unit);
        unit.CurrentOrder = order;
        unit.Defence = new DefenceState(remembered.Sector, RouteTo(simulation, unit, remembered.Spot, grid), DefendPositionImprovement.StartThreshold)
        {
            Settled = true,
        };
        if (unit.Defence.Route.Count > 1 && !DefendPositionImprovement.KnowsOfAnEnemy(simulation, unit))
        {
            CombatQueries.WantPosture(unit, Posture.Standing); // a walk back, upright as to any position (0009 D3)
        }
    }

    private static bool Preparing(Simulation simulation, SquadDefence defence) =>
        Rules(simulation).Enabled && defence.Stage is not (PreparationStage.Done or PreparationStage.Stopped);

    private static DefencePreparationRules Rules(Simulation simulation) => simulation.Config.SquadDoctrine.DefencePreparation;

    private static void Acted(Squad squad, Unit unit)
    {
        if (squad.Defence is { } defence && !defence.Acted.Contains(unit.Id))
        {
            defence.Acted.Add(unit.Id);
        }
    }

    /// <summary>
    /// The leader tells the squad to remember the positions it holds, and logs where each member stands: a member still on
    /// its way to a better spot (0008, when the leader stopped waiting for it to settle) is listed at the end of its way.
    /// </summary>
    private static void Remember(Simulation simulation, Squad squad, Unit leader, SquadDefence defence, List<Unit> inAction)
    {
        var spots = inAction
            .Where(u => u.Defence is not null)
            .Select(u => new RememberedSpot(u.Id, u.Defence!.Occupied ? u.Position.Xy : u.Defence.Route[^1], u.Defence.Threat))
            .ToList();
        if (defence.Kind == PositionKind.Primary && defence.Slices is { } slices && defence.Place is { } place)
        {
            defence.Primary = (slices, place);
        }

        defence.Stage = PreparationStage.Remembering;
        defence.Remembered.Add(defence.Kind);
        defence.Acted.Clear();
        simulation.Log(new SquadPositionsRemembered(simulation.TimeSeconds, leader.Id, squad.Id, defence.Kind, spots));
        SquadSystem.Command(simulation, squad, leader, new SquadRememberPositions(defence.Kind, spots));
    }

    /// <summary>
    /// The leader sends the squad back to its primary positions. The squad's defence stands in its primary place again: its
    /// slices are those the members hold.
    /// </summary>
    private static void ReturnToPrimary(Simulation simulation, Squad squad, Unit leader, SquadDefence defence)
    {
        StandInPrimary(defence);
        defence.Stage = PreparationStage.Returning;
        defence.Acted.Clear();
        SquadSystem.Command(simulation, squad, leader, new SquadReturnToPositions(PositionKind.Primary));
    }

    /// <summary>The squad's defence stands in its primary place again: the slices and place the members remember.</summary>
    private static void StandInPrimary(SquadDefence defence)
    {
        if (defence.Primary is { } primary)
        {
            defence.Slices = primary.Slices;
            defence.Place = primary.Place;
        }

        defence.Current = defence.Order;
        defence.Kind = PositionKind.Primary;
        defence.Reconsidered = true; // the primary place was reconsidered when it was taken
    }

    /// <summary>
    /// The next step after the last positions remembered: the exchange positions of a flank no friendly troops hold (a held
    /// flank is skipped and logged), or, with none left, the preparation is done.
    /// </summary>
    private static void Next(Simulation simulation, Squad squad, Unit leader, SquadDefence defence)
    {
        var last = defence.Remembered.Count == 0 ? PositionKind.Primary : defence.Remembered[^1];
        var after = last == PositionKind.Primary ? 0 : Array.IndexOf(Steps, last) + 1;
        foreach (var kind in Steps.Skip(after))
        {
            if (HeldBy(simulation, squad, leader, defence.Order, kind) is { } held)
            {
                simulation.Log(new SquadExchangeSkipped(simulation.TimeSeconds, leader.Id, squad.Id, kind, held.Id));
                continue;
            }

            Begin(simulation, defence, kind);
            return;
        }

        defence.Stage = PreparationStage.Done;
    }

    /// <summary>
    /// The leader turns to the exchange positions of <paramref name="kind"/>: the same area, the threat turned toward the
    /// flank. The placement starts afresh (0009): the leader estimates the places from the next tick, places the squad and
    /// reconsiders, with its own two moves.
    /// </summary>
    private static void Begin(Simulation simulation, SquadDefence defence, PositionKind kind)
    {
        var threat = defence.Order.Threat;
        var turn = Rules(simulation).ExchangeTurnDegrees * (kind == PositionKind.LeftExchange ? 1 : -1);
        defence.Current = defence.Order with { Threat = threat with { Centre = SquadSystem.Rotated(threat.Centre.Normalized(), turn) } };
        defence.Kind = kind;
        defence.Stage = PreparationStage.Placing;
        defence.ReadyAt = null;
        defence.Slices = null;
        defence.Places = null;
        defence.Candidates.Clear();
        defence.Looks.Clear();
        defence.Place = null;
        defence.Tried.Clear();
        defence.Taken.Clear();
        defence.Reconsidered = false;
    }

    /// <summary>
    /// The friendly unit holding the flank of <paramref name="kind"/>, nearest the area's centre first: of the same side as
    /// the leader, in action, not in the squad, within <see cref="DefencePreparationRules.FlankRadiusMeters"/> of the area's
    /// centre and within <see cref="DefencePreparationRules.FlankHalfAngleDegrees"/> of the flank's direction, the threat
    /// taken as straight ahead. Null if none does. The leader is taken to know where friendly troops are.
    /// </summary>
    private static Unit? HeldBy(Simulation simulation, Squad squad, Unit leader, DefendArea order, PositionKind kind)
    {
        var rules = Rules(simulation);
        var left = SquadDefending.Left(order.Threat);
        var flank = kind == PositionKind.LeftExchange ? left : left * -1;
        var centre = order.Area.Centre;
        var cosLimit = Math.Cos(rules.FlankHalfAngleDegrees * Math.PI / 180);
        return simulation.Units
            .Where(u => u.Combatant is { } c && c.Side == leader.Combatant?.Side && u.Health != Health.OutOfAction &&
                !squad.Members.Any(m => m.UnitId == u.Id))
            .Select(u => (Unit: u, Offset: u.Position.Xy - centre))
            .Where(x => x.Offset.Length > Tolerance.Epsilon && x.Offset.Length <= rules.FlankRadiusMeters &&
                x.Offset.Normalized().Dot(flank) >= cosLimit - Tolerance.Epsilon)
            .OrderBy(x => x.Offset.Length).ThenBy(x => x.Unit.Id, StringComparer.Ordinal)
            .Select(x => x.Unit)
            .FirstOrDefault();
    }

    /// <summary>
    /// The way to <paramref name="spot"/>: through the reachable point nearest it (0007's walk), then onto the spot itself.
    /// A member standing there already, or one that can reach no point near it, holds where it stands.
    /// </summary>
    private static List<Vec2> RouteTo(Simulation simulation, Unit unit, Vec2 spot, double grid)
    {
        var here = unit.Position.Xy;
        if (here.DistanceTo(spot) <= Tolerance.Epsilon)
        {
            return [here];
        }

        if (DefendPositionSearch.RouteInto(simulation, unit, DefenceArea.Circle(spot, grid)) is not { Count: > 0 } route)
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
