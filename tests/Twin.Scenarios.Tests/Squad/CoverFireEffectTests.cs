using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Rules of the machine gunner's cover fire (backlog 0016) that the review of PR #99 (2026-12-15) found no test for: a
/// direction burst may hit an enemy in sight near its aim point and puts it under fire, forest on the way weakens its
/// pressure (CF6); no burst at an aim point out of range (CF5); no cover fire after a squad cease fire.
/// <para>
/// The layout of <see cref="CoverFireTests"/>: open flat ground 240 m × 320 m, the reference squad in a row facing north
/// from rj at (100, 41), kk at (121, 41), defending where it stands; red-a at (170, 281) and red-b at (180, 281) holding
/// fire, 240 m north; 0003's fire sector narrowed to 10°. Once rj and kk know of both red fighters, a test orders the
/// objective, (100, 141); the first bound goes to the point team, which kk covers. Weapons never hit unless a test says
/// otherwise.
/// </para>
/// </summary>
public class CoverFireEffectTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Advance = TimeSpan.FromMinutes(25);
    private static readonly Vec2 Leader = new(100, 41);
    private static readonly Vec2 Objective = new(100, 141);
    private static readonly string[] Reds = ["red-a", "red-b"];

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    /// <summary>
    /// The layout, run until rj and kk know of both red fighters. kk carries <paramref name="gun"/> (default: a machine gun
    /// that never hits); the squad's doctrine has <paramref name="rules"/> (default: the spec's). With
    /// <paramref name="hidden"/>, both red fighters go prone behind a low mound in front of them once known, out of the
    /// squad's sight, and the fire they took while in sight wears off first.
    /// </summary>
    private static ScenarioRun Squad(
        WeaponProfile? gun = null, CoverFireRules? rules = null, bool hidden = false, Func<TestMap, TestMap>? terrain = null)
    {
        var map = TestMap.Create(widthMeters: 240, heightMeters: 320);
        if (hidden)
        {
            map.WithMound(fromX: 160, fromY: 276, toX: 240, toY: 279, height: 0.6); // hides a fighter lying prone at y 281
        }

        map = terrain?.Invoke(map) ?? map;
        var sim = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine with { CoverFire = rules ?? SpecCoverFire.Rules })
            // Exact reports: cover fire is specified for them so far (backlog 0015 B4, open question).
            .WithCombatRules(SpecCoverFire.NarrowFireSector(SpecBelief.ExactReports))
            .WithTerrain(map.Build())
            .WithSquad(SpecSquad.Reference(), Leader, rules: RulesOfEngagement.ReturnFire,
                weapons: m => m.UnitId == "kk" && gun is not null ? gun : NeverHits(m))
            .WithFighter("red-a", new Vec2(170, 281), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithFighter("red-b", new Vec2(180, 281), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .Build()
            .Order("rj", new Defend(Leader));
        sim.RunUntil(s => Reds.All(id => s.Simulation.KnowsOf("rj", id) && s.Simulation.KnowsOf("kk", id)), TwoMinutes,
            "rj and kk know of both red fighters");
        if (hidden)
        {
            foreach (var id in Reds)
            {
                sim.Order(id, new SetPosture(Posture.Prone));
            }

            sim.RunUntil(s => Reds.All(id => !s.Simulation.CanSee("kk", id) && !s.Unit(id).IsSuppressed), TwoMinutes,
                "both red fighters are out of kk's sight and not suppressed");
        }

        return sim;
    }

    /// <summary>The bounds ordered since <paramref name="time"/>.</summary>
    private static List<SpecAdvance.Bound> BoundsSince(ScenarioRun sim, double time) =>
        SpecAdvance.Bounds(sim).Where(b => b.Time >= time).ToList();

    /// <summary>Orders the objective and runs until the second bound; the first is the point team's.</summary>
    private static (SpecAdvance.Bound First, SpecAdvance.Bound Second) FirstBound(ScenarioRun sim)
    {
        var ordered = sim.Order("rj", new TakeObjective(Objective)).TimeSeconds;
        sim.RunUntil(s => BoundsSince(s, ordered).Count >= 2, Advance, "rj has ordered two bounds");
        var bounds = BoundsSince(sim, ordered);
        Assert.Equal(SpecSquad.PointTeam, bounds[0].Team);
        return (bounds[0], bounds[1]);
    }

    private static List<DirectionFired> BurstsDuring(ScenarioRun sim, SpecAdvance.Bound first, SpecAdvance.Bound second) =>
        SpecCoverFire.Bursts(sim, "kk").Where(e => e.Time > first.Time && e.Time < second.Time).ToList();

    // ---- CF6: the effect of a direction burst ----

    [Fact]
    public void A_direction_burst_may_hit_an_enemy_in_sight_near_its_aim_point()
    {
        // kk's machine gun hits; no burst is aimed, and a direction burst hits as often as an aimed snap burst would.
        var sim = Squad(gun: SpecSuppression.MachineGun, rules: SpecCoverFire.Rules with { AimedShare = 0, HitFactor = 1 });

        var (first, second) = FirstBound(sim);

        Assert.NotEmpty(BurstsDuring(sim, first, second));
        Assert.DoesNotContain(sim.ShotsBy("kk"), e => e.Time > first.Time && e.Time < second.Time);
        Assert.Contains(sim.Events.OfType<HealthChanged>(), e => Reds.Contains(e.AgentId) && e.Time > first.Time && e.Time < second.Time);
    }

    /// <summary>What <see cref="HiddenInTheOpen"/> records at the second bound.</summary>
    private static readonly BoundRecord Hidden = new();

    private sealed class BoundRecord
    {
        public SpecAdvance.Bound? First { get; set; }

        public SpecAdvance.Bound? Second { get; set; }

        /// <summary>red-a's peak pressure during the first bound.</summary>
        public double PeakPressure { get; set; }
    }

    /// <summary>
    /// The hidden red fighters on open ground, run as <see cref="FirstBound"/> does once for the facts that only read it
    /// (they must not order, step or run it on); with red-a's peak pressure as <see cref="PeakPressureDuringTheFirstBound"/>
    /// measures it, recorded in <see cref="Hidden"/>.
    /// </summary>
    private static readonly SharedRun HiddenInTheOpen = SharedRun.Start(RedsHidden, () => Squad(hidden: true))
        .Stage(SecondBound, sim => (Hidden.First, Hidden.Second, Hidden.PeakPressure) = PeakPressureDuringTheFirstBound(sim, untilSecondBound: true));

    private const string RedsHidden = "rj and kk know of both red fighters, and both are hidden";
    private const string SecondBound = "rj has ordered two bounds";

    [Fact]
    public void A_direction_burst_puts_an_enemy_near_its_aim_point_under_fire()
    {
        var sim = HiddenInTheOpen.Require(SecondBound);
        var (first, second) = (Hidden.First!, Hidden.Second!);

        Assert.NotEmpty(BurstsDuring(sim, first, second));
        Assert.Contains(sim.Events.OfType<FiredUpon>(), e => e.AgentId == "red-a" && e.EnemyId == "kk" && e.Time > first.Time);
    }

    [Fact]
    public void Forest_on_the_way_to_the_aim_point_weakens_the_pressure_of_a_direction_burst()
    {
        // The same hidden red fighters, with and without a forest belt 10 m deep across kk's lines of fire, 40 m short of
        // them: the forest lowers the pressure red-a takes during the bound.
        HiddenInTheOpen.Require(SecondBound);
        var open = Hidden.PeakPressure;
        var forest = PeakPressureDuringTheFirstBound(Squad(hidden: true, terrain: map => map.Fill(TerrainClass.Forest, 140, 230, 240, 240))).Peak;

        Assert.True(open > 0, "the ground: red-a took no pressure in the open");
        Assert.True(forest < 0.7 * open, $"red-a's peak pressure is {forest} through the forest and {open} in the open");
    }

    /// <summary>
    /// Orders the objective and returns red-a's highest suppression pressure while the first bound is under way, in the
    /// first two minutes after the order. Runs until the second bound is ordered (after which no pressure counts) or the
    /// two minutes are up; with <paramref name="untilSecondBound"/>, on until the second bound in any case, as
    /// <see cref="FirstBound"/> does, and returns both bounds.
    /// </summary>
    private static (SpecAdvance.Bound? First, SpecAdvance.Bound? Second, double Peak) PeakPressureDuringTheFirstBound(
        ScenarioRun sim, bool untilSecondBound = false)
    {
        var ordered = sim.Order("rj", new TakeObjective(Objective)).TimeSeconds;
        var lastTick = sim.Simulation.Tick + (long)Math.Ceiling(TimeSpan.FromMinutes(2).TotalSeconds * sim.Simulation.Config.TickRateHz);
        var peak = 0.0;
        sim.RunUntil(s =>
        {
            var bounds = BoundsSince(s, ordered).Count;
            if (bounds == 1 && s.Simulation.Tick <= lastTick)
            {
                peak = Math.Max(peak, s.Unit("red-a").SuppressionPressure);
            }

            return bounds >= 2 || (!untilSecondBound && s.Simulation.Tick >= lastTick);
        }, Advance, "rj has ordered two bounds, or two minutes are up");
        var all = BoundsSince(sim, ordered);
        if (untilSecondBound)
        {
            Assert.Equal(SpecSquad.PointTeam, all[0].Team);
        }

        return (all.ElementAtOrDefault(0), all.ElementAtOrDefault(1), peak);
    }

    // ---- CF5: out of range ----

    [Fact]
    public void No_direction_fire_at_aim_points_out_of_the_machine_guns_range()
    {
        // kk's machine gun reaches 200 m; the zone lies about 245 m off.
        var sim = Squad(gun: SpecSuppression.NeverHits(SpecSuppression.MachineGun) with { MaxRangeMeters = 200 });

        var (first, second) = FirstBound(sim);

        Assert.Empty(BurstsDuring(sim, first, second));
    }

    // ---- CF1: cease fire ----

    [Fact]
    public void No_cover_fire_after_a_squad_cease_fire()
    {
        var sim = Squad();
        sim.RunFor(TimeSpan.FromSeconds(20)); // rj's fire distribution reaches everyone
        var ceaseFire = sim.Command("rj", new SquadCeaseFire());
        sim.RunUntil(s => s.ReceivedBy("kk", ceaseFire) is not null, TwoMinutes, "the cease fire reaches kk");

        var (first, second) = FirstBound(sim);

        Assert.DoesNotContain(sim.Events.OfType<CommandIssued>(), e => e.AgentId == "rj" && e.Time > ceaseFire.Time &&
            e.Command.StartsWith(SpecSquad.DirectSquadFireCommand, StringComparison.Ordinal)); // the ground: still under it
        Assert.Contains(sim.Events.OfType<CommandIssued>(), e => e.AgentId == "rj" && e.Time > first.Time - 1e-9 &&
            e.Command.StartsWith(SpecCoverFire.CoverBoundCommand, StringComparison.Ordinal)); // the ground: the cover command
        Assert.Empty(BurstsDuring(sim, first, second));
    }
}
