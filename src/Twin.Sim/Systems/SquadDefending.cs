using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Sim.Systems;

/// <summary>
/// A squad takes a defensive position (backlog 0009). On <see cref="DefendArea"/> the leader, if it stands in the area,
/// places the squad at once; otherwise the squad goes to the area's centre as on <see cref="Defend"/> (backlog 0006) and
/// is placed when it holds there. To place it the leader cuts the area into one slice per team with a member in action,
/// side by side across the threat direction, logs <see cref="SquadDefenceAssigned"/> and gives a squad command; each
/// member, when the command reaches it, takes <see cref="DefendPosition"/> for its team's slice and its team's share of
/// the threat sector (backlog 0007, 0008). The members stay under the squad's command. The leader's next order ends the
/// defence.
/// </summary>
internal static class SquadDefending
{
    /// <summary>The leader takes the order: places the squad if it stands in the area, otherwise leads it there first.</summary>
    public static void Start(Simulation simulation, Squad squad, Unit leader, DefendArea order)
    {
        var defence = new SquadDefence(order);
        squad.Defence = defence;
        if (order.Area.Contains(leader.Position.Xy))
        {
            CombatQueries.EndOrder(leader);
            Place(simulation, squad, leader, defence);
            return;
        }

        SquadAdvancing.Start(simulation, squad, leader, order.Area.Centre, new Defend(order.Area.Centre), AdvanceMode.Defend);
    }

    /// <summary>
    /// Each tick: a squad that has come to its area is placed by its leader. It has come there when the leader has ended
    /// its move and stands in the area, knowing of no enemy in action. The leader does not wait for the squad to close up
    /// on the area's centre first (as 0006 does at an objective): the members go from where they are to their slices.
    /// <see cref="SquadDefenceAssigned"/> marks the end of the way there; no <see cref="AdvanceEnded"/> is logged for it.
    /// A squad that met the enemy on the way and stopped short of the area (its advance ended at assault distance) is
    /// not placed: it fights where it is (0005) until the platoon leader's next order. Placing in and after a contact is
    /// stage D4.
    /// </summary>
    public static void Update(Simulation simulation, Squad squad)
    {
        if (squad.Defence is not { Slices: null } defence || squad.LeaderId is not { } leaderId ||
            simulation.GetUnit(leaderId) is not { Health: not Health.OutOfAction } leader)
        {
            return;
        }

        var arrived = leader.CurrentOrder is not (MoveTo or MoveThroughCorridor) && defence.Order.Area.Contains(leader.Position.Xy) &&
            !leader.KnownEnemies.Keys.Any(id => simulation.GetUnit(id).Health != Health.OutOfAction);
        if (!arrived)
        {
            return;
        }

        if (squad.Advance is not null)
        {
            squad.Deliveries.RemoveAll(d => d.Command is BoundToPosition);
            squad.Advance = null;
        }

        Place(simulation, squad, leader, defence);
    }

    /// <summary>
    /// The leader's next order ends the defence: an assignment on its way is called off, and the members holding or
    /// walking to their positions stand down.
    /// </summary>
    public static void End(Simulation simulation, Squad squad)
    {
        if (squad.Defence is null)
        {
            return;
        }

        squad.Defence = null;
        squad.Deliveries.RemoveAll(d => d.Command is SquadDefenceAssignment);
        foreach (var member in squad.Members)
        {
            var unit = simulation.GetUnit(member.UnitId);
            if (squad.IsFollowing(unit.Id) && unit.CurrentOrder is DefendPosition)
            {
                CombatQueries.EndOrder(unit);
                unit.Defence = null;
            }
        }
    }

    /// <summary>
    /// A member acts on the leader's assignment: it takes <see cref="DefendPosition"/> for its team's slice and share, and
    /// chooses its position. A member in the contact drill keeps to the drill and takes no position (the leader too, if it
    /// places the squad from the drill): placing in and after a contact is stage D4.
    /// </summary>
    public static void TakePosition(Simulation simulation, Squad squad, Unit unit, SquadDefenceAssignment assignment)
    {
        var team = squad.Member(unit.Id).Team;
        if (unit.Drill is not null || assignment.Slices.FirstOrDefault(s => s.Team == team) is not { } slice)
        {
            return;
        }

        var area = assignment.Order.Area.Between(Left(assignment.Order.Threat), slice.FromMeters, slice.ToMeters);
        var order = new DefendPosition(area, slice.Sector);
        CombatQueries.EndOrder(unit);
        OrderSystem.StandDown(unit);
        unit.CurrentOrder = order;
        DefendPositionMovement.Begin(simulation, unit, order);
        if (unit.CurrentOrder is null)
        {
            // No position in its slice (PositionNotFound is logged). A lone fighter's order ends there (0007); a squad
            // member keeps looking (decided 2026-12-05): it holds where it stands, crouching, observing its share, and
            // 0008's calm looks search around it for a spot it can fire from, with the slice as a score term.
            unit.CurrentOrder = order;
            unit.Defence = new DefenceState(order.Threat, [unit.Position.Xy], DefendPositionImprovement.StartThreshold) { Occupied = true };
            CombatQueries.WantPosture(unit, Posture.Crouching);
        }
    }

    /// <summary>
    /// The fighters a member of a placed squad spaces itself against (backlog 0008's chain): the members in action that
    /// have taken their positions, slice by slice from left to right, in squad order within a team. Null if
    /// <paramref name="agent"/> is not under the command of a squad placed in a defence area.
    /// </summary>
    public static List<Unit>? Chain(Simulation simulation, Unit agent)
    {
        if (simulation.SquadOf(agent.Id) is not { Defence.Slices: { } slices } squad || !squad.IsFollowing(agent.Id))
        {
            return null;
        }

        return [.. slices
            .SelectMany(slice => squad.Members.Where(m => m.Team == slice.Team))
            .Select(m => simulation.GetUnit(m.UnitId))
            .Where(u => u.Id == agent.Id ||
                (u.Health != Health.OutOfAction && squad.IsFollowing(u.Id) && u is { CurrentOrder: DefendPosition, Defence: not null }))];
    }

    private static void Place(Simulation simulation, Squad squad, Unit leader, SquadDefence defence)
    {
        var order = defence.Order;
        var centre = order.Area.Centre;
        var forward = order.Threat.Centre.Normalized();
        var left = Left(order.Threat);
        var inAction = squad.Members.Where(m => simulation.GetUnit(m.UnitId).Health != Health.OutOfAction).ToList();

        // The command team in the middle; the other teams on the side they stand on now, seen facing the threat. Teams
        // level with each other keep the squad's team order (the sort is stable).
        double Across(string team) =>
            inAction.Where(m => m.Team == team).Average(m => (simulation.GetUnit(m.UnitId).Position.Xy - centre).Dot(left));
        var teams = squad.Teams.Where(team => inAction.Any(m => m.Team == team)).ToList();
        var command = squad.Member(leader.Id).Team;
        var inTheMiddle = teams.Count >= 3;
        var lineUp = teams.Where(team => !inTheMiddle || team != command).OrderByDescending(Across).ToList();
        if (inTheMiddle)
        {
            lineUp.Insert(lineUp.Count / 2, command);
        }

        // Each team's slice is as wide as its share of the members in action. The teams share the threat sector equally,
        // left slice to left share, each share widened so that neighbours overlap (as in fire distribution, 0004 S5b).
        var (rightEdge, leftEdge) = order.Area.Extent(left);
        var share = order.Threat.WidthDegrees / lineUp.Count;
        var width = lineUp.Count == 1
            ? order.Threat.WidthDegrees
            : Math.Min(360, share * (1 + simulation.Config.SquadDoctrine.TeamShareWidening));
        var slices = new List<DefenceSlice>(lineUp.Count);
        var to = leftEdge;
        for (var i = 0; i < lineUp.Count; i++)
        {
            var team = lineUp[i];
            var from = i == lineUp.Count - 1
                ? rightEdge
                : to - ((leftEdge - rightEdge) * inAction.Count(m => m.Team == team) / inAction.Count);
            var turn = (order.Threat.WidthDegrees / 2) - ((i + 0.5) * share);
            slices.Add(new DefenceSlice(team, from, to, new ObservationSector(SquadSystem.Rotated(forward, turn), width)));
            to = from;
        }

        // The squad's movement is over: the members stand in their positions, not in formation slots, and the leader does
        // not wait for them (0004 S2a's cohesion would hold it while they are away from their slots). A movement order
        // suspended by a halt is replaced, as on Defend (0006): ResumeMovement does not take it up again. A member's
        // request to cross a boundary on the old way is dropped with it.
        squad.SuspendedOrder = null;
        squad.PendingRequest = null;
        squad.ClearMovementOrder();
        squad.MovementStarted = false;
        squad.LeaderHeld = false;
        leader.HeldBySquad = false;
        leader.SquadSpeedFactor = 1;
        defence.Slices = slices;
        simulation.Log(new SquadDefenceAssigned(simulation.TimeSeconds, leader.Id, squad.Id, centre, order.Threat, slices));
        SquadSystem.Command(simulation, squad, leader, new SquadDefenceAssignment(order, slices));
    }

    /// <summary>The unit vector to the left of the threat's centre direction, seen facing it.</summary>
    private static Vec2 Left(ObservationSector threat)
    {
        var forward = threat.Centre.Normalized();
        return new Vec2(-forward.Y, forward.X);
    }
}
