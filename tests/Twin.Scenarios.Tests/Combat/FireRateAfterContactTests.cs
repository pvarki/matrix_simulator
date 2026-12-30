using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// The rate of fire at a far and at a near enemy, from the first shot on. At a standing enemy 150 m off a soldier fires at a
/// fifth of its weapon's rate, so most of its rounds are not spent in the first minutes; at one within 25 m at the full
/// rate. Backlog 0029 part 1 (decided 2026-12-30) replaced the full rate of the first 10 s of contact (backlog 0024 D5): the
/// rate follows the chance to hit from the start (<see cref="FireDensityTests"/>).
/// <para>
/// Blue stands at (50, 100) on open flat ground under free fire, alone; red holds fire. Observation is off, so blue sees red
/// from the start. Blue's rifle never hits (hit chance 0 at any range, which scoring ignores), so red stays in the fight
/// and blue keeps firing: the rifle fires an aimed shot every 2 s. The spec rules keep the full rate for other tests; these
/// turn the slowing on (<see cref="SpecShooting.SlowingTargeting"/>).
/// </para>
/// </summary>
public class FireRateAfterContactTests
{
    private static readonly Vec2 Blue = new(50, 100);
    private static readonly WeaponProfile NeverHits = SpecShooting.Rifle with { HitProbabilityAtZero = 0 };

    private static ScenarioRun Fight(double redMeters) =>
        Scenario.ForCombat()
            .WithCombatRules(SpecShooting.Rules with { Doctrine = SpecShooting.Rules.Doctrine with { Targeting = SpecShooting.SlowingTargeting } })
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 200).Build())
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.FreeFire, NeverHits)
            .WithFighter("red", Blue + new Vec2(redMeters, 0), Side.Red, RulesOfEngagement.HoldFire)
            .Build();

    private static int ShotsBetween(ScenarioRun sim, double from, double to) =>
        sim.ShotsBy("blue").Count(s => s.Time >= from && s.Time < to);

    [Fact]
    public void The_first_ten_seconds_of_contact_are_no_denser_than_the_rest()
    {
        var sim = Fight(redMeters: 150);

        sim.RunFor(TimeSpan.FromSeconds(10));

        // One shot every 10 s: the first at once, the next when the 10 s are over, give or take a tick.
        Assert.InRange(ShotsBetween(sim, 0, 10), 1, 2);
    }

    [Fact]
    public void After_ten_seconds_a_soldier_fires_at_a_far_enemy_at_a_fifth_of_the_rate()
    {
        var sim = Fight(redMeters: 150);

        sim.RunFor(TimeSpan.FromSeconds(70));

        // One shot every 10 s instead of every 2 s: 6 in the minute after the first 10 s, not 30.
        Assert.InRange(ShotsBetween(sim, 10, 70), 5, 8);
    }

    [Fact]
    public void After_ten_seconds_a_soldier_still_fires_at_an_enemy_within_25_m_at_the_full_rate()
    {
        var sim = Fight(redMeters: 20);

        sim.RunFor(TimeSpan.FromSeconds(70));

        Assert.InRange(ShotsBetween(sim, 10, 70), 28, 31);
    }
}
