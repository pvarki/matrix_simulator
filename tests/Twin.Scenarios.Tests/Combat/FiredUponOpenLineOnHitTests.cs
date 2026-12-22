using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Backlog 0015, task 6 item 3, the shot that hits: a hit also puts the target prone, so the open line is judged where
/// it stood when the shot arrived, as for a miss that suppresses (<see cref="FiredUponOpenLineTests"/>, same layout:
/// a 0.6 m mound on x = 43–45 hides red from blue's prone eye but not from its standing eye).
/// </summary>
public class FiredUponOpenLineOnHitTests
{
    private static readonly Vec2 Blue = new(41, 21);
    private static readonly Vec2 Red = new(91, 21);
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);

    [Fact]
    public void A_shot_that_hits_and_puts_its_target_prone_still_gets_the_open_line_error()
    {
        var world = TestMap.Create(widthMeters: 120, heightMeters: 100)
            .WithMound(fromX: 43, fromY: 10, toX: 45, toY: 30, height: 0.6).Build();
        var sim = Scenario.ForCombat().WithCombatRules(SpecBelief.Rules).WithSeed(1).WithTerrain(world)
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", Red, Side.Red, RulesOfEngagement.HoldFire,
                SpecShooting.Rifle with { HitProbabilityAtZero = 1, HitFalloffMeters = 1e9, Rounds = 1 })
            .Build()
            .Order("blue", new Watch(new Vec2(-1, 0)))
            .Order("red", new Watch(Blue - Red));
        sim.RunUntil(s => s.Simulation.KnowsOf("red", "blue"), OneMinute, "red spots blue");
        sim.Order("red", new FireAt("blue"));
        sim.RunUntil(s => s.ShotsBy("red").Any(), OneMinute, "red fires");

        Assert.True(sim.ShotsBy("red")[0].Hit, "the layout: the shot hits");
        Assert.Equal(Posture.Prone, sim.Unit("blue").Posture);
        var contact = SpecTracking.Contact(sim, "blue", "red");
        Assert.NotNull(contact);
        Assert.Equal(SpecBelief.FiredUponRadius(Red.DistanceTo(Blue), openLine: true), contact.Radius!.Value, 6);
    }
}
