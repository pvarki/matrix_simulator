using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Backlog 0029 part 4, an edge case found in review: "can fire from the pit" is the rule a shot is fired by (0024 D3: a
/// living own fighter within 1 m of the line of fire blocks it), not the drill's wide fire sector. The ground is
/// <see cref="StayingInThePitTests"/>'.
/// </summary>
public class StayingInThePitEdgeCaseTests
{
    private static readonly Vec2 Blue = new(41, 21);
    private static readonly WeaponProfile Rifle = SpecCoverFire.Harmless(SpecShooting.Rifle);

    [Fact]
    public void A_soldier_stays_in_its_pit_with_a_team_mate_ahead_but_clear_of_its_line_of_fire()
    {
        // The team mate is 20 m ahead and 5 m to the side: 14 degrees off the line to red, inside the drill's sector.
        var sim = Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 200, heightMeters: 60).WithMound(fromX: 53, fromY: 27, toX: 53, toY: 35, height: 0.5).Build())
            .WithPit(Blue, TimeSpan.FromHours(3))
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.ReturnFire, Rifle)
            .WithFighter("friend", Blue + new Vec2(20, -5), Side.Blue, RulesOfEngagement.HoldFire, Rifle)
            .WithFighter("red", new Vec2(141, 21), Side.Red, RulesOfEngagement.HoldFire, Rifle)
            .Build()
            .Order("red", new FireAt("blue"));

        var farthest = sim.Sample(TimeSpan.FromMinutes(2), s => s.Unit("blue").Position.Xy.DistanceTo(Blue)).Max(x => x.Value);

        Assert.True(farthest <= SpecDigging.PitRadiusMeters, $"blue went {farthest:0.0} m from its pit");
        Assert.Contains(sim.ShotsBy("blue"), s => s.Mode == FireMode.Aimed);
    }
}
