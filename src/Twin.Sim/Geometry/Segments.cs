namespace Twin.Sim.Geometry;

/// <summary>2D segment and polyline geometry for corridors and boundaries.</summary>
public static class Segments
{
    /// <summary>Shortest distance from a point to a polyline (a single point counts as a polyline).</summary>
    public static double DistanceToPolyline(Vec2 point, IReadOnlyList<Vec2> polyline)
    {
        ArgumentNullException.ThrowIfNull(polyline);
        if (polyline.Count == 1)
        {
            return point.DistanceTo(polyline[0]);
        }

        var best = double.PositiveInfinity;
        for (var i = 0; i + 1 < polyline.Count; i++)
        {
            best = Math.Min(best, DistanceToSegment(point, polyline[i], polyline[i + 1]));
        }

        return best;
    }

    /// <summary>
    /// True if every point of the segment <paramref name="from"/>–<paramref name="to"/> is within <paramref name="radius"/>
    /// of <paramref name="polyline"/> (a nanometre of tolerance for points on the limit). Exact, unlike sampling: round
    /// the inside of a bend the segment can leave the limit and come back between two samples.
    /// </summary>
    public static bool StaysWithin(Vec2 from, Vec2 to, IReadOnlyList<Vec2> polyline, double radius)
    {
        ArgumentNullException.ThrowIfNull(polyline);
        var limit = radius + Tolerance.Epsilon;
        var spans = new List<(double Low, double High)>();
        for (var i = 0; i < polyline.Count; i++)
        {
            var span = i + 1 < polyline.Count || polyline.Count == 1
                ? WithinSegment(from, to, polyline[i], polyline[Math.Min(i + 1, polyline.Count - 1)], limit)
                : null;
            if (span is { } found)
            {
                spans.Add(found);
            }
        }

        spans.Sort((x, y) => x.Low.CompareTo(y.Low));
        var covered = 0.0;
        foreach (var (low, high) in spans)
        {
            if (low > covered + Tolerance.Epsilon)
            {
                break;
            }

            covered = Math.Max(covered, high);
        }

        return covered >= 1 - Tolerance.Epsilon;
    }

    /// <summary>
    /// The parameters t in [0, 1] for which from + t (to − from) is within <paramref name="radius"/> of the segment a–b,
    /// or null. The region is convex (a capsule), so they form one interval: the union of what the band along a–b and
    /// the discs round a and b each cut from the line.
    /// </summary>
    private static (double Low, double High)? WithinSegment(Vec2 from, Vec2 to, Vec2 a, Vec2 b, double radius)
    {
        var direction = to - from;
        var low = double.PositiveInfinity;
        var high = double.NegativeInfinity;

        void Add((double Low, double High)? span)
        {
            if (span is { } s && Math.Max(s.Low, 0) <= Math.Min(s.High, 1))
            {
                low = Math.Min(low, Math.Max(s.Low, 0));
                high = Math.Max(high, Math.Min(s.High, 1));
            }
        }

        Add(InDisc(from, direction, a, radius));
        Add(InDisc(from, direction, b, radius));
        var ab = b - a;
        var length = ab.Length;
        if (length > 0)
        {
            var along = ab * (1 / length);
            var across = new Vec2(-along.Y, along.X);
            var offset = from - a;
            var band = Clip((0, 1), offset.Dot(along), direction.Dot(along), 0, length);
            Add(band is { } inBand ? Clip(inBand, offset.Dot(across), direction.Dot(across), -radius, radius) : null);
        }

        return low <= high ? (low, high) : null;
    }

    /// <summary>The t in <paramref name="span"/> with <paramref name="min"/> ≤ start + t·rate ≤ <paramref name="max"/>, or null.</summary>
    private static (double Low, double High)? Clip((double Low, double High) span, double start, double rate, double min, double max)
    {
        if (rate == 0)
        {
            return start >= min && start <= max ? span : null;
        }

        var (t1, t2) = ((min - start) / rate, (max - start) / rate);
        var low = Math.Max(span.Low, Math.Min(t1, t2));
        var high = Math.Min(span.High, Math.Max(t1, t2));
        return low <= high ? (low, high) : null;
    }

    /// <summary>The t with |from + t·direction − center| ≤ radius, or null.</summary>
    private static (double Low, double High)? InDisc(Vec2 from, Vec2 direction, Vec2 center, double radius)
    {
        var offset = from - center;
        var a = direction.Dot(direction);
        var b = 2 * offset.Dot(direction);
        var c = offset.Dot(offset) - (radius * radius);
        if (a == 0)
        {
            return c <= 0 ? (0, 1) : null;
        }

        var discriminant = (b * b) - (4 * a * c);
        if (discriminant < 0)
        {
            return null;
        }

        var root = Math.Sqrt(discriminant);
        return ((-b - root) / (2 * a), (-b + root) / (2 * a));
    }

    /// <summary>Shortest distance from a point to the segment a–b.</summary>
    public static double DistanceToSegment(Vec2 point, Vec2 a, Vec2 b)
    {
        var ab = b - a;
        var lengthSquared = ab.Dot(ab);
        var t = lengthSquared == 0 ? 0 : Math.Clamp((point - a).Dot(ab) / lengthSquared, 0, 1);
        return point.DistanceTo(a + (ab * t));
    }

    /// <summary>
    /// Where segment p1–p2 meets segment q1–q2, touching included (an end point on the other segment counts), or null.
    /// Collinear overlaps return the first overlapping point of p1–p2. Conservative on purpose: a route that only
    /// touches a hard boundary is treated as crossing it.
    /// </summary>
    public static Vec2? Intersection(Vec2 p1, Vec2 p2, Vec2 q1, Vec2 q2)
    {
        var d1 = Cross(q1, q2, p1);
        var d2 = Cross(q1, q2, p2);
        var d3 = Cross(p1, p2, q1);
        var d4 = Cross(p1, p2, q2);

        if (((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0)))
        {
            return p1 + ((p2 - p1) * (d1 / (d1 - d2)));
        }

        if (d1 == 0 && OnSegment(q1, q2, p1))
        {
            return p1;
        }

        if (d3 == 0 && OnSegment(p1, p2, q1))
        {
            return q1;
        }

        if (d4 == 0 && OnSegment(p1, p2, q2))
        {
            return q2;
        }

        if (d2 == 0 && OnSegment(q1, q2, p2))
        {
            return p2;
        }

        return null;
    }

    /// <summary>The first point where segment a–b meets the polyline, or null.</summary>
    public static Vec2? FirstIntersection(Vec2 a, Vec2 b, IReadOnlyList<Vec2> polyline)
    {
        ArgumentNullException.ThrowIfNull(polyline);
        Vec2? best = null;
        var bestDistance = double.PositiveInfinity;
        for (var i = 0; i + 1 < polyline.Count; i++)
        {
            if (Intersection(a, b, polyline[i], polyline[i + 1]) is { } hit && a.DistanceTo(hit) < bestDistance)
            {
                best = hit;
                bestDistance = a.DistanceTo(hit);
            }
        }

        return best;
    }

    private static double Cross(Vec2 origin, Vec2 a, Vec2 b) =>
        ((a.X - origin.X) * (b.Y - origin.Y)) - ((a.Y - origin.Y) * (b.X - origin.X));

    private static bool OnSegment(Vec2 a, Vec2 b, Vec2 p) =>
        p.X >= Math.Min(a.X, b.X) && p.X <= Math.Max(a.X, b.X) && p.Y >= Math.Min(a.Y, b.Y) && p.Y <= Math.Max(a.Y, b.Y);
}
