using Twin.Sim.Geometry;

namespace Twin.Sim.Orders;

/// <summary>
/// The ground a fighter may take a defensive position in (backlog 0007): a circle or a rectangle in map coordinates.
/// Create one with <see cref="Circle"/> or <see cref="Rectangle"/>.
/// </summary>
public abstract record DefenceArea
{
    private protected DefenceArea()
    {
    }

    /// <summary>The area's centre.</summary>
    public abstract Vec2 Centre { get; }

    /// <summary>A circle of <paramref name="radiusMeters"/> around <paramref name="centre"/>.</summary>
    public static DefenceArea Circle(Vec2 centre, double radiusMeters) => new CircleArea(centre, radiusMeters);

    /// <summary>A rectangle between its south-west and north-east corners (edges included).</summary>
    public static DefenceArea Rectangle(Vec2 southWest, Vec2 northEast) => new RectangleArea(southWest, northEast);

    /// <summary>True if <paramref name="point"/> lies in the area, its edge included.</summary>
    public abstract bool Contains(Vec2 point);

    /// <summary>How far <paramref name="point"/> lies outside the area, in metres; 0 inside it.</summary>
    internal abstract double DistanceOutside(Vec2 point);

    /// <summary>True if the area has finite values and a positive size.</summary>
    internal abstract bool IsValid { get; }

    /// <summary>The smallest axis-aligned rectangle that holds the area.</summary>
    internal abstract (Vec2 SouthWest, Vec2 NorthEast) Bounds { get; }

    /// <summary>Adds the area's kind and every field to the state hash.</summary>
    internal abstract void AddTo(StateHasher hash);

    private static bool Finite(Vec2 p) => double.IsFinite(p.X) && double.IsFinite(p.Y);

    private sealed record CircleArea(Vec2 Middle, double RadiusMeters) : DefenceArea
    {
        public override Vec2 Centre => Middle;

        internal override bool IsValid => Finite(Middle) && double.IsFinite(RadiusMeters) && RadiusMeters > 0;

        internal override (Vec2 SouthWest, Vec2 NorthEast) Bounds =>
            (new Vec2(Middle.X - RadiusMeters, Middle.Y - RadiusMeters), new Vec2(Middle.X + RadiusMeters, Middle.Y + RadiusMeters));

        public override bool Contains(Vec2 point) => point.DistanceTo(Middle) <= RadiusMeters + Tolerance.Epsilon;

        internal override double DistanceOutside(Vec2 point) => Math.Max(0, point.DistanceTo(Middle) - RadiusMeters);

        internal override void AddTo(StateHasher hash)
        {
            hash.Add(nameof(CircleArea));
            hash.Add(Middle);
            hash.Add(RadiusMeters);
        }
    }

    private sealed record RectangleArea(Vec2 SouthWest, Vec2 NorthEast) : DefenceArea
    {
        public override Vec2 Centre => new((SouthWest.X + NorthEast.X) / 2, (SouthWest.Y + NorthEast.Y) / 2);

        internal override bool IsValid =>
            Finite(SouthWest) && Finite(NorthEast) && NorthEast.X > SouthWest.X && NorthEast.Y > SouthWest.Y;

        internal override (Vec2 SouthWest, Vec2 NorthEast) Bounds => (SouthWest, NorthEast);

        public override bool Contains(Vec2 point) =>
            point.X >= SouthWest.X - Tolerance.Epsilon && point.X <= NorthEast.X + Tolerance.Epsilon &&
            point.Y >= SouthWest.Y - Tolerance.Epsilon && point.Y <= NorthEast.Y + Tolerance.Epsilon;

        internal override double DistanceOutside(Vec2 point)
        {
            var dx = Math.Max(0, Math.Max(SouthWest.X - point.X, point.X - NorthEast.X));
            var dy = Math.Max(0, Math.Max(SouthWest.Y - point.Y, point.Y - NorthEast.Y));
            return Math.Sqrt((dx * dx) + (dy * dy));
        }

        internal override void AddTo(StateHasher hash)
        {
            hash.Add(nameof(RectangleArea));
            hash.Add(SouthWest);
            hash.Add(NorthEast);
        }
    }
}
