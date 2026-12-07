using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// Teammates spread out in their defensive positions (backlog 0008, decided 2026-12-04): the best distance to the
/// nearest teammate is the squad doctrine's interval in forest (10 m) and twice it in the open (20 m), in the first
/// choice and while improving. The ground: a forest west of x = 225, its edge facing the threat (east) and uniform along
/// its length. The area is a strip 100 m long just inside that edge, so a fighter on its own takes the edge spot nearest
/// to where it starts. Two fighters of one group start side by side, so on their own each would take the same spot.
/// </summary>
public class DefendPositionSpacingTests
{
    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);
    private static readonly DefenceArea Area = DefenceArea.Rectangle(new Vec2(205, 100), new Vec2(224, 200));
    private static readonly Vec2 StartA = new(180, 150);
    private static readonly Vec2 StartB = new(180, 152);

    private static RasterWorld World() => TestMap.Create(widthMeters: 500, heightMeters: 300)
        .Fill(TerrainClass.Forest, fromX: 0, fromY: 0, toX: 225, toY: 300).Build();

    private static ScenarioRun Defend(params (string Id, Vec2 At)[] fighters)
    {
        var scenario = Scenario.ForCombat().WithTerrain(World());
        foreach (var (id, at) in fighters)
        {
            scenario.WithFighter(id, at, Side.Blue, RulesOfEngagement.HoldFire, unitId: "team");
        }

        var sim = scenario.Build();
        foreach (var (id, _) in fighters)
        {
            sim.Order(id, new DefendPosition(Area, East));
        }

        sim.RunFor(TimeSpan.FromMinutes(3));
        return sim;
    }

    [Fact]
    public void DS1_two_teammates_ordered_to_the_same_edge_spread_out_instead_of_taking_the_same_spot()
    {
        // On their own they would take the same spot.
        var aloneA = Defend(("a", StartA)).Unit("a").Position.Xy;
        var aloneB = Defend(("b", StartB)).Unit("b").Position.Xy;
        Assert.True(aloneA.DistanceTo(aloneB) <= 4, $"alone they end at {aloneA} and {aloneB}; the test needs them close");

        var sim = Defend(("a", StartA), ("b", StartB));

        var a = sim.Unit("a").Position.Xy;
        var b = sim.Unit("b").Position.Xy;
        Assert.InRange(a.DistanceTo(b), 6, 16);
        Assert.Equal(TerrainClass.Forest, World().ClassAt(a.X, a.Y));
        Assert.Equal(TerrainClass.Forest, World().ClassAt(b.X, b.Y));
    }

    [Fact]
    public void DS2_the_position_chosen_event_carries_the_spacing_term()
    {
        var sim = Defend(("a", StartA), ("b", StartB));

        // The second to choose sees the first one's chosen spot; both are scored for spacing.
        var chosen = sim.Events.OfType<PositionChosen>().ToList();
        Assert.Equal(2, chosen.Count);
        Assert.All(chosen, c => Assert.InRange(c.Score.Spacing, 0, 1));
        Assert.Contains(chosen, c => c.Score.Spacing < 1);
    }
}
