using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Backlog 0029, SP2 and SP4 together: a soldier in a dug-in pit whose only attacker is out of sight does not stay there if a
/// team mate stands on the line of fire, as it could not fire back when the attacker shows itself.
/// <para>The ground is <see cref="UnseenInThePitTests"/>'.</para>
/// </summary>
public class UnseenBehindItsOwnTests
{
    private static readonly Vec2 Blue = new(41, 21);
    private static readonly WeaponProfile Rifle = SpecCoverFire.Harmless(SpecShooting.Rifle);

    [Theory]
    [InlineData(0, true)]
    [InlineData(5, false)]
    public void A_soldier_leaves_its_pit_for_an_unseen_attacker_only_if_its_own_block_the_line_of_fire(double sideways, bool leaves)
    {
        // The team mate stands 3 m in front, on the line to red or 5 m to the side of it.
        var sim = Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 200, heightMeters: 60)
                .WithMound(fromX: 53, fromY: 27, toX: 53, toY: 35, height: 0.5)
                .WithMound(fromX: 91, fromY: 17, toX: 91, toY: 23, height: 0.9)
                .Build())
            .WithPit(Blue, TimeSpan.FromHours(3))
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.ReturnFire, Rifle)
            .WithFighter("friend", Blue + new Vec2(3, -sideways), Side.Blue, RulesOfEngagement.HoldFire, Rifle)
            .WithFighter("red", new Vec2(141, 21), Side.Red, RulesOfEngagement.HoldFire, Rifle with { Rounds = 1 })
            .Build()
            .Order("red", new FireAt("blue"));
        sim.RunUntil(s => s.ShotsBy("red").Count > 0, TimeSpan.FromSeconds(10), "red fires its round");
        sim.Order("red", new CeaseFire()).Order("red", new SetPosture(Posture.Prone));
        sim.RunFor(TimeSpan.FromSeconds(3));
        Assert.False(sim.Simulation.CanSee("blue", "red"), "precondition: red is out of blue's sight");

        var farthest = sim.Sample(TimeSpan.FromMinutes(2), s => s.Unit("blue").Position.Xy.DistanceTo(Blue)).Max(x => x.Value);

        Assert.True(farthest > SpecDigging.PitRadiusMeters == leaves, $"blue went {farthest:0.0} m from its pit");
    }
}
