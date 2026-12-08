using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// Edge cases of the defensive position order (backlog 0007) found in review: the size and distance of the area are
/// limited so the search stays cheap (<c>DefendPositionSearch.MaxAreaSideMeters</c>, <c>MaxDistanceMeters</c>: 300 m and
/// 500 m **[PROPOSAL]**), a fighter already at the only point there is occupies it at once, and a new order ends the hold.
/// </summary>
public class DefendPositionEdgeCaseTests
{
    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    private static ScenarioRun Fighter(double width, Vec2 at) => Scenario.ForCombat()
        .WithTerrain(TestMap.Create(widthMeters: width, heightMeters: 100).Build())
        .WithFighter("blue", at, Side.Blue, RulesOfEngagement.HoldFire)
        .Build();

    [Fact]
    public void DE1_an_area_farther_than_the_search_limit_is_rejected()
    {
        var sim = Fighter(width: 3000, at: new Vec2(100, 50));

        Assert.Throws<OrderRejectedException>(() =>
            sim.Order("blue", new DefendPosition(DefenceArea.Circle(new Vec2(2500, 50), radiusMeters: 20), East)));
    }

    [Fact]
    public void DE2_an_area_larger_than_the_size_limit_is_rejected()
    {
        var sim = Fighter(width: 1200, at: new Vec2(100, 50));

        Assert.Throws<OrderRejectedException>(() =>
            sim.Order("blue", new DefendPosition(DefenceArea.Rectangle(new Vec2(0, 0), new Vec2(1000, 100)), East)));
    }

    [Fact]
    public void DE3_an_area_inside_the_limits_is_accepted()
    {
        var sim = Fighter(width: 1200, at: new Vec2(100, 50));

        sim.Order("blue", new DefendPosition(DefenceArea.Rectangle(new Vec2(300, 0), new Vec2(580, 100)), East));
        sim.Step();

        Assert.Single(sim.Events.OfType<PositionChosen>());
    }

    [Fact]
    public void DE4_a_fighter_already_at_the_only_point_there_is_occupies_it_at_once()
    {
        var start = new Vec2(100, 50);
        var sim = Fighter(width: 400, at: start);

        sim.Order("blue", new DefendPosition(DefenceArea.Circle(start, radiusMeters: 1), East));
        sim.RunUntil(s => s.Unit("blue").IsIdle && s.Unit("blue").Posture == Posture.Crouching, Timeout, "blue occupies its position");

        sim.Unit("blue").Should().BeAt(start);
        Assert.Single(sim.Events.OfType<PositionChosen>());
        Assert.Equal(East, sim.Unit("blue").ObservationSectors.Single());
    }

    [Fact]
    public void DE5_a_new_order_while_walking_ends_the_hold()
    {
        var sim = Fighter(width: 400, at: new Vec2(100, 50));
        var elsewhere = new Vec2(100, 90);
        sim.Order("blue", new DefendPosition(DefenceArea.Rectangle(new Vec2(150, 30), new Vec2(190, 70)), East));
        sim.RunFor(TimeSpan.FromSeconds(2));

        sim.Order("blue", new MoveTo(elsewhere));
        sim.RunUntil(s => s.Unit("blue").IsIdle, Timeout, "blue reaches the new destination");

        sim.Unit("blue").Should().BeAt(elsewhere, toleranceMeters: 0.5);
        Assert.Empty(sim.Unit("blue").ObservationSectors);
    }
}
