using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Backlog 0014, found in the review of PR #73 (2026-12-08): a pit protects a soldier standing still in it, whatever else
/// the soldier does: idle, firing, suppressed, pinned or changing posture. A soldier on the move through a pit is hit
/// as in the open (<b>[PROPOSAL]</b>, confirmed in the test review). Standing still, not idle: a soldier suppressed or
/// pinned in its pit keeps the pit exactly when it is under fire.
/// <para>
/// The ground is <see cref="DiggingTests"/>': flat and open, 400 by 200 m. r stands at (100, 100); a pit dug for three
/// hours lies at (200, 100), 100 m east of it. Nobody digs.
/// </para>
/// </summary>
public class PitStandingStillTests
{
    private static readonly Vec2 Shooter = new(100, 100);
    private static readonly Vec2 PitAt = new(200, 100);
    private static readonly TimeSpan Dug = TimeSpan.FromHours(3);
    private static readonly double Protection = SpecDigging.Protection(Dug.TotalSeconds);

    private static Scenario Ground() =>
        Scenario.ForCombat().WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 200).Build()).WithPit(PitAt, Dug);

    /// <summary>The chance r's aimed shot at b has now by the hit model, with b's pit protecting by <paramref name="pit"/>.</summary>
    private static double Chance(ScenarioRun sim, double pit)
    {
        var shooter = sim.Unit("r");
        var target = sim.Unit("b");
        return HitModel.Probability(
            SpecShooting.Rifle, SpecShooting.Rules, shooter.EyePosition.DistanceTo(target.AimPoint), 1, target.Posture,
            shooterSuppressed: false, shooterWounded: false, Experience.Regular, FireMode.Aimed, targetPitProtection: pit);
    }

    private static bool InThePit(ScenarioRun sim) => sim.Unit("b").Position.Xy.DistanceTo(PitAt) <= SpecDigging.PitRadiusMeters;

    [Fact]
    public void A_soldier_walking_through_a_pit_is_hit_as_in_the_open()
    {
        // b walks south across the pit's centre, from 20 m north of it to 20 m south.
        var sim = Ground()
            .WithFighter("r", Shooter, Side.Red, RulesOfEngagement.HoldFire)
            .WithFighter("b", PitAt + new Vec2(0, 20), Side.Blue, RulesOfEngagement.HoldFire)
            .Build()
            .Order("b", new MoveTo(PitAt - new Vec2(0, 20)));

        var samples = sim.Sample(TimeSpan.FromMinutes(1), s => (
            Crossing: s.Unit("b").Activity == UnitActivity.Moving && InThePit(s),
            Chance: s.Simulation.HitChance("r", "b"),
            InTheOpen: Chance(s, pit: 0)));

        var crossing = samples.Where(x => x.Value.Crossing).ToList();
        Assert.True(crossing.Count > 0, "the ground: b was never in the pit while on the move");
        Assert.All(crossing, x => Assert.True(
            Math.Abs(x.Value.Chance - x.Value.InTheOpen) <= 1e-12,
            $"at {x.Time:0.#} s, on the move in the pit, b's hit chance is {x.Value.Chance}, not the open ground's {x.Value.InTheOpen}"));
    }

    [Fact]
    public void A_soldier_that_walks_into_a_pit_and_stops_there_is_protected_by_it()
    {
        var sim = Ground()
            .WithFighter("r", Shooter, Side.Red, RulesOfEngagement.HoldFire)
            .WithFighter("b", PitAt + new Vec2(0, 20), Side.Blue, RulesOfEngagement.HoldFire)
            .Build()
            .Order("b", new MoveTo(PitAt))
            .RunUntil(s => s.Unit("b").IsIdle && InThePit(s), TimeSpan.FromMinutes(1), "b has stopped in the pit");

        Assert.Equal(Chance(sim, Protection), sim.Simulation.HitChance("r", "b"), 12);
    }

    [Fact]
    public void A_soldier_standing_still_in_a_pit_keeps_its_protection_while_suppressed_pinned_or_changing_posture()
    {
        // r fires on b in its pit for three minutes; b holds its fire and stays where it is.
        var sim = Ground()
            .WithFighter("r", Shooter, Side.Red, RulesOfEngagement.HoldFire)
            .WithFighter("b", PitAt, Side.Blue, RulesOfEngagement.HoldFire)
            .Build()
            .Order("r", new FireAt("b"));

        var samples = sim.Sample(TimeSpan.FromMinutes(3), s => (
            s.Unit("b").Activity,
            Chance: s.Simulation.HitChance("r", "b"),
            InThePit: Chance(s, Protection)));

        var busy = samples.Where(x => x.Value.Activity is UnitActivity.Suppressed or UnitActivity.Pinned or UnitActivity.ChangingPosture).ToList();
        Assert.True(busy.Exists(x => x.Value.Activity == UnitActivity.Suppressed), "the ground: b was never suppressed");
        Assert.All(busy, x => Assert.True(
            Math.Abs(x.Value.Chance - x.Value.InThePit) <= 1e-12,
            $"at {x.Time:0.#} s, {x.Value.Activity} in its pit, b's hit chance is {x.Value.Chance}, not {x.Value.InThePit}"));
    }
}
