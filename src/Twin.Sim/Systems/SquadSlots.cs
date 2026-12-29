using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Sim.Systems;

/// <summary>
/// Where each member of a moving squad should be now (backlog 0004, S2a). A slot is <c>(along, across)</c> relative to
/// the leader (<see cref="FormationSlots"/>), laid out along the leader's path: the path it has walked behind it, its
/// planned route ahead, both extended straight beyond their ends. After an about turn the walked path starts again at the
/// leader, so the formation re-forms in the new direction (<see cref="TurnsAbout"/>). A formation wider than the corridor's inner zone is
/// compressed evenly to fit, or becomes a file when the lateral gap between neighbours would fall below the minimum. A slot
/// in impassable terrain or outside the corridor's outer limit moves toward the leader's path to the nearest usable point.
/// The open line's slots are all level with the leader, so there several would stop at one point: its slots beyond the
/// outer limit are folded back along the path instead (<see cref="FoldedBack"/>), and those tucked in at a forest edge or
/// a hard boundary fall in behind the end of the line (<see cref="FallInBehind"/>).
/// </summary>
internal static class SquadSlots
{
    /// <summary>Step when searching along the line from an unusable slot toward the path, in metres.</summary>
    private const double SearchStepMeters = 0.25;

    /// <summary>Lateral distances closer than this, in metres, are equal up to rounding.</summary>
    private const double EqualDistanceMeters = 1e-6;

    /// <summary>
    /// Every following member's slot and the leader's own position, or null while the members have nothing to follow:
    /// before the squad's first movement order, while it has no leader, while the leader is in the drill under fire, and
    /// while the leader's path gives no direction (a new leader that has not moved yet, for example).
    /// </summary>
    public static SortedDictionary<string, Vec2>? Compute(Simulation simulation, Squad squad) => Layout(simulation, squad)?.Slots;

    /// <summary>
    /// Where each following member and the leader should be now (<see cref="SquadLayout.Slots"/>), and for observation
    /// which way the leader's path runs at each slot and the formation each member is really in (a compressed wedge can be a
    /// file). Null while the members have nothing to follow (see <see cref="Compute"/>).
    /// </summary>
    public static SquadLayout? Layout(Simulation simulation, Squad squad)
    {
        if (!squad.MovementStarted || squad.LeaderId is not { } leaderId || simulation.GetUnit(leaderId).Drill is not null)
        {
            return null;
        }

        var leader = simulation.GetUnit(leaderId);
        var doctrine = simulation.Config.SquadDoctrine;
        var corridor = squad.Corridor;
        var tables = new SortedDictionary<SquadFormation, (IReadOnlyDictionary<string, (double Along, double Across)> Slots, SquadFormation Effective)>();
        var inAction = new SortedSet<SquadFormation>();
        foreach (var member in squad.Members)
        {
            var formation = squad.FormationOf(member.UnitId);
            if (!tables.ContainsKey(formation))
            {
                tables.Add(formation, TableOf(squad, formation, doctrine, corridor));
            }

            // Only the formations of the leader and those who follow it in action set the span: a member out of action
            // never acts on a change of formation, so its own would otherwise keep, for example, the open line's (O1).
            // It keeps its slot in that formation all the same.
            if (member.UnitId == leaderId || FollowsInAction(simulation, squad, member.UnitId))
            {
                inAction.Add(formation);
            }
        }

        var halfSpan = SmoothingHalfSpan(doctrine, inAction.Select(f => tables[f]).Where(t => t.Effective == SquadFormation.OpenLine)
            .SelectMany(t => t.Slots.Values).Select(s => Math.Abs(s.Across)).DefaultIfEmpty(0).Max());
        var ahead = tables.Values.SelectMany(t => t.Slots.Values).Max(s => s.Along) + halfSpan + doctrine.IntervalMeters;
        var path = LeaderPath(squad, leader, ahead, out var leaderAt);
        var line = ActiveLine(squad, leader);
        if (path.Count < 2)
        {
            return line is null ? null : LineOnly(simulation, squad, leader, line);
        }

        leaderAt += ExtendEnds(path, 2 * doctrine.IntervalMeters);
        var layout = new SquadLayout(line);
        var wings = new List<(Unit Member, double Across, bool TuckedIn)>();
        layout.Slots.Add(leaderId, leader.Position.Xy);
        layout.Forward.Add(leaderId, SmoothedDirectionAt(path, leaderAt, halfSpan));
        layout.Effective.Add(leaderId, tables[squad.FormationOf(leaderId)].Effective);
        foreach (var member in squad.Members)
        {
            if (member.UnitId == leaderId || !squad.IsFollowing(member.UnitId))
            {
                continue;
            }

            var (table, effective) = tables[squad.FormationOf(member.UnitId)];
            var (along, across) = table[member.UnitId];
            var unit = simulation.GetUnit(member.UnitId);
            var onPath = OnPathUsable(simulation, unit, corridor, path, leaderAt, along, halfSpan, out var direction, out var at);
            layout.Forward.Add(member.UnitId, direction);
            layout.Effective.Add(member.UnitId, effective);
            if (line is not null && line.Acted.Contains(member.UnitId) && line.Spots.TryGetValue(member.UnitId, out var spot))
            {
                layout.Slots.Add(member.UnitId, spot); // deployed at the forest edge (S2c)
                continue;
            }

            // A slot to the side is laid off from the path smoothed like its direction, not from the path's own jogs (S2e).
            var from = across == 0 ? onPath : SmoothedPointAt(path, at, LayOffHalfSpan(doctrine, halfSpan));
            var nominal = from + (Left(direction) * across);
            if (effective == SquadFormation.OpenLine && across != 0)
            {
                // The k-th slot outward on a side keeps k gaps, so two slots pushed back to their side stay apart.
                var place = table.Values.Count(s => Math.Sign(s.Across) == Math.Sign(across) && Math.Abs(s.Across) <= Math.Abs(across));
                nominal = OnItsOwnSide(nominal, leader.Position.Xy, Left(direction) * Math.Sign(across), place * doctrine.MinimumGapMeters);
            }

            var tucked = TuckIn(simulation, squad, onPath, nominal);
            var slot = Usable(simulation, unit, corridor, tucked, onPath);
            var tuckedIn = tucked.DistanceTo(nominal) > EqualDistanceMeters;
            if (effective == SquadFormation.OpenLine && across != 0 && BeyondOuterLimit(corridor, tucked))
            {
                // The outer limit is what stops this slot, also where a forest edge lies beyond the limit: fold.
                slot = FoldedBack(simulation, squad, unit, path, leaderAt, halfSpan, slot, nominal, onPath, ref direction);
                layout.Forward[member.UnitId] = direction;
                tuckedIn = false;
            }

            layout.Slots.Add(member.UnitId, slot);
            if (effective == SquadFormation.OpenLine && across != 0)
            {
                wings.Add((unit, across, tuckedIn));
            }
        }

        FallInBehind(simulation, squad, layout, wings, leader.Position.Xy, path, leaderAt, halfSpan);
        return layout;
    }

    /// <summary>
    /// Open-line members whose slots are tucked in (<see cref="TuckIn"/>: out of the forest sideways, or across an
    /// unpermitted hard boundary) fall in behind the end of the line (backlog 0011 O1, review of PR 71). Every open-line
    /// slot is level with the leader, so slots that are tucked in toward its path all stop at the same point at the edge.
    /// On each side of the leader, outward from it, the first such member keeps that point, level with the line, and is
    /// the end of the line; if that point is closer than the minimum gap to its inner neighbour's slot (the leader's, for
    /// the leader's neighbour), the neighbour's slot is the end and the member is the first one behind it. Each further one
    /// stands one open-line interval farther behind the end, against the line's direction, and is tucked in from there
    /// toward its own point that far back on the leader's path: a file along the edge, as a wedge's arm makes there.
    /// Slots that give way for the corridor's outer limit or impassable terrain (<see cref="Usable"/>) are not changed.
    /// </summary>
    private static void FallInBehind(
        Simulation simulation, Squad squad, SquadLayout layout, List<(Unit Member, double Across, bool TuckedIn)> wings,
        Vec2 leaderSlot, List<Vec2> path, double leaderAt, double halfSpan)
    {
        var doctrine = simulation.Config.SquadDoctrine;
        foreach (var side in new[] { 1, -1 })
        {
            var behind = 0;
            Vec2? end = null;
            var back = default(Vec2);
            var inner = leaderSlot;
            foreach (var (member, _, tuckedIn) in wings.Where(w => Math.Sign(w.Across) == side).OrderBy(w => Math.Abs(w.Across))
                .ThenBy(w => w.Member.Id, StringComparer.Ordinal))
            {
                var own = layout.Slots[member.Id];
                if (!tuckedIn)
                {
                    inner = own;
                    continue;
                }

                if (end is null)
                {
                    back = layout.Forward[member.Id] * -1;
                    if (own.DistanceTo(inner) >= doctrine.MinimumGapMeters)
                    {
                        end = own;
                        behind = 1;
                        continue;
                    }

                    end = inner;
                    behind = 1;
                }

                var along = -behind * doctrine.OpenLineIntervalMeters;
                var onPath = OnPathUsable(simulation, member, squad.Corridor, path, leaderAt, along, halfSpan, out var direction, out _);
                var slot = TuckIn(simulation, squad, onPath, end.Value + (back * -along));
                layout.Slots[member.Id] = Usable(simulation, member, squad.Corridor, slot, onPath);
                layout.Forward[member.Id] = direction;
                behind++;
            }
        }
    }

    /// <summary>
    /// An open-line slot kept on its own side of the leader (backlog 0011 O1, review of PR 71). Round a bend the line is
    /// laid off from the smoothed path, not from the leader, so the slot of the leader's neighbour could pass the leader's
    /// own position onto the other side. The slot is moved along the line, <paramref name="outward"/>, until it is at
    /// least <paramref name="gap"/> to its side of <paramref name="leaderAt"/>.
    /// </summary>
    private static Vec2 OnItsOwnSide(Vec2 slot, Vec2 leaderAt, Vec2 outward, double gap)
    {
        var toItsSide = Dot(slot - leaderAt, outward);
        return toItsSide >= gap ? slot : slot + (outward * (gap - toItsSide));
    }

    /// <summary>True if <paramref name="point"/> is farther from the corridor's centerline than its outer limit.</summary>
    private static bool BeyondOuterLimit(Corridor? corridor, Vec2 point) =>
        corridor is not null && Segments.DistanceToPolyline(point, corridor.Centerline) > corridor.OuterLimit;

    /// <summary>
    /// The slot of an open-line member whose slot <paramref name="nominal"/> lies beyond the corridor's outer limit
    /// (backlog 0011 O1, review of PR 71). Such slots all move toward the leader's path to the same first point inside the
    /// limit, <paramref name="edge"/>. The line is folded back there instead, along the path the leader walked: the
    /// member's slot is as far back on that path as its slot lay beyond <paramref name="edge"/>, and as far to the side of
    /// it as <paramref name="edge"/> is from <paramref name="abreast"/>, its point on the path level with the leader.
    /// Neighbours keep their distance, and a slot only just beyond the limit hardly moves, so nobody's slot jumps as the
    /// leader's route nears the limit (stepping the members back one interval each made the inside wing turn back).
    /// The folded slot is tucked in like any other, and <paramref name="direction"/> becomes the path's direction there.
    /// </summary>
    private static Vec2 FoldedBack(
        Simulation simulation, Squad squad, Unit member, List<Vec2> path, double leaderAt, double halfSpan, Vec2 edge,
        Vec2 nominal, Vec2 abreast, ref Vec2 direction)
    {
        var beyond = nominal.DistanceTo(edge);
        var onPath = OnPathUsable(simulation, member, squad.Corridor, path, leaderAt, -beyond, halfSpan, out direction, out _);
        var slot = TuckIn(simulation, squad, onPath, onPath + (edge - abreast));
        return Usable(simulation, member, squad.Corridor, slot, onPath);
    }

    /// <summary>
    /// A squad deployed at the forest edge whose leader has no path to lay a formation along (it deployed where it stood):
    /// members that have acted on the command stand to their spots, the others stay where they are.
    /// </summary>
    private static SquadLayout LineOnly(Simulation simulation, Squad squad, Unit leader, EdgeLine line)
    {
        var layout = new SquadLayout(line);
        foreach (var member in squad.Members)
        {
            if (member.UnitId != leader.Id && !squad.IsFollowing(member.UnitId))
            {
                continue;
            }

            var spot = member.UnitId == leader.Id
                ? leader.Position.Xy
                : line.Acted.Contains(member.UnitId) && line.Spots.TryGetValue(member.UnitId, out var inLine)
                    ? inLine
                    : simulation.GetUnit(member.UnitId).Position.Xy;
            layout.Slots.Add(member.UnitId, spot);
            layout.Forward.Add(member.UnitId, line.Outward);
            layout.Effective.Add(member.UnitId, squad.FormationOf(member.UnitId));
        }

        return layout;
    }

    /// <summary>
    /// The squad's open line at the forest edge while its leader's corridor order is deployed there: from the deployment
    /// command until the squad moves on (after a denial with no way round it stays deployed). Null otherwise.
    /// </summary>
    internal static EdgeLine? ActiveLine(Squad squad, Unit leader) =>
        squad.EdgeDeployment is { } line && leader.CorridorProgress is { } progress && ReferenceEquals(progress.Deployment, line) &&
        ReferenceEquals(leader.CurrentOrder, progress.Order) && progress.State != CorridorState.Moving
            ? line
            : null;

    /// <summary>
    /// True while the squad's leader walks up to the forest edge to deploy there, or is deployed and asking (S2c): no
    /// member asks to leave the forest itself meanwhile.
    /// </summary>
    internal static bool GoingToDeployAtEdge(Simulation simulation, Squad squad) =>
        squad.LeaderId is { } leaderId && simulation.GetUnit(leaderId) is { CorridorProgress: { } progress } leader &&
        ReferenceEquals(leader.CurrentOrder, progress.Order) && (progress.EdgeCrossing is not null || progress.Deployment is not null);

    /// <summary>True if <paramref name="unitId"/> follows the squad's leader and is not out of action.</summary>
    private static bool FollowsInAction(Simulation simulation, Squad squad, string unitId) =>
        squad.IsFollowing(unitId) && simulation.GetUnit(unitId).Health != Health.OutOfAction;

    /// <summary>
    /// The squad's <see cref="Table"/> for <paramref name="formation"/>, read-only, made again only when the squad's corridor
    /// or the doctrine is another than the one it was made for.
    /// </summary>
    private static (IReadOnlyDictionary<string, (double Along, double Across)> Slots, SquadFormation Effective) TableOf(
        Squad squad, SquadFormation formation, SquadDoctrine doctrine, Corridor? corridor)
    {
        if (!squad.FormationTables.TryGetValue(formation, out var kept) || !ReferenceEquals(kept.Corridor, corridor) ||
            !ReferenceEquals(kept.Doctrine, doctrine))
        {
            var table = Table(squad.Definition, formation, doctrine, corridor, out var effective);
            kept = new FormationTable(corridor, doctrine, table.AsReadOnly(), effective);
            squad.FormationTables[formation] = kept;
        }

        return (kept.Slots, kept.Effective);
    }

    /// <summary>
    /// The formation's slots after compression to the corridor's inner zone; a file if the lateral gap between neighbours
    /// would fall below the minimum (<paramref name="effective"/> says which). Also where a scenario's squad starts.
    /// </summary>
    internal static SortedDictionary<string, (double Along, double Across)> Table(
        SquadDefinition definition, SquadFormation formation, SquadDoctrine doctrine, Corridor? corridor, out SquadFormation effective)
    {
        effective = formation;
        var slots = FormationSlots.For(formation, definition, doctrine.IntervalFor(formation));
        var maxAcross = slots.Max(s => Math.Abs(s.Across));
        var scale = 1.0;
        if (corridor is not null && maxAcross > corridor.Width / 2)
        {
            scale = corridor.Width / 2 / maxAcross;
            // A gap of exactly the minimum, up to rounding, still fits.
            if (SmallestLateralGap(slots) * scale < doctrine.MinimumGapMeters - EqualDistanceMeters)
            {
                slots = FormationSlots.For(SquadFormation.File, definition, doctrine.IntervalMeters);
                scale = 1;
                effective = SquadFormation.File;
            }
        }

        var table = new SortedDictionary<string, (double, double)>(StringComparer.Ordinal);
        foreach (var slot in slots)
        {
            table.Add(slot.UnitId, (slot.Along, slot.Across * scale));
        }

        return table;
    }

    /// <summary>The smallest positive difference between the distances of slots from the axis.</summary>
    private static double SmallestLateralGap(IReadOnlyList<FormationSlot> slots)
    {
        var distances = slots.Select(s => Math.Abs(s.Across)).Order().ToList();
        var gap = double.PositiveInfinity;
        for (var i = 1; i < distances.Count; i++)
        {
            var difference = distances[i] - distances[i - 1];
            if (difference > EqualDistanceMeters) // equal distances, up to rounding, are side by side on the two arms
            {
                gap = Math.Min(gap, difference);
            }
        }

        return gap;
    }

    /// <summary>
    /// The leader's path: the trail it walked, its position, then its planned route ahead as far as the front slot needs
    /// (<paramref name="aheadMeters"/>). <paramref name="leaderAt"/> is the leader's distance along it. The trail starts
    /// where the leader last turned about (<see cref="TurnsAbout"/>): from there on the path runs in the new direction.
    /// </summary>
    private static List<Vec2> LeaderPath(Squad squad, Unit leader, double aheadMeters, out double leaderAt)
    {
        var here = leader.Position.Xy;
        var path = new List<Vec2>(squad.LeaderTrail.Count + 8); // the trail, the leader and a few points ahead, mostly
        if (squad.TrailLeaderId == leader.Id)
        {
            foreach (var point in squad.LeaderTrail)
            {
                Append(path, point);
            }
        }

        Append(path, here);
        leaderAt = Length(path);
        var reach = 0.0;
        foreach (var point in RouteAhead(leader, knowsDirection: path.Count >= 2))
        {
            if (reach > aheadMeters)
            {
                break; // the path is extended straight from here, and no slot lies this far ahead
            }

            reach += path[^1].DistanceTo(point);
            Append(path, point, maxDropMeters: JogMeters); // a step back too short for an about turn drops little of the trail (A2e)
        }

        return path;
    }

    /// <summary>
    /// Where the leader is going: its planned corridor route, or the destination of a plain move. While a corridor order
    /// is not moving (waiting for permission, blocked) nothing lies ahead, so the formation keeps facing the way it came,
    /// or holds if it has no direction (S2b); only before the order is planned does a squad with no direction yet face
    /// the destination.
    /// </summary>
    private static IEnumerable<Vec2> RouteAhead(Unit leader, bool knowsDirection)
    {
        switch (leader.CurrentOrder)
        {
            case MoveThroughCorridor order when leader.CorridorProgress is { Route.Count: > 0 } progress &&
                ReferenceEquals(progress.Order, order) && progress.State == CorridorState.Moving:
                return progress.Route.Skip(progress.Next);
            case MoveThroughCorridor order when leader.CorridorProgress is { } progress && ReferenceEquals(progress.Order, order):
                return []; // planned, but waiting for permission or blocked: the squad halts as it stands
            case MoveThroughCorridor order:
                return knowsDirection ? [] : [order.Destination]; // not planned yet
            case MoveTo move:
                return [move.Destination];
            default:
                return [];
        }
    }

    /// <summary>Longest step back that is treated as a route's jog round a cell center rather than a turn, in metres.</summary>
    private const double JogMeters = 3;

    /// <summary>
    /// A leader whose movement order heads more than this many degrees away from the way it walked has turned about: its
    /// squad re-forms behind it in the new direction instead of following the walked path round the turn. Up to this
    /// angle the turn is a bend, and the rear follows the path round it. A developer's choice.
    /// </summary>
    private const double AboutTurnDegrees = 90;

    /// <summary>
    /// The way the leader walked and the way it is going are each taken over this many metres of its trail and of its
    /// route ahead, so a route's jog round a cell center (<see cref="JogMeters"/>) is not taken for an about turn.
    /// </summary>
    private const double AboutTurnSpanMeters = 2 * JogMeters;

    /// <summary>
    /// True if the leader's own movement order now takes it back against the way it walked: the route ahead heads more
    /// than <see cref="AboutTurnDegrees"/> away from the direction of its trail. <see cref="SquadFollowSystem"/> then
    /// starts the trail again at the leader, so the path is extended straight back in the new direction, as for a leader
    /// that has not walked yet. False while the leader has no route ahead or has not walked, and while either leads no
    /// farther than a jog from the leader in a straight line (<see cref="JogMeters"/>): a leader walks past its route's
    /// last cell center and steps back to the exact destination. A turn of exactly the limit, up to rounding, is a bend.
    /// </summary>
    internal static bool TurnsAbout(Squad squad, Unit leader)
    {
        var here = leader.Position.Xy;
        var walked = here - FirstPointBeyond(here, NewestFirst(squad.LeaderTrail), AboutTurnSpanMeters);
        var going = FirstPointBeyond(here, RouteAhead(leader, knowsDirection: true), AboutTurnSpanMeters) - here;
        return walked.Length > JogMeters && going.Length > JogMeters &&
            Dot(walked.Normalized(), going.Normalized()) < Math.Cos(AboutTurnDegrees * Math.PI / 180) - EqualDistanceMeters;
    }

    private static IEnumerable<Vec2> NewestFirst(List<Vec2> trail)
    {
        for (var i = trail.Count - 1; i >= 0; i--)
        {
            yield return trail[i];
        }
    }

    /// <summary>
    /// The first of <paramref name="points"/> at least <paramref name="spanMeters"/> along the polyline that starts at
    /// <paramref name="from"/>; the last point if it is shorter, <paramref name="from"/> itself if there are none.
    /// </summary>
    private static Vec2 FirstPointBeyond(Vec2 from, IEnumerable<Vec2> points, double spanMeters)
    {
        var at = from;
        var length = 0.0;
        foreach (var point in points)
        {
            length += at.DistanceTo(point);
            at = point;
            if (length >= spanMeters)
            {
                break;
            }
        }

        return at;
    }

    /// <summary>
    /// Adds a point to the path. A route through cell centers can jog back a little (past the last cell center to the
    /// exact destination, or from the start to its cell center); such a short step back would turn the path round, so
    /// the point it steps back from is dropped. At most <paramref name="maxDropMeters"/> of the path is dropped: where a
    /// route ahead leads back over the trail without being an about turn (<see cref="TurnsAbout"/>: a leader moved by
    /// another rule, a route no longer than a jog), the trail of short steps would otherwise be unwound one jog at a
    /// time, and the leader's place on the path lost.
    /// </summary>
    private static void Append(List<Vec2> path, Vec2 point, double maxDropMeters = double.PositiveInfinity)
    {
        if (path.Count > 0 && path[^1].DistanceTo(point) <= Tolerance.Epsilon)
        {
            return;
        }

        var dropped = 0.0;
        while (path.Count >= 2 && path[^1].DistanceTo(path[^2]) <= JogMeters &&
            dropped + path[^1].DistanceTo(path[^2]) <= maxDropMeters && Dot(point - path[^1], path[^1] - path[^2]) < 0)
        {
            dropped += path[^1].DistanceTo(path[^2]);
            path.RemoveAt(path.Count - 1);
        }

        if (path.Count == 0 || path[^1].DistanceTo(point) > Tolerance.Epsilon)
        {
            path.Add(point);
        }
    }

    private static double Dot(Vec2 a, Vec2 b) => (a.X * b.X) + (a.Y * b.Y);

    private static double Length(List<Vec2> path)
    {
        var length = 0.0;
        for (var i = 1; i < path.Count; i++)
        {
            length += path[i - 1].DistanceTo(path[i]);
        }

        return length;
    }

    /// <summary>
    /// The point <paramref name="distance"/> metres along the path, extended straight beyond its ends, and the direction of
    /// the path there.
    /// </summary>
    private static Vec2 PointAt(List<Vec2> path, double distance, out Vec2 direction)
    {
        if (path.Count < 2)
        {
            direction = new Vec2(1, 0); // no direction known yet: the leader has neither walked nor planned
            return path[0] + (direction * distance);
        }

        if (distance <= 0)
        {
            direction = (path[1] - path[0]).Normalized();
            return path[0] + (direction * distance);
        }

        var travelled = 0.0;
        for (var i = 1; i < path.Count; i++)
        {
            var length = path[i - 1].DistanceTo(path[i]);
            direction = (path[i] - path[i - 1]).Normalized();
            if (distance < travelled + length || i == path.Count - 1)
            {
                return path[i - 1] + (direction * (distance - travelled));
            }

            travelled += length;
        }

        throw new InvalidOperationException("unreachable");
    }

    private static Vec2 Left(Vec2 direction) => new(-direction.Y, direction.X);

    /// <summary>
    /// Extends the path straight beyond both ends in its smoothed direction there: the direction over the first and the
    /// last <paramref name="span"/> metres, not that of the end segment alone (S2e). A leader that has not walked yet has
    /// only its route's first jog behind it, which would turn the members behind it away from the way the squad faces.
    /// Returns how far the start moved back, to add to distances along the path.
    /// </summary>
    private static double ExtendEnds(List<Vec2> path, double span)
    {
        var length = Length(path);
        var back = path[0] - PointAt(path, Math.Min(span, length), out _);
        var on = path[^1] - PointAt(path, Math.Max(0, length - span), out _);
        if (on.Length > 1e-6)
        {
            path.Add(path[^1] + on.Normalized());
        }

        if (back.Length > 1e-6)
        {
            path.Insert(0, path[0] + back.Normalized());
            return 1;
        }

        return 0;
    }

    /// <summary>
    /// How far behind and ahead along the path the formation's direction is taken from (S2e): one and a half intervals,
    /// or the open line's farthest slot from the leader if a member moves in it and that is more (backlog 0011 O1; 40 m
    /// for the reference squad, whose line reaches 24 m to the left and 40 m to the right). Everyone in the open line is
    /// level with the leader, so a slot far to the side swings with the direction in proportion to its distance from the
    /// path. The span is the squad's, so while anyone moves in the open line (also during a change to or from it) every
    /// member's direction uses it; otherwise file and wedge keep S2e's 15 m.
    /// </summary>
    /// <param name="doctrine">The squad doctrine.</param>
    /// <param name="openLineFarthestSlot">
    /// The open line's farthest slot from the leader, across, after compression; 0 if nobody moves in it.
    /// </param>
    private static double SmoothingHalfSpan(SquadDoctrine doctrine, double openLineFarthestSlot) =>
        Math.Max(1.5 * doctrine.IntervalMeters, openLineFarthestSlot);

    /// <summary>
    /// How far behind and ahead along the path the point a side slot is laid off from is smoothed: the direction's span,
    /// but at most two and a half intervals (25 m for the reference squad; backlog 0011 O1, review of PR 71). The middle of
    /// the open line's 40 m chord sits up to 15 m inside a 45° bend of the leader's route, so the line was laid off from a
    /// point well away from the leader: its neighbour's slot came up to 23 m from it. A shorter span keeps the line nearer
    /// the leader, but under about 25 m the point and the 40 m direction disagree so much round a bend that the line moves
    /// sideways and back, and a member at a wing steps back. At 25 m the neighbour's slot stays within 18 m and no one
    /// steps back. File and wedge are unchanged while nobody moves in the open line: their span is 15 m.
    /// </summary>
    private static double LayOffHalfSpan(SquadDoctrine doctrine, double halfSpan) =>
        Math.Min(halfSpan, 2.5 * doctrine.IntervalMeters);

    /// <summary>
    /// The formation's direction at <paramref name="at"/> metres along the path (S2e): from the point
    /// <paramref name="halfSpan"/> behind it to the one as far ahead, so a route that zigzags through cell centers does not
    /// swing the slots with every jog. Where the path folds back on itself, the direction of the segment ahead.
    /// </summary>
    private static Vec2 SmoothedDirectionAt(List<Vec2> path, double at, double halfSpan)
    {
        var behind = PointAt(path, at - halfSpan, out _);
        var ahead = PointAt(path, at + halfSpan, out var segment);
        var chord = ahead - behind;
        return chord.Length > 1e-6 ? chord.Normalized() : segment;
    }

    /// <summary>
    /// The middle of the chord <see cref="SmoothedDirectionAt"/> takes its direction from: the path smoothed. A slot to
    /// the side is laid off from here, not from the path's own jogs.
    /// </summary>
    private static Vec2 SmoothedPointAt(List<Vec2> path, double at, double halfSpan) =>
        (PointAt(path, at - halfSpan, out _) + PointAt(path, at + halfSpan, out _)) * 0.5;

    /// <summary>
    /// The slot's point on the leader's path; if the member cannot stand there (behind the start of a corridor, for
    /// example), the nearest point on the path toward the leader where it can. <paramref name="direction"/> is the
    /// formation's smoothed direction at that point.
    /// </summary>
    private static Vec2 OnPathUsable(
        Simulation simulation, Unit member, Corridor? corridor, List<Vec2> path, double leaderAt, double along, double halfSpan,
        out Vec2 direction, out double at)
    {
        var steps = (int)Math.Ceiling(Math.Abs(along) / SearchStepMeters);
        for (var i = 0; i <= steps; i++)
        {
            at = steps == 0 ? leaderAt : leaderAt + (along * (1 - ((double)i / steps)));
            var point = PointAt(path, at, out _);
            if (CanStand(simulation, member, corridor, point))
            {
                direction = SmoothedDirectionAt(path, at, halfSpan);
                return point;
            }
        }

        at = leaderAt;
        direction = SmoothedDirectionAt(path, leaderAt, halfSpan);
        return PointAt(path, leaderAt, out _);
    }

    /// <summary>
    /// The slot itself if the member can stand there; otherwise the nearest point that it can on the line toward
    /// <paramref name="onPath"/>, its point on the leader's path.
    /// </summary>
    private static Vec2 Usable(Simulation simulation, Unit member, Corridor? corridor, Vec2 slot, Vec2 onPath)
    {
        var distance = slot.DistanceTo(onPath);
        var steps = (int)Math.Ceiling(distance / SearchStepMeters);
        for (var i = 0; i <= steps; i++)
        {
            var point = steps == 0 ? slot : slot + ((onPath - slot) * Math.Min(1, (double)i / steps));
            if (CanStand(simulation, member, corridor, point))
            {
                return point;
            }
        }

        return onPath;
    }

    /// <summary>
    /// Where a member at <paramref name="position"/> heads for its slot while the squad is on its way (S2e): the slot itself
    /// if the member is behind or abreast of it in the formation's direction <paramref name="forward"/>; if it is ahead,
    /// the point abreast of it on the slot's line, so it only moves sideways and waits there for the slot to come to it.
    /// </summary>
    internal static Vec2 WaitingPoint(Vec2 position, Vec2 slot, Vec2 forward)
    {
        var ahead = Dot(position - slot, forward);
        return ahead > 0 ? slot + (forward * ahead) : slot;
    }

    /// <summary>
    /// How far a member at <paramref name="position"/> still has to walk to its slot itself (S2e): its distance to the
    /// slot if it is behind or abreast of it in the formation's direction <paramref name="forward"/>, only its distance
    /// sideways if it is ahead (it waits for the slot to come to it).
    /// </summary>
    internal static double Lag(Vec2 position, Vec2 slot, Vec2 forward) => position.DistanceTo(WaitingPoint(position, slot, forward));

    /// <summary>True if <paramref name="member"/> can stand at <paramref name="point"/>: on the map, passable, inside the corridor.</summary>
    internal static bool CanStand(Simulation simulation, Unit member, Corridor? corridor, Vec2 point)
    {
        if (!simulation.Terrain.Contains(point))
        {
            return false;
        }

        if (corridor is not null && Segments.DistanceToPolyline(point, corridor.Centerline) > corridor.OuterLimit)
        {
            return false;
        }

        return simulation.Terrain is not IWorldQuery world || member.Profile is not { } profile ||
            profile.BaseSpeed(world.ClassAt(point.X, point.Y)) > 0;
    }

    /// <summary>
    /// A slot across an unpermitted hard boundary from its point on the leader's path moves toward that point, to the
    /// nearest point on the path's side (S2b: tucking in; several such members make a double file along the boundary).
    /// So does a slot outside the forest sideways from a point in it, permit or not: the formation narrows to the forest
    /// rather than a member leaving it sideways (backlog 0004, decided 2026-11-19).
    /// </summary>
    private static Vec2 TuckIn(Simulation simulation, Squad squad, Vec2 onPath, Vec2 slot)
    {
        if (!OutOfReach(simulation, squad, onPath, slot))
        {
            return slot;
        }

        var steps = (int)Math.Ceiling(slot.DistanceTo(onPath) / SearchStepMeters);
        for (var i = 1; i < steps; i++)
        {
            var point = slot + ((onPath - slot) * ((double)i / steps));
            if (!OutOfReach(simulation, squad, onPath, point))
            {
                return point;
            }
        }

        return onPath;
    }

    private static bool OutOfReach(Simulation simulation, Squad squad, Vec2 onPath, Vec2 point) =>
        CrossesUnpermitted(simulation, squad, onPath, point) || LeavesForestSideways(simulation, squad, onPath, point);

    /// <summary>
    /// True if the move <paramref name="a"/>–<paramref name="b"/> leaves the forest (from a forest point to a passable
    /// point of another class, as docs/adr/0009) in a direction more than <see cref="SquadDoctrine.ForwardCrossingDegrees"/>
    /// from the direction of movement at <paramref name="a"/>.
    /// </summary>
    private static bool LeavesForestSideways(Simulation simulation, Squad squad, Vec2 a, Vec2 b) =>
        squad.Corridor is { } corridor && simulation.Terrain is IWorldQuery world &&
        world.ClassAt(a.X, a.Y) == TerrainClass.Forest &&
        world.ClassAt(b.X, b.Y) is not (TerrainClass.Forest or TerrainClass.Water or TerrainClass.Building) &&
        !corridor.IsForward(a, a, b, simulation.Config.SquadDoctrine.ForwardCrossingDegrees);

    /// <summary>
    /// True if the move a–b crosses a hard boundary of the squad's corridor, or leaves the forest, where none of the
    /// squad's permits covers it. A squad on a plain move (no corridor) has no hard boundaries.
    /// </summary>
    internal static bool CrossesUnpermitted(Simulation simulation, Squad squad, Vec2 a, Vec2 b) =>
        FirstUnpermittedCrossing(simulation, squad, [a, b]) is not null;

    /// <summary>The first unpermitted crossing along a polyline for this squad, or null (see <see cref="CrossesUnpermitted"/>).</summary>
    internal static Movement.BoundaryCrossing? FirstUnpermittedCrossing(Simulation simulation, Squad squad, IReadOnlyList<Vec2> points) =>
        squad.Corridor is { } corridor && simulation.Terrain is IWorldQuery world
            ? Movement.Pathfinder.FirstUnpermittedCrossing(world, points, corridor, squad.Permits)
            : null;

    /// <summary>The formation's half-width now: the farthest slot from the axis after compression to the corridor.</summary>
    internal static double HalfWidth(Simulation simulation, Squad squad) =>
        Table(squad.Definition, squad.Formation, simulation.Config.SquadDoctrine, squad.Corridor, out _).Values.Max(s => Math.Abs(s.Across));

    /// <summary>True if the member is a casualty the squad does not leave: pinned or out of action.</summary>
    public static bool IsCasualty(Unit unit) => unit.Health is Health.Pinned or Health.OutOfAction;
}

/// <summary>A squad's <see cref="SquadSlots.Table"/> for one formation, read-only, and the corridor and doctrine it was made for.</summary>
internal sealed record FormationTable(
    Corridor? Corridor, SquadDoctrine Doctrine, IReadOnlyDictionary<string, (double Along, double Across)> Slots, SquadFormation Effective);

/// <summary>A squad's slots now, with the path's direction at each and the formation each member is really in.</summary>
internal sealed class SquadLayout(EdgeLine? line)
{
    /// <summary>Each following member's slot and the leader's position.</summary>
    public SortedDictionary<string, Vec2> Slots { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The direction of the leader's path at each slot's point on it, smoothed along the path (S2e): forward for that
    /// member, and the way it faces. In the open line at the forest edge, the line's outward direction.
    /// </summary>
    public SortedDictionary<string, Vec2> Forward { get; } = new(StringComparer.Ordinal);

    /// <summary>The formation each member is in after compression (a wedge too narrow for the corridor is a file).</summary>
    public SortedDictionary<string, SquadFormation> Effective { get; } = new(StringComparer.Ordinal);

    /// <summary>The squad's open line at the forest edge while it is deployed there, or null.</summary>
    public EdgeLine? Line { get; } = line;
}
