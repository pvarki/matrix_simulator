using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Fire slows after the first seconds of contact (backlog 0024 follow-up, decided 2026-12-20). For the first 10 s after a
/// soldier first sees an enemy it fires at its weapon's rate; after that at a fifth of it (its time between shots five
/// times as long), so most of its rounds are not spent in the first minutes. An enemy within 25 m is still fired at at the
/// full rate. A soldier that has seen no enemy for 5 minutes gets a new 10 s of full fire at its next sighting.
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
    public void A_soldier_fires_at_the_full_rate_for_the_first_ten_seconds_of_contact()
    {
        var sim = Fight(redMeters: 150);

        sim.RunFor(TimeSpan.FromSeconds(10));

        // One shot every 2 s: 5 in 10 s, give or take one at either end.
        Assert.InRange(ShotsBetween(sim, 0, 10), 4, 6);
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
