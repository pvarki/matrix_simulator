using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// An area the fighter can only reach by a long way round (backlog 0007, review of the bounded search). The search keeps
/// its walk near the way from the fighter to the area to stay cheap, but that must not lose an area that can be reached:
/// a wall of buildings stands between the fighter and the area, with its only gap far to the north, well outside the
/// straight way there.
/// </summary>
public class DefendPositionDetourTests
{
    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);

    [Fact]
    public void DD1_an_area_reachable_only_by_a_long_way_round_is_still_found()
    {
        // The wall runs from y = 0 to 360 at x = 200; the gap is from y = 360 to 400.
        var world = TestMap.Create(widthMeters: 500, heightMeters: 400)
            .Fill(TerrainClass.Building, fromX: 200, fromY: 0, toX: 202, toY: 360).Build();
        var area = DefenceArea.Rectangle(new Vec2(300, 180), new Vec2(340, 220));
        var sim = Scenario.ForCombat().WithTerrain(world)
            .WithFighter("blue", new Vec2(100, 200), Side.Blue, RulesOfEngagement.HoldFire)
            .Build();

        sim.Order("blue", new DefendPosition(area, East));
        sim.Step();

        Assert.Empty(sim.Events.OfType<PositionNotFound>());
        var chosen = Assert.Single(sim.Events.OfType<PositionChosen>());
        Assert.True(area.Contains(chosen.Position), $"{chosen.Position} is outside the area");
    }
}
