using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// Backlog 0014, stage P2, found in review: which pits the search looks at. The way onto a pit's centre keeps the rules
/// of every step (a fighter in forest leaves it only with a permit, ADR 0009), and the search looks at five pits at
/// most: the deepest it can reach.
/// <para>
/// The area is the rectangle x 201 to 241, y 30 to 70, on open ground 400 by 100 m; the threat east.
/// </para>
/// </summary>
public class DefendPositionPitReachTests
{
    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);
    private static readonly DefenceArea Area = DefenceArea.Rectangle(new Vec2(201, 30), new Vec2(241, 70));

    private static ScenarioRun Defend(RasterWorld world, Vec2 start, params (Vec2 At, TimeSpan Dug)[] pits)
    {
        var scenario = Scenario.ForCombat().WithTerrain(world).WithFighter("blue", start, Side.Blue, RulesOfEngagement.HoldFire);
        foreach (var (at, dug) in pits)
        {
            scenario.WithPit(at, dug);
        }

        var sim = scenario.Build();
        sim.Order("blue", new DefendPosition(Area, East));
        sim.RunUntil(
            s => s.Events.OfType<PositionChosen>().Any() && s.Unit("blue").IsIdle && s.Unit("blue").Posture == Posture.Crouching,
            TimeSpan.FromMinutes(5), "blue occupies its position");
        return sim;
    }

    private static PositionChosen Chosen(ScenarioRun sim) => sim.Events.OfType<PositionChosen>().Single();

    [Fact]
    public void A_fighter_in_forest_without_a_permit_is_not_led_out_onto_a_pit_beyond_the_edge()
    {
        // Forest up to x = 226. blue starts at (181, 51), so its grid points lie at odd coordinates: the last ones in the
        // forest at x = 225. The pit, dug for two hours, lies at (226.5, 52), on open ground 1.8 m from them.
        var world = TestMap.Create(widthMeters: 400, heightMeters: 100).Fill(TerrainClass.Forest, fromX: 150, fromY: 0, toX: 225, toY: 100).Build();
        var pit = new Vec2(226.5, 52);
        Assert.NotEqual(TerrainClass.Forest, world.ClassAt(pit.X, pit.Y));

        var sim = Defend(world, new Vec2(181, 51), (pit, TimeSpan.FromHours(2)));

        var chosen = Chosen(sim);
        Assert.Equal(TerrainClass.Forest, world.ClassAt(chosen.Position.X, chosen.Position.Y));
        Assert.Equal(0, chosen.Score.Pit);
        var at = sim.Unit("blue").Position.Xy;
        Assert.Equal(TerrainClass.Forest, world.ClassAt(at.X, at.Y));
        Assert.Null(sim.PitOf("blue"));
    }

    [Fact]
    public void Pits_out_of_reach_take_no_place_among_the_five_looked_at()
    {
        // As above: five pits dug for two hours on the open ground beyond the edge, which blue may not step onto, and one
        // dug for an hour in the forest at (220, 52), off blue's grid. The search looks at the one it can reach.
        var world = TestMap.Create(widthMeters: 400, heightMeters: 100).Fill(TerrainClass.Forest, fromX: 150, fromY: 0, toX: 225, toY: 100).Build();
        var inForest = new Vec2(220, 52);
        var beyondTheEdge = BlindPitY.Select(y => (new Vec2(226.5, y + 0.5), TimeSpan.FromHours(2)));

        var sim = Defend(world, new Vec2(181, 51), [.. beyondTheEdge, (inForest, TimeSpan.FromHours(1))]);

        var chosen = Chosen(sim);
        Assert.True(chosen.Position.DistanceTo(inForest) <= 1e-9, $"blue chose {chosen.Position}, not the pit in the forest at {inForest}");
        Assert.Equal("pit-6", sim.PitOf("blue")?.Id);
    }

    // Five pits at most. A wall of buildings across the area (x 220 to 222, y 20 to 80) leaves no field of fire west of
    // it; blind pits dug for two hours lie there, and east of it a good pit dug for an hour, the shallower one.

    private static readonly Vec2 GoodPit = new(231, 61);

    /// <summary>Where the blind pits lie along x = 215, in the order they are dug.</summary>
    private static readonly int[] BlindPitY = [35, 43, 51, 59, 67];

    private static ScenarioRun BehindAWall(int blindPits)
    {
        var world = TestMap.Create(widthMeters: 400, heightMeters: 100).Fill(TerrainClass.Building, fromX: 220, fromY: 20, toX: 222, toY: 80).Build();
        var blind = BlindPitY.Take(blindPits).Select(y => (new Vec2(215, y), TimeSpan.FromHours(2)));
        return Defend(world, new Vec2(160, 50), [.. blind, (GoodPit, TimeSpan.FromHours(1))]);
    }

    [Fact]
    public void With_four_deeper_pits_the_search_also_looks_at_the_fifth_and_takes_it()
    {
        var chosen = Chosen(BehindAWall(blindPits: 4));

        Assert.True(chosen.Position.DistanceTo(GoodPit) <= 1e-9, $"blue chose {chosen.Position}, not the good pit at {GoodPit}");
    }

    [Fact]
    public void With_five_deeper_pits_the_search_looks_no_further()
    {
        var chosen = Chosen(BehindAWall(blindPits: 5));

        Assert.True(chosen.Position.DistanceTo(GoodPit) > 1, $"blue chose the sixth pit at {chosen.Position}");
        Assert.Equal(0, chosen.Score.Pit);
    }
}
