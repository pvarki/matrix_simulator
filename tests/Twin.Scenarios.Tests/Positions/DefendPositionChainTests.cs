using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// A group given one shared area holds together as a chain (backlog 0008, decided 2026-12-04): each member keeps the
/// best distance (10 m in forest) to the members before and after it in the group's order, so the group does not split
/// into pairs. The ground: a forest west of x = 225, its edge facing the threat (east) and uniform along its length.
/// The shared area is a strip 180 m long just inside the edge. The four members start as two pairs, 10 m apart within a
/// pair and 40 m between the pairs. With one shared area they choose one after another, each next to where the one
/// before is going, and end as one chain. (Measured before the chain rule, 2026-12-04: spacing to the nearest teammate
/// with a shared area already gave this, even with the pairs 100 m apart; the test guards it. The chain rule itself is
/// specified in TeammateChainScoreTests.)
/// </summary>
public class DefendPositionChainTests
{
    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);
    private static readonly DefenceArea Area = DefenceArea.Rectangle(new Vec2(205, 60), new Vec2(224, 240));
    private static readonly string[] Members = ["m1", "m2", "m3", "m4"];

    [Fact]
    public void DCH1_two_pairs_of_one_group_close_up_into_one_chain()
    {
        var world = TestMap.Create(widthMeters: 500, heightMeters: 300)
            .Fill(TerrainClass.Forest, fromX: 0, fromY: 0, toX: 225, toY: 300).Build();
        var scenario = Scenario.ForCombat().WithTerrain(world);
        double[] startY = [100, 110, 150, 160];
        for (var i = 0; i < Members.Length; i++)
        {
            scenario.WithFighter(Members[i], new Vec2(180, startY[i]), Side.Blue, RulesOfEngagement.HoldFire, unitId: "team");
        }

        var sim = scenario.Build();
        foreach (var member in Members)
        {
            sim.Order(member, new DefendPosition(Area, East));
        }

        sim.RunFor(TimeSpan.FromMinutes(5));

        var at = Members.Select(m => sim.Unit(m).Position.Xy).ToList();
        for (var i = 1; i < at.Count; i++)
        {
            Assert.InRange(at[i - 1].DistanceTo(at[i]), 5, 20);
        }

        var extent = at.SelectMany(p => at.Select(q => p.DistanceTo(q))).Max();
        Assert.True(extent <= 60, $"the group is spread over {extent:0} m: {string.Join(", ", at)}");
        Assert.All(at, p => Assert.Equal(TerrainClass.Forest, world.ClassAt(p.X, p.Y)));
    }
}
