using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// The machine gunner keeps rounds for the bounds (backlog 0016, part D0, CF8; rates decided by the developer,
/// 2026-12-14). Without an order a squad's machine gunner fires a burst at most every 2 s while another team of its squad
/// bounds and at most every 5 s otherwise; fire on an order keeps the weapon's own rate, and so do the riflemen.
/// <para>
/// The layout of <see cref="CoverFireTests"/>: open flat ground, the reference squad in a row facing north from rj at
/// (100, 41), ordered to defend there, weapons that never hit, and two red fighters holding fire in plain sight 240 m
/// north, red-a at (170, 281) and red-b at (180, 281). The machine gun's own rates are a burst every 2 s aimed and every
/// 1 s as snap fire; a rifle's a shot every 2 s aimed.
/// </para>
/// </summary>
public class CoverFireRateTests
{
    private const double Epsilon = 1e-6;
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly Vec2 Leader = new(100, 41);
    private static readonly string[] Riflemen = ["j1", "j2", "k1", "k2", "t1"];
    private static readonly string[] Watchers = ["rj", "kk"];

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    /// <summary>
    /// The layout, the squad ordered to defend where it stands before contact (0006 AW10: it holds and never strikes on
    /// its own), run until rj and kk know of both red fighters.
    /// </summary>
    private static ScenarioRun Squad()
    {
        var sim = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecCoverFire.Doctrine)
            .WithCombatRules(SpecCoverFire.NarrowFireSector(SpecSpotting.Rules))
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 320).Build())
            .WithSquad(SpecSquad.Reference(), Leader, rules: RulesOfEngagement.ReturnFire, weapons: NeverHits)
            .WithFighter("red-a", new Vec2(170, 281), Side.Red, RulesOfEngagement.HoldFire)
            .WithFighter("red-b", new Vec2(180, 281), Side.Red, RulesOfEngagement.HoldFire)
            .Build()
            .Order("rj", new Defend(Leader));
        return sim.RunUntil(s => Watchers.All(id => s.Simulation.KnowsOf(id, "red-a") && s.Simulation.KnowsOf(id, "red-b")),
            TwoMinutes, "rj and kk know of both red fighters");
    }

    /// <summary>The squad holds, so no team bounds, and fights for a minute.</summary>
    private static ScenarioRun Holding()
    {
        var sim = Squad();
        sim.RunUntil(s => s.ShotsBy("kk").Count > 0, TwoMinutes, "kk fires");
        return sim.RunFor(TimeSpan.FromSeconds(60));
    }

    private static List<double> Gaps(IEnumerable<double> times)
    {
        var sorted = times.Order().ToList();
        return sorted.Zip(sorted.Skip(1), (a, b) => b - a).ToList();
    }

    [Fact]
    public void Between_bounds_the_machine_gunner_fires_a_burst_at_most_every_5_s()
    {
        var sim = Holding();

        var gaps = Gaps(sim.ShotsBy("kk").Select(e => e.Time));

        Assert.True(gaps.Count >= 5, $"kk fired {gaps.Count + 1} bursts");
        Assert.All(gaps, g => Assert.True(g >= SpecCoverFire.SustainedSecondsPerBurst - Epsilon, $"a gap of {g} s"));
        Assert.Contains(gaps, g => Math.Abs(g - SpecCoverFire.SustainedSecondsPerBurst) < Epsilon); // and keeps that rate
    }

    [Fact]
    public void During_a_bound_the_machine_gunner_fires_a_burst_every_2_s()
    {
        var sim = Squad();
        var ordered = sim.Order("rj", new TakeObjective(new Vec2(100, 141))).TimeSeconds;
        sim.RunUntil(s => SpecAdvance.Bounds(s).Count(b => b.Time >= ordered) >= 2, TimeSpan.FromMinutes(25), "rj has ordered two bounds");
        var bounds = SpecAdvance.Bounds(sim).Where(b => b.Time >= ordered).ToList();

        // Every burst, aimed or direction, after the bound's tick (it is ordered after fire) and before the next bound's.
        bool InBound(double time) => time > bounds[0].Time && time < bounds[1].Time;
        var times = SpecCoverFire.Bursts(sim, "kk").Select(b => b.Time).Concat(sim.ShotsBy("kk").Select(e => e.Time)).Where(InBound).ToList();
        var gaps = Gaps(times);

        Assert.True(times.Count >= 4, $"kk fired {times.Count} bursts in the point team's bound");
        Assert.Contains(SpecCoverFire.Bursts(sim, "kk"), b => InBound(b.Time)); // it is the cover fire
        Assert.All(gaps, g => Assert.True(g >= SpecCoverFire.CoverSecondsPerBurst - Epsilon, $"a gap of {g} s"));
        Assert.Contains(gaps, g => Math.Abs(g - SpecCoverFire.CoverSecondsPerBurst) < Epsilon);
    }

    [Fact]
    public void A_rifleman_keeps_the_rate_of_its_weapon()
    {
        var sim = Holding();

        Assert.Contains(Riflemen, id => Gaps(sim.ShotsBy(id).Select(e => e.Time)).Any(g => Math.Abs(g - SpecShooting.Rifle.SecondsPerShot) < Epsilon));
    }

    [Fact]
    public void An_ordered_machine_gunner_fires_at_the_rate_of_its_weapon()
    {
        var sim = Squad();
        sim.RunUntil(s => s.SpottedBy("kk", "red-a") is not null, TwoMinutes, "kk spots red-a");
        var from = sim.Order("kk", new FireAt("red-a")).TimeSeconds;

        sim.RunFor(TimeSpan.FromSeconds(30));

        var gaps = Gaps(sim.ShotsBy("kk").Where(e => e.Time > from && e.TargetId == "red-a").Select(e => e.Time));
        Assert.Contains(gaps, g => Math.Abs(g - SpecSuppression.MachineGun.SecondsPerShot) < Epsilon); // aimed, 2 s
    }
}
