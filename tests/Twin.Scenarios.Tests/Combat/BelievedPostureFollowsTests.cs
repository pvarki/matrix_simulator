using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// The believed posture follows the enemy while the agent observes it (backlog 0015 B3, review of PR #93). The agent's own
/// belief is read here, not the live snapshot, which gives an observed contact the enemy's true posture anyway: decisions
/// read the belief, so cover and firing positions depend on it.
/// <para>
/// Open flat ground 120 m × 120 m. Blue stands at (20, 20) holding fire, watching red; red stands at (80, 80), about 85 m
/// north-east, holding fire. Observation on, exact belief.
/// </para>
/// </summary>
public class BelievedPostureFollowsTests
{
    [Fact]
    public void A_tick_after_an_observed_enemy_changes_posture_the_agents_belief_has_the_new_posture()
    {
        var blue = new Vec2(20, 20);
        var red = new Vec2(80, 80);
        var sim = Scenario.ForCombat().WithCombatRules(SpecBelief.Exact)
            .WithTerrain(TestMap.Create(widthMeters: 120, heightMeters: 120).Build())
            .WithFighter("blue", blue, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", red, Side.Red, RulesOfEngagement.HoldFire)
            .Build()
            .Order("blue", new Watch(red - blue));
        sim.RunUntil(s => s.Simulation.KnowsOf("blue", "red"), TimeSpan.FromMinutes(1), "blue spots red");
        Assert.Equal(Posture.Standing, sim.Unit("blue").Belief.ByEnemy["red"].Posture);

        sim.Order("red", new SetPosture(Posture.Crouching));
        sim.RunUntil(s => s.Unit("red").Posture == Posture.Crouching, TimeSpan.FromSeconds(10), "red crouches");
        sim.Step();

        Assert.Equal(Posture.Crouching, sim.Unit("blue").Belief.ByEnemy["red"].Posture);
    }
}
