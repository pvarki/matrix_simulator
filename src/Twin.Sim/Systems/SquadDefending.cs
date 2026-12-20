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
    /// The leader takes the order: if it stands in the area (or no farther outside it than a fighter may hold, as after an
    /// earlier order for the same area) it looks at the area and places the squad (at once where the area holds one place
    /// only, otherwise when it has estimated the places, one each tick); otherwise it leads the squad there first.
    /// </summary>
    public static void Start(Simulation simulation, Squad squad, Unit leader, DefendArea order)
    {
        var defence = new SquadDefence(order);
        squad.Defence = defence;
        if (AtTheArea(order, leader.Position.Xy))
        {
            CombatQueries.EndOrder(leader);
            if (Estimated(simulation, squad, leader, defence))
            {
                Place(simulation, squad, leader, defence);
            }

            return;
        }

        SquadAdvancing.Start(simulation, squad, leader, order.Area.Centre, new Defend(order.Area.Centre), AdvanceMode.Defend);
        SetOff(simulation, squad, leader);
    }

    /// <summary>
    /// A member of a squad on its way to the area it is to defend, setting off (the leader as it gives the order, a member
    /// as it hears it): knowing of no enemy, and not in 0003's drill, it stands up for the walk, as a member walks to its
    /// position upright (stage D3). One that crouched in an earlier position would otherwise creep all the way.
    /// </summary>
    internal static void SetOff(Simulation simulation, Squad squad, Unit unit)
    {
        if (squad.Defence is { Slices: null } && unit.Drill is null && !KnowsOfAnEnemy(simulation, unit))
        {
            CombatQueries.WantPosture(unit, Posture.Standing);
        }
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

        DefencePreparation.WatchForTheEnemy(simulation, squad, leader, defence);
        if (defence.Slices is not null)
        {
            if (defence.Stage != PreparationStage.Stopped)
            {
                // A preparation stopped by an enemy (backlog 0013) is not taken up again: the squad fights where it stands.
                Reconsider(simulation, squad, leader, defence);
            }

            DefencePreparation.Update(simulation, squad, leader, defence); // backlog 0013
            return;
        }

        if (defence.Stage == PreparationStage.Stopped)
        {
            return; // an enemy was seen before the leader placed the squad for its next positions: it fights where it is
        }

        // A leader that began to look at the area on the order itself (it stood in the area) goes on, as it would have
        // placed the squad at once in an area of one place; a squad on its way is placed only out of contact.
        var arrived = leader.CurrentOrder is not (MoveTo or MoveThroughCorridor) && AtTheArea(defence.Order, leader.Position.Xy) &&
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
    /// The leader looks at the area (stage D3): one candidate place each tick, every member's share of it, so that no tick
    /// carries the cost of them all. An area of one place is placed at once, as in D1. True once every place is estimated.
    /// </summary>
    private static bool Estimated(Simulation simulation, Squad squad, Unit leader, SquadDefence defence)
    {
        var (inAction, lineUp) = LineUp(simulation, squad, leader, defence.Current);
        defence.Places ??= Candidates(defence.Current, inAction.Count);
        if (defence.Candidates.Count < defence.Places.Count)
        {
            var candidate = defence.Places[defence.Candidates.Count];
            var standing = lineUp.SelectMany(team => inAction.Where(m => m.Team == team)).ToList();
            var aside = DefencePreparation.PitsSetAside(simulation, leader);
            for (var n = 0; n < standing.Count && defence.Looks.Count < standing.Count; n++)
            {
                defence.Looks.Add(LookAt(simulation, defence.Current, standing, candidate, defence.Looks.Count, aside));
            }

            if (defence.Looks.Count >= standing.Count)
            {
                defence.Candidates.Add(new ScoredPlace(candidate, Squad(simulation, defence.Current, defence.Looks)));
                defence.Looks.Clear();
            }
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
    /// walking to their positions stand down. They forget the positions they remembered while preparing it (backlog
    /// 0013), and a command to remember or go back that is still on its way is called off.
    /// </summary>
    public static void End(Simulation simulation, Squad squad)
    {
        if (squad.Defence is null)
        {
            return;
        }

        squad.Defence = null;
        squad.Deliveries.RemoveAll(d => d.Command is SquadDefenceAssignment or SquadRememberPositions or SquadReturnToPositions or SquadTakeSectors or SquadWithdrawToBackup);
        foreach (var member in squad.Members)
        {
            var unit = simulation.GetUnit(member.UnitId);
            unit.Remembered.Clear();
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
        var order = new DefendPosition(area, slice.Sector, assignment.SpacingMeters);
        if (squad.Defence is { } defence && !defence.Taken.Contains(unit.Id))
        {
            defence.Taken.Add(unit.Id);
        }

        CombatQueries.EndOrder(unit);
        OrderSystem.StandDown(unit);
        unit.CurrentOrder = order;
        DefendPositionMovement.Begin(simulation, unit, order, fromSquad: true);
        if (unit.CurrentOrder is null)
        {
            // No position in its slice (PositionNotFound is logged). A lone fighter's order ends there (0007); a squad
            // member keeps looking (decided 2026-12-05): it goes into its slice, to the reachable point nearest the slice's
            // centre (stage D3b, decided 2026-12-06), holds there, crouching, observing its share, and 0008's calm looks
            // search around it for a spot it can fire from. With no reachable point it holds where it stands.
            unit.CurrentOrder = order;
            var route = DefendPositionSearch.RouteInto(simulation, unit, area, DefencePreparation.Permits(simulation, unit));
            if (route is { Count: > 1 })
            {
                unit.Defence = new DefenceState(order.Threat, route, DefendPositionImprovement.StartThreshold) { FromSquad = true };
            }
            else
            {
                unit.Defence = new DefenceState(order.Threat, [unit.Position.Xy], DefendPositionImprovement.StartThreshold) { Occupied = true, FromSquad = true };
                CombatQueries.WantPosture(unit, Posture.Crouching);
            }
        }

        if (unit.Defence is { Occupied: false } && !KnowsOfAnEnemy(simulation, unit))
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
        var order = defence.Current;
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
            defence.Candidates.First(c => c.Place == chosen).Score, [.. defence.Candidates.Where(c => c.Place != chosen)], defence.Kind));
        SquadSystem.Command(simulation, squad, leader, new SquadDefenceAssignment(order, slices, chosen, (chosen.ToMeters - chosen.FromMeters) / inAction.Count));
    }

    /// <summary>A place is at most this wide for each member in action (stage D3b, decided 2026-12-06).</summary>
    private const double MaxSpacingMeters = 30;

    /// <summary>A place is at least this wide for each member in action (stage D3b, decided 2026-12-06).</summary>
    private const double MinSpacingMeters = 5;

    /// <summary>A place is this deep, or the area's depth if that is less (<b>[PROPOSAL]</b>).</summary>
    private const double PlaceMeters = 100;

    /// <summary>How much the members' combined position score counts beside the squad's sight (stage D3b).</summary>
    private const double CombinedWeight = 0.5;

    /// <summary>A member stands in the place if it is no farther outside it than this (0008's free margin in the open).</summary>
    private const double InPlaceMarginMeters = 30;

    /// <summary>The leader's lattice of spots in a member's share of a place: across, and in depth (stage D3b).</summary>
    private const int LatticeAcross = 3, LatticeDeep = 2;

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

        var order = defence.Current;
        var left = Left(order.Threat);
        var aside = DefencePreparation.PitsSetAside(simulation, leader);
        var looks = inAction.Select(m =>
            InPlace(order, place, m.Unit.Position.Xy) && DefendPositionSearch.LookForSquad(simulation, m.Unit, m.Unit.Position.Xy, order.Area, order.Threat, aside) is { } look
                ? new SpotLook(m.Unit.Id, Weight(m.Member), look.Score.Total, look.Score.FieldOfFire, m.Unit.Position.Xy, look.Seen)
                : new SpotLook(m.Unit.Id, Weight(m.Member), 0, 0, null, [])).ToList();
        var members = inAction.Select((m, i) => new MemberPlaceScore(m.Unit.Id, looks[i].Score, looks[i].FieldOfFire, looks[i].Weight)).ToList();
        // Neighbours along the line: from left to right as the members stand.
        var lineOrder = looks.OrderByDescending(l => l.Spot is { } spot ? (spot - order.Area.Centre).Dot(left) : double.MinValue).ToList();
        var achieved = Squad(simulation, order, lineOrder);
        // Good enough: the total, and every member in the place with a field of fire (stage D3b).
        var goodEnough = achieved.Total >= GoodEnoughTotal && looks.All(l => l.FieldOfFire > 0);
        defence.Reconsidered = true;
        simulation.Log(new SquadDefenceReady(simulation.TimeSeconds, leader.Id, squad.Id, place, achieved, members, goodEnough, defence.Kind));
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
    /// The candidate places in the area of <paramref name="order"/> for a squad of <paramref name="members"/> in action
    /// (stage D3b): 30 m wide per member, no wider than the area is across the threat at the place's middle depth and no
    /// narrower than 5 m per member; 100 m deep, or the area's depth. In depth at the front, in the middle and at the
    /// back; at each depth across the threat against the left edge of the area there, in the middle and against its right
    /// edge. A place counts only if its middle line, from the middle
    /// of its leftmost member's share to that of its rightmost, at its middle depth, lies in the area. If none does, the
    /// place in the middle of the area.
    /// </summary>
    private static List<DefencePlace> Candidates(DefendArea order, int members)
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
        var left = Left(order.Threat);
        var extentAcross = order.Area.Extent(left);
        var along = Bands(order.Area.Extent(forward), PlaceMeters);
        // At each depth the places are as wide as the area is there (at the band's middle), up to 30 m a member.
        var all = new List<DefencePlace>();
        foreach (var depth in along)
        {
            var chord = Chord(order, forward, left, (depth.From + depth.To) / 2, extentAcross);
            var width = chord is { } c ? Math.Min(members * MaxSpacingMeters, c.To - c.From) : 0;
            if (chord is { } within && width >= members * MinSpacingMeters)
            {
                all.AddRange(Bands(within, width).Select(band => new DefencePlace(band.From, band.To, depth.From, depth.To)));
            }
        }

        var inside = all.Where(place =>
        {
            var share = (place.ToMeters - place.FromMeters) / members;
            var line = order.Area.Centre + (forward * ((place.BackMeters + place.FrontMeters) / 2));
            return order.Area.Contains(line + (left * (place.FromMeters + (share / 2)))) &&
                   order.Area.Contains(line + (left * (place.ToMeters - (share / 2))));
        }).ToList();
        if (inside.Count > 0)
        {
            return inside;
        }

        var fallback = Math.Max(members * MinSpacingMeters, Math.Min(members * MaxSpacingMeters, extentAcross.To - extentAcross.From));
        var fallbackBands = Bands(extentAcross, fallback);
        var middleAcross = fallbackBands[fallbackBands.Count / 2];
        var middleAlong = along[along.Count / 2];
        return [new DefencePlace(middleAcross.From, middleAcross.To, middleAlong.From, middleAlong.To)];
    }

    /// <summary>
    /// The longest stretch across the threat direction, at <paramref name="depth"/> metres along it from the area's centre,
    /// that lies in the area: sampled every metre over the area's extent across. Null if none does.
    /// </summary>
    private static (double From, double To)? Chord(DefendArea order, Vec2 forward, Vec2 left, double depth, (double From, double To) extent)
    {
        var line = order.Area.Centre + (forward * depth);
        (double From, double To)? best = null;
        double? start = null;
        double last = extent.From;
        var steps = (int)Math.Ceiling(extent.To - extent.From);
        for (var i = 0; i <= steps; i++)
        {
            var t = Math.Min(extent.From + i, extent.To);
            var inArea = order.Area.Contains(line + (left * t));
            if (inArea)
            {
                start ??= t;
            }

            if (start is { } from && (!inArea || i == steps))
            {
                var to = inArea ? t : last;
                if (best is null || to - from > best.Value.To - best.Value.From)
                {
                    best = (from, to);
                }

                start = null;
            }

            last = t;
        }

        return best;
    }

    /// <summary>
    /// The leader's look at member <paramref name="k"/>'s share of <paramref name="place"/> (stage D3b): a small lattice of
    /// spots in its share, a quick look at each it can stand on, and a full look at the most promising (as a fighter's
    /// own search does), so that a place costs about a third of full looks at every spot. It judges whether the
    /// ground offers the member a good spot; it does not tell the member where to stand. A share with no spot in the area
    /// that the member can stand on brings nothing. The pits in <paramref name="aside"/> count for nothing
    /// (<see cref="DefencePreparation.PitsSetAside"/>, asked for the leader).
    /// </summary>
    private static SpotLook LookAt(
        Simulation simulation, DefendArea order, List<SquadMember> standing, DefencePlace place, int k, IReadOnlyList<Pit> aside)
    {
        var forward = order.Threat.Centre.Normalized();
        var left = Left(order.Threat);
        var share = (place.ToMeters - place.FromMeters) / standing.Count;
        var depth = place.FrontMeters - place.BackMeters;
        var member = standing[k];
        var unit = simulation.GetUnit(member.UnitId);
        (Vec2 Point, double Promise)? best = null;
        for (var j = 0; j < LatticeDeep; j++)
        {
            for (var i = 0; i < LatticeAcross; i++)
            {
                var across = place.ToMeters - (share * (k + ((i + 0.5) / LatticeAcross)));
                var along = place.BackMeters + (depth * ((j + 0.5) / LatticeDeep));
                var point = order.Area.Centre + (left * across) + (forward * along);
                if (!order.Area.Contains(point) || !SquadSlots.CanStand(simulation, unit, null, point) ||
                    DefendPositionSearch.QuickLookForSquad(simulation, unit, point, order.Area, order.Threat, aside) is not { } quick)
                {
                    continue;
                }

                if (best is null || Promise(quick) > best.Value.Promise)
                {
                    best = (point, Promise(quick));
                }
            }
        }

        return best is { Point: var spot } && DefendPositionSearch.LookForSquad(simulation, unit, spot, order.Area, order.Threat, aside) is { } look
            ? new SpotLook(unit.Id, Weight(member), look.Score.Total, look.Score.FieldOfFire, spot, look.Seen)
            : new SpotLook(unit.Id, Weight(member), 0, 0, null, []);
    }

    /// <summary>How much a spot promises the squad, as the total weighs it: its field of fire first, then its score.</summary>
    private static double Promise(PositionScore score) => score.FieldOfFire + (CombinedWeight * score.Total);

    /// <summary>
    /// True if <paramref name="point"/> lies in the ordered area or no farther outside it than the free margin a fighter's
    /// position may take (0008): a leader holding its position there is at the area already.
    /// </summary>
    private static bool AtTheArea(DefendArea order, Vec2 point) => order.Area.DistanceOutside(point) <= InPlaceMarginMeters;

    /// <summary>True if <paramref name="point"/> lies in <paramref name="place"/>, or no farther outside it than the free margin.</summary>
    private static bool InPlace(DefendArea order, DefencePlace place, Vec2 point)
    {
        var offset = point - order.Area.Centre;
        var across = offset.Dot(Left(order.Threat));
        var along = offset.Dot(order.Threat.Centre.Normalized());
        var outsideAcross = Math.Max(0, Math.Max(place.FromMeters - across, across - place.ToMeters));
        var outsideAlong = Math.Max(0, Math.Max(place.BackMeters - along, along - place.FrontMeters));
        return Math.Sqrt((outsideAcross * outsideAcross) + (outsideAlong * outsideAlong)) <= InPlaceMarginMeters;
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

    internal static bool KnowsOfAnEnemy(Simulation simulation, Unit unit) =>
        unit.Belief.EnemyIds.Any(id => simulation.GetUnit(id).Health != Health.OutOfAction);

    private static double Weight(SquadMember member) => member.Role == SquadRole.MachineGunner ? MachineGunnerWeight : 1;

    /// <summary>
    /// The squad's score from what each member brings (stage D3b), the members given from left to right as they stand.
    /// <i>Combined</i> is the weighted mean of their position scores. <i>Sight</i> asks, for each member, how well the
    /// ground in front of it is covered: the sample points of the threat sector in front of its spot, each seen by the
    /// member itself or its neighbours on either side (<see cref="Coverage"/>); a member with no spot in the place leaves
    /// its ground uncovered. Sight is the weighted mean over the members, the machine gunner counting three times.
    /// <c>total = 0.5 x combined + sight</c>.
    /// </summary>
    private static SquadPlaceScore Squad(Simulation simulation, DefendArea order, List<SpotLook> looks)
    {
        var weights = looks.Sum(l => l.Weight);
        if (weights <= 0)
        {
            return new SquadPlaceScore(0, 0, 0);
        }

        var combined = looks.Sum(l => l.Weight * l.Score) / weights;
        double sight = 0;
        for (var k = 0; k < looks.Count; k++)
        {
            if (looks[k].Spot is not { } spot)
            {
                continue; // its ground is not covered
            }

            var points = DefendPositionSearch.SamplePoints(order.Threat, spot);
            var onMap = Enumerable.Range(0, points.Count).Where(i => i < looks[k].Seen.Count && looks[k].Seen[i] is not null).ToList();
            if (onMap.Count == 0)
            {
                continue;
            }

            var viewers = new List<(double Weight, IReadOnlyList<bool> Sees)>
            {
                (looks[k].Weight, [.. onMap.Select(i => looks[k].Seen[i] == true)]),
            };
            var ground = onMap.Select(i => points[i]).ToList();
            foreach (var n in new[] { k - 1, k + 1 })
            {
                if (n >= 0 && n < looks.Count && looks[n].Spot is { } beside)
                {
                    viewers.Add((looks[n].Weight, DefendPositionSearch.Sees(simulation, simulation.GetUnit(looks[n].Unit), beside, ground)));
                }
            }

            sight += looks[k].Weight * Coverage(viewers);
        }

        sight /= weights;
        return new SquadPlaceScore(combined, sight, (CombinedWeight * combined) + sight);
    }

    /// <summary>
    /// How well a squad covers the sample points of a threat sector (stage D3b): each point counts
    /// <c>min(1, weight of the members who see it / 2)</c>, a rifleman weighing 1 and the machine gunner 3; the coverage is
    /// the mean over the points, 0 with none.
    /// </summary>
    internal static double Coverage(IReadOnlyList<(double Weight, IReadOnlyList<bool> Sees)> members)
    {
        var points = members.Count == 0 ? 0 : members.Max(m => m.Sees.Count);
        if (points == 0)
        {
            return 0;
        }

        double total = 0;
        for (var i = 0; i < points; i++)
        {
            var weight = members.Where(m => i < m.Sees.Count && m.Sees[i]).Sum(m => m.Weight);
            total += Math.Min(1, weight / 2);
        }

        return total / points;
    }

    /// <summary>The unit vector to the left of the threat's centre direction, seen facing it.</summary>
    internal static Vec2 Left(ObservationSector threat)
    {
        var forward = threat.Centre.Normalized();
        return new Vec2(-forward.Y, forward.X);
    }
}
