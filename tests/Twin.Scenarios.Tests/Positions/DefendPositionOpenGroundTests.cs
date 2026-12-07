using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// In calm time open ground is penalized (backlog 0008, changed 2026-12-03): a fighter holding a well covered spot in the
/// open still moves to forest nearby when it is not in immediate danger. The penalty applies only while improving, not
/// to the first choice, and shrinks with the forest's depth (deep forest none, open ground or a lone bush in full).
/// <para>
/// The ground: a low rise (0.5 m) runs north-south at x = 214; close behind it a prone fighter is hidden from the east
/// and, crouching, sees over it. The area is a 3 m circle just behind the rise, on open ground, so the first spot is a
/// good one (as in DefendPositionImprovementTests DI4). A forest from y = 115 northward, with its east edge at x = 212
/// just behind the same rise, lies about 15 m from the area: within the forest's free margin.
/// </para>
/// </summary>
public class DefendPositionOpenGroundTests
{
    private const double StartThreshold = 0.75;

    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);
    private static readonly DefenceArea Area = DefenceArea.Circle(new Vec2(210, 100), radiusMeters: 3);

    [Fact]
    public void DO1_in_calm_time_a_fighter_leaves_a_good_spot_in_the_open_for_forest_nearby()
    {
        var world = TestMap.Create(widthMeters: 500, heightMeters: 300)
            .WithMound(fromX: 214, fromY: 60, toX: 216, toY: 200, height: 0.5)
            .Fill(TerrainClass.Forest, fromX: 150, fromY: 115, toX: 212, toY: 200)
            .Build();
        var sim = Scenario.ForCombat().WithTerrain(world)
            .WithFighter("blue", new Vec2(190, 100), Side.Blue, RulesOfEngagement.HoldFire)
            .Build();

        sim.Order("blue", new DefendPosition(Area, East));
        sim.RunFor(TimeSpan.FromMinutes(3));

        var first = sim.Events.OfType<PositionChosen>().Single();
        Assert.Equal(TerrainClass.Open, world.ClassAt(first.Position.X, first.Position.Y));
        Assert.True(first.Score.Total >= StartThreshold, $"the first spot scores only {first.Score.Total}; the test needs a good one");
        Assert.NotEmpty(sim.Events.OfType<PositionImproved>());
        var at = sim.Unit("blue").Position.Xy;
        Assert.Equal(TerrainClass.Forest, world.ClassAt(at.X, at.Y));
    }
}
