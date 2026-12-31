using System.Diagnostics.CodeAnalysis;
using Twin.Sim.Corridors;
using Twin.Sim.Decisions;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Sim.Systems;

/// <summary>
/// How long a member's way is and how much of it lies in a known enemy's sight (backlog 0006 A2g): the metres in sight
/// (EW1), and the metres over open ground in sight and out of it (EW3).
/// </summary>
/// <param name="Length">The way's length.</param>
/// <param name="Exposed">The metres of it in sight.</param>
/// <param name="ExposedOpen">The metres of it over open ground in sight.</param>
/// <param name="HiddenOpen">The metres of it over open ground out of sight.</param>
internal readonly record struct WayMeasure(double Length, double Exposed, double ExposedOpen, double HiddenOpen)
{
    /// <summary>This way followed by <paramref name="next"/>.</summary>
    public WayMeasure Plus(WayMeasure next) =>
        new(Length + next.Length, Exposed + next.Exposed, ExposedOpen + next.ExposedOpen, HiddenOpen + next.HiddenOpen);

    /// <summary>This way without its first part <paramref name="first"/>.</summary>
    public WayMeasure Minus(WayMeasure first) =>
        new(Length - first.Length, Exposed - first.Exposed, ExposedOpen - first.ExposedOpen, HiddenOpen - first.HiddenOpen);

    /// <summary>What the way takes off a bound's score (EW3).</summary>
    public double Cost(AdvanceRules rules) =>
        (rules.ExposedWayWeightPerMeter * ExposedOpen) + (rules.OpenWayWeightPerMeter * HiddenOpen);
}

/// <summary>
/// The ground in sight of the enemies a squad leader knows of (backlog 0006 A2g, "in sight"): a point is in sight when a
/// crouching fighter's aim point there is visible, as for spotting, from the eye of a standing fighter at an enemy's last
/// known position. Standing, because the squad leader does not know how the enemy lies.
/// </summary>
internal sealed class EnemySight
{
    /// <summary>A way is measured in pieces of at most this length, each in sight when its middle is (0005's way sampling).</summary>
    public const double PieceMeters = 2;

    private readonly IWorldQuery _world;
    private readonly Combat.CombatRules _rules;
    private readonly List<Combat.GroundSightCache.Eye> _eyes;

    /// <summary>The sight of enemies known to be at <paramref name="enemies"/>.</summary>
    public EnemySight(Simulation simulation, IWorldQuery world, IEnumerable<Vec2> enemies)
    {
        _rules = simulation.Config.Combat;
        _world = world;
        _eyes = [.. enemies.Select(e => simulation.GroundSight.From(
            e.WithZ(world.GroundHeight(e.X, e.Y) + _rules.Standing.EyeHeight), _rules.Crouching.AimHeight))];
    }

    /// <summary>True if a crouching fighter at <paramref name="point"/> is in an enemy's sight.</summary>
    public bool InSight(Vec2 point)
    {
        foreach (var eye in _eyes)
        {
            if (eye.Seen(_world, point, _rules))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The straight way from <paramref name="a"/> to <paramref name="b"/>, measured.</summary>
    public WayMeasure Measure(Vec2 a, Vec2 b) => Measure(a, b, double.PositiveInfinity)!.Value;

    /// <summary>
    /// The straight way from <paramref name="a"/> to <paramref name="b"/>, measured; null as soon as more than
    /// <paramref name="allowedMeters"/> of it lies in sight (EW1).
    /// </summary>
    public WayMeasure? Concealed(Vec2 a, Vec2 b, double allowedMeters) => Measure(a, b, allowedMeters);

    private WayMeasure? Measure(Vec2 a, Vec2 b, double allowedMeters)
    {
        var length = a.DistanceTo(b);
        if (length <= Tolerance.Epsilon)
        {
            return default(WayMeasure);
        }

        var steps = Math.Max(1, (int)Math.Ceiling(length / PieceMeters));
        var piece = length / steps;
        var allowed = allowedMeters + Tolerance.Epsilon;
        double exposed = 0, exposedOpen = 0, hiddenOpen = 0;
        for (var s = 0; s < steps; s++)
        {
            var middle = a + ((b - a) * ((s + 0.5) / steps));
            var open = _world.ClassAt(middle.X, middle.Y) != TerrainClass.Forest;
            if (InSight(middle))
            {
                exposed += piece;
                exposedOpen += open ? piece : 0;
                if (exposed > allowed)
                {
                    return null;
                }
            }
            else if (open)
            {
                hiddenOpen += piece;
            }
        }

        return new WayMeasure(length, exposed, exposedOpen, hiddenOpen);
    }
}

/// <summary>
/// A bounding team's concealed routes (backlog 0006 A2g, EW2): the least exposed ways from its team leader over a grid of
/// <see cref="AdvanceRules.SearchGridMeters"/> near the team's place, on ground every member can walk. A step's cost is
/// its length plus <see cref="ExposedWeight"/> times its metres in sight, so a route keeps out of sight where it can and
/// is otherwise as short as it can be.
/// </summary>
/// <remarks>
/// Limits of the search, which keep it quick on open ground: a route stays within its reach of the team's place (and
/// inside the corridor's limits unless lifted, EW5), is at most twice its reach long, and has at most
/// <see cref="AdvanceRules.ExposedShare"/> of <see cref="AdvanceRules.BoundMaxMeters"/> in sight, the most any bound may
/// have (EW1). Deterministic: fixed grid order, ties by node index.
/// </remarks>
internal sealed class TeamRoutes
{
    private const int Unreached = -2;
    private const int Root = -1;

    private static readonly (int Di, int Dj)[] Steps = [(1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)];

    private readonly IWorldQuery _world;
    private readonly Squad _squad;
    private readonly EnemySight _sight;
    private readonly List<MovementProfile> _profiles;
    private readonly double _maxSlope;
    private readonly CliffIndex? _cliffs;
    private readonly Corridor? _corridor;
    private readonly bool _corridorLimits;
    private readonly Vec2 _start;
    private readonly Vec2 _place;
    private readonly double _reach;
    private readonly double _spacing;
    private readonly int _half;
    private readonly int _width;
    private readonly int[] _parent;
    private readonly double[] _cost;
    private readonly WayMeasure[] _measure;
    private readonly double _maxLength;
    private readonly double _maxExposed;

    /// <summary>
    /// The routes of <paramref name="members"/> (in action, in squad order) from their team leader, within
    /// <paramref name="reach"/> of <paramref name="place"/>; inside <paramref name="corridor"/>'s limits when
    /// <paramref name="corridorLimits"/>, and never across its hard boundaries without a squad permit (AC2).
    /// </summary>
    public TeamRoutes(
        Simulation simulation, IWorldQuery world, Squad squad, IReadOnlyList<Unit> members, Vec2 place, double reach,
        Corridor? corridor, bool corridorLimits, EnemySight sight)
    {
        var rules = simulation.Config.SquadDoctrine.Advance;
        var team = squad.Members.First(m => m.UnitId == members[0].Id).Team;
        var leaderId = squad.TeamLeaderId(team) is { } id && members.Any(m => m.Id == id) ? id : members[0].Id;
        LeaderId = leaderId;
        File = [leaderId, .. members.Where(m => m.Id != leaderId).Select(m => m.Id)];
        _world = world;
        _squad = squad;
        _sight = sight;
        _profiles = [.. members.Where(m => m.Profile is not null).Select(m => m.Profile!)];
        _maxSlope = _profiles.Count > 0 ? _profiles.Min(p => p.MaxSlope) : 0;
        _corridor = corridor;
        _corridorLimits = corridorLimits;
        _start = members.First(m => m.Id == leaderId).Position.Xy;
        _place = place;
        _reach = reach;
        _spacing = rules.SearchGridMeters;
        _half = (int)Math.Ceiling((reach + _start.DistanceTo(place)) / _spacing);
        _width = (2 * _half) + 1;
        _parent = Enumerable.Repeat(Unreached, _width * _width).ToArray();
        _cost = Enumerable.Repeat(double.PositiveInfinity, _width * _width).ToArray();
        _measure = new WayMeasure[_width * _width];
        _maxLength = 2 * reach;
        _maxExposed = rules.ExposedShare * rules.BoundMaxMeters;
        ExposedWeight = 2 / Math.Max(rules.ExposedShare, 0.01);
        _cliffs = _profiles.Any(p => !p.CanRappel) ? new CliffIndex(world.Cliffs, _start, (_half + 1) * _spacing) : null;
        if (_profiles.Count == members.Count)
        {
            Explore();
        }
    }

    /// <summary>The team leader, who leads the file.</summary>
    public string LeaderId { get; }

    /// <summary>The file's order: the team leader, then the others in squad order (EW2).</summary>
    public IReadOnlyList<string> File { get; }

    /// <summary>
    /// What a metre in sight costs a route, in metres out of sight: a route as exposed as EW1 allows costs its length plus
    /// twice the bound's progress.
    /// </summary>
    public double ExposedWeight { get; }

    /// <summary>
    /// The way <paramref name="member"/> walks to <paramref name="spot"/> by the team's route, after the point it set out
    /// from, and its measure: straight onto the route (the team leader is on it), along it, and off it straight to the
    /// spot. Null if the route does not come near the spot.
    /// </summary>
    public (List<Vec2> Points, WayMeasure Measure)? WayTo(Unit member, Vec2 spot)
    {
        var x = (spot.X - _start.X) / _spacing;
        var y = (spot.Y - _start.Y) / _spacing;
        var end = -1;
        var endCost = double.PositiveInfinity;
        var tail = default(WayMeasure);
        for (var j = (int)Math.Floor(y) - 1; j <= (int)Math.Ceiling(y) + 1; j++)
        {
            for (var i = (int)Math.Floor(x) - 1; i <= (int)Math.Ceiling(x) + 1; i++)
            {
                if (Math.Abs(i) > _half || Math.Abs(j) > _half || _parent[Node(i, j)] == Unreached)
                {
                    continue;
                }

                var node = Node(i, j);
                var point = Point(node);
                if (point.DistanceTo(spot) > (_spacing * Math.Sqrt(2)) + Tolerance.Epsilon || !Walkable(point, spot))
                {
                    continue;
                }

                var last = _sight.Measure(point, spot);
                var total = _measure[node].Plus(last);
                var cost = total.Length + (ExposedWeight * total.Exposed);
                if (cost < endCost - Tolerance.Epsilon)
                {
                    (end, endCost, tail) = (node, cost, last);
                }
            }
        }

        if (end < 0)
        {
            return null;
        }

        var path = new List<int>();
        for (var n = end; n != Root; n = _parent[n])
        {
            path.Add(n);
        }

        path.Reverse();
        var join = 0;
        var head = default(WayMeasure);
        if (member.Id != LeaderId)
        {
            // Onto the route where it passes nearest, walking straight there.
            var from = member.Position.Xy;
            var nearest = double.PositiveInfinity;
            join = -1;
            for (var k = 0; k < path.Count; k++)
            {
                var distance = from.DistanceTo(Point(path[k]));
                if (distance <= nearest + Tolerance.Epsilon && Walkable(from, Point(path[k])))
                {
                    (join, nearest) = (k, distance);
                }
            }

            if (join < 0)
            {
                return null;
            }

            head = _sight.Measure(from, Point(path[join]));
        }

        var points = new List<Vec2>();
        for (var k = member.Id == LeaderId ? 1 : join; k < path.Count; k++)
        {
            points.Add(Point(path[k]));
        }

        points.Add(spot);
        return (points, head.Plus(_measure[end].Minus(_measure[path[join]])).Plus(tail));
    }

    private void Explore()
    {
        var start = Node(0, 0);
        _parent[start] = Root;
        _cost[start] = 0;
        var done = new bool[_parent.Length];
        var queue = new PriorityQueue<int, (double Cost, int Node)>();
        queue.Enqueue(start, (0, start));
        while (queue.TryDequeue(out var from, out _))
        {
            if (done[from])
            {
                continue;
            }

            done[from] = true;
            var a = Point(from);
            foreach (var (di, dj) in Steps)
            {
                var (i, j) = (I(from) + di, J(from) + dj);
                if (Math.Abs(i) > _half || Math.Abs(j) > _half)
                {
                    continue;
                }

                var to = Node(i, j);
                var b = Point(to);
                if (done[to] || !Allowed(b) || !CanStep(a, b, di, dj))
                {
                    continue;
                }

                var measure = _measure[from].Plus(_sight.Measure(a, b));
                if (measure.Length > _maxLength + Tolerance.Epsilon || measure.Exposed > _maxExposed + Tolerance.Epsilon)
                {
                    continue;
                }

                var cost = measure.Length + (ExposedWeight * measure.Exposed);
                if (cost < _cost[to] - Tolerance.Epsilon)
                {
                    _cost[to] = cost;
                    _parent[to] = from;
                    _measure[to] = measure;
                    queue.Enqueue(to, (cost, to));
                }
            }
        }
    }

    private bool Allowed(Vec2 point) =>
        _world.IsInside(point.X, point.Y) && point.DistanceTo(_place) <= _reach + Tolerance.Epsilon &&
        (!_corridorLimits || _corridor is null ||
            Segments.DistanceToPolyline(point, _corridor.Centerline) <= _corridor.OuterLimit + Tolerance.Epsilon);

    private bool Passable(Vec2 point) => _profiles.All(p => p.BaseSpeed(_world.ClassAt(point.X, point.Y)) > 0);

    private bool CanStep(Vec2 a, Vec2 b, int di, int dj) =>
        // A diagonal step may not cut the corner of an impassable cell.
        (di == 0 || dj == 0 || (Passable(a + new Vec2(di * _spacing, 0)) && Passable(a + new Vec2(0, dj * _spacing)))) &&
        Walkable(a, b);

    /// <summary>
    /// True if every member can walk straight from <paramref name="a"/> to <paramref name="b"/>: passable, no slope too
    /// steep (sampled every metre, as a bound's straight way), no cliff it cannot rappel down, no unpermitted crossing of
    /// the corridor's hard boundaries. The forest edge does not stop a bound (AB3).
    /// </summary>
    private bool Walkable(Vec2 a, Vec2 b)
    {
        var samples = Math.Max(1, (int)Math.Ceiling(a.DistanceTo(b)));
        var previous = a;
        double? previousHeight = null; // the start's ground is looked up only once the first sample is passable
        for (var s = 1; s <= samples; s++)
        {
            var point = a + ((b - a) * ((double)s / samples));
            if (!Passable(point))
            {
                return false;
            }

            var height = _world.GroundHeight(point.X, point.Y);
            previousHeight ??= _world.GroundHeight(previous.X, previous.Y);
            if (Math.Abs(height - previousHeight.Value) / previous.DistanceTo(point) > _maxSlope)
            {
                return false;
            }

            previous = point;
            previousHeight = height;
        }

        if (_cliffs is not null && _cliffs.Crosses(a, b))
        {
            return false;
        }

        return _corridor?.HardBoundaries.All(boundary => Segments.FirstIntersection(a, b, boundary.Line) is not { } crossing ||
            _squad.Permits.Any(p => p.Covers(boundary.Id, crossing))) ?? true;
    }

    private Vec2 Point(int node) => _start + new Vec2(I(node) * _spacing, J(node) * _spacing);

    private int I(int node) => (node % _width) - _half;

    private int J(int node) => (node / _width) - _half;

    private int Node(int i, int j) => i + _half + ((j + _half) * _width);
}

/// <summary>
/// A squad leader's search for concealed bounds (backlog 0006 A2g, EW1–EW3), made once per decision: the enemies' sight,
/// each team's routes, explored when first needed, and the ways to each line of spots looked at.
/// </summary>
/// <param name="sight">The ground in the known enemies' sight.</param>
/// <param name="reach">How far from a team's place its route may go: <see cref="AdvanceRules.BoundMaxMeters"/>, or
/// <see cref="AdvanceRules.DetourMaxMeters"/> with the platoon leader's leave (EW5).</param>
/// <param name="corridorLimits">True if a route stays inside the corridor's limits (not with that leave).</param>
/// <param name="progress">How far along the advance's axis a point lies.</param>
internal sealed class ConcealedSearch(EnemySight sight, double reach, bool corridorLimits, Func<Vec2, double> progress)
{
    private readonly SortedDictionary<string, TeamRoutes> _routes = new(StringComparer.Ordinal);

    // The ways to a line of spots, by team and middle: the search looks at each line twice (AD5). Looked up, never iterated.
    private readonly Dictionary<(string Team, Vec2 Middle), (SortedDictionary<string, WayMeasure> Measures, TeamRoute? Route)?> _ways = [];

    /// <summary>
    /// The members' ways to <paramref name="spots"/>, a line whose middle is <paramref name="middle"/>, if each lies in sight
    /// for at most <see cref="AdvanceRules.ExposedShare"/> of the bound's progress along the axis, from the team's place
    /// <paramref name="place"/> to the middle (EW1): straight when every straight way does (and <paramref name="straight"/>
    /// lets the member walk it), otherwise by the team's concealed route, in file (EW2), which keeps within its reach of the
    /// team's place. Null if neither.
    /// </summary>
    [SuppressMessage("ApiDesign", "RS0030:Do not use banned APIs", Justification = "_ways is looked up by key, never iterated (ADR 0005).")]
    public (SortedDictionary<string, WayMeasure> Measures, TeamRoute? Route)? Ways(
        Simulation simulation, IWorldQuery world, Squad squad, IReadOnlyList<Unit> members, IReadOnlyDictionary<string, Vec2> spots,
        Vec2 place, Vec2 middle, Corridor? corridor, Func<Unit, Vec2, bool> straight)
    {
        var key = (string.Join(",", members.Select(m => m.Id)), middle);
        if (!_ways.TryGetValue(key, out var ways))
        {
            ways = Find(simulation, world, squad, members, spots, place, middle, corridor, straight);
            _ways[key] = ways;
        }

        return ways;
    }

    private (SortedDictionary<string, WayMeasure> Measures, TeamRoute? Route)? Find(
        Simulation simulation, IWorldQuery world, Squad squad, IReadOnlyList<Unit> members, IReadOnlyDictionary<string, Vec2> spots,
        Vec2 place, Vec2 middle, Corridor? corridor, Func<Unit, Vec2, bool> straight)
    {
        var share = simulation.Config.SquadDoctrine.Advance.ExposedShare;
        var allowed = share * Math.Max(0, progress(middle) - progress(place));
        var measures = new SortedDictionary<string, WayMeasure>(StringComparer.Ordinal);
        foreach (var member in members)
        {
            if (sight.Concealed(member.Position.Xy, spots[member.Id], allowed) is not { } measure || !straight(member, spots[member.Id]))
            {
                measures.Clear();
                break;
            }

            measures[member.Id] = measure;
        }

        if (measures.Count == members.Count)
        {
            return (measures, null);
        }

        var team = string.Join(",", members.Select(m => m.Id));
        if (!_routes.TryGetValue(team, out var routes))
        {
            routes = new TeamRoutes(simulation, world, squad, members, place, reach, corridor, corridorLimits, sight);
            _routes[team] = routes;
        }

        var ways = new SortedDictionary<string, IReadOnlyList<Vec2>>(StringComparer.Ordinal);
        foreach (var id in routes.File)
        {
            var member = members.First(m => m.Id == id);
            if (routes.WayTo(member, spots[id]) is not { } way || way.Measure.Exposed > allowed + Tolerance.Epsilon)
            {
                return null;
            }

            ways[id] = way.Points;
            measures[id] = way.Measure;
        }

        return (measures, new TeamRoute(ways, routes.File));
    }
}
