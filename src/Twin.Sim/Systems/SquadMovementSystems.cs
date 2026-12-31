using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Sim.Systems;

/// <summary>
/// Squad cohesion (backlog 0004, S2a, paced as in S2e). Once a squad leader has a movement order (<see cref="MoveTo"/> or
/// <see cref="MoveThroughCorridor"/>) its squad follows it. The leader moves off, on the order and after any halt, once
/// <see cref="SquadDoctrine.MoveOffShare"/> of the squad is in place (lagging at most
/// <see cref="SquadDoctrine.RegroupMeters"/>). It walks at <see cref="SquadDoctrine.LeaderSpeedFactor"/> of its speed,
/// slowing evenly as the largest lag grows from <see cref="SquadDoctrine.RegroupMeters"/> to
/// <see cref="SquadDoctrine.StragglerMeters"/>, and is held, keeping its order, beyond that or while any following member is
/// pinned or out of action (nobody is left behind). A leader moved by another rule without its own movement order keeps
/// S2a's halt-and-regroup instead. Runs after the members have moved (<see cref="SquadFollowSystem"/>) and before the
/// leader moves, so it judges where the members are now.
/// </summary>
internal sealed class SquadCohesionSystem : ISimSystem
{
    /// <inheritdoc />
    public void Update(Simulation simulation, double dtSeconds)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        var doctrine = simulation.Config.SquadDoctrine;
        foreach (var squad in simulation.Squads)
        {
            ResetSquadFactors(simulation, squad);
            if (squad.LeaderId is not { } leaderId)
            {
                continue;
            }

            var leader = simulation.GetUnit(leaderId);
            AdoptLeaderOrder(squad, leader);
            if (squad.MovementOrder is not null && squad.OrderRequestedAt is null && leader.Health != Combat.Health.OutOfAction &&
                leader.Drill is null && leader.CurrentOrder is not (MoveTo or MoveThroughCorridor))
            {
                squad.ClearMovementOrder(); // done, or stopped: a successor has nothing to carry on
            }

            var noOwnMoveOrder = leader.CurrentOrder is not (MoveTo or MoveThroughCorridor);
            if (!squad.MovementStarted)
            {
                continue;
            }

            if (squad.TrailLeaderId != leaderId)
            {
                squad.LeaderTrail.Clear();
                squad.LeaderTrail.Add(leader.Position.Xy);
                squad.TrailLeaderId = leaderId;
            }

            AnswerMemberRequest(simulation, squad, leaderId);
            var (held, pace) = Cohesion(simulation, squad, leaderId, doctrine, noOwnMoveOrder);
            if (leader.Drill is null)
            {
                leader.SquadSpeedFactor = doctrine.LeaderSpeedFactor * pace; // not in 0003's drill, where it rushes like anyone
            }

            squad.LeaderHeld = squad.PendingRequest is not null || held;
            squad.MovingOff = noOwnMoveOrder || (squad.MovingOff && squad.LeaderHeld); // its next move is a moving off (S2e)
            squad.RegroupHeld = noOwnMoveOrder && squad.LeaderHeld;
            leader.HeldBySquad = squad.LeaderHeld;
        }
    }

    /// <summary>Clears last tick's squad hold and speed factor on every member; this tick's rules set them again.</summary>
    private static void ResetSquadFactors(Simulation simulation, Squad squad)
    {
        foreach (var member in squad.Members)
        {
            var unit = simulation.GetUnit(member.UnitId);
            unit.HeldBySquad = false;
            unit.SquadSpeedFactor = 1;
        }
    }

    /// <summary>The squad takes its corridor from the leader's movement order, and starts moving once the leader has one.</summary>
    private static void AdoptLeaderOrder(Squad squad, Unit leader)
    {
        switch (leader.CurrentOrder)
        {
            case MoveThroughCorridor order:
                squad.Corridor = order.Corridor;
                squad.MovementStarted = true;
                break;
            case MoveTo:
                squad.Corridor = null;
                squad.MovementStarted = true;
                break;
            default:
                break;
        }
    }

    /// <summary>
    /// A member's request to cross a boundary (S2b): after the relay time the leader asks the platoon leader (the scripted
    /// leader), unless a squad permit already covers it; a grant becomes a squad permit, a denial or timeout leaves the
    /// member on its side.
    /// </summary>
    private static void AnswerMemberRequest(Simulation simulation, Squad squad, string leaderId)
    {
        if (squad.PendingRequest is not { } request)
        {
            return;
        }

        var now = simulation.TimeSeconds;
        if (!squad.IsFollowing(request.UnitId) || simulation.GetUnit(request.UnitId).Health == Combat.Health.OutOfAction)
        {
            squad.PendingRequest = null;
            return;
        }

        if (request.LeaderAskedAt is not { } askedAt)
        {
            if (now >= request.AskedAt + simulation.Config.SquadDoctrine.RelaySeconds - CombatQueries.TimeEpsilon)
            {
                if (squad.Permits.Any(p => p.Covers(request.BoundaryId, request.At)))
                {
                    squad.PendingRequest = null;
                }
                else
                {
                    simulation.Log(new PermissionRequested(now, leaderId, request.BoundaryId, request.At));
                    squad.PendingRequest = request with { LeaderAskedAt = now, HalfWidth = SquadSlots.HalfWidth(simulation, squad) };
                }
            }

            return;
        }

        var platoonLeader = simulation.PlatoonLeader?.Reply(new Command.LeaderRequest(Command.LeaderRequestKind.CrossBoundary, leaderId));
        var timeout = simulation.Config.Permission.TimeoutSeconds;
        var waited = now - askedAt;
        if (platoonLeader is { Answer: not Command.LeaderAnswer.NoAnswer } && platoonLeader.DelaySeconds <= timeout &&
            waited >= platoonLeader.DelaySeconds - CombatQueries.TimeEpsilon)
        {
            simulation.Log(new PermissionAnswered(now, leaderId, request.BoundaryId, platoonLeader.Answer));
            if (platoonLeader.Answer == Command.LeaderAnswer.Grant)
            {
                squad.AddPermit(new CrossingPermit(request.BoundaryId, request.At, platoonLeader.PermitRadiusMeters + request.HalfWidth));
            }
            else
            {
                squad.Refuse(request.BoundaryId);
            }

            squad.PendingRequest = null;
        }
        else if (waited >= timeout - CombatQueries.TimeEpsilon)
        {
            simulation.Log(new PermissionTimedOut(now, leaderId, request.BoundaryId));
            squad.Refuse(request.BoundaryId);
            squad.PendingRequest = null;
        }
    }

    /// <summary>
    /// Whether the leader is held for its squad, and the fraction of its squad speed it walks at (S2e). It is held while
    /// any following member is a casualty, or once a member lags more than <see cref="SquadDoctrine.StragglerMeters"/>;
    /// when moving off it is also held until <see cref="SquadDoctrine.MoveOffShare"/> of the members are in place. Moving,
    /// it slows evenly as the largest lag grows from <see cref="SquadDoctrine.RegroupMeters"/> to the straggler distance.
    /// All this is for the leader's own movement order. A leader with <paramref name="noOwnMoveOrder"/>, moved by another
    /// rule (a firing position, a bound of an advance, its own defence order), keeps S2a's rule at its speed factor without
    /// S2e's slowing (<see cref="Squad.RegroupHeld"/>): held while a member is a casualty,
    /// or once a member is farther than the straggler distance from its slot until every member is within
    /// <see cref="SquadDoctrine.RegroupMeters"/> of it.
    /// </summary>
    private static (bool Held, double Pace) Cohesion(
        Simulation simulation, Squad squad, string leaderId, SquadDoctrine doctrine, bool noOwnMoveOrder)
    {
        // The follow system's layout of this step, unless taking the leader's order or answering a member's request has
        // changed the corridor or the permits since: the layout depends on both. Between the two only a permit can be added,
        // none removed, so a permit count that still matches means the same permits.
        var followed = squad.FollowLayout is { } made && ReferenceEquals(made.Corridor, squad.Corridor) && made.Permits == squad.Permits.Count
            ? made.Layout
            : SquadSlots.Layout(simulation, squad);
        if (followed is not { } layout)
        {
            return (false, 1); // nothing to follow: the leader is not waiting for anyone
        }

        var counted = 0;
        var inPlace = 0;
        var largest = 0.0;
        var deployingAtEdge = SquadSlots.GoingToDeployAtEdge(simulation, squad);
        foreach (var member in squad.Members)
        {
            if (member.UnitId == leaderId || !squad.IsFollowing(member.UnitId))
            {
                continue;
            }

            var unit = simulation.GetUnit(member.UnitId);
            if (SquadSlots.IsCasualty(unit))
            {
                return (true, noOwnMoveOrder ? 1 : 0); // nobody is left behind
            }

            var slot = layout.Slots[member.UnitId];
            if (deployingAtEdge && SquadFollowSystem.CrossingAhead(simulation, squad, unit.Position.Xy, slot)
                is { Crossing.BoundaryId: HardBoundary.ForestEdgeId })
            {
                continue; // it waits at the edge for the leader to come up and deploy the squad (S2c)
            }

            // In the open line at the edge every member walks to its spot; on the way one ahead of its slot waits for it.
            var lag = layout.Line is null && !noOwnMoveOrder
                ? SquadSlots.Lag(unit.Position.Xy, slot, layout.Forward[member.UnitId])
                : unit.Position.Xy.DistanceTo(slot);
            counted++;
            inPlace += lag <= doctrine.RegroupMeters ? 1 : 0;
            largest = Math.Max(largest, lag);
        }

        if (noOwnMoveOrder)
        {
            // Moved by another rule (a firing position, a bound), the leader keeps S2a's halt-and-regroup without slowing:
            // held once a member is farther than the straggler distance, until every member is in place.
            return (squad.RegroupHeld ? inPlace < counted : largest > doctrine.StragglerMeters, 1);
        }

        var pace = Pace(largest, doctrine);
        var movingOff = squad.MovingOff || squad.LeaderHeld; // on its order, and after any halt
        var held = pace <= 0 || (movingOff && inPlace < (doctrine.MoveOffShare * counted) - 1e-9);
        return (held, pace);
    }

    /// <summary>
    /// The leader's pace for the largest lag: 1 up to <see cref="SquadDoctrine.RegroupMeters"/>, falling evenly to 0 at
    /// <see cref="SquadDoctrine.StragglerMeters"/>. With no span between the two it is 1 until the straggler distance.
    /// </summary>
    private static double Pace(double largestLag, SquadDoctrine doctrine)
    {
        var span = doctrine.StragglerMeters - doctrine.RegroupMeters;
        return span <= 0
            ? largestLag < doctrine.StragglerMeters ? 1 : 0
            : Math.Clamp((doctrine.StragglerMeters - largestLag) / span, 0, 1);
    }
}

/// <summary>
/// Squad members follow their leader (backlog 0004, S2a): each following member moves toward its slot at its own terrain
/// speed, in a straight line when it can, otherwise by a path search in a window of
/// <see cref="SquadDoctrine.LocalSearchMeters"/> around itself. It never leaves the corridor's outer limit or crosses a
/// cliff. Members that cannot move (pinned, suppressed, changing posture, out of action) or are in the drill under fire
/// stay, and so do members that know of an enemy and the whole squad while it is halted on one (S5a1). Runs before the
/// leader moves: members head for their slots around where the leader is at the start of the step,
/// and the leader's trail is recorded. The trail starts again at the leader when its movement order turns it about
/// (<see cref="SquadSlots.TurnsAbout"/>).
/// </summary>
internal sealed class SquadFollowSystem : ISimSystem
{
    /// <summary>Extra length of the leader's trail kept beyond the deepest possible slot (a file), in metres.</summary>
    private const double TrailMarginMeters = 50;

    /// <summary>The leader's trail gets a new point once the leader is this far from the last one.</summary>
    private const double TrailStepMeters = 0.5;

    /// <summary>Spacing of the samples that check a straight move.</summary>
    private const double SampleMeters = 0.5;

    /// <inheritdoc />
    public void Update(Simulation simulation, double dtSeconds)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        foreach (var squad in simulation.Squads)
        {
            squad.FollowLayout = null;
            if (!squad.MovementStarted || squad.LeaderId is not { } leaderId)
            {
                continue;
            }

            var leader = simulation.GetUnit(leaderId);
            if (leader.Drill is null && squad.TrailLeaderId == leaderId)
            {
                if (SquadSlots.TurnsAbout(squad, leader))
                {
                    squad.LeaderTrail.Clear(); // an about turn: the squad re-forms behind the leader in the new direction
                }

                var keep = (squad.Members.Count * simulation.Config.SquadDoctrine.IntervalMeters) + TrailMarginMeters;
                RecordTrail(squad, leader.Position.Xy, keep);
            }

            if (squad.IsHalted || SquadSlots.Layout(simulation, squad) is not { } layout)
            {
                Hold(simulation, squad, leaderId);
                continue;
            }

            squad.FollowLayout = (squad.Corridor, squad.Permits.Count, layout);

            // While the leader is on its way, a member ahead of its slot waits for it (S2e). Once it has arrived, or while
            // the squad is halted for a casualty (the slot does not come), every member walks to its slot.
            var onTheWay = layout.Line is null && leader.CurrentOrder is MoveTo or MoveThroughCorridor &&
                !squad.Members.Any(m => m.UnitId != leaderId && squad.IsFollowing(m.UnitId) &&
                    SquadSlots.IsCasualty(simulation.GetUnit(m.UnitId)));
            foreach (var (unitId, slot) in layout.Slots)
            {
                if (unitId != leaderId)
                {
                    var target = onTheWay ? SquadSlots.WaitingPoint(simulation.GetUnit(unitId).Position.Xy, slot, layout.Forward[unitId]) : slot;
                    Follow(simulation, squad, simulation.GetUnit(unitId), target, onTheWay, dtSeconds);
                }
            }
        }
    }

    /// <summary>Members with nothing to follow stay where they are.</summary>
    private static void Hold(Simulation simulation, Squad squad, string leaderId)
    {
        foreach (var member in squad.Members)
        {
            var unit = simulation.GetUnit(member.UnitId);
            if (member.UnitId != leaderId && squad.IsFollowing(member.UnitId) && unit.CurrentOrder is null &&
                unit.Drill is null && !unit.IsImmobilized && !unit.HoldsFiringPosition)
            {
                unit.Velocity = Vec3.Zero;
                CombatQueries.SetActivity(unit, UnitActivity.Idle);
            }
        }
    }

    private static void RecordTrail(Squad squad, Vec2 leaderAt, double keepMeters)
    {
        var trail = squad.LeaderTrail;
        if (trail.Count > 0 && trail[^1].DistanceTo(leaderAt) < TrailStepMeters)
        {
            return;
        }

        trail.Add(leaderAt);
        var length = 0.0;
        for (var i = trail.Count - 1; i > 0; i--)
        {
            length += trail[i].DistanceTo(trail[i - 1]);
            if (length > keepMeters)
            {
                trail.RemoveRange(0, i - 1);
                break;
            }
        }
    }

    /// <summary>
    /// Moves a member one tick toward <paramref name="slot"/>. While the leader is <paramref name="onTheWay"/> the slot
    /// keeps moving, so a member close to it does not step against its last step; once the leader has arrived it walks
    /// the last bit into its slot whatever the direction.
    /// </summary>
    private static void Follow(Simulation simulation, Squad squad, Unit member, Vec2 slot, bool onTheWay, double dt)
    {
        if (member.IsImmobilized || member.Drill is not null || member.CurrentOrder is not null || member.HoldsFiringPosition ||
            member.Profile is not { } profile)
        {
            return;
        }

        var previous = member.Position;
        var position = previous.Xy;
        if (member.IsAlerted || position.DistanceTo(slot) <= Tolerance.Epsilon)
        {
            member.Velocity = Vec3.Zero;
            CombatQueries.SetActivity(member, UnitActivity.Idle);
            return;
        }

        // A member outside the corridor (back from a detached order, for example) heads into it unconstrained.
        var corridor = squad.Corridor is { } inside && Segments.DistanceToPolyline(position, inside.Centerline) <= inside.OuterLimit
            ? inside
            : null;
        var goRound = false;
        if (corridor is not null && CrossingAhead(simulation, squad, position, slot) is var (crossing, stopAt))
        {
            if (squad.WasRefused(crossing.BoundaryId))
            {
                goRound = true; // refused under this order: it finds a way round, which the path search keeps to
            }
            else if (position.DistanceTo(stopAt) > Tolerance.Epsilon)
            {
                slot = stopAt; // S2b: it walks up to the boundary first
            }
            else if (crossing.BoundaryId == HardBoundary.ForestEdgeId && SquadSlots.GoingToDeployAtEdge(simulation, squad))
            {
                member.Velocity = Vec3.Zero; // the leader deploys the squad at the edge and asks for it (S2c)
                CombatQueries.SetActivity(member, UnitActivity.Idle);
                return;
            }
            else
            {
                WaitForPermission(simulation, squad, member, crossing); // then waits there and asks the leader
                return;
            }
        }

        List<Vec2>? route = !goRound && StraightUsable(simulation, member, profile, corridor, position, slot)
            ? [position, slot]
            : LocalRoute(simulation, member, profile, corridor, position, slot);
        if (route is null)
        {
            member.Velocity = Vec3.Zero;
            CombatQueries.SetActivity(member, UnitActivity.Idle); // no way to its slot from here for now
            return;
        }

        if (onTheWay && position.DistanceTo(slot) <= TurnBackToleranceMeters && (route[1] - position).Dot(member.LastFollowStep) < 0)
        {
            member.Velocity = Vec3.Zero; // a small correction against its last step: it waits a moment instead (S2e)
            return;
        }

        Walk(simulation, member, profile, route, previous, dt);
    }

    /// <summary>Walks the member along its route for one tick, from where it was at the start of the tick.</summary>
    private static void Walk(Simulation simulation, Unit member, MovementProfile profile, List<Vec2> route, Vec3 previous, double dt)
    {
        var position = previous.Xy;
        var remaining = dt;
        var next = 1;
        while (remaining > 0 && next < route.Count)
        {
            var target = route[next];
            var speed = (simulation.Terrain is IWorldQuery world ? profile.SegmentSpeed(world, route[next - 1], target) : profile.OpenMps) *
                member.SpeedFactor;
            var needed = position.DistanceTo(target) / speed;
            if (needed <= remaining)
            {
                position = target;
                remaining -= needed;
                next++;
            }
            else
            {
                position += (target - position).Normalized() * (speed * remaining);
                remaining = 0;
            }
        }

        member.Position = position.WithZ(simulation.Terrain.HeightAt(position));
        member.Velocity = (member.Position - previous) * (1 / dt);
        if (position.DistanceTo(previous.Xy) > 1e-9)
        {
            member.LastFollowStep = (position - previous.Xy).Normalized();
        }

        CombatQueries.SetActivity(member, UnitActivity.Moving);
    }

    /// <summary>
    /// A member this close to where it heads does not step against its last step: the slot of a member on the inside of a
    /// turn shuffles to and fro, and the member waits for it instead of following each shuffle (S2e).
    /// </summary>
    private const double TurnBackToleranceMeters = 1;

    /// <summary>A member stops this short of a boundary it may not cross yet, in metres.</summary>
    private const double StopShortMeters = 0.25;

    /// <summary>
    /// The first boundary the squad has no permit for on the straight way from the member to its slot, with the point where
    /// the member stops short of it: just before a drawn line, or at the last point still inside the forest. Null if none.
    /// </summary>
    internal static (BoundaryCrossing Crossing, Vec2 StopAt)? CrossingAhead(Simulation simulation, Squad squad, Vec2 from, Vec2 to)
    {
        var samples = Math.Max(1, (int)Math.Ceiling(from.DistanceTo(to) / SampleMeters));
        var previous = from;
        for (var i = 1; i <= samples; i++)
        {
            var point = from + ((to - from) * ((double)i / samples));
            if (SquadSlots.FirstUnpermittedCrossing(simulation, squad, [previous, point]) is { } crossing)
            {
                if (crossing.BoundaryId == HardBoundary.ForestEdgeId)
                {
                    return (crossing, previous);
                }

                var before = Math.Max(0, from.DistanceTo(crossing.At) - StopShortMeters);
                return (crossing, from + ((to - from).Normalized() * before));
            }

            previous = point;
        }

        return null;
    }

    /// <summary>
    /// The member waits at a boundary for permission (S2b). It asks the leader unless a request is already on its way.
    /// </summary>
    private static void WaitForPermission(Simulation simulation, Squad squad, Unit member, BoundaryCrossing crossing)
    {
        member.Velocity = Vec3.Zero;
        CombatQueries.SetActivity(member, UnitActivity.WaitingForPermission);
        if (squad.PendingRequest is null)
        {
            squad.PendingRequest = new Squad.MemberRequest(member.Id, crossing.BoundaryId, crossing.At, simulation.TimeSeconds);
            simulation.Log(new PermissionRequested(simulation.TimeSeconds, member.Id, crossing.BoundaryId, crossing.At));
        }
    }

    /// <summary>True if the straight move stays on passable ground inside the corridor and crosses no cliff or unpermitted boundary.</summary>
    private static bool StraightUsable(Simulation simulation, Unit member, MovementProfile profile, Corridor? corridor, Vec2 from, Vec2 to)
    {
        var samples = (int)Math.Ceiling(from.DistanceTo(to) / SampleMeters);
        var points = new List<Vec2>(samples + 1) { from };
        for (var i = 1; i <= samples; i++)
        {
            var point = from + ((to - from) * ((double)i / samples));
            if (!SquadSlots.CanStand(simulation, member, corridor, point))
            {
                return false;
            }

            points.Add(point);
        }

        if (corridor is not null && !Segments.StaysWithin(from, to, corridor.Centerline, corridor.OuterLimit))
        {
            return false; // between two samples it would leave the corridor, round the inside of a bend
        }

        if (corridor is not null && simulation.SquadOf(member.Id) is { } squad &&
            SquadSlots.FirstUnpermittedCrossing(simulation, squad, points) is not null)
        {
            return false; // it would cross a boundary the squad has no permit for
        }

        return simulation.Terrain is not IWorldQuery world || !Pathfinder.CrossesCliff(world, profile, [from, to]);
    }

    /// <summary>
    /// A way to the slot found by a path search in the member's local window, or null. The search starts from the
    /// nearest cell center the member can walk to straight (its own cell's center may lie across a cliff or behind it),
    /// and the route then goes straight to the farthest waypoint it can, so replanning every step never steps back.
    /// </summary>
    private static List<Vec2>? LocalRoute(Simulation simulation, Unit member, MovementProfile profile, Corridor? corridor, Vec2 from, Vec2 to)
    {
        if (simulation.Terrain is not IWorldQuery world)
        {
            return null;
        }

        var half = simulation.Config.SquadDoctrine.LocalSearchMeters / 2;
        var window = (new Vec2(from.X - half, from.Y - half), new Vec2(from.X + half, from.Y + half));
        var goal = Math.Abs(to.X - from.X) <= half - world.CellSize && Math.Abs(to.Y - from.Y) <= half - world.CellSize
            ? to
            : NearestStandableInWindow(simulation, member, corridor, world, window, to);
        if (goal is not { } reachable)
        {
            return null;
        }

        var options = new PathOptions(corridor, simulation.SquadOf(member.Id)?.Permits ?? [], Window: window);
        foreach (var start in NearbyCellCenters(world, from))
        {
            if (!StraightUsable(simulation, member, profile, corridor, from, start))
            {
                continue;
            }

            var path = Pathfinder.FindPath(world, profile, start, reachable, options);
            if (!path.Found)
            {
                continue;
            }

            var waypoints = new List<Vec2> { start };
            foreach (var point in path.Waypoints.Append(reachable))
            {
                if (point.DistanceTo(waypoints[^1]) > Tolerance.Epsilon)
                {
                    waypoints.Add(point);
                }
            }

            if (waypoints.Count > 1 && !StraightUsable(simulation, member, profile, corridor, waypoints[^2], reachable))
            {
                waypoints.RemoveAt(waypoints.Count - 1); // the last leg is not walkable: stop at the last cell center
            }

            var first = 0;
            while (first + 1 < waypoints.Count && StraightUsable(simulation, member, profile, corridor, from, waypoints[first + 1]))
            {
                first++;
            }

            return [from, .. waypoints.Skip(first)];
        }

        return null;
    }

    /// <summary>
    /// When the slot is beyond the search window: the cell center inside the window nearest to it where the member can
    /// stand, or null.
    /// </summary>
    private static Vec2? NearestStandableInWindow(
        Simulation simulation, Unit member, Corridor? corridor, IWorldQuery world, (Vec2 Min, Vec2 Max) window, Vec2 slot)
    {
        var cell = world.CellSize;
        var c0 = Math.Ceiling(((window.Min.X - world.Bounds.MinX) / cell) - 0.5);
        var r0 = Math.Ceiling(((window.Min.Y - world.Bounds.MinY) / cell) - 0.5);
        Vec2? best = null;
        for (var row = r0; world.Bounds.MinY + ((row + 0.5) * cell) <= window.Max.Y; row++)
        {
            for (var column = c0; world.Bounds.MinX + ((column + 0.5) * cell) <= window.Max.X; column++)
            {
                var center = new Vec2(world.Bounds.MinX + ((column + 0.5) * cell), world.Bounds.MinY + ((row + 0.5) * cell));
                if ((best is null || center.DistanceTo(slot) < best.Value.DistanceTo(slot)) &&
                    SquadSlots.CanStand(simulation, member, corridor, center))
                {
                    best = center;
                }
            }
        }

        return best;
    }

    /// <summary>The centers of the cell containing <paramref name="point"/> and its eight neighbours, nearest first.</summary>
    private static IEnumerable<Vec2> NearbyCellCenters(IWorldQuery world, Vec2 point)
    {
        var cell = world.CellSize;
        var column = Math.Floor((point.X - world.Bounds.MinX) / cell);
        var row = Math.Floor((point.Y - world.Bounds.MinY) / cell);
        var centers = new List<Vec2>(9);
        for (var dr = -1; dr <= 1; dr++)
        {
            for (var dc = -1; dc <= 1; dc++)
            {
                centers.Add(new Vec2(
                    world.Bounds.MinX + ((column + dc + 0.5) * cell), world.Bounds.MinY + ((row + dr + 0.5) * cell)));
            }
        }

        return centers.OrderBy(c => c.DistanceTo(point)).ThenBy(c => c.Y).ThenBy(c => c.X);
    }
}
