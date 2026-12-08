using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// A single fighter finds a firing / defensive position (backlog 0007, smoke test III part 1). The order is
/// <c>DefendPosition(area, threat)</c>: a <see cref="DefenceArea"/> (circle or rectangle) and the threat direction as an
/// <see cref="ObservationSector"/>. The fighter scores the reachable points of the area by cover, field of fire,
/// elevation and cost, walks to the best one and occupies it. It logs one <see cref="PositionChosen"/> event that says why.
/// <para>
/// The tests do not pin the weights. Each scenario has a clear winner, and the chosen point is checked against the
/// definitions with the 0002 line of sight, as in CoverPositionTests:
/// </para>
/// <list type="bullet">
/// <item>Cover: a standing attacker at either reference threat point cannot see the fighter lying prone.</item>
/// <item>Field of fire: the fighter, crouching, sees a standing target at either reference threat point.</item>
/// </list>
/// The reference threat points lie 100 m and 150 m from the area's centre along the sector's centre direction. How far
/// the model assumes the threat to be is an open question in the ticket; the scenarios hold at both distances.
/// Occupying a position means: idle at the point, crouching (the firing posture of 0003), observation sector = the threat.
/// </summary>
public class DefendPositionTests
{
    private static readonly CombatRules Rules = SpecShooting.Rules;
    private static readonly Vec2 East = new(1, 0);
    private static readonly Vec2 West = new(-1, 0);
    private static readonly Vec2 AreaCentre = new(221, 50);
    private static readonly DefenceArea Area = DefenceArea.Rectangle(new Vec2(201, 30), new Vec2(241, 70));
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);
    private static readonly double[] ReferenceDistances = [100.0, 150.0];

    private static ObservationSector Threat(Vec2 centre, double widthDegrees = 40) => new(centre, widthDegrees);

    private static IEnumerable<Vec2> ReferencePoints(Vec2 centre) =>
        ReferenceDistances.Select(d => AreaCentre + (centre.Normalized() * d));

    private static Vec3 Ground(RasterWorld world, Vec2 p, double above) => p.WithZ(world.GroundHeight(p.X, p.Y) + above);

    // A standing attacker at the reference point sees the point's prone aim point.
    private static bool ExposedProne(RasterWorld world, Vec2 attacker, Vec2 point) => LineOfSight.Between(world,
        Ground(world, attacker, SpecShooting.Standing.EyeHeight), Ground(world, point, SpecShooting.Prone.AimHeight), Rules).IsVisible(Rules);

    // From the point, a crouching fighter sees a standing target at the reference point.
    private static bool SeesFromCrouch(RasterWorld world, Vec2 point, Vec2 target) => LineOfSight.Between(world,
        Ground(world, point, SpecShooting.Crouching.EyeHeight), Ground(world, target, SpecShooting.Standing.AimHeight), Rules).IsVisible(Rules);

    private static RasterWorld Flat() => TestMap.Create(widthMeters: 400, heightMeters: 100).Build();

    // A low rise (0.5 m) running north-south across the area: it hides a prone fighter behind it, not a crouching one.
    private static RasterWorld WithRise() => TestMap.Create(widthMeters: 400, heightMeters: 100)
        .WithMound(fromX: 220, fromY: 20, toX: 222, toY: 80, height: 0.5).Build();

    // A wall of buildings across the area: complete cover behind it, and no field of fire through it.
    private static RasterWorld WithWall() => TestMap.Create(widthMeters: 400, heightMeters: 100)
        .Fill(TerrainClass.Building, fromX: 220, fromY: 20, toX: 222, toY: 80).Build();

    private static ScenarioRun Fighter(RasterWorld world, Vec2? at = null) => Scenario.ForCombat().WithTerrain(world)
        .WithFighter("blue", at ?? new Vec2(160, 50), Side.Blue, RulesOfEngagement.HoldFire)
        .Build();

    private static ScenarioRun Defend(ScenarioRun sim, ObservationSector threat, DefenceArea? area = null)
    {
        sim.Order("blue", new DefendPosition(area ?? Area, threat));
        sim.RunUntil(
            s => s.Events.OfType<PositionChosen>().Any() && s.Unit("blue").IsIdle && s.Unit("blue").Posture == Posture.Crouching,
            Timeout, "blue occupies its position");
        return sim;
    }

    private static PositionChosen Chosen(ScenarioRun sim) => sim.Events.OfType<PositionChosen>().Single();

    // ---- Criterion 1: the position comes from the spatial data --------------------------------------------------------

    [Fact]
    public void DP1_chooses_a_position_that_is_hidden_from_the_threat_and_still_sees_it()
    {
        var world = WithRise();
        var sim = Defend(Fighter(world), Threat(East));

        var position = sim.Unit("blue").Position.Xy;

        Assert.True(Area.Contains(position), $"{position} is outside the area");
        foreach (var point in ReferencePoints(East))
        {
            Assert.False(ExposedProne(world, point, position), $"an attacker at {point} sees blue prone at {position}");
            Assert.True(SeesFromCrouch(world, position, point), $"blue crouching at {position} cannot see {point}");
        }
    }

    [Fact]
    public void DP1_a_position_with_no_field_of_fire_is_rejected_however_well_hidden_it_is()
    {
        // The wall hides everything west of it, and nothing there can see east. The only positions with a field of fire
        // are east of the wall, in the open.
        var world = WithWall();
        var sim = Defend(Fighter(world), Threat(East));

        var position = sim.Unit("blue").Position.Xy;

        // The wall's cell ends at x = 222, so its east face is x = 222 and a point on it is on the open side.
        Assert.True(position.X >= 222, $"blue took the blind side of the wall, at {position}");
        foreach (var point in ReferencePoints(East))
        {
            Assert.True(SeesFromCrouch(world, position, point), $"blue crouching at {position} cannot see {point}");
        }
    }

    [Fact]
    public void DP1_with_no_cover_anywhere_it_takes_the_best_available_and_says_so()
    {
        var world = WithWall();
        var sim = Defend(Fighter(world), Threat(East));

        var chosen = Chosen(sim);

        Assert.True(chosen.NoCoverAvailable);
        Assert.Equal(0, chosen.Score.Cover, precision: 6);
        Assert.True(chosen.Score.FieldOfFire > 0, "it still has a field of fire");
    }

    [Fact]
    public void DP1_when_there_is_cover_it_does_not_say_there_is_none()
    {
        var sim = Defend(Fighter(WithRise()), Threat(East));

        var chosen = Chosen(sim);

        Assert.False(chosen.NoCoverAvailable);
        Assert.True(chosen.Score.Cover > 0, "it chose a position with cover");
    }

    // ---- Criterion 2: the choice depends on the threat direction ------------------------------------------------------

    [Fact]
    public void DP2_turning_the_threat_around_moves_the_position_to_the_other_side_of_the_rise()
    {
        var world = WithRise();

        var fromEast = Defend(Fighter(world, new Vec2(221, 5)), Threat(East)).Unit("blue").Position.Xy;
        var fromWest = Defend(Fighter(world, new Vec2(221, 5)), Threat(West)).Unit("blue").Position.Xy;

        Assert.True(fromEast.X < 220, $"against a threat from the east blue lies west of the rise, at {fromEast}");
        Assert.True(fromWest.X > 222, $"against a threat from the west blue lies east of the rise, at {fromWest}");
    }

    // ---- Criterion 3: it moves to the position and occupies it --------------------------------------------------------

    [Fact]
    public void DP3_walks_to_the_chosen_point_and_occupies_it()
    {
        var sim = Defend(Fighter(WithRise()), Threat(East, widthDegrees: 40));

        var chosen = Chosen(sim);

        sim.Unit("blue").Should().BeAt(chosen.Position, toleranceMeters: 1.0);
        Assert.Equal(Posture.Crouching, sim.Unit("blue").Posture);
        Assert.Equal(new ObservationSector(East, 40), sim.Unit("blue").ObservationSectors.Single());
    }

    [Fact]
    public void DP3_does_not_arrive_before_it_has_walked_there()
    {
        var sim = Fighter(WithRise());
        sim.Order("blue", new DefendPosition(Area, Threat(East)));

        sim.RunFor(TimeSpan.FromSeconds(2));

        Assert.True(sim.Unit("blue").Position.Xy.DistanceTo(new Vec2(160, 50)) > 0.5, "blue has started walking");
        Assert.False(sim.Unit("blue").IsIdle, "blue is still on its way");
    }

    // ---- Criterion 4: only places it may go -------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DP4_the_position_is_inside_the_area_whatever_its_shape(bool circle)
    {
        var area = circle ? DefenceArea.Circle(AreaCentre, radiusMeters: 20) : Area;
        var sim = Defend(Fighter(WithRise()), Threat(East), area);

        Assert.True(area.Contains(sim.Unit("blue").Position.Xy), $"{sim.Unit("blue").Position.Xy} is outside the area");
    }

    [Fact]
    public void DP4_a_fighter_in_a_forest_stays_in_the_forest_even_when_the_best_ground_is_outside_it()
    {
        // ADR 0009: leaving a forest crosses a hard boundary, and the fighter has no permit. The area reaches into the
        // open east of the forest; the fighter must pick a position inside the forest.
        var world = TestMap.Create(widthMeters: 400, heightMeters: 100)
            .Fill(TerrainClass.Forest, fromX: 160, fromY: 0, toX: 220, toY: 100).Build();
        var area = DefenceArea.Rectangle(new Vec2(180, 30), new Vec2(260, 70));
        var sim = Defend(Fighter(world, new Vec2(200, 50)), Threat(East), area);

        Assert.All(sim.Trail("blue"), p => Assert.Equal(TerrainClass.Forest, world.ClassAt(p.X, p.Y)));
        Assert.Equal(TerrainClass.Forest, world.ClassAt(sim.Unit("blue").Position.X, sim.Unit("blue").Position.Y));
    }

    // ---- Criterion 5: we can see why --------------------------------------------------------------------------------

    [Fact]
    public void DP5_one_position_chosen_event_names_the_point_the_fighter_walks_to()
    {
        var sim = Defend(Fighter(WithRise()), Threat(East));

        var chosen = Chosen(sim);

        Assert.Equal("blue", chosen.AgentId);
        Assert.True(Area.Contains(chosen.Position));
        sim.Unit("blue").Should().BeAt(chosen.Position, toleranceMeters: 1.0);
    }

    [Fact]
    public void DP5_the_event_carries_the_score_terms_and_the_best_alternatives()
    {
        var sim = Defend(Fighter(WithRise()), Threat(East));

        var chosen = Chosen(sim);

        foreach (var term in new[] { chosen.Score.Cover, chosen.Score.FieldOfFire, chosen.Score.Elevation, chosen.Score.Cost })
        {
            Assert.InRange(term, 0, 1);
        }

        Assert.InRange(chosen.Alternatives.Count, 1, 5);
        Assert.All(chosen.Alternatives, a => Assert.True(a.Score.Total <= chosen.Score.Total + 1e-9,
            $"an alternative at {a.Position} scores {a.Score.Total}, more than the chosen {chosen.Score.Total}"));
        Assert.DoesNotContain(chosen.Alternatives, a => a.Position == chosen.Position);
        Assert.Equal(chosen.Alternatives.OrderByDescending(a => a.Score.Total).Select(a => a.Position),
            chosen.Alternatives.Select(a => a.Position));
    }

    [Fact]
    public void DP5_the_event_is_logged_when_the_order_takes_effect_not_when_the_fighter_arrives()
    {
        var sim = Fighter(WithRise());
        sim.Order("blue", new DefendPosition(Area, Threat(East)));

        sim.Step();

        Assert.Single(sim.Events.OfType<PositionChosen>());
        Assert.False(sim.Unit("blue").IsIdle);
    }

    [Fact]
    public void DP5_the_event_survives_a_round_trip_through_the_log()
    {
        var sim = Defend(Fighter(WithRise()), Threat(East));

        var text = EventLog.ToJsonLines(sim.Events);

        Assert.Contains(nameof(PositionChosen), text, StringComparison.Ordinal);
        Assert.Equal(text, EventLog.ToJsonLines(EventLog.FromJsonLines(text)));
    }

    // ---- Criterion 6: deterministic -----------------------------------------------------------------------------------

    [Fact]
    public void DP6_the_same_scenario_gives_the_same_position_and_the_same_event_log()
    {
        var first = Defend(Fighter(WithRise()), Threat(East));
        var second = Defend(Fighter(WithRise()), Threat(East));

        Assert.Equal(EventLog.ToJsonLines(first.Events), EventLog.ToJsonLines(second.Events));
    }

    // ---- Invalid orders -----------------------------------------------------------------------------------------------

    [Fact]
    public void DP7_an_unknown_unit_is_rejected()
    {
        var sim = Fighter(Flat());

        Assert.Throws<OrderRejectedException>(() => sim.Order("nobody", new DefendPosition(Area, Threat(East))));
    }

    [Fact]
    public void DP7_a_circle_with_no_radius_is_rejected()
    {
        var sim = Fighter(Flat());

        Assert.Throws<OrderRejectedException>(() =>
            sim.Order("blue", new DefendPosition(DefenceArea.Circle(AreaCentre, radiusMeters: 0), Threat(East))));
    }

    [Fact]
    public void DP7_a_rectangle_with_no_area_is_rejected()
    {
        var sim = Fighter(Flat());

        Assert.Throws<OrderRejectedException>(() =>
            sim.Order("blue", new DefendPosition(DefenceArea.Rectangle(new Vec2(201, 30), new Vec2(201, 70)), Threat(East))));
    }

    [Fact]
    public void DP7_an_area_wholly_outside_the_map_is_rejected()
    {
        var sim = Fighter(Flat());

        Assert.Throws<OrderRejectedException>(() =>
            sim.Order("blue", new DefendPosition(DefenceArea.Circle(new Vec2(900, 50), radiusMeters: 20), Threat(East))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    [InlineData(360.5)]
    public void DP7_a_threat_sector_that_is_empty_or_wider_than_a_full_circle_is_rejected(double widthDegrees)
    {
        var sim = Fighter(Flat());

        Assert.Throws<OrderRejectedException>(() =>
            sim.Order("blue", new DefendPosition(Area, Threat(East, widthDegrees))));
    }

    [Fact]
    public void DP7_a_threat_with_no_direction_is_rejected()
    {
        var sim = Fighter(Flat());

        Assert.Throws<OrderRejectedException>(() =>
            sim.Order("blue", new DefendPosition(Area, new ObservationSector(new Vec2(0, 0), 40))));
    }

    [Fact]
    public void DP7_a_unit_that_is_not_a_fighter_is_rejected()
    {
        var sim = Scenario.Create().WithTerrain(Flat()).WithUnit("plain", new Vec2(160, 50)).Build();

        Assert.Throws<OrderRejectedException>(() => sim.Order("plain", new DefendPosition(Area, Threat(East))));
    }
}
