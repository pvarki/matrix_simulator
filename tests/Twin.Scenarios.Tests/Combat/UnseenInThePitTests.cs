using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Backlog 0029 SP4 (decided 2026-12-30): a soldier fired upon in a dug-in pit also stays there when it cannot fire back
/// because no attacker is in sight, as none can see it either.
/// <para>
/// The ground is <see cref="StayingInThePitTests"/>', with a 0.9 m bank halfway to red. Red, standing, sees blue over it and
/// fires its only round, then lies down behind it. From the pit blue cannot see red lying down, but from the covered firing
/// position 12 m away, past the end of the bank, it could.
/// </para>
/// </summary>
public class UnseenInThePitTests
{
    private static readonly Vec2 Blue = new(41, 21);
    private static readonly WeaponProfile Rifle = SpecCoverFire.Harmless(SpecShooting.Rifle);

    /// <summary>The farthest blue gets from where it stood in the two minutes after red's round.</summary>
    private static double FarthestAfterRedsRound(TimeSpan dug)
    {
        var sim = Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 200, heightMeters: 60)
                .WithMound(fromX: 53, fromY: 27, toX: 53, toY: 35, height: 0.5)
                .WithMound(fromX: 91, fromY: 17, toX: 91, toY: 23, height: 0.9)
                .Build())
            .WithPit(Blue, dug)
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.ReturnFire, Rifle)
            .WithFighter("red", new Vec2(141, 21), Side.Red, RulesOfEngagement.HoldFire, Rifle with { Rounds = 1 })
            .Build()
            .Order("red", new FireAt("blue"));
        sim.RunUntil(s => s.ShotsBy("red").Count > 0, TimeSpan.FromSeconds(10), "red fires its round");
        sim.Order("red", new CeaseFire()).Order("red", new SetPosture(Posture.Prone));
        sim.RunFor(TimeSpan.FromSeconds(3));
        Assert.False(sim.Simulation.CanSee("blue", "red"), "precondition: red is out of blue's sight");
        Assert.False(sim.Simulation.CanSee("red", "blue"), "precondition: blue is out of red's sight");

        return sim.Sample(TimeSpan.FromMinutes(2), s => s.Unit("blue").Position.Xy.DistanceTo(Blue)).Max(x => x.Value);
    }

    [Fact]
    public void SP4_a_soldier_that_no_attacker_sees_stays_in_its_dug_in_pit()
    {
        var farthest = FarthestAfterRedsRound(dug: TimeSpan.FromHours(3));

        Assert.True(farthest <= SpecDigging.PitRadiusMeters, $"blue went {farthest:0.0} m from its pit");
    }

    [Fact]
    public void SP4_from_a_shallow_pit_it_moves_to_a_firing_position()
    {
        // The counterpart: there is a firing position to go to, and only the pit's depth differs.
        var farthest = FarthestAfterRedsRound(dug: TimeSpan.FromMinutes(5));

        Assert.True(farthest > SpecDigging.PitRadiusMeters, "blue stayed in its shallow pit");
    }
}
