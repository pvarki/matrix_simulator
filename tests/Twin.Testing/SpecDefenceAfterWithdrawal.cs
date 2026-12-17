using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Testing;

/// <summary>
/// The ground and measures of backlog 0023's tests of a squad that moves to its remembered positions in contact and
/// withdraws to its backup positions (criteria 11, 17, 18 and 19).
/// <para>
/// The ground: an open, flat field 400 by 560 m. The reference squad stands in a row along x from (150, 380); the area is
/// a 50 m circle around (162, 380), so the leader is in it, and the backup band (100 to 200 m behind the primary line)
/// lies on the field. The threat is to the north, 60° wide; "left" is west, as in <see cref="SpecDefence"/>. The squad
/// runs with <see cref="SpecDefenceFight.FightingDoctrine"/>: it prepares its defence (backlog 0013) and then fights it.
/// </para>
/// <para>
/// Two red fighters may wait, holding fire, 140 m from the area's centre: <see cref="RightRed"/> 60° to the right of the
/// threat (on the right flank) and <see cref="FrontRed"/> straight ahead. Each lies prone 5 to 8 m behind a 0.8 m wall
/// that hides it prone but not standing (as in 0013's EX6), so the squad prepares its defence undisturbed. A test stands
/// them up with <see cref="StandUp"/> when it wants contact. The walls are on the field whether or not the reds are.
/// </para>
/// </summary>
public static class SpecDefenceAfterWithdrawal
{
    /// <summary>The field's size west to east, in metres.</summary>
    public const double MapWidthMeters = 400;

    /// <summary>The field's size south to north, in metres.</summary>
    public const double MapHeightMeters = 560;

    /// <summary>The threat sector's width, in degrees.</summary>
    public const double ThreatWidthDegrees = 60;

    /// <summary>The area's radius, in metres.</summary>
    public const double RadiusMeters = 50;

    /// <summary>The walls' height, in metres: they hide a prone fighter behind them, not a standing one.</summary>
    public const double WallHeightMeters = 0.8;

    /// <summary>The red fighter on the right flank.</summary>
    public const string RightRed = "red-r";

    /// <summary>The red fighter in front.</summary>
    public const string FrontRed = "red-f";

    /// <summary>The squad leader of the reference squad, who is given the orders.</summary>
    public const string Leader = "rj";

    /// <summary>A member this close to a remembered spot stands in it (as in backlog 0013's tests).</summary>
    public const double AtSpotMeters = 0.5;

    /// <summary>The direction of the threat: north.</summary>
    public static Vec2 North { get; } = new(0, 1);

    /// <summary>The threat: north, <see cref="ThreatWidthDegrees"/> wide.</summary>
    public static ObservationSector Threat { get; } = new(North, ThreatWidthDegrees);

    /// <summary>Where the reference squad's first member stands; the others follow eastward.</summary>
    public static Vec2 SquadAt { get; } = new(150, 380);

    /// <summary>The area's centre.</summary>
    public static Vec2 Centre { get; } = new(162, 380);

    /// <summary>The area the squad defends.</summary>
    public static DefenceArea Area { get; } = DefenceArea.Circle(Centre, RadiusMeters);

    /// <summary><see cref="RightRed"/>'s place: 140 m from the area's centre, 60° to the right of the threat.</summary>
    public static Vec2 RightRedAt { get; } = new(283, 450);

    /// <summary><see cref="FrontRed"/>'s place: 140 m straight ahead of the area's centre.</summary>
    public static Vec2 FrontRedAt { get; } = new(162, 520);

    /// <summary>The reference squad (<see cref="SpecSquad.Reference"/>).</summary>
    public static SquadSpec Squad { get; } = SpecSquad.Reference();

    /// <summary>The reference squad's members, in squad order.</summary>
    public static IReadOnlyList<string> Members { get; } = Squad.Members.Select(m => m.UnitId).ToList();

    /// <summary>The longest a squad on this field may take to prepare its defence (0013 takes about a quarter of an hour).</summary>
    public static TimeSpan PreparationTimeout { get; } = TimeSpan.FromMinutes(30);

    /// <summary>
    /// The field with its two walls: one across the line of sight to <see cref="RightRedAt"/> (x 276 to 278 m, y 400 to
    /// 500 m) and one across the line of sight to <see cref="FrontRedAt"/> (x 100 to 225 m, y 512 to 514 m).
    /// </summary>
    public static TestMap Ground() =>
        TestMap.Create(widthMeters: MapWidthMeters, heightMeters: MapHeightMeters)
            .WithMound(fromX: 276, fromY: 400, toX: 278, toY: 500, height: WallHeightMeters)
            .WithMound(fromX: 100, fromY: 512, toX: 225, toY: 514, height: WallHeightMeters);

    /// <summary>
    /// The reference squad on <see cref="Ground"/> with the reds asked for, its leader ordered to defend
    /// <see cref="Area"/> against <see cref="Threat"/>; the reds are ordered to lie prone.
    /// </summary>
    public static ScenarioRun Ordered(bool redOnTheRight = false, bool redInFront = false)
    {
        var scenario = Scenario.ForSquad()
            .WithSquadDoctrine(SpecDefenceFight.FightingDoctrine)
            .WithTerrain(Ground().Build())
            .WithSquad(Squad, SquadAt);
        var reds = new List<string>();
        if (redOnTheRight)
        {
            scenario = scenario.WithFighter(RightRed, RightRedAt, Side.Red, RulesOfEngagement.HoldFire);
            reds.Add(RightRed);
        }

        if (redInFront)
        {
            scenario = scenario.WithFighter(FrontRed, FrontRedAt, Side.Red, RulesOfEngagement.HoldFire);
            reds.Add(FrontRed);
        }

        var sim = scenario.Build().Order(Leader, new DefendArea(Area, Threat));
        foreach (var red in reds)
        {
            sim.Order(red, new SetPosture(Posture.Prone));
        }

        return sim;
    }

    /// <summary>
    /// Runs <paramref name="sim"/> until the leader logs <see cref="SquadDefencePrepared"/> (backlog 0013). Fails if that
    /// takes longer than <see cref="PreparationTimeout"/>, or if any member then knows of a red fighter: the walls must
    /// have hidden them.
    /// </summary>
    public static ScenarioRun Prepared(ScenarioRun sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        sim.RunUntilLogged<SquadDefencePrepared>(PreparationTimeout, "the squad prepared its defence");
        foreach (var red in new[] { RightRed, FrontRed }.Where(id => sim.Simulation.Units.Any(u => u.Id == id)))
        {
            var knowing = Members.Where(id => sim.Simulation.KnowsOf(id, red)).ToList();
            if (knowing.Count > 0)
            {
                throw new ScenarioAssertionException(
                    $"The ground: {string.Join(", ", knowing)} knew of {red} when the squad was prepared; the wall should hide it." +
                    $"{Environment.NewLine}{sim.Describe()}");
            }
        }

        return sim;
    }

    /// <summary>
    /// Orders <paramref name="reds"/> to stand up, all on the same tick, and runs until the leader knows of every one of
    /// them (at most 30 s): the squad is in contact from then on.
    /// </summary>
    public static ScenarioRun StandUp(ScenarioRun sim, params string[] reds)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(reds);
        foreach (var red in reds)
        {
            sim.Order(red, new SetPosture(Posture.Standing));
        }

        return sim.RunUntil(
            s => reds.All(red => s.Simulation.KnowsOf(Leader, red)), TimeSpan.FromSeconds(30), $"{Leader} knows of {string.Join(" and ", reds)}");
    }

    /// <summary>
    /// True if <paramref name="unitId"/> holds its remembered <paramref name="kind"/> spot: it remembers one, stands within
    /// <see cref="AtSpotMeters"/> of it, is idle and crouches (the posture a member takes in its position, backlog 0013).
    /// </summary>
    public static bool Holds(ScenarioRun sim, string unitId, PositionKind kind)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var unit = sim.Unit(unitId);
        return unit.RememberedPositions.TryGetValue(kind, out var spot) &&
            unit.Position.Xy.DistanceTo(spot.Spot) <= AtSpotMeters &&
            unit.IsIdle && unit.Posture == Posture.Crouching;
    }

    /// <summary>
    /// The first time after <paramref name="afterSeconds"/> at which <paramref name="unitId"/> stood within
    /// <see cref="AtSpotMeters"/> of <paramref name="spot"/>, from its trail; null if it has not yet.
    /// </summary>
    public static double? ReachedAt(ScenarioRun sim, string unitId, Vec2 spot, double afterSeconds)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var trail = sim.Trail(unitId);
        var hz = sim.Simulation.Config.TickRateHz;
        for (var i = Math.Max(0, (int)Math.Ceiling(afterSeconds * hz)); i < trail.Count; i++)
        {
            if (trail[i].DistanceTo(spot) <= AtSpotMeters)
            {
                return (double)i / hz;
            }
        }

        return null;
    }

    /// <summary>
    /// How fast <paramref name="unitId"/> moved, tick by tick, from <paramref name="fromSeconds"/> to
    /// <paramref name="toSeconds"/>, as a multiple of its walking speed on the ground it crossed: the distance it covered in
    /// the tick (from its trail) over the tick's length, divided by its profile's speed between the tick's two points
    /// (<see cref="Twin.Sim.Movement.MovementProfile.SegmentSpeed"/>: upright, unhurt, on that ground and slope). Ticks
    /// slower than <see cref="SpecAdvance.CrawlMaxMps"/> are left out: in them it stood, got up or down, or crawled.
    /// A walk upright gives 1, a walk crouched 0.5.
    /// </summary>
    public static IReadOnlyList<double> SpeedsOverWalking(ScenarioRun sim, string unitId, double fromSeconds, double toSeconds)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var world = sim.Terrain as IWorldQuery
            ?? throw new ScenarioAssertionException("The ground: the scenario's terrain has no terrain classes (IWorldQuery).");
        var profile = sim.Unit(unitId).Profile
            ?? throw new ScenarioAssertionException($"'{unitId}' has no movement profile.");
        var trail = sim.Trail(unitId);
        var hz = sim.Simulation.Config.TickRateHz;
        var tick = sim.Simulation.Config.TickSeconds;
        var first = Math.Max(1, (int)Math.Round(fromSeconds * hz) + 1);
        var last = Math.Min(trail.Count - 1, (int)Math.Round(toSeconds * hz));
        var ratios = new List<double>();
        for (var i = first; i <= last; i++)
        {
            var mps = trail[i - 1].DistanceTo(trail[i]) / tick;
            if (mps > SpecAdvance.CrawlMaxMps)
            {
                ratios.Add(mps / profile.SegmentSpeed(world, trail[i - 1], trail[i]));
            }
        }

        return ratios;
    }

    /// <summary>
    /// The median of <paramref name="values"/>: the typical tick of a move, so that the odd short tick (arriving, turning a
    /// corner of the route) does not decide. Fails if there are none.
    /// </summary>
    public static double Median(IReadOnlyList<double> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count == 0)
        {
            throw new ScenarioAssertionException("No ticks to take the median of: the member did not move.");
        }

        var sorted = values.Order().ToList();
        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }
}
