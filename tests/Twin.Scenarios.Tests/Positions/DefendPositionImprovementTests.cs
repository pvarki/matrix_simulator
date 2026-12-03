using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// A fighter improves its defensive position while there is no contact (backlog 0008). The first position is 0007's,
/// inside the ordered area. Then, every few seconds while calm, the fighter looks around where it is for a better spot
/// for the same threat and walks there, logging <see cref="PositionImproved"/>. It stops when its spot is good enough: a
/// threshold that starts at <see cref="StartThreshold"/> and drops by <see cref="ThresholdStep"/> with each move. The
/// ordered area is a score term for these moves: no penalty up to 30 m outside it, a growing one beyond. Forest counts in
/// its own right, a forest edge facing the threat more.
/// <para>
/// The ground: open field, the area a 20 m circle at (200, 100), the threat east. A forest block north-west of the area
/// (x 150 to 225, y from <c>forestFromY</c> up) has its east edge at x = 225, facing the threat: the spots just inside
/// that edge see east over open ground. With the forest from y = 135 its edge lies about 20 m outside the area, in reach;
/// from y = 200 it lies about 80 m outside, too far.
/// </para>
/// </summary>
public class DefendPositionImprovementTests
{
    /// <summary>The good-enough threshold before the first move (<b>[PROPOSAL]</b>).</summary>
    private const double StartThreshold = 0.75;

    /// <summary>How much the threshold drops with each move (<b>[PROPOSAL]</b>).</summary>
    private const double ThresholdStep = 0.05;

    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);
    private static readonly Vec2 AreaCentre = new(200, 100);
    private static readonly DefenceArea Area = DefenceArea.Circle(AreaCentre, radiusMeters: 20);
    private static readonly TimeSpan Calm = TimeSpan.FromMinutes(3);

    private static RasterWorld WithForest(double forestFromY) => TestMap.Create(widthMeters: 500, heightMeters: 300)
        .Fill(TerrainClass.Forest, fromX: 150, fromY: forestFromY, toX: 225, toY: 300).Build();

    private static ScenarioRun Defend(RasterWorld world, params (string Id, Vec2 At)[] red)
    {
        var scenario = Scenario.ForCombat().WithTerrain(world)
            .WithFighter("blue", new Vec2(160, 100), Side.Blue, RulesOfEngagement.HoldFire);
        foreach (var (id, at) in red)
        {
            scenario.WithFighter(id, at, Side.Red, RulesOfEngagement.HoldFire);
        }

        var sim = scenario.Build();
        sim.Order("blue", new DefendPosition(Area, East));
        sim.RunFor(Calm);
        return sim;
    }

    private static IReadOnlyList<PositionImproved> Improvements(ScenarioRun sim) =>
        sim.Events.OfType<PositionImproved>().Where(e => e.AgentId == "blue").ToList();

    [Fact]
    public void DI1_in_calm_time_the_fighter_moves_from_the_open_field_to_the_forest_edge_facing_the_threat()
    {
        var world = WithForest(forestFromY: 135);

        var sim = Defend(world);

        var first = sim.Events.OfType<PositionChosen>().Single();
        Assert.True(Area.Contains(first.Position), $"the first position {first.Position} is outside the area");
        var improved = Improvements(sim);
        Assert.NotEmpty(improved);
        Assert.All(improved, e => Assert.True(e.After.Total > e.Before.Total, $"a move from {e.From} to {e.To} did not score higher"));
        var at = sim.Unit("blue").Position.Xy;
        Assert.Equal(TerrainClass.Forest, world.ClassAt(at.X, at.Y));
        Assert.True(at.X >= 215, $"blue at {at} is not at the forest's east edge (x = 225)");
        Assert.True(improved[^1].After.ForestEdge > 0, "the last position does not count as a forest edge");
        Assert.Equal(improved[^1].To, at);
    }

    [Fact]
    public void DI2_a_forest_far_outside_the_area_does_not_draw_the_fighter()
    {
        var world = WithForest(forestFromY: 200);

        var sim = Defend(world);

        var at = sim.Unit("blue").Position.Xy;
        Assert.NotEqual(TerrainClass.Forest, world.ClassAt(at.X, at.Y));
        Assert.True(at.DistanceTo(AreaCentre) <= 20 + 30, $"blue at {at} went more than 30 m outside the area");
    }

    [Fact]
    public void DI3_a_forest_edge_facing_the_threat_beats_deep_forest()
    {
        // The area lies across the forest's east edge (x = 225): deep forest to the west, the edge, open field east.
        var world = WithForest(forestFromY: 0);
        var area = DefenceArea.Rectangle(new Vec2(170, 80), new Vec2(240, 120));
        var sim = Scenario.ForCombat().WithTerrain(world)
            .WithFighter("blue", new Vec2(180, 100), Side.Blue, RulesOfEngagement.HoldFire)
            .Build();
        sim.Order("blue", new DefendPosition(area, East));
        sim.RunFor(Calm);

        var at = sim.Unit("blue").Position.Xy;
        Assert.Equal(TerrainClass.Forest, world.ClassAt(at.X, at.Y));
        Assert.InRange(at.X, 215, 225);
    }

    [Fact]
    public void DI3_a_forest_edge_on_higher_ground_beats_one_on_low_ground()
    {
        // Two forest blocks with their east edges at x = 225, one north of the area on a 3 m rise, one south on the flat.
        var world = TestMap.Create(widthMeters: 500, heightMeters: 300)
            .Fill(TerrainClass.Forest, fromX: 180, fromY: 125, toX: 225, toY: 160)
            .WithMound(fromX: 180, fromY: 125, toX: 225, toY: 160, height: 3)
            .Fill(TerrainClass.Forest, fromX: 180, fromY: 40, toX: 225, toY: 75)
            .Build();
        var sim = Defend(world);

        var at = sim.Unit("blue").Position.Xy;
        Assert.Equal(TerrainClass.Forest, world.ClassAt(at.X, at.Y));
        Assert.True(at.Y >= 125, $"blue at {at} took the low forest edge, not the one on the rise");
    }

    [Fact]
    public void DI4_a_fighter_whose_first_spot_is_good_enough_does_not_move()
    {
        // A low rise (0.5 m) at x = 214: close behind it a prone fighter is hidden from the east and, crouching, sees over
        // it. The area is a small circle just behind the rise, so every spot in it is that good from the start.
        var world = TestMap.Create(widthMeters: 500, heightMeters: 300)
            .WithMound(fromX: 214, fromY: 60, toX: 216, toY: 140, height: 0.5).Build();
        var area = DefenceArea.Circle(new Vec2(210, 100), radiusMeters: 3);
        var sim = Scenario.ForCombat().WithTerrain(world)
            .WithFighter("blue", new Vec2(190, 100), Side.Blue, RulesOfEngagement.HoldFire)
            .Build();
        sim.Order("blue", new DefendPosition(area, East));
        sim.RunFor(Calm);

        var first = sim.Events.OfType<PositionChosen>().Single();
        Assert.True(first.Score.Total >= StartThreshold, $"the first spot scores only {first.Score.Total}; the test needs a good one");
        Assert.Empty(Improvements(sim));
    }

    [Fact]
    public void DI4_each_move_lowers_the_threshold_by_the_step_and_the_moves_are_few()
    {
        var sim = Defend(WithForest(forestFromY: 135));

        var improved = Improvements(sim);
        Assert.NotEmpty(improved);
        Assert.True(improved.Count <= 5, $"{improved.Count} moves");
        Assert.Equal(StartThreshold, improved[0].Threshold, precision: 6);
        for (var i = 1; i < improved.Count; i++)
        {
            Assert.Equal(improved[i - 1].Threshold - ThresholdStep, improved[i].Threshold, precision: 6);
        }
    }

    [Fact]
    public void DI5_once_the_fighter_knows_of_an_enemy_it_stops_improving()
    {
        // Red stands in the open 150 m east of the area, in plain view, holding fire. Spotting is off in these rules, so
        // blue knows of red as soon as it sees it (Simulation.KnowsOf); the run is stepped to find that moment.
        var sim = Scenario.ForCombat().WithTerrain(WithForest(forestFromY: 135))
            .WithFighter("blue", new Vec2(160, 100), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", new Vec2(350, 100), Side.Red, RulesOfEngagement.HoldFire)
            .Build();
        sim.Order("blue", new DefendPosition(Area, East));
        double? knownAt = null;
        while (sim.TimeSeconds < Calm.TotalSeconds)
        {
            sim.Step();
            if (knownAt is null && sim.Simulation.KnowsOf("blue", "red"))
            {
                knownAt = sim.TimeSeconds;
            }
        }

        Assert.NotNull(knownAt);
        Assert.DoesNotContain(Improvements(sim), e => e.Time >= knownAt);
    }

    [Fact]
    public void DI6_the_same_run_twice_gives_the_same_moves()
    {
        var first = Improvements(Defend(WithForest(forestFromY: 135)));
        var second = Improvements(Defend(WithForest(forestFromY: 135)));

        Assert.Equal(first.Select(e => (e.Time, e.To)), second.Select(e => (e.Time, e.To)));
    }
}
