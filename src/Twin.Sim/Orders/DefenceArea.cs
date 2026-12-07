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

    /// <summary>
    /// How far the area reaches along the unit vector <paramref name="direction"/>, measured from <see cref="Centre"/>:
    /// from the far side behind the centre (negative) to the far side ahead of it.
    /// </summary>
    internal abstract (double From, double To) Extent(Vec2 direction);

    /// <summary>
    /// The part of this area between <paramref name="fromMeters"/> and <paramref name="toMeters"/> along the unit vector
    /// <paramref name="direction"/>, measured from <see cref="Centre"/>: a team's slice of a squad's area (backlog 0009).
    /// </summary>
    internal DefenceArea Between(Vec2 direction, double fromMeters, double toMeters) => new SliceArea(this, direction, fromMeters, toMeters);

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

        internal override (double From, double To) Extent(Vec2 direction) => (-RadiusMeters, RadiusMeters);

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

        internal override (double From, double To) Extent(Vec2 direction)
        {
            var half = (Math.Abs(direction.X) * (NorthEast.X - SouthWest.X) / 2) + (Math.Abs(direction.Y) * (NorthEast.Y - SouthWest.Y) / 2);
            return (-half, half);
        }

        internal override void AddTo(StateHasher hash)
        {
            hash.Add(nameof(RectangleArea));
            hash.Add(SouthWest);
            hash.Add(NorthEast);
        }
    }

    private sealed record SliceArea(DefenceArea Whole, Vec2 Direction, double FromMeters, double ToMeters) : DefenceArea
    {
        public override Vec2 Centre => Whole.Centre + (Direction * ((FromMeters + ToMeters) / 2));

        internal override bool IsValid =>
            Whole.IsValid && Finite(Direction) && double.IsFinite(FromMeters) && double.IsFinite(ToMeters) && ToMeters > FromMeters;

        // The part of the whole area's bounds that lies in the band: a member's search walks no farther than its slice
        // needs, which matters in a large area (stage D3).
        internal override (Vec2 SouthWest, Vec2 NorthEast) Bounds
        {
            get
            {
                var (southWest, northEast) = Whole.Bounds;
                List<Vec2> corners = [southWest, new Vec2(northEast.X, southWest.Y), northEast, new Vec2(southWest.X, northEast.Y)];
                var inBand = Clip(Clip(corners, FromMeters, keepAbove: true), ToMeters, keepAbove: false);
                return inBand.Count == 0
                    ? (southWest, northEast)
                    : (new Vec2(inBand.Min(c => c.X), inBand.Min(c => c.Y)), new Vec2(inBand.Max(c => c.X), inBand.Max(c => c.Y)));
            }
        }

        /// <summary>
        /// The part of the convex polygon <paramref name="corners"/> on one side of the line across
        /// <see cref="Direction"/> at <paramref name="meters"/> from the whole area's centre.
        /// </summary>
        private List<Vec2> Clip(List<Vec2> corners, double meters, bool keepAbove)
        {
            double Side(Vec2 p) => keepAbove ? (p - Whole.Centre).Dot(Direction) - meters : meters - (p - Whole.Centre).Dot(Direction);
            var kept = new List<Vec2>(corners.Count + 2);
            for (var i = 0; i < corners.Count; i++)
            {
                var a = corners[i];
                var b = corners[(i + 1) % corners.Count];
                var (sideA, sideB) = (Side(a), Side(b));
                if (sideA >= 0)
                {
                    kept.Add(a);
                }

                if ((sideA > 0 && sideB < 0) || (sideA < 0 && sideB > 0))
                {
                    kept.Add(a + ((b - a) * (sideA / (sideA - sideB))));
                }
            }

            return kept;
        }

        public override bool Contains(Vec2 point) => Whole.Contains(point) && OutsideBand(point) <= Tolerance.Epsilon;

        internal override double DistanceOutside(Vec2 point) => Math.Max(Whole.DistanceOutside(point), OutsideBand(point));

        internal override (double From, double To) Extent(Vec2 direction) => Whole.Extent(direction);

        internal override void AddTo(StateHasher hash)
        {
            hash.Add(nameof(SliceArea));
            Whole.AddTo(hash);
            hash.Add(Direction);
            hash.Add(FromMeters);
            hash.Add(ToMeters);
        }

        /// <summary>How far <paramref name="point"/> lies outside the band between the slice's two edges; 0 inside it.</summary>
        private double OutsideBand(Vec2 point)
        {
            var along = (point - Whole.Centre).Dot(Direction);
            return Math.Max(0, Math.Max(FromMeters - along, along - ToMeters));
        }
    }
}
