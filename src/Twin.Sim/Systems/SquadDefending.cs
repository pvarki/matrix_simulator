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
    /// <summary>
    /// The leader takes the order: if it stands in the area it looks at the area and places the squad (at once where the
    /// area holds one place only, otherwise when it has estimated the places, one each tick); otherwise it leads the
    /// squad there first.
    /// </summary>
    public static void Start(Simulation simulation, Squad squad, Unit leader, DefendArea order)
    {
        var defence = new SquadDefence(order);
        squad.Defence = defence;
        if (order.Area.Contains(leader.Position.Xy))
        {
            CombatQueries.EndOrder(leader);
            if (Estimated(simulation, squad, leader, defence))
            {
                Place(simulation, squad, leader, defence);
            }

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
        if (squad.Defence is not { } defence || squad.LeaderId is not { } leaderId ||
            simulation.GetUnit(leaderId) is not { Health: not Health.OutOfAction } leader)
        {
            return;
        }

        if (defence.Slices is not null)
        {
            Reconsider(simulation, squad, leader, defence);
            return;
        }

        // A leader that began to look at the area on the order itself (it stood in the area) goes on, as it would have
        // placed the squad at once in an area of one place; a squad on its way is placed only out of contact.
        var arrived = leader.CurrentOrder is not (MoveTo or MoveThroughCorridor) && defence.Order.Area.Contains(leader.Position.Xy) &&
            (defence.Places is not null || !KnowsOfAnEnemy(simulation, leader));
        if (!arrived)
        {
            return;
        }

        if (squad.Advance is not null)
        {
            squad.Deliveries.RemoveAll(d => d.Command is BoundToPosition);
            squad.Advance = null;
        }

        if (Estimated(simulation, squad, leader, defence))
        {
            Place(simulation, squad, leader, defence);
        }
    }

    /// <summary>
    /// The leader looks at the area (stage D3): it estimates one more candidate place, so that no tick carries the cost
    /// of them all. True once every place is estimated.
    /// </summary>
    private static bool Estimated(Simulation simulation, Squad squad, Unit leader, SquadDefence defence)
    {
        var (inAction, lineUp) = LineUp(simulation, squad, leader, defence.Order);
        defence.Places ??= Candidates(defence.Order, inAction.Count, simulation.Config.SquadDoctrine.IntervalMeters);
        if (defence.Candidates.Count < defence.Places.Count)
        {
            var candidate = defence.Places[defence.Candidates.Count];
            var standing = lineUp.SelectMany(team => inAction.Where(m => m.Team == team)).ToList();
            defence.Candidates.Add(new ScoredPlace(candidate, Estimate(simulation, defence.Order, standing, candidate)));
        }

        return defence.Candidates.Count >= defence.Places.Count;
    }

    /// <summary>
    /// The members in action and their teams from left to right as seen facing the threat: the command team in the middle
    /// when there are three or more; the other teams on the side they stand on now. Teams level with each other keep the
    /// squad's team order (the sort is stable).
    /// </summary>
    private static (List<SquadMember> InAction, List<string> LineUp) LineUp(Simulation simulation, Squad squad, Unit leader, DefendArea order)
    {
        var centre = order.Area.Centre;
        var left = Left(order.Threat);
        var inAction = squad.Members.Where(m => simulation.GetUnit(m.UnitId).Health != Health.OutOfAction).ToList();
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

        return (inAction, lineUp);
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

        // Its team's slice of the place the leader chose: the slice across the threat direction, the place's depth along it.
        var area = assignment.Order.Area.Between(Left(assignment.Order.Threat), slice.FromMeters, slice.ToMeters)
            .Between(assignment.Order.Threat.Centre.Normalized(), assignment.Place.BackMeters, assignment.Place.FrontMeters);
        var order = new DefendPosition(area, slice.Sector);
        if (squad.Defence is { } defence && !defence.Taken.Contains(unit.Id))
        {
            defence.Taken.Add(unit.Id);
        }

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
        else if (unit.Defence is { Occupied: false } && !KnowsOfAnEnemy(simulation, unit))
        {
            // Knowing of no enemy, it walks to its position upright: a member that crouched in an earlier position would
            // otherwise creep the whole way to the new one.
            CombatQueries.WantPosture(unit, Posture.Standing);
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

    /// <summary>
    /// The leader places the squad: in <paramref name="place"/> if given (a move, stage D3), otherwise in the place it
    /// estimates best. It has estimated every place by now.
    /// </summary>
    private static void Place(Simulation simulation, Squad squad, Unit leader, SquadDefence defence, DefencePlace? place = null)
    {
        var order = defence.Order;
        var centre = order.Area.Centre;
        var forward = order.Threat.Centre.Normalized();
        var left = Left(order.Threat);
        var (inAction, lineUp) = LineUp(simulation, squad, leader, order);

        // The place (stage D3): the best of those the leader estimated. The slices are cut from it. Each team's slice is
        // as wide as its share of the members in action. The teams share the threat sector equally, left slice to left
        // share, each share widened so that neighbours overlap (as in fire distribution, 0004 S5b).
        var chosen = place ?? Best(defence.Candidates, defence.Tried, centre, left, forward, leader.Position.Xy)?.Place
            ?? throw new InvalidOperationException("The leader places the squad before it has estimated a place.");
        var (rightEdge, leftEdge) = (chosen.FromMeters, chosen.ToMeters);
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
        defence.Place = chosen;
        defence.Tried.Add(chosen);
        defence.Taken.Clear();
        defence.Reconsidered = false;
        simulation.Log(new SquadDefenceAssigned(simulation.TimeSeconds, leader.Id, squad.Id, centre, order.Threat, slices, chosen,
            defence.Candidates.First(c => c.Place == chosen).Score, [.. defence.Candidates.Where(c => c.Place != chosen)]));
        SquadSystem.Command(simulation, squad, leader, new SquadDefenceAssignment(order, slices, chosen));
    }

    /// <summary>A place is this wide for each member in action, in multiples of the doctrine's interval (0008's best distance in the open).</summary>
    private const double PlaceIntervals = 2;

    /// <summary>A place is at least this wide, and this deep (<b>[PROPOSAL]</b>).</summary>
    private const double PlaceMeters = 100;

    /// <summary>How much the squad's sight of the threat sector counts beside its combined position score (<b>[PROPOSAL]</b>).</summary>
    private const double SightWeight = 0.5;

    /// <summary>The machine gunner counts this many times in the squad's score (decided 2026-12-06).</summary>
    private const double MachineGunnerWeight = 3;

    /// <summary>A place the squad achieves at least this total in is good enough (<b>[PROPOSAL]</b>).</summary>
    private const double GoodEnoughTotal = 0.6;

    /// <summary>The leader moves the squad to another place at most this many times for one order (<b>[PROPOSAL]</b>).</summary>
    private const int MaxMoves = 2;

    /// <summary>
    /// Once for each placement, when every member in action holds its position (or holds without one) and no assignment
    /// is on its way: the leader works out what the squad achieved, from where the members stand, and logs
    /// <see cref="SquadDefenceReady"/>. If that is not good enough and an untried place promises more, it places the squad
    /// there. A member in the contact drill holds no position, so a squad in contact is not reconsidered (stage D4).
    /// </summary>
    private static void Reconsider(Simulation simulation, Squad squad, Unit leader, SquadDefence defence)
    {
        if (defence.Reconsidered || defence.Place is not { } place || squad.Deliveries.Any(d => d.Command is SquadDefenceAssignment) ||
            KnowsOfAnEnemy(simulation, leader))
        {
            return; // not in contact: a move would take the squad across open ground in view of the enemy
        }

        var inAction = squad.Members.Select(m => (Member: m, Unit: simulation.GetUnit(m.UnitId)))
            .Where(m => m.Unit.Health != Health.OutOfAction).ToList();
        // Every member in action has acted on the assignment to this place and holds. A member the command never
        // reached (in the contact drill, or with no team leader to pass it on) keeps the leader waiting: stage D4.
        if (inAction.Any(m => !defence.Taken.Contains(m.Unit.Id) || m.Unit is not { CurrentOrder: DefendPosition, Defence.Occupied: true }))
        {
            return;
        }

        var order = defence.Order;
        var members = inAction.Select(m =>
        {
            var score = DefendPositionSearch.ScoreForSquad(simulation, m.Unit, m.Unit.Position.Xy, order.Area, order.Threat);
            return new MemberPlaceScore(m.Unit.Id, score?.Total ?? 0, score?.FieldOfFire ?? 0, Weight(m.Member));
        }).ToList();
        var achieved = Mean(members);
        var blind = members.Count(m => m.Sight <= 0);
        var goodEnough = achieved.Total >= GoodEnoughTotal && blind * 3 <= members.Count;
        defence.Reconsidered = true;
        simulation.Log(new SquadDefenceReady(simulation.TimeSeconds, leader.Id, squad.Id, place, achieved, members, goodEnough));
        if (goodEnough || defence.Tried.Count > MaxMoves)
        {
            return;
        }

        var forward = order.Threat.Centre.Normalized();
        if (Best(defence.Candidates, defence.Tried, order.Area.Centre, Left(order.Threat), forward, leader.Position.Xy) is { } next &&
            next.Score.Total > achieved.Total)
        {
            Place(simulation, squad, leader, defence, next.Place);
        }
    }

    /// <summary>
    /// The candidate places in the area of <paramref name="order"/> for a squad of <paramref name="members"/> in action:
    /// across the threat against the left edge, in the middle and against the right edge; in depth at the front, in the
    /// middle and at the back. Where the area is no wider (or deeper) than a place, the place takes all of it.
    /// </summary>
    private static List<DefencePlace> Candidates(DefendArea order, int members, double interval)
    {
        static List<(double From, double To)> Bands((double From, double To) extent, double size)
        {
            if (extent.To - extent.From <= size + Tolerance.Epsilon)
            {
                return [extent];
            }

            var middle = (extent.From + extent.To) / 2;
            return [(extent.To - size, extent.To), (middle - (size / 2), middle + (size / 2)), (extent.From, extent.From + size)];
        }

        var forward = order.Threat.Centre.Normalized();
        var width = Math.Max(PlaceMeters, members * PlaceIntervals * interval);
        var across = Bands(order.Area.Extent(Left(order.Threat)), width);
        var along = Bands(order.Area.Extent(forward), PlaceMeters);
        return [.. along.SelectMany(depth => across.Select(band => new DefencePlace(band.From, band.To, depth.From, depth.To)))];
    }

    /// <summary>
    /// The leader's estimate of <paramref name="place"/> from the map: one sample spot for each of
    /// <paramref name="standing"/> (the members in action in the order they will stand, from left to right) along the
    /// place's middle line. A spot outside the area, or one the member cannot stand on, scores nothing.
    /// </summary>
    private static SquadPlaceScore Estimate(Simulation simulation, DefendArea order, List<SquadMember> standing, DefencePlace place)
    {
        var forward = order.Threat.Centre.Normalized();
        var left = Left(order.Threat);
        var line = order.Area.Centre + (forward * ((place.BackMeters + place.FrontMeters) / 2));
        var step = (place.ToMeters - place.FromMeters) / standing.Count;
        var spots = new List<MemberPlaceScore>(standing.Count);
        for (var k = 0; k < standing.Count; k++)
        {
            var unit = simulation.GetUnit(standing[k].UnitId);
            var point = line + (left * (place.ToMeters - ((k + 0.5) * step)));
            var score = order.Area.Contains(point) && SquadSlots.CanStand(simulation, unit, null, point)
                ? DefendPositionSearch.ScoreForSquad(simulation, unit, point, order.Area, order.Threat)
                : null;
            spots.Add(new MemberPlaceScore(unit.Id, score?.Total ?? 0, score?.FieldOfFire ?? 0, Weight(standing[k])));
        }

        return Mean(spots);
    }

    /// <summary>
    /// The untried place with the highest estimate; of equals, the one whose middle is nearest
    /// <paramref name="from"/>, then the one looked at first. A place that shares more than half its ground with a tried
    /// one counts as tried: in an area little larger than a place the candidates overlap, and a move a few metres
    /// sideways would only repeat the failure. Null if no place is left.
    /// </summary>
    private static ScoredPlace? Best(
        IReadOnlyList<ScoredPlace> candidates, List<DefencePlace> tried, Vec2 centre, Vec2 left, Vec2 forward, Vec2 from)
    {
        double Distance(DefencePlace p) =>
            (centre + (left * ((p.FromMeters + p.ToMeters) / 2)) + (forward * ((p.BackMeters + p.FrontMeters) / 2))).DistanceTo(from);
        static double Shared(DefencePlace a, DefencePlace b)
        {
            var across = Math.Min(a.ToMeters, b.ToMeters) - Math.Max(a.FromMeters, b.FromMeters);
            var along = Math.Min(a.FrontMeters, b.FrontMeters) - Math.Max(a.BackMeters, b.BackMeters);
            return across <= 0 || along <= 0 ? 0 : across * along / ((a.ToMeters - a.FromMeters) * (a.FrontMeters - a.BackMeters));
        }

        return candidates.Where(c => !tried.Any(t => Shared(c.Place, t) > 0.5))
            .OrderByDescending(c => c.Score.Total).ThenBy(c => Distance(c.Place)).FirstOrDefault();
    }

    private static bool KnowsOfAnEnemy(Simulation simulation, Unit unit) =>
        unit.KnownEnemies.Keys.Any(id => simulation.GetUnit(id).Health != Health.OutOfAction);

    private static double Weight(SquadMember member) => member.Role == SquadRole.MachineGunner ? MachineGunnerWeight : 1;

    private static SquadPlaceScore Mean(List<MemberPlaceScore> members)
    {
        var weights = members.Sum(m => m.Weight);
        var combined = members.Sum(m => m.Weight * m.Score) / weights;
        var sight = members.Sum(m => m.Weight * m.Sight) / weights;
        return new SquadPlaceScore(combined, sight, combined + (SightWeight * sight));
    }

    /// <summary>The unit vector to the left of the threat's centre direction, seen facing it.</summary>
    private static Vec2 Left(ObservationSector threat)
    {
        var forward = threat.Centre.Normalized();
        return new Vec2(-forward.Y, forward.X);
    }
}
