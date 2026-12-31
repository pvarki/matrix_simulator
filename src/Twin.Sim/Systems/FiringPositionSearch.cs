using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Decisions;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Sim.Systems;

/// <summary>
/// Firing positions in contact (backlog 0005), scored rather than nearest first (0003's drill keeps its own search):
/// <list type="bullet">
/// <item>A candidate is a point the agent can fire from at one of its targets: crouching it sees the target's known
/// position, in range, with its fire sector clear of its own side.</item>
/// <item>Score: cover (no target sees it lying prone there) and concealment (forest there) count for it, and so does
/// height above the target's ground; the way there counts against it, more so over open ground. Highest wins, ties by
/// 0003's grid order (nearest first).</item>
/// </list>
/// A fighter's own search walks 0003's grid from where it stands, through ground it can walk, never across a hard
/// boundary of its squad's corridor and out of forest only on its squad's permit (ADR 0009). A team's search tries every
/// grid point near a centre as the middle of a line of the team's spots across the direction to the enemy, at the squad
/// interval, and takes the one from which the most members can fire. Deterministic: fixed grid order, no hashing.
/// </summary>
internal static class FiringPositionSearch
{
    /// <summary>An enemy to fire at, and where the searcher knows it to be.</summary>
    internal readonly record struct Target(Unit Enemy, Vec2 Known);

    /// <summary>The route to the agent's best firing position within <paramref name="radius"/>, or null if there is none.</summary>
    public static List<Vec2>? Best(Simulation simulation, Unit agent, IReadOnlyList<Target> targets, double radius)
    {
        if (targets.Count == 0 || simulation.Terrain is not IWorldQuery world || agent.Profile is null || agent.Combatant is null)
        {
            return null;
        }

        var squad = simulation.SquadOf(agent.Id);
        var grid = new SearchGrid(world, agent.Position.Xy, agent.Profile, simulation.Config.Combat.Doctrine.Drill.SearchGridMeters, radius,
            BoundariesOf(agent, squad), squad?.Permits ?? []);
        grid.Explore();
        List<Vec2>? best = null;
        var bestScore = double.NegativeInfinity;
        foreach (var node in grid.Reached())
        {
            var point = grid.Point(node);
            if (!SquadSlots.CanStand(simulation, agent, squad?.Corridor, point) ||
                FirstTargetFrom(simulation, world, agent, point, targets, exclude: null, extraFriends: []) is not { } target)
            {
                continue;
            }

            var route = grid.RouteTo(node);
            var score = Score(simulation, world, route, target, targets);
            if (score > bestScore + Tolerance.Epsilon)
            {
                bestScore = score;
                best = route;
            }
        }

        return best;
    }

    /// <summary>
    /// The best spots for <paramref name="members"/> (in squad order) in a line within <paramref name="radius"/> of
    /// <paramref name="centre"/>: the most of them able to fire, then the highest summed score, ties by grid order (rows
    /// from the south-west). Null unless from somewhere more than <paramref name="moreThan"/> of them can fire.
    /// </summary>
    public static IReadOnlyDictionary<string, Vec2>? TeamSpots(
        Simulation simulation, Squad squad, IReadOnlyList<Unit> members, IReadOnlyList<Target> targets, Vec2 centre, double radius,
        int moreThan = 0)
    {
        if (members.Count == 0 || targets.Count == 0 || simulation.Terrain is not IWorldQuery world)
        {
            return null;
        }

        var target = targets.OrderBy(t => t.Known.DistanceTo(centre)).ThenBy(t => t.Enemy.Id, StringComparer.Ordinal).First();
        var spacing = simulation.Config.Combat.Doctrine.Drill.SearchGridMeters;
        var interval = simulation.Config.SquadDoctrine.IntervalMeters;
        var half = (int)Math.Floor(radius / spacing);
        var team = new SortedSet<string>(members.Select(m => m.Id), StringComparer.Ordinal);
        SortedDictionary<string, Vec2>? best = null;
        var bestCount = moreThan;
        var bestScore = double.NegativeInfinity;
        for (var j = -half; j <= half; j++)
        {
            for (var i = -half; i <= half; i++)
            {
                if (Math.Sqrt((i * i) + (j * j)) * spacing > radius + Tolerance.Epsilon)
                {
                    continue;
                }

                var middle = centre + new Vec2(i * spacing, j * spacing);
                var toEnemy = (target.Known - middle).Normalized();
                if (toEnemy == Vec2.Zero)
                {
                    continue;
                }

                var across = new Vec2(-toEnemy.Y, toEnemy.X);
                var spots = new SortedDictionary<string, Vec2>(StringComparer.Ordinal);
                for (var k = 0; k < members.Count; k++)
                {
                    spots[members[k].Id] = middle + (across * ((k - ((members.Count - 1) / 2.0)) * interval));
                }

                if (!members.All(m => Reachable(simulation, world, squad, m, spots[m.Id], squad.Corridor, forestEdgeFree: false)))
                {
                    continue;
                }

                var count = 0;
                foreach (var member in members)
                {
                    var spot = spots[member.Id];
                    var others = spots.Where(s => s.Key != member.Id).Select(s => s.Value).ToList();
                    if (FirstTargetFrom(simulation, world, member, spot, [target], team, others) is not null)
                    {
                        count++;
                    }
                }

                if (count < bestCount || count == 0)
                {
                    continue; // it cannot win: skip the score
                }

                var score = members.Sum(m => Score(simulation, world, [m.Position.Xy, spots[m.Id]], target, targets));
                if (count > bestCount || score > bestScore + Tolerance.Epsilon)
                {
                    bestCount = count;
                    bestScore = score;
                    best = spots;
                }
            }
        }

        return best;
    }

    /// <summary>
    /// A bound's intermediate point (backlog 0006, AD3): the best line of <paramref name="members"/>' spots (in squad
    /// order, across the direction to the nearest target, at the squad interval) whose middle lies on the grid within
    /// <paramref name="radius"/> of <paramref name="centre"/> and which <paramref name="accept"/> takes. Every spot must be
    /// reachable (inside <paramref name="corridor"/> and across none of its hard boundaries, when there is one; the forest
    /// edge does not stop a bound, backlog 0006 AB3) and at least the squad interval from every member of another team. With <paramref name="requireFire"/>
    /// at least one member must be able to fire from its spot; the most members able to fire win, then the highest score
    /// (each member's <see cref="Cover"/> and <see cref="BoundScore"/>), then the middle nearest <paramref name="from"/>, then
    /// grid order. Null if there is none.
    /// <para>
    /// With <paramref name="concealed"/> (backlog 0006 A2g) a line counts only if each member has a way to its spot that
    /// lies in sight for at most <see cref="AdvanceRules.ExposedShare"/> of the bound's progress from
    /// <paramref name="from"/>, the team's place (EW1): straight, or by the team's concealed route (EW2). The score then
    /// counts each member's way by EW3's weights instead of 0005's open-ground weight.
    /// </para>
    /// <para>
    /// With <paramref name="kept"/> the lines a team can reach are found once per search key and scored again on later
    /// calls. <paramref name="accept"/> and <paramref name="targets"/> are not part of the key: every call with one
    /// <see cref="BoundLines"/> must pass the same ones for the same team and search.
    /// </para>
    /// </summary>
    public static (Vec2 Middle, SortedDictionary<string, Vec2> Spots, TeamRoute? Route)? BoundSpots(
        Simulation simulation, Squad squad, IReadOnlyList<Unit> members, IReadOnlyList<Target> targets, Vec2 centre, double radius,
        Vec2 from, bool requireFire, Corridor? corridor, Func<Vec2, IReadOnlyDictionary<string, Vec2>, bool> accept,
        ConcealedSearch? concealed = null, BoundLines? kept = null)
    {
        if (members.Count == 0 || targets.Count == 0 || simulation.Terrain is not IWorldQuery world)
        {
            return null;
        }

        var team = new SortedSet<string>(members.Select(m => m.Id), StringComparer.Ordinal);
        var lines = kept is null
            ? Lines(simulation, world, squad, members, targets, centre, radius, from, corridor, accept, concealed, team)
            : kept.Of(members, concealed, centre, radius, from, corridor,
                () => [.. Lines(simulation, world, squad, members, targets, centre, radius, from, corridor, accept, concealed, team)]);
        (Vec2 Middle, SortedDictionary<string, Vec2> Spots, TeamRoute? Route)? best = null;
        var bestCount = 0;
        var bestScore = double.NegativeInfinity;
        var bestDistance = double.PositiveInfinity;
        var advance = simulation.Config.SquadDoctrine.Advance;
        var weights = simulation.Config.SquadDoctrine.FiringPositions;
        foreach (var (middle, spots, ways) in lines)
        {
            var count = 0;
            if (requireFire)
            {
                foreach (var member in members)
                {
                    var spot = spots[member.Id];
                    var mates = spots.Where(s => s.Key != member.Id).Select(s => s.Value).ToList();
                    if (FirstTargetFrom(simulation, world, member, spot, targets, team, mates) is not null)
                    {
                        count++;
                    }
                }

                if (count == 0 || count < bestCount)
                {
                    continue;
                }
            }

            // Cover needs a line of sight per target, so it is scored last, and only for a line that could still win or
            // tie: with full cover a line scores the most it can.
            var parts = new SpotParts[members.Count];
            var atMost = 0.0;
            for (var k = 0; k < members.Count; k++)
            {
                var member = members[k];
                parts[k] = ways is { } measured
                    ? SpotScore(simulation, world, spots[member.Id], targets, measured.Measures[member.Id].Cost(advance))
                    : BoundScore(simulation, world, member.Position.Xy, spots[member.Id], targets);
                atMost += parts[k].With(Math.Max(0, weights.CoverWeight));
            }

            // Below the best by more than the tolerance even then, as the tie test below rounds it: it can neither win nor tie.
            if (count <= bestCount && atMost - bestScore < -Tolerance.Epsilon)
            {
                continue;
            }

            var score = 0.0;
            for (var k = 0; k < members.Count; k++)
            {
                score += parts[k].With(weights.CoverWeight * Cover(simulation, world, spots[members[k].Id], targets));
            }

            var distance = middle.DistanceTo(from);
            if (count > bestCount || score > bestScore + Tolerance.Epsilon || (Math.Abs(score - bestScore) <= Tolerance.Epsilon && distance < bestDistance - Tolerance.Epsilon))
            {
                bestCount = count;
                bestScore = score;
                bestDistance = distance;
                best = (middle, spots, ways?.Route);
            }
        }

        return best;
    }

    /// <summary>
    /// The lines of <see cref="BoundSpots"/> its members can reach, in grid order: each line's middle, its spots, and with
    /// <paramref name="concealed"/> the members' ways there.
    /// </summary>
    private static IEnumerable<BoundLine> Lines(
        Simulation simulation, IWorldQuery world, Squad squad, IReadOnlyList<Unit> members, IReadOnlyList<Target> targets, Vec2 centre,
        double radius, Vec2 from, Corridor? corridor, Func<Vec2, IReadOnlyDictionary<string, Vec2>, bool> accept,
        ConcealedSearch? concealed, SortedSet<string> team)
    {
        var spacing = simulation.Config.SquadDoctrine.Advance.SearchGridMeters;
        var interval = simulation.Config.SquadDoctrine.IntervalMeters;
        var half = (int)Math.Floor(radius / spacing);
        var others = squad.Members
            .Where(m => !team.Contains(m.UnitId))
            .Select(m => simulation.GetUnit(m.UnitId))
            .Where(u => u.Health != Health.OutOfAction)
            .Select(u => u.Position.Xy)
            .ToList();
        bool Straight(Unit member, Vec2 spot) => Reachable(simulation, world, squad, member, spot, corridor, forestEdgeFree: true);
        for (var j = -half; j <= half; j++)
        {
            for (var i = -half; i <= half; i++)
            {
                if (Math.Sqrt((i * i) + (j * j)) * spacing > radius + Tolerance.Epsilon)
                {
                    continue;
                }

                var middle = centre + new Vec2(i * spacing, j * spacing);
                var target = Nearest(targets, middle);
                var toEnemy = (target.Known - middle).Normalized();
                if (toEnemy == Vec2.Zero)
                {
                    continue;
                }

                var across = new Vec2(-toEnemy.Y, toEnemy.X);
                var spots = new SortedDictionary<string, Vec2>(StringComparer.Ordinal);
                for (var k = 0; k < members.Count; k++)
                {
                    spots[members[k].Id] = middle + (across * ((k - ((members.Count - 1) / 2.0)) * interval));
                }

                if (!accept(middle, spots) ||
                    spots.Values.Any(spot => others.Any(o => o.DistanceTo(spot) < interval - Tolerance.Epsilon)))
                {
                    continue;
                }

                if (concealed is null)
                {
                    if (members.All(m => Straight(m, spots[m.Id])))
                    {
                        yield return new BoundLine(middle, spots, null);
                    }
                }
                else if (members.All(m => world.IsInside(spots[m.Id].X, spots[m.Id].Y) && SquadSlots.CanStand(simulation, m, corridor, spots[m.Id])) &&
                    concealed.Ways(simulation, world, squad, members, spots, from, middle, corridor, Straight) is { } found)
                {
                    yield return new BoundLine(middle, spots, found);
                }
            }
        }
    }

    /// <summary>The target known to be nearest <paramref name="point"/>, ties by enemy ID (ordinal), then the first given.</summary>
    private static Target Nearest(IReadOnlyList<Target> targets, Vec2 point)
    {
        var nearest = targets[0];
        var nearestDistance = nearest.Known.DistanceTo(point);
        for (var k = 1; k < targets.Count; k++)
        {
            var distance = targets[k].Known.DistanceTo(point);
            if (distance < nearestDistance ||
                (distance == nearestDistance && string.CompareOrdinal(targets[k].Enemy.Id, nearest.Enemy.Id) < 0))
            {
                (nearest, nearestDistance) = (targets[k], distance);
            }
        }

        return nearest;
    }

    /// <summary>
    /// A member's score at a bound's spot (backlog 0006, AD3), but for cover: 0005's concealment and height above the
    /// targets' ground, less the open-ground weight per metre of the straight way there that runs over open ground. The
    /// length of the way itself costs nothing: the terrain decides.
    /// </summary>
    private static SpotParts BoundScore(Simulation simulation, IWorldQuery world, Vec2 from, Vec2 spot, IReadOnlyList<Target> targets)
    {
        var weights = simulation.Config.SquadDoctrine.FiringPositions;
        var length = from.DistanceTo(spot);
        var steps = Math.Max(1, (int)Math.Ceiling(length / WaySampleMeters));
        var open = 0.0;
        for (var s = 0; s < steps; s++)
        {
            var middle = from + ((spot - from) * ((s + 0.5) / steps));
            if (world.ClassAt(middle.X, middle.Y) != TerrainClass.Forest)
            {
                open += length / steps;
            }
        }

        return SpotScore(simulation, world, spot, targets, weights.OpenGroundWeightPerMeter * open);
    }

    /// <summary>
    /// A member's score at a bound's spot itself (backlog 0006, AD3), but for cover: 0005's concealment and height above
    /// the targets' ground, less <paramref name="way"/>, what the way there costs.
    /// </summary>
    private static SpotParts SpotScore(Simulation simulation, IWorldQuery world, Vec2 spot, IReadOnlyList<Target> targets, double way)
    {
        var weights = simulation.Config.SquadDoctrine.FiringPositions;
        var concealment = world.ClassAt(spot.X, spot.Y) == TerrainClass.Forest ? 1 : 0;
        var enemyGround = targets.Min(t => world.GroundHeight(t.Known.X, t.Known.Y));
        var height = Math.Max(0, world.GroundHeight(spot.X, spot.Y) - enemyGround);
        return new SpotParts(weights.ConcealmentWeight * concealment, weights.HeightWeightPerMeter * height, way);
    }

    /// <summary>1 if no target sees a member lying prone at <paramref name="spot"/> (0005's cover), otherwise 0.</summary>
    private static int Cover(Simulation simulation, IWorldQuery world, Vec2 spot, IReadOnlyList<Target> targets)
    {
        var rules = simulation.Config.Combat;
        var prone = spot.WithZ(world.GroundHeight(spot.X, spot.Y) + rules.Prone.AimHeight);
        return targets.All(t => !LineOfSight.Between(world, EyeAt(world, t), prone, rules).IsVisible(rules)) ? 1 : 0;
    }

    /// <summary>
    /// A member's score at a bound's spot but for its cover, weighted: <see cref="With"/> adds the weighted cover in the
    /// order the score has always summed its terms, so the result is the same to the last bit.
    /// </summary>
    private readonly record struct SpotParts(double Concealment, double Height, double Way)
    {
        /// <summary>The score with <paramref name="cover"/>, the cover term already weighted.</summary>
        public double With(double cover) => cover + Concealment + Height - Way;
    }

    /// <summary>How finely a bound's straight way is sampled for open ground, in metres (the raster cell).</summary>
    private const double WaySampleMeters = 2;

    /// <summary>
    /// True if <paramref name="agent"/> can fire from <paramref name="point"/>, crouching, at one of <paramref name="targets"/>
    /// (backlog 0006 A2g, CL1): in range, in sight of its known position, and no one of its side within its fire sector,
    /// but those in <paramref name="exclude"/>, and with those standing at <paramref name="extraFriends"/>.
    /// </summary>
    internal static bool CanFireFrom(
        Simulation simulation, Unit agent, Vec2 point, IReadOnlyList<Target> targets, ISet<string>? exclude = null,
        IReadOnlyList<Vec2>? extraFriends = null) =>
        agent.Combatant is not null && simulation.Terrain is IWorldQuery world &&
        FirstTargetFrom(simulation, world, agent, point, targets, exclude, extraFriends ?? []) is not null;

    /// <summary>
    /// The first target the agent may fire at from <paramref name="point"/> when crouching: in range, in sight of its known
    /// position, and no one of its side (but those in <paramref name="exclude"/>, and with those standing at
    /// <paramref name="extraFriends"/>) within its fire sector.
    /// </summary>
    private static Target? FirstTargetFrom(
        Simulation simulation, IWorldQuery world, Unit agent, Vec2 point, IReadOnlyList<Target> targets,
        ISet<string>? exclude, IReadOnlyList<Vec2> extraFriends)
    {
        var rules = simulation.Config.Combat;
        var eye = point.WithZ(world.GroundHeight(point.X, point.Y) + rules.Crouching.EyeHeight);
        foreach (var target in targets)
        {
            var aim = AimAt(world, target);
            if (eye.DistanceTo(aim) <= agent.Combatant!.Weapon.MaxRangeMeters &&
                SectorClear(simulation, agent, point, target.Known, exclude, extraFriends) &&
                LineOfSight.Between(world, eye, aim, rules).IsVisible(rules))
            {
                return target;
            }
        }

        return null;
    }

    private static bool SectorClear(
        Simulation simulation, Unit agent, Vec2 from, Vec2 to, ISet<string>? exclude, IReadOnlyList<Vec2> extraFriends)
    {
        if (exclude is null && extraFriends.Count == 0)
        {
            return CombatQueries.SectorClear(simulation, agent, from, to);
        }

        var aim = to - from;
        if (aim.Length == 0)
        {
            return true;
        }

        var direction = aim.Normalized();
        var limit = Math.Cos(simulation.Config.Combat.Doctrine.Drill.FireSectorHalfAngleDegrees * Math.PI / 180);
        var range = agent.Combatant!.Weapon.MaxRangeMeters;
        var friends = simulation.Units
            .Where(u => u != agent && u.Combatant?.Side == agent.Combatant.Side && !(exclude?.Contains(u.Id) ?? false))
            .Select(u => u.Position.Xy)
            .Concat(extraFriends);
        foreach (var friend in friends)
        {
            var toFriend = friend - from;
            var length = toFriend.Length;
            if (length > 0 && length <= range && direction.Dot(toFriend * (1 / length)) > limit)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The score of the position at the end of <paramref name="route"/> for firing at <paramref name="target"/>.</summary>
    private static double Score(Simulation simulation, IWorldQuery world, List<Vec2> route, Target target, IReadOnlyList<Target> targets)
    {
        var weights = simulation.Config.SquadDoctrine.FiringPositions;
        var rules = simulation.Config.Combat;
        var point = route[^1];
        var prone = point.WithZ(world.GroundHeight(point.X, point.Y) + rules.Prone.AimHeight);
        var cover = targets.All(t => !LineOfSight.Between(world, EyeAt(world, t), prone, rules).IsVisible(rules)) ? 1 : 0;
        var concealment = world.ClassAt(point.X, point.Y) == TerrainClass.Forest ? 1 : 0;
        var height = Math.Max(0, world.GroundHeight(point.X, point.Y) - world.GroundHeight(target.Known.X, target.Known.Y));
        double length = 0, open = 0;
        for (var i = 1; i < route.Count; i++)
        {
            var step = route[i - 1].DistanceTo(route[i]);
            length += step;
            var middle = (route[i - 1] + route[i]) * 0.5;
            if (world.ClassAt(middle.X, middle.Y) != TerrainClass.Forest)
            {
                open += step;
            }
        }

        return (weights.CoverWeight * cover) + (weights.ConcealmentWeight * concealment) + (weights.HeightWeightPerMeter * height) -
            (weights.DistanceWeightPerMeter * length) - (weights.OpenGroundWeightPerMeter * open);
    }

    /// <summary>
    /// True if the member can walk straight to the spot: passable, inside <paramref name="corridor"/> (if any), no slope too
    /// steep, no cliff it cannot rappel down, no unpermitted crossing of the corridor's hard boundaries, nor of the forest
    /// edge unless <paramref name="forestEdgeFree"/>.
    /// </summary>
    internal static bool Reachable(
        Simulation simulation, IWorldQuery world, Squad squad, Unit member, Vec2 spot, Corridor? corridor, bool forestEdgeFree)
    {
        if (member.Profile is not { } profile || !world.IsInside(spot.X, spot.Y) ||
            !SquadSlots.CanStand(simulation, member, corridor, spot))
        {
            return false;
        }

        return Walkable(world, squad, profile, member.Position.Xy, spot, corridor, forestEdgeFree);
    }

    /// <summary>
    /// True if a member with <paramref name="profile"/> can walk straight from <paramref name="from"/> to
    /// <paramref name="spot"/>: passable, no slope too steep, no cliff it cannot rappel down, no unpermitted crossing of
    /// <paramref name="corridor"/>'s hard boundaries, nor of the forest edge unless <paramref name="forestEdgeFree"/>.
    /// </summary>
    internal static bool Walkable(
        IWorldQuery world, Squad squad, MovementProfile profile, Vec2 from, Vec2 spot, Corridor? corridor, bool forestEdgeFree)
    {
        var samples = Math.Max(1, (int)Math.Ceiling(from.DistanceTo(spot)));
        var previous = from;
        double? previousHeight = null; // the start's ground is looked up only once the first sample is passable
        for (var s = 1; s <= samples; s++)
        {
            var point = from + ((spot - from) * ((double)s / samples));
            if (profile.BaseSpeed(world.ClassAt(point.X, point.Y)) <= 0)
            {
                return false;
            }

            var height = world.GroundHeight(point.X, point.Y);
            previousHeight ??= world.GroundHeight(previous.X, previous.Y);
            if (Math.Abs(height - previousHeight.Value) / previous.DistanceTo(point) > profile.MaxSlope)
            {
                return false;
            }

            if (!forestEdgeFree && world.ClassAt(previous.X, previous.Y) == TerrainClass.Forest &&
                world.ClassAt(point.X, point.Y) != TerrainClass.Forest && !squad.Permits.Any(p => p.Covers(HardBoundary.ForestEdgeId, point)))
            {
                return false;
            }

            previous = point;
            previousHeight = height;
        }

        if (!profile.CanRappel && world.Cliffs.Any(cliff => Segments.FirstIntersection(from, spot, cliff) is not null))
        {
            return false;
        }

        // A drawn boundary may be crossed where a squad permit covers the crossing (0004 S2b; backlog 0006, AC2).
        return corridor?.HardBoundaries.All(b => Segments.FirstIntersection(from, spot, b.Line) is not { } crossing ||
            squad.Permits.Any(p => p.Covers(b.Id, crossing))) ?? true;
    }

    private static List<IReadOnlyList<Vec2>> BoundariesOf(Unit agent, Squad? squad) =>
        ((agent.CurrentOrder as MoveThroughCorridor)?.Corridor ?? squad?.Corridor)?.HardBoundaries
            .Select(b => (IReadOnlyList<Vec2>)b.Line).ToList() ?? [];

    private static Vec3 AimAt(IWorldQuery world, Target target) =>
        target.Known.WithZ(world.GroundHeight(target.Known.X, target.Known.Y) + (target.Enemy.AimPoint.Z - target.Enemy.Position.Z));

    private static Vec3 EyeAt(IWorldQuery world, Target target) =>
        target.Known.WithZ(world.GroundHeight(target.Known.X, target.Known.Y) + (target.Enemy.EyePosition.Z - target.Enemy.Position.Z));
}

/// <summary>A line of a bound's spots its team can reach: its middle, the spots, and the members' concealed ways there, if looked for.</summary>
internal readonly record struct BoundLine(
    Vec2 Middle, SortedDictionary<string, Vec2> Spots, (SortedDictionary<string, WayMeasure> Measures, TeamRoute? Route)? Ways);

/// <summary>
/// The lines a squad leader's bound search found each team can reach (<see cref="FiringPositionSearch.BoundSpots"/>), kept
/// for one decision: in it the leader looks at a team's lines more than once (with fire, then without, AD5; concealed, then
/// as before A2g, EW6), and nothing that decides which lines a team can reach changes in between. The key leaves out the
/// search's <c>accept</c> test and its targets, which one decision fixes per team and search, so make one per decision,
/// share it only among searches of the same advance, and do not keep it past that. The searches are kept in a list, in the
/// order made.
/// </summary>
internal sealed class BoundLines
{
    private readonly List<(string Team, ConcealedSearch? Concealed, Vec2 Centre, double Radius, Vec2 From, Corridor? Corridor, List<BoundLine> Lines)> _kept = [];

    /// <summary>The lines kept for this team and search, or those <paramref name="find"/> finds, which are kept from then on.</summary>
    public IReadOnlyList<BoundLine> Of(
        IReadOnlyList<Unit> members, ConcealedSearch? concealed, Vec2 centre, double radius, Vec2 from, Corridor? corridor,
        Func<List<BoundLine>> find)
    {
        var team = string.Join(",", members.Select(m => m.Id));
        foreach (var kept in _kept)
        {
            if (kept.Team == team && ReferenceEquals(kept.Concealed, concealed) && kept.Centre == centre && kept.Radius == radius &&
                kept.From == from && ReferenceEquals(kept.Corridor, corridor))
            {
                return kept.Lines;
            }
        }

        var lines = find();
        _kept.Add((team, concealed, centre, radius, from, corridor, lines));
        return lines;
    }
}
