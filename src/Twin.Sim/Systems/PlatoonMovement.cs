using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Platoons;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Sim.Systems;

/// <summary>
/// A platoon on the move (backlog 0025). A <see cref="MoveTo"/> to the platoon leader is a move of the whole platoon: the
/// leader commands it (<see cref="CommandIssued"/>), and each squad leader and leader-group member acts on it after its
/// reaction time (<see cref="CommandReceived"/>), taking a move through the order queue. The platoon arrives when its 1st
/// squad does: the leader's own move is shortened so that the 1st squad's foremost member ends at the destination.
/// <para>
/// Every follower (a squad leader, or a leader-group member) has a place relative to the platoon leader, laid out by the
/// formation (<see cref="Layout"/>). Behind its place it walks straight to it; level with or ahead of it but off its line
/// it steps sideways onto the line; at its place it heads for the point <see cref="PlatoonDoctrine.LookAheadMeters"/>
/// ahead on its line, no faster than its place moves, and waits while it is ahead of it. The squads follow their leaders
/// as before (backlog 0004). The platoon leader walks at <see cref="PlatoonDoctrine.LeaderSpeedFactor"/> of its speed
/// and paces the platoon as a squad leader paces its squad (S2e): it slows evenly as the largest lag of a follower behind
/// or beside its place grows from <see cref="SquadDoctrine.RegroupMeters"/> to <see cref="SquadDoctrine.StragglerMeters"/>,
/// and waits beyond that.
/// </para>
/// <para>
/// A squad's successor takes its place in the move once it carries the squad's order on; a squad busy with something
/// else (a drill) keeps its place and the platoon waits for it. An order straight to a follower takes it out of the move.
/// Another order to the platoon leader, or the leader out of action, ends the move: every follower halts.
/// </para>
/// Runs at the end of <see cref="SquadCohesionSystem"/>, after the squads' own pacing and before anyone moves, so the
/// system order (ADR 0013) is unchanged.
/// </summary>
internal static class PlatoonMovement
{
    /// <summary>
    /// A follower farther than this behind its place walks straight to it; one level with or ahead of its place but
    /// farther than this off its line steps sideways onto the line. Closer, it is paced to its place. More than a step,
    /// so a follower never arrives at the point it heads for while the platoon moves.
    /// </summary>
    private const double ApproachMeters = 2;

    /// <summary>
    /// The leader group's places lie within this share of <see cref="PlatoonDoctrine.LeaderGroupMeters"/> of the platoon
    /// leader; the rest is room for lag.
    /// </summary>
    private const double GroupShare = 0.65;

    /// <summary>The platoon leader takes a move: the platoon's move starts, replacing any other.</summary>
    internal static void Start(Simulation simulation, Platoon platoon, Unit leader, MoveTo order)
    {
        End(simulation, platoon);
        var now = simulation.TimeSeconds;
        var toDestination = order.Destination - leader.Position.Xy;
        var direction = toDestination.Length > Tolerance.Epsilon ? toDestination.Normalized() : platoon.Direction;
        var layout = Layout(simulation, platoon);
        var own = new MoveTo(order.Destination - (direction * layout.Front));
        leader.CurrentOrder = own;
        platoon.LeaderOrder = own;
        platoon.Direction = direction;

        var commandId = simulation.NextCommandId();
        simulation.Log(new CommandIssued(now, leader.Id, null, commandId, order.ToString(), platoon.Id));
        var reaction = simulation.Config.SquadDoctrine;
        foreach (var place in layout.Places)
        {
            var experience = place.SquadId is { } squadId
                ? ExperienceOf(simulation, simulation.GetSquad(squadId).LeaderId)
                : ExperienceOf(simulation, place.UnitId);
            platoon.Followers.Add(place.Key, new Platoon.Follower(place.SquadId, place.UnitId, place.Offset, place.Formation,
                commandId, now + reaction.ReactionSeconds(experience)));
        }
    }

    /// <summary>
    /// The platoon's move ends: the platoon leader took another order, or is out of action. Every follower still on the
    /// move it was given halts where it is; one whose move is still queued never takes it.
    /// </summary>
    internal static void End(Simulation simulation, Platoon platoon)
    {
        if (platoon.LeaderOrder is null)
        {
            return;
        }

        platoon.LeaderOrder = null;
        var leader = simulation.GetUnit(platoon.LeaderId);
        leader.HeldBySquad = false;
        leader.SquadSpeedFactor = 1;
        foreach (var follower in platoon.Followers.Values)
        {
            if (follower.UnitId is not { } unitId)
            {
                continue;
            }

            var unit = simulation.GetUnit(unitId);
            if (follower.SquadId is null)
            {
                unit.HeldBySquad = false;
                unit.SquadSpeedFactor = 1;
            }

            if (follower.Done || follower.Order is not { } move)
            {
                continue;
            }

            if (!follower.Started)
            {
                platoon.Withdrawn.Add(move);
            }
            else if (ReferenceEquals(unit.CurrentOrder, move))
            {
                CombatQueries.EndOrder(unit); // halts where it is
            }
        }

        platoon.Followers.Clear();
    }

    /// <summary>
    /// An order is about to apply to <paramref name="unitId"/> (<see cref="OrderSystem"/>). Returns false for a platoon
    /// move withdrawn before it took effect, which the caller drops. Any other order to a follower, except a posture,
    /// formation or fire command or taking up a halted move, takes it out of the platoon's move.
    /// </summary>
    internal static bool Applies(Simulation simulation, string unitId, Order order)
    {
        foreach (var platoon in simulation.Platoons)
        {
            if (order is MoveTo move && platoon.Withdrawn.RemoveAll(m => ReferenceEquals(m, move)) > 0)
            {
                return false;
            }

            if (order is SetPosture or SetSquadPosture or SetSquadFormation or DirectSquadFire or SquadCeaseFire or CeaseFire
                or ResumeMovement)
            {
                continue;
            }

            foreach (var follower in platoon.Followers.Values)
            {
                if (!follower.Done && !ReferenceEquals(order, follower.Order) &&
                    string.Equals(UnitOf(simulation, follower)?.Id, unitId, StringComparison.Ordinal))
                {
                    follower.Done = true; // ordered straight: out of the platoon's move
                    follower.Order = null;
                }
            }
        }

        return true;
    }

    /// <summary>Delivers the platoon leader's command, steers and paces every platoon on the move.</summary>
    internal static void Update(Simulation simulation, double dtSeconds)
    {
        foreach (var platoon in simulation.Platoons)
        {
            if (platoon.LeaderOrder is { } order)
            {
                Update(simulation, platoon, order, dtSeconds);
            }
        }
    }

    private static void Update(Simulation simulation, Platoon platoon, MoveTo order, double dtSeconds)
    {
        var leader = simulation.GetUnit(platoon.LeaderId);
        if (leader.Health == Health.OutOfAction)
        {
            End(simulation, platoon); // no one leads the move: the platoon halts (a successor is a later slice)
            return;
        }

        var leaderMoving = ReferenceEquals(leader.CurrentOrder, order);
        var direction = platoon.Direction;
        var left = new Vec2(-direction.Y, direction.X);
        var origin = leader.Position.Xy;
        Vec2 Place(Vec2 from, Vec2 offset) => from + (direction * offset.X) + (left * offset.Y);

        foreach (var follower in platoon.Followers.Values)
        {
            if (follower.SquadId is null && follower.UnitId is { } groupId)
            {
                var member = simulation.GetUnit(groupId);
                member.HeldBySquad = false; // set again below while it follows
                member.SquadSpeedFactor = 1;
            }
        }

        // Who lags most behind or beside its place, also before the command has reached it.
        var largest = 0.0;
        foreach (var follower in platoon.Followers.Values)
        {
            if (follower.Done || UnitOf(simulation, follower) is not { Health: not Health.OutOfAction } unit)
            {
                continue;
            }

            var gap = Place(origin, follower.Offset) - unit.Position.Xy;
            var behind = Math.Max(0, gap.Dot(direction));
            largest = Math.Max(largest, Math.Sqrt((behind * behind) + Math.Pow(gap.Dot(left), 2)));
        }

        var squadDoctrine = simulation.Config.SquadDoctrine;
        var leaderStep = 0.0;
        if (leaderMoving)
        {
            var pace = largest <= squadDoctrine.RegroupMeters ? 1
                : largest >= squadDoctrine.StragglerMeters ? 0
                : 1 - ((largest - squadDoctrine.RegroupMeters) / (squadDoctrine.StragglerMeters - squadDoctrine.RegroupMeters));
            leader.HeldBySquad = pace <= 0;
            leader.SquadSpeedFactor = simulation.Config.PlatoonDoctrine.LeaderSpeedFactor * Math.Max(pace, 0);
            leaderStep = leader.HeldBySquad || leader.IsImmobilized ? 0 : leader.MaxSpeedMps * leader.SpeedFactor * dtSeconds;
        }
        else
        {
            leader.HeldBySquad = false;
            leader.SquadSpeedFactor = 1;
        }

        foreach (var follower in platoon.Followers.Values)
        {
            if (follower.Done)
            {
                continue;
            }

            if (!follower.Received)
            {
                if (simulation.TimeSeconds >= follower.Due - CombatQueries.TimeEpsilon)
                {
                    Deliver(simulation, follower, Target(follower, null).Point);
                }

                continue;
            }

            if (UnitOf(simulation, follower) is not { Health: not Health.OutOfAction } unit)
            {
                // Its squad's leader is down: it waits for the successor, unless no one is left to lead the squad.
                follower.Done = follower.SquadId is not { } downId || simulation.GetSquad(downId).LeaderId is null;
                continue;
            }

            if (!string.Equals(unit.Id, follower.UnitId, StringComparison.Ordinal))
            {
                follower.UnitId = unit.Id; // a successor took the squad over
                follower.Order = null;
                follower.Started = true;
            }

            if (!ReferenceEquals(unit.CurrentOrder, follower.Order))
            {
                if (!follower.Started)
                {
                    continue; // its move takes effect on the next tick
                }

                if (follower.SquadId is { } squadId && simulation.GetSquad(squadId) is var squad &&
                    unit.CurrentOrder is MoveTo carried && ReferenceEquals(carried, squad.MovementOrder))
                {
                    follower.Order = carried; // a successor carries the squad's order on, or the squad takes it up again
                }
                else if (unit.CurrentOrder is not null ||
                    (follower.SquadId is { } askingId && simulation.GetSquad(askingId).OrderRequestedAt is not null))
                {
                    continue; // busy with something else, or asking for the order: the platoon waits for it
                }
                else if (!leaderMoving)
                {
                    follower.Done = true; // arrived
                    follower.Order = null;
                    continue;
                }
            }

            follower.Started = true;
            var (target, paced) = Target(follower, unit);
            if ((follower.Order is null || target.DistanceTo(follower.Order.Destination) > Tolerance.Epsilon) &&
                simulation.Terrain.Contains(target))
            {
                var move = new MoveTo(target);
                unit.CurrentOrder = move;
                follower.Order = move;
            }

            if (leaderMoving && paced)
            {
                // Level with its place: no faster than the place moves; ahead of it, it waits for it.
                var allowed = (Place(origin, follower.Offset) - unit.Position.Xy).Dot(direction) + leaderStep;
                var factor = unit.MaxSpeedMps * dtSeconds > 0 ? Math.Max(0, allowed) / (unit.MaxSpeedMps * dtSeconds) : 0;
                unit.SquadSpeedFactor = Math.Min(unit.SquadSpeedFactor, factor);
                unit.HeldBySquad |= allowed <= Tolerance.Epsilon;
            }
        }

        if (!leaderMoving && platoon.Followers.Values.All(f => f.Done))
        {
            End(simulation, platoon);
        }

        (Vec2 Point, bool Paced) Target(Platoon.Follower follower, Unit? unit)
        {
            var place = Place(origin, follower.Offset);
            var final = Place(order.Destination, follower.Offset);
            if (!leaderMoving)
            {
                return (final, false);
            }

            if (unit is not null)
            {
                var gap = place - unit.Position.Xy;
                var side = gap.Dot(left);
                if (gap.Dot(direction) > ApproachMeters)
                {
                    return (place, false); // behind its place: straight to it
                }

                if (Math.Abs(side) > ApproachMeters)
                {
                    return (unit.Position.Xy + (left * side), false); // level with or ahead of its place: onto its line first
                }
            }

            var toFinal = Math.Max(0, (final - place).Dot(direction));
            return (place + (direction * Math.Min(simulation.Config.PlatoonDoctrine.LookAheadMeters, toFinal)), true);
        }
    }

    /// <summary>
    /// The command reaches a follower in action: it logs <see cref="CommandReceived"/>; a squad leader commands its
    /// squad's formation for the platoon's. Then the follower takes the move through the order queue, as from its platoon
    /// leader. A squad whose leader is down waits for its successor.
    /// </summary>
    private static void Deliver(Simulation simulation, Platoon.Follower follower, Vec2 target)
    {
        Squad? squad = null;
        Unit unit;
        if (follower.SquadId is { } squadId)
        {
            squad = simulation.GetSquad(squadId);
            if (squad.LeaderId is not { } leaderId)
            {
                follower.Done = true; // no one is left to lead the squad
                return;
            }

            unit = simulation.GetUnit(leaderId);
            if (unit.Health == Health.OutOfAction)
            {
                return; // the command waits for the successor
            }
        }
        else
        {
            unit = simulation.GetUnit(follower.UnitId!);
            if (unit.Health == Health.OutOfAction)
            {
                follower.Done = true;
                return;
            }
        }

        follower.Received = true;
        follower.UnitId = unit.Id;
        simulation.Log(new CommandReceived(simulation.TimeSeconds, unit.Id, follower.CommandId));
        if (squad is not null && squad.Formation != follower.Formation)
        {
            SquadSystem.Command(simulation, squad, unit, new SetSquadFormation(follower.Formation));
        }

        if (!simulation.Terrain.Contains(target))
        {
            follower.Done = true;
            return;
        }

        var move = new MoveTo(target);
        follower.Order = move;
        simulation.Issue(unit.Id, move);
    }

    /// <summary>The unit following: a squad's current leader, or the leader-group member.</summary>
    private static Unit? UnitOf(Simulation simulation, Platoon.Follower follower)
    {
        if (follower.SquadId is { } squadId)
        {
            return simulation.GetSquad(squadId).LeaderId is { } leaderId ? simulation.GetUnit(leaderId) : null;
        }

        return follower.UnitId is { } unitId ? simulation.GetUnit(unitId) : null;
    }

    private static Experience ExperienceOf(Simulation simulation, string? unitId) =>
        unitId is not null && simulation.GetUnit(unitId).Combatant is { } combatant ? combatant.Experience : Experience.Regular;

    /// <summary>A follower's place in the formation: a squad (by id) or a leader-group member (by unit id).</summary>
    internal sealed record PlacedFollower(string Key, string? SquadId, string? UnitId, Vec2 Offset, SquadFormation Formation);

    /// <summary>
    /// Where every follower walks relative to the platoon leader (along, across; across positive to the left), and
    /// <c>Front</c>: how far ahead of the platoon leader the 1st squad's foremost member walks (0 with no squads).
    /// <list type="bullet">
    /// <item><b>File:</b> the 1st squad, its last member <see cref="PlatoonDoctrine.SquadGapMeters"/> ahead of the platoon
    /// leader; the leader group behind the platoon leader, 2 m apart; each further squad that gap behind the element
    /// before it; the deputies <see cref="PlatoonDoctrine.DeputyGapMeters"/> behind the last squad. Every squad in file.</item>
    /// <item><b>Wedge:</b> the 1st squad in a squad wedge, its leader <see cref="PlatoonDoctrine.WedgeLeadMeters"/> ahead;
    /// the others in file, their leaders level with the platoon leader, alternately left and right, each further pair
    /// another <see cref="PlatoonDoctrine.SideSquadMeters"/> out.</item>
    /// <item><b>Line (joukkueavorivi):</b> every squad in open line, <see cref="PlatoonDoctrine.LineLeadMeters"/> ahead of
    /// the platoon leader, side by side left to right in squad order with <see cref="PlatoonDoctrine.LineGapMeters"/>
    /// between neighbouring squads' end men; the whole line centred on the platoon leader's route.</item>
    /// </list>
    /// In wedge and line the leader group, deputies included, stands round the platoon leader: two by two, 3 m behind
    /// each other, 2 m to either side. Either way the leader group is drawn closer if a place would lie farther than
    /// <see cref="GroupShare"/> of <see cref="PlatoonDoctrine.LeaderGroupMeters"/> from the platoon leader.
    /// </summary>
    internal static (double Front, IReadOnlyList<PlacedFollower> Places) Layout(Simulation simulation, Platoon platoon)
    {
        var doctrine = simulation.Config.PlatoonDoctrine;
        var squadDoctrine = simulation.Config.SquadDoctrine;
        var squads = platoon.Squads.Select(simulation.GetSquad).ToList();
        var places = new List<PlacedFollower>();
        var group = platoon.LeaderGroup.Where(m => m.Role != PlatoonRole.PlatoonLeader).ToList();

        SquadFormation FormationOf(int index) =>
            platoon.Formation switch
            {
                PlatoonFormation.Wedge => index == 0 ? SquadFormation.Wedge : SquadFormation.File,
                PlatoonFormation.Line => SquadFormation.OpenLine,
                PlatoonFormation.File => SquadFormation.File,
                _ => throw new InvalidOperationException($"Unknown platoon formation {platoon.Formation}."),
            };

        IReadOnlyList<FormationSlot> SlotsOf(int index)
        {
            var formation = FormationOf(index);
            return FormationSlots.For(formation, squads[index].Definition, squadDoctrine.IntervalFor(formation));
        }

        (double Front, double Rear) Extent(int index)
        {
            var slots = SlotsOf(index);
            return (slots.Max(s => s.Along), slots.Min(s => s.Along));
        }

        void AddSquad(int index, Vec2 offset) =>
            places.Add(new PlacedFollower("squad:" + squads[index].Id, squads[index].Id, null, offset, FormationOf(index)));

        void AddMember(PlatoonMember member, Vec2 offset) =>
            places.Add(new PlacedFollower("unit:" + member.UnitId, null, member.UnitId, offset, SquadFormation.File));

        var front = 0.0;
        if (platoon.Formation == PlatoonFormation.File)
        {
            var close = group.Where(m => m.Role != PlatoonRole.Deputy).ToList();
            var step = close.Count == 0 ? 2 : Math.Min(2, GroupShare * doctrine.LeaderGroupMeters / close.Count);
            for (var k = 0; k < close.Count; k++)
            {
                AddMember(close[k], new Vec2(-step * (k + 1), 0));
            }

            var cursor = -step * close.Count; // the leader group's rear
            if (squads.Count > 0)
            {
                var (front1, rear1) = Extent(0);
                var lead = doctrine.SquadGapMeters - rear1;
                AddSquad(0, new Vec2(lead, 0));
                front = lead + front1;
            }

            for (var i = 1; i < squads.Count; i++)
            {
                var (frontI, rearI) = Extent(i);
                var at = cursor - doctrine.SquadGapMeters - frontI;
                AddSquad(i, new Vec2(at, 0));
                cursor = at + rearI;
            }

            var deputies = group.Where(m => m.Role == PlatoonRole.Deputy).ToList();
            for (var k = 0; k < deputies.Count; k++)
            {
                AddMember(deputies[k], new Vec2(cursor - doctrine.DeputyGapMeters - (2 * k), 0));
            }

            return (front, places);
        }

        var cluster = group.Select((_, k) => new Vec2(-3 * ((k / 2) + 1), k % 2 == 0 ? 2 : -2)).ToList();
        var farthest = cluster.Count == 0 ? 0 : cluster.Max(o => o.Length);
        var scale = farthest > GroupShare * doctrine.LeaderGroupMeters ? GroupShare * doctrine.LeaderGroupMeters / farthest : 1;
        for (var k = 0; k < group.Count; k++)
        {
            AddMember(group[k], cluster[k] * scale);
        }

        if (platoon.Formation == PlatoonFormation.Wedge)
        {
            for (var i = 0; i < squads.Count; i++)
            {
                var rank = ((i - 1) / 2) + 1;
                AddSquad(i, i == 0 ? new Vec2(doctrine.WedgeLeadMeters, 0)
                    : new Vec2(0, (i % 2 == 1 ? 1 : -1) * doctrine.SideSquadMeters * rank));
            }
        }
        else
        {
            // Left to right in squad order: each squad leader's place across, then the whole line centred on the route.
            var leaders = new List<double>();
            var edge = 0.0;
            for (var i = 0; i < squads.Count; i++)
            {
                var slots = SlotsOf(i);
                var (left, right) = (Math.Max(0, slots.Max(s => s.Across)), Math.Min(0, slots.Min(s => s.Across)));
                var leader = (i == 0 ? edge : edge - doctrine.LineGapMeters) - left;
                leaders.Add(leader);
                edge = leader + right;
            }

            var shift = -edge / 2;
            for (var i = 0; i < squads.Count; i++)
            {
                AddSquad(i, new Vec2(doctrine.LineLeadMeters, leaders[i] + shift));
            }
        }

        if (squads.Count > 0)
        {
            front = places.Single(p => p.SquadId == squads[0].Id).Offset.X + Extent(0).Front;
        }

        return (front, places);
    }
}
