using Twin.Sim.Corridors;
using Twin.Sim.Geometry;
using Twin.Sim.World;

namespace Twin.Sim.Movement;

/// <summary>
/// How an agent type moves (spec v0.1, "Liikemalli"): base speed per terrain class, the steepest slope it can take and
/// its eye height above the ground. Water and buildings are impassable.
/// </summary>
/// <param name="RoadMps">Base speed on roads, m/s.</param>
/// <param name="OpenMps">Base speed on open land, m/s.</param>
/// <param name="FieldMps">Base speed on fields, m/s.</param>
/// <param name="ForestMps">Base speed in forest, m/s.</param>
/// <param name="BogMps">Base speed on bog, m/s.</param>
/// <param name="MaxSlope">Steepest passable slope, rise over run, up or down.</param>
/// <param name="EyeHeightMeters">Eye height above the ground.</param>
/// <param name="CanRappel">
/// True if the unit can rappel: it may cross cliff lines, up or down, whatever the slope there (docs/adr/0010).
/// </param>
public sealed record MovementProfile(
    double RoadMps, double OpenMps, double FieldMps, double ForestMps, double BogMps, double MaxSlope, double EyeHeightMeters,
    bool CanRappel = false)
{
    /// <summary>Spec v0.1 starting values for walking infantry in full kit, standing.</summary>
    public static MovementProfile Infantry { get; } = new(
        RoadMps: 1.5, OpenMps: 1.3, FieldMps: 1.2, ForestMps: 0.9, BogMps: 0.6, MaxSlope: 0.8, EyeHeightMeters: 1.6);

    /// <summary>The fastest base speed of any class.</summary>
    public double MaxBaseSpeed => Math.Max(Math.Max(Math.Max(RoadMps, OpenMps), Math.Max(FieldMps, ForestMps)), BogMps);

    /// <summary>Base speed on a terrain class; 0 for impassable classes (water, building).</summary>
    public double BaseSpeed(TerrainClass terrain) => terrain switch
    {
        TerrainClass.Road => RoadMps,
        TerrainClass.Open => OpenMps,
        TerrainClass.Field => FieldMps,
        TerrainClass.Forest => ForestMps,
        TerrainClass.Bog => BogMps,
        TerrainClass.Water or TerrainClass.Building => 0,
        _ => throw new ArgumentOutOfRangeException(nameof(terrain), terrain, null),
    };

    /// <summary>
    /// The slowest speed a move between two points gets, m/s. It keeps the travel time finite on a move between two
    /// impassable cells, where the mean base speed is 0. The pathfinder does not need it: it only expands cells with a
    /// base speed above 0.
    /// </summary>
    public const double MinimumSpeedMps = 0.01;

    // Tobler's hiking function: speed falls off as exp(−ToblerDecay · |S + ToblerOffset|).
    private const double ToblerDecay = 3.5;
    private const double ToblerOffset = 0.05;

    /// <summary>
    /// Relative speed on a slope from Tobler's hiking function, 1 on flat ground: exp(−3.5|S + 0.05|) / exp(−3.5 · 0.05),
    /// where S is dz/ds in the direction of travel, uphill positive.
    /// </summary>
    public static double SlopeFactor(double slope) =>
        Math.Exp((-ToblerDecay * Math.Abs(slope + ToblerOffset)) + (ToblerDecay * ToblerOffset));

    /// <summary>
    /// Speed along a move with this slope, for this profile: the slope factor with the slope clamped to the limit, so a
    /// rappelled cliff costs as much as the steepest slope the unit could walk.
    /// </summary>
    public double SlopeSpeedFactor(double slope) => SlopeFactor(Math.Clamp(slope, -MaxSlope, MaxSlope));

    /// <summary>Largest value <see cref="SlopeFactor"/> can take (at a gentle 5 % descent).</summary>
    public static double MaxSlopeFactor => SlopeFactor(-ToblerOffset);

    /// <summary>
    /// Walking speed for a move from <paramref name="a"/> to <paramref name="b"/>: the mean base speed of the two
    /// points' terrain (the passable one's alone if only one is passable) times <see cref="SlopeSpeedFactor"/>, and at
    /// least <see cref="MinimumSpeedMps"/>. The pathfinder's arc speed follows the same rule, without the floor.
    /// </summary>
    public double SegmentSpeed(IWorldQuery world, Vec2 a, Vec2 b)
    {
        var sa = BaseSpeed(world.ClassAt(a.X, a.Y));
        var sb = BaseSpeed(world.ClassAt(b.X, b.Y));
        var baseSpeed = sa > 0 && sb > 0 ? (sa + sb) / 2 : Math.Max(sa, sb);
        var length = a.DistanceTo(b);
        var slope = length > 0 ? (world.GroundHeight(b.X, b.Y) - world.GroundHeight(a.X, a.Y)) / length : 0;
        return Math.Max(baseSpeed * SlopeSpeedFactor(slope), MinimumSpeedMps);
    }
}

/// <summary>What a path search must respect.</summary>
/// <param name="Corridor">The corridor; null searches the whole world without corridor costs or drawn boundaries.</param>
/// <param name="Permits">Permits that open hard boundaries near given points.</param>
/// <param name="IgnoreHardBoundaries">True for the reference route: hard boundaries, including the forest edge, are ignored.</param>
/// <param name="Window">If set, the search stays inside this rectangle (minimum and maximum corner), for example a squad
/// member's local search around itself (backlog 0004).</param>
public sealed record PathOptions(
    Corridor? Corridor = null, IReadOnlyList<CrossingPermit>? Permits = null, bool IgnoreHardBoundaries = false,
    (Vec2 Min, Vec2 Max)? Window = null);

/// <summary>The result of a path search.</summary>
/// <param name="Found">True if a path exists.</param>
/// <param name="Waypoints">Centers of the cells visited, from the start cell to the goal cell; empty if none.</param>
/// <param name="CostSeconds">Travel time in seconds including corridor penalties; infinity if none.</param>
public sealed record PathResult(bool Found, IReadOnlyList<Vec2> Waypoints, double CostSeconds)
{
    /// <summary>No path.</summary>
    public static PathResult None { get; } = new(false, [], double.PositiveInfinity);
}

/// <summary>A place where a path crosses a hard boundary.</summary>
/// <param name="BoundaryId">The boundary.</param>
/// <param name="At">The crossing point (forest edge: the end of the move out of the forest).</param>
public sealed record BoundaryCrossing(string BoundaryId, Vec2 At);
