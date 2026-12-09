using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Sim.Systems;

/// <summary>
/// A defending squad prepares its defence (backlog 0013). Once the leader is happy with the primary positions (its last
/// report on the placement, <see cref="SquadDefenceReady"/>, and every member settled in 0008's calm improvement, or
/// <see cref="DefencePreparationRules.SettleWaitSeconds"/> after the report) it tells the members to remember them. It
/// then places the squad for the exchange positions on the left flank, with the threat turned toward it, as it placed the
/// primary positions (backlog 0009); is happy with them, has them remembered, and sends the squad back to its primary
/// positions. The right flank follows. A flank that friendly troops hold is skipped. Last come the backup positions, in a
/// band behind the primary line against the order's threat (stage E2); the order covers the forest edge for them. Back in
/// its primary positions after them, the squad is ready to defend: the leader logs <see cref="SquadDefencePrepared"/>. An
/// enemy seen stops the preparation for good: the squad fights where it stands. Runs as part of <see cref="SquadSystem"/>,
/// after the leader reconsiders.
/// </summary>
internal static class DefencePreparation
{
    /// <summary>The steps after the primary positions, in order.</summary>
    private static readonly PositionKind[] Steps = [PositionKind.LeftExchange, PositionKind.RightExchange, PositionKind.Backup];

    /// <summary>The order covers the forest edge for the backup positions, wherever the way crosses it (decided 2026-12-07).</summary>
    private static readonly IReadOnlyList<CrossingPermit> ForestEdge =
        [new CrossingPermit(HardBoundary.ForestEdgeId, new Vec2(0, 0), double.PositiveInfinity)];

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
            case PreparationStage.Returning when inAction.All(u => defence.Acted.Contains(u.Id) && Holds(u)):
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
            FromSquad = true,
        };
        if (unit.Defence.Route.Count > 1 && !DefendPositionImprovement.KnowsOfAnEnemy(simulation, unit))
        {
            CombatQueries.WantPosture(unit, Posture.Standing); // a walk back, upright as to any position (0009 D3)
        }
    }

    /// <summary>
    /// The crossing permits the squad's defence gives a following member for the positions the squad gives it: its
    /// search for a spot, its calm improvement and its way to a spot (backlog 0013, decided 2026-12-07). The forest edge
    /// while its squad places itself for its backup positions or walks back from them, as on an objective order (0006
    /// AB3). None in the other steps, none once the squad is prepared or the preparation stopped, and none for a member
    /// detached from its squad. Only the squad's own paths ask for them (<see cref="DefenceState.FromSquad"/>): an order of
    /// the operator's, the leader's own <see cref="DefendPosition"/> among them, takes none. The squad's permits from an
    /// advance to the area are not among them.
    /// </summary>
    internal static IReadOnlyList<CrossingPermit> Permits(Simulation simulation, Unit agent) =>
        simulation.SquadOf(agent.Id) is { Defence: { } defence } squad && squad.IsFollowing(agent.Id) && Preparing(simulation, defence) &&
        (defence.Kind == PositionKind.Backup || (defence.Stage == PreparationStage.Returning && defence.Remembered is [.., PositionKind.Backup]))
            ? ForestEdge
            : [];

    /// <summary>
    /// The pits that count for nothing in a search for the squad's positions now (backlog 0014, review of PR #73): while
    /// the squad looks for its exchange or backup positions, the pits within the pit radius of its members' remembered
    /// primary spots. Otherwise the primary pits, which deepen while the squad prepares, would draw the exchange positions
    /// back onto the primary ones. None in the primary step, none once the squad is prepared or the preparation stopped,
    /// none outside a squad's defence, and, as with <see cref="Permits"/>, none for a member detached from its squad. Only
    /// the squad's own paths ask for them: the members' searches for the positions it gives, and the leader's estimate of
    /// a place (asked for the leader). A pit set aside still protects whoever stands still in it; it only scores nothing.
    /// </summary>
    internal static IReadOnlyList<Pit> PitsSetAside(Simulation simulation, Unit agent)
    {
        if (simulation.SquadOf(agent.Id) is not { Defence: { } defence } squad || !squad.IsFollowing(agent.Id) ||
            !Preparing(simulation, defence) || defence.Kind == PositionKind.Primary)
        {
            return [];
        }

        var aside = new List<Pit>();
        foreach (var member in squad.Members)
        {
            if (!simulation.GetUnit(member.UnitId).RememberedPositions.TryGetValue(PositionKind.Primary, out var primary))
            {
                continue;
            }

            foreach (var pit in simulation.PitsAt(primary.Spot))
            {
                if (!aside.Contains(pit))
                {
                    aside.Add(pit);
                }
            }
        }

        return aside;
    }

    /// <summary>
    /// True once a member that went back holds its spot: it has arrived, stands idle and has taken the posture it wants
    /// there (crouching, unless the squad was told otherwise). Only then does the leader start the next step, so the squad
    /// is seen back in its primary positions between two steps.
    /// </summary>
    private static bool Holds(Unit unit) =>
        unit is { CurrentOrder: DefendPosition, Defence.Occupied: true, IsIdle: true } && unit.Posture == unit.DesiredPosture;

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
        if (defence.Kind == PositionKind.Primary)
        {
            if (defence.Slices is { } slices && defence.Place is { } place)
            {
                defence.Primary = (slices, place);
            }

            // The primary line: the mean of the listed spots along the threat; with none listed, the middle of the place.
            var forward = defence.Order.Threat.Centre.Normalized();
            defence.PrimaryLine = spots.Count > 0
                ? spots.Average(s => (s.Spot - defence.Order.Area.Centre).Dot(forward))
                : defence.Place is { } middle ? (middle.BackMeters + middle.FrontMeters) / 2 : 0;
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
    /// flank is skipped and logged), then the backup positions. With none left (the squad is back in its primary positions
    /// after the backup positions) the preparation is done and the squad is ready to defend.
    /// </summary>
    private static void Next(Simulation simulation, Squad squad, Unit leader, SquadDefence defence)
    {
        var last = defence.Remembered.Count == 0 ? PositionKind.Primary : defence.Remembered[^1];
        var after = last == PositionKind.Primary ? 0 : Array.IndexOf(Steps, last) + 1;
        foreach (var kind in Steps.Skip(after))
        {
            if (kind != PositionKind.Backup && HeldBy(simulation, squad, leader, defence.Order, kind) is { } held)
            {
                simulation.Log(new SquadExchangeSkipped(simulation.TimeSeconds, leader.Id, squad.Id, kind, held.Id));
                continue;
            }

            Begin(simulation, defence, kind);
            return;
        }

        defence.Stage = PreparationStage.Done;
        simulation.Log(new SquadDefencePrepared(simulation.TimeSeconds, leader.Id, squad.Id, [.. defence.Remembered]));
    }

    /// <summary>
    /// The leader turns to the positions of <paramref name="kind"/>: for exchange positions the same area with the threat
    /// turned toward the flank; for the backup positions <see cref="BackupBand"/> against the order's threat. The placement
    /// starts afresh (0009): the leader estimates the places from the next tick, places the squad and reconsiders, with its
    /// own two moves.
    /// </summary>
    private static void Begin(Simulation simulation, SquadDefence defence, PositionKind kind)
    {
        var threat = defence.Order.Threat;
        if (kind == PositionKind.Backup)
        {
            defence.Current = defence.Order with { Area = BackupBand(simulation, defence) };
        }
        else
        {
            var turn = Rules(simulation).ExchangeTurnDegrees * (kind == PositionKind.LeftExchange ? 1 : -1);
            defence.Current = defence.Order with { Threat = threat with { Centre = SquadSystem.Rotated(threat.Centre.Normalized(), turn) } };
        }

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
    /// The band the backup positions are placed in: across the order's threat as wide as the ordered area and centred
    /// behind its centre; along it from <see cref="DefencePreparationRules.BackupFarMeters"/> to
    /// <see cref="DefencePreparationRules.BackupNearMeters"/> behind the primary line. Clipped neither to the ordered area
    /// nor to the map.
    /// </summary>
    private static DefenceArea BackupBand(Simulation simulation, SquadDefence defence)
    {
        var rules = Rules(simulation);
        var order = defence.Order;
        var (from, to) = order.Area.Extent(SquadDefending.Left(order.Threat));
        var line = defence.PrimaryLine ?? 0;
        return DefenceArea.Band(order.Area.Centre, order.Threat.Centre.Normalized(), from, to, line - rules.BackupFarMeters, line - rules.BackupNearMeters);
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

        if (DefendPositionSearch.RouteInto(simulation, unit, DefenceArea.Circle(spot, grid), Permits(simulation, unit)) is not { Count: > 0 } route)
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
