using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.World;

namespace Twin.Sim.Decisions;

/// <summary>
/// The square grid around a start point and a breadth-first walk over it, for an agent that moves with a
/// <see cref="MovementProfile"/> (the drill's searches, backlog 0003; firing positions, 0005; defence positions, 0007). Leaving forest needs one of
/// <c>permits</c> (the drill has none; a squad member in contact carries its squad's, backlog 0005).
/// </summary>
internal sealed class SearchGrid
{
    private static readonly (int Di, int Dj)[] Steps = [(1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)];

    private readonly IWorldQuery _world;
    private readonly MovementProfile _profile;
    private readonly double _spacing;
    private readonly double _radius;
    private readonly IReadOnlyList<IReadOnlyList<Vec2>> _boundaries;
    private readonly int _half;
    private readonly int _width;
    private readonly int[] _parent;
    private readonly IReadOnlyList<Corridors.CrossingPermit> _permits;

    public SearchGrid(
        IWorldQuery world, Vec2 start, MovementProfile profile, double spacing, double radius, IReadOnlyList<IReadOnlyList<Vec2>> boundaries,
        IReadOnlyList<Corridors.CrossingPermit>? permits = null, (Vec2 Min, Vec2 Max)? box = null)
    {
        _permits = permits ?? [];
        _box = box;
        _world = world;
        _profile = profile;
        _spacing = spacing;
        _radius = radius;
        _boundaries = boundaries;
        _half = (int)Math.Floor(radius / spacing);
        _width = (2 * _half) + 1;
        _parent = Enumerable.Repeat(Unvisited, _width * _width).ToArray();
        Start = start;
        _cliffs = !profile.CanRappel ? new CliffIndex(world.Cliffs, Start, (_half + 1) * spacing) : null;
    }

    private readonly CliffIndex? _cliffs;

    /// <summary>If set, the walk stays inside this box as well as the radius.</summary>
    private readonly (Vec2 Min, Vec2 Max)? _box;

    private const int Unvisited = -2;
    private const int Root = -1;

    public Vec2 Start { get; }

    /// <summary>The distance between neighbouring grid points.</summary>
    public double Spacing => _spacing;

    public Vec2 Point(int node) => Start + new Vec2(I(node) * _spacing, J(node) * _spacing);

    /// <summary>Visits every point reachable from the start within the radius.</summary>
    public void Explore()
    {
        var start = Node(0, 0);
        _parent[start] = Root;
        var queue = new List<int> { start };
        for (var head = 0; head < queue.Count; head++)
        {
            var from = queue[head];
            foreach (var (di, dj) in Steps)
            {
                var (i, j) = (I(from) + di, J(from) + dj);
                if (Math.Abs(i) > _half || Math.Abs(j) > _half || Math.Sqrt((i * i) + (j * j)) * _spacing > _radius + Tolerance.Epsilon)
                {
                    continue;
                }

                var to = Node(i, j);
                if (_box is { } box && !Inside(box, Point(to)))
                {
                    continue;
                }

                if (_parent[to] != Unvisited || !CanStep(from, to, di, dj))
                {
                    continue;
                }

                _parent[to] = from;
                queue.Add(to);
            }
        }
    }

    /// <summary>Reached points, nearest to the start first (straight distance), ties by grid order.</summary>
    public IEnumerable<int> Reached()
    {
        if (_width > CachedWidthMax)
        {
            return Enumerable.Range(0, _parent.Length)
                .Where(n => _parent[n] != Unvisited)
                .OrderBy(n => Math.Sqrt((I(n) * I(n)) + (J(n) * J(n))))
                .ThenBy(n => n);
        }

        int[]? order;
        lock (NearestFirst)
        {
            if (!NearestFirst.TryGetValue(_width, out order))
            {
                order = Order(_width);
                NearestFirst.Add(_width, order);
            }
        }

        return order.Where(n => _parent[n] != Unvisited);
    }

    /// <summary>
    /// The widest grid whose order <see cref="Reached"/> keeps: the drill's and the defence's usual searches. Wider ones,
    /// whose width depends on how far a defence area lies, are sorted on each call, so the kept orders never take more
    /// than about 2 MB.
    /// </summary>
    private const int CachedWidthMax = 151;

    /// <summary>
    /// Every node of a grid <paramref name="width"/> nodes wide, nearest to the start first (straight distance), ties by
    /// grid order: the order depends on the width alone.
    /// </summary>
    private static int[] Order(int width)
    {
        var half = (width - 1) / 2;
        int I(int node) => (node % width) - half;
        int J(int node) => (node / width) - half;
        return [.. Enumerable.Range(0, width * width).OrderBy(n => Math.Sqrt((I(n) * I(n)) + (J(n) * J(n)))).ThenBy(n => n)];
    }

    // The order of every grid width up to CachedWidthMax met so far, shared by every simulation, so locked: tests run
    // them in parallel. Looked up, never iterated; no one writes to a kept order.
    private static readonly SortedDictionary<int, int[]> NearestFirst = [];

    /// <summary>The route from the agent's position through the grid to the node.</summary>
    public List<Vec2> RouteTo(int node)
    {
        var points = new List<Vec2>();
        for (var n = node; n != Root; n = _parent[n])
        {
            points.Add(Point(n));
        }

        points.Reverse();
        return points;
    }

    private static bool Inside((Vec2 Min, Vec2 Max) box, Vec2 p) =>
        p.X >= box.Min.X && p.Y >= box.Min.Y && p.X <= box.Max.X && p.Y <= box.Max.Y;

    private int I(int node) => (node % _width) - _half;

    private int J(int node) => (node / _width) - _half;

    private int Node(int i, int j) => i + _half + ((j + _half) * _width);

    private bool Passable(Vec2 p) =>
        _world.IsInside(p.X, p.Y) && _profile.BaseSpeed(_world.ClassAt(p.X, p.Y)) > 0;

    private bool CanStep(int from, int to, int di, int dj)
    {
        var a = Point(from);
        var b = Point(to);
        if (!Passable(b))
        {
            return false;
        }

        // A diagonal step may not cut the corner of an impassable cell.
        if (di != 0 && dj != 0 && (!Passable(a + new Vec2(di * _spacing, 0)) || !Passable(a + new Vec2(0, dj * _spacing))))
        {
            return false;
        }

        return MayCross(a, b);
    }

    /// <summary>
    /// True if the agent may step from the grid point <paramref name="from"/> straight onto <paramref name="to"/>, a
    /// point off the grid a step or so away (backlog 0014: a pit's centre), by the rules of a step on the grid: onto
    /// passable ground, cutting no corner of an impassable cell, out of forest only with a permit, no steeper than the
    /// agent's slope limit, over no cliff and no boundary.
    /// </summary>
    public bool CanStepOff(int from, Vec2 to)
    {
        var a = Point(from);
        var d = to - a;
        if (!Passable(to) || (d.X != 0 && d.Y != 0 && (!Passable(a + new Vec2(d.X, 0)) || !Passable(a + new Vec2(0, d.Y)))))
        {
            return false;
        }

        return MayCross(a, to);
    }

    /// <summary>The rules of a step from <paramref name="a"/> to <paramref name="b"/> past the ground itself.</summary>
    private bool MayCross(Vec2 a, Vec2 b)
    {
        // ADR 0009: leaving forest crosses a hard boundary, and the drill has no permit for it.
        if (_world.ClassAt(a.X, a.Y) == TerrainClass.Forest && _world.ClassAt(b.X, b.Y) != TerrainClass.Forest &&
            !_permits.Any(p => p.Covers(Corridors.HardBoundary.ForestEdgeId, b)))
        {
            return false;
        }

        var profile = _profile;
        var slope = Math.Abs(_world.GroundHeight(b.X, b.Y) - _world.GroundHeight(a.X, a.Y)) / a.DistanceTo(b);
        if (slope > profile.MaxSlope)
        {
            return false;
        }

        if (_cliffs is not null && _cliffs.Crosses(a, b))
        {
            return false;
        }

        return _boundaries.All(line => Segments.FirstIntersection(a, b, line) is null);
    }
}

/// <summary>
/// The cliff segments near the grid, binned into squares, so a step is tested only against the cliffs around it
/// instead of every cliff of the map. Same answer as testing every cliff: a crossing point lies inside both
/// segments' bounds, so a segment outside the step's bins cannot cross it.
/// </summary>
internal sealed class CliffIndex
{
    private const double BinMeters = 16;
    private const double Margin = 1e-6;

    private readonly List<(Vec2 A, Vec2 B)> _segments = [];
    private readonly List<int>[] _bins;
    private readonly Vec2 _origin;
    private readonly int _count;

    public CliffIndex(IReadOnlyList<IReadOnlyList<Vec2>> cliffs, Vec2 centre, double halfSide)
    {
        _origin = centre - new Vec2(halfSide, halfSide);
        _count = (int)Math.Ceiling(2 * halfSide / BinMeters) + 1;
        _bins = new List<int>[_count * _count];
        foreach (var cliff in cliffs)
        {
            for (var i = 0; i + 1 < cliff.Count; i++)
            {
                var (a, b) = (cliff[i], cliff[i + 1]);
                if (!TryBins(a, b, out var x0, out var y0, out var x1, out var y1))
                {
                    continue; // wholly outside the grid
                }

                var index = _segments.Count;
                _segments.Add((a, b));
                for (var y = y0; y <= y1; y++)
                {
                    for (var x = x0; x <= x1; x++)
                    {
                        (_bins[x + (y * _count)] ??= []).Add(index);
                    }
                }
            }
        }
    }

    /// <summary>True if the step from <paramref name="a"/> to <paramref name="b"/> crosses a cliff.</summary>
    public bool Crosses(Vec2 a, Vec2 b)
    {
        if (_segments.Count == 0 || !TryBins(a, b, out var x0, out var y0, out var x1, out var y1))
        {
            return false;
        }

        for (var y = y0; y <= y1; y++)
        {
            for (var x = x0; x <= x1; x++)
            {
                if (_bins[x + (y * _count)] is not { } bin)
                {
                    continue;
                }

                foreach (var index in bin)
                {
                    var (p, q) = _segments[index];
                    if (Segments.Intersection(a, b, p, q) is not null)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary>The bins the bounds of a segment overlap, clamped to the index; false if it lies wholly outside.</summary>
    private bool TryBins(Vec2 a, Vec2 b, out int x0, out int y0, out int x1, out int y1)
    {
        x0 = Bin(Math.Min(a.X, b.X) - Margin - _origin.X);
        y0 = Bin(Math.Min(a.Y, b.Y) - Margin - _origin.Y);
        x1 = Bin(Math.Max(a.X, b.X) + Margin - _origin.X);
        y1 = Bin(Math.Max(a.Y, b.Y) + Margin - _origin.Y);
        if (x1 < 0 || y1 < 0 || x0 >= _count || y0 >= _count)
        {
            return false;
        }

        (x0, y0) = (Math.Max(x0, 0), Math.Max(y0, 0));
        (x1, y1) = (Math.Min(x1, _count - 1), Math.Min(y1, _count - 1));
        return true;
    }

    private static int Bin(double offset) => (int)Math.Floor(offset / BinMeters);
}
