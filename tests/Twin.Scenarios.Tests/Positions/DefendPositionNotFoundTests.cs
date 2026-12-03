using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// An area with no usable position (backlog 0007, decided 2026-12-03). The fighter logs one
/// <see cref="PositionNotFound"/> event that says why, chooses nothing, stays where it is and drops the order:
/// <list type="bullet">
/// <item><see cref="PositionNotFoundReason.NoFieldOfFire"/>: points of the area can be reached, but from none of them can
/// the fighter see into the threat sector.</item>
/// <item><see cref="PositionNotFoundReason.NoReachablePoint"/>: no point of the area can be reached and stood on, for
/// example because the way there crosses a hard boundary (ADR 0009).</item>
/// </list>
/// A new event type is additive inside v1 (ADR 0014 rule 2); the golden log has a line for it.
/// </summary>
public class DefendPositionNotFoundTests
{
    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);

    private static ScenarioRun Order(RasterWorld world, Vec2 start, DefenceArea area)
    {
        var sim = Scenario.ForCombat().WithTerrain(world)
            .WithFighter("blue", start, Side.Blue, RulesOfEngagement.HoldFire)
            .Build();
        sim.Order("blue", new DefendPosition(area, East));
        sim.RunFor(TimeSpan.FromSeconds(5));
        return sim;
    }

    private static void AssertNothingChosen(ScenarioRun sim, Vec2 start)
    {
        Assert.Empty(sim.Events.OfType<PositionChosen>());
        sim.Unit("blue").Should().BeAt(start);
        Assert.Null(sim.Unit("blue").CurrentOrder);
    }

    [Fact]
    public void DN1_an_area_wholly_behind_a_wall_has_no_field_of_fire_and_the_fighter_says_so()
    {
        // A wall of buildings from y = 20 to 80; the area lies west of it, so every sight line into the threat sector
        // (east, 40 degrees wide) runs into the wall.
        var world = TestMap.Create(widthMeters: 400, heightMeters: 100)
            .Fill(TerrainClass.Building, fromX: 220, fromY: 20, toX: 222, toY: 80).Build();
        var start = new Vec2(160, 50);

        var sim = Order(world, start, DefenceArea.Rectangle(new Vec2(200, 40), new Vec2(216, 60)));

        var notFound = Assert.Single(sim.Events.OfType<PositionNotFound>());
        Assert.Equal("blue", notFound.AgentId);
        Assert.Equal(PositionNotFoundReason.NoFieldOfFire, notFound.Reason);
        AssertNothingChosen(sim, start);
    }

    [Fact]
    public void DN2_an_area_only_reachable_across_a_hard_boundary_has_no_reachable_point_and_the_fighter_says_so()
    {
        // ADR 0009: leaving the forest crosses a hard boundary, and the fighter has no permit. The area lies wholly in
        // the open east of the forest.
        var world = TestMap.Create(widthMeters: 400, heightMeters: 100)
            .Fill(TerrainClass.Forest, fromX: 160, fromY: 0, toX: 220, toY: 100).Build();
        var start = new Vec2(200, 50);

        var sim = Order(world, start, DefenceArea.Rectangle(new Vec2(240, 30), new Vec2(280, 70)));

        var notFound = Assert.Single(sim.Events.OfType<PositionNotFound>());
        Assert.Equal(PositionNotFoundReason.NoReachablePoint, notFound.Reason);
        AssertNothingChosen(sim, start);
    }
}
