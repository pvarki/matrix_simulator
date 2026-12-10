using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// The drill's contact report on belief (backlog 0015 B3.4): it reports the attacker the agent believes nearest, where it
/// believes it; with no contact of any attacker left, it places none. Edge cases found in the review of B3.
/// <para>
/// A wall 1.2 m high, the cells x = 88–90 (or, far east, 738–740), hides a standing shooter just east of it from blue
/// at (41, 21), while the shooter sees blue over it (the layout of <see cref="FiredUponContactTests"/>).
/// </para>
/// </summary>
public class FiredUponReportTests
{
    private static readonly Vec2 Blue = new(41, 21);
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);

    [Fact]
    public void The_drill_reports_the_attacker_it_believes_nearest_not_the_one_truly_nearest()
    {
        // Observation off (exact belief). Red hits blue from A, 50 m east, and pins it; then walks behind the wall to B,
        // 71 m off. Grey fires from 58 m and stays. When the pin ends blue still believes red at A, nearer than grey, and
        // reports red there, although grey is truly nearer.
        var a = new Vec2(91, 21);
        var b = new Vec2(91, 71);
        var grey = new Vec2(91, 51);
        var world = TestMap.Create(widthMeters: 120, heightMeters: 100)
            .WithMound(fromX: 87, fromY: 10, toX: 89, toY: 80, height: 1.2).Build();
        var sim = Scenario.ForCombat().WithTerrain(world)
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.ReturnFire)
            .WithFighter("red", a, Side.Red, RulesOfEngagement.HoldFire,
                SpecShooting.Rifle with { HitProbabilityAtZero = 1, HitFalloffMeters = 1e9, Rounds = 1 })
            .WithFighter("grey", grey, Side.Red, RulesOfEngagement.HoldFire,
                SpecSuppression.NeverHits(SpecShooting.Rifle) with { Rounds = 1 })
            .Build()
            .Order("red", new FireAt("blue"));
        sim.RunUntil(s => s.ShotsBy("red").Any(), OneMinute, "red fires");
        sim.Step();
        Assert.Equal(Health.Pinned, sim.Unit("blue").Health);
        sim.Order("red", new MoveTo(b)).Order("grey", new FireAt("blue"));
        sim.RunUntil(s => s.ShotsBy("grey").Any() && s.Unit("red").Position.Xy.DistanceTo(b) <= 0.5, OneMinute, "grey fires, red walks to B");
        Assert.True(Blue.DistanceTo(grey) < Blue.DistanceTo(b), "the layout: grey is truly nearer than red");

        sim.RunUntil(s => s.Events.OfType<ContactReported>().Any(), TimeSpan.FromMinutes(2), "blue reports contact");

        var report = sim.Events.OfType<ContactReported>().Single();
        Assert.Equal("red", report.AttackerId);
        Assert.NotNull(report.Believed);
        Assert.True(report.Believed.Value.DistanceTo(a) <= 1e-6, $"blue should report red at {a}, not at {report.Believed}");
    }

    [Fact]
    public void A_contact_forgotten_before_the_report_leaves_no_belief_and_the_replay_still_matches()
    {
        // Observation on. Red fires one round from 700 m: the contact starts at 0.4 × 700 = 280 m, past the forget radius,
        // and is forgotten in the next tick, before the drill reports. The report places no attacker, and blue gets no
        // contact that the log does not show.
        var red = new Vec2(741, 21);
        var world = TestMap.Create(widthMeters: 800, heightMeters: 100)
            .WithMound(fromX: 737, fromY: 10, toX: 739, toY: 80, height: 1.2).Build();
        var sim = Scenario.ForCombat().WithCombatRules(SpecBelief.Rules).WithTerrain(world)
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.ReturnFire)
            .WithFighter("red", red, Side.Red, RulesOfEngagement.HoldFire,
                SpecSuppression.NeverHits(SpecShooting.Rifle) with { MaxRangeMeters = 900, Rounds = 1 })
            .Build()
            .Order("red", new Watch(Blue - red));
        sim.RunUntil(s => s.Simulation.KnowsOf("red", "blue"), TimeSpan.FromMinutes(2), "red spots blue");
        sim.Order("red", new FireAt("blue"));
        Assert.True(SpecBelief.FiredUponRadius(red.DistanceTo(Blue)) > SpecBelief.ForgetRadiusMeters, "the layout: far enough");

        var live = new List<WorldSnapshot>();
        sim.RunUntil(s =>
        {
            live.Add(s.Simulation.Snapshot());
            return s.Events.OfType<ContactReported>().Any();
        }, OneMinute, "blue reports contact");
        sim.Step();
        live.Add(sim.Simulation.Snapshot());

        Assert.Null(sim.Events.OfType<ContactReported>().Single().Believed);
        Assert.Null(SpecTracking.Contact(sim, "blue", "red"));
        var log = EventLog.FromJsonLines(EventLog.ToJsonLines(sim.Events));
        foreach (var expected in live)
        {
            var replayed = EventReplay.SnapshotAt(log, expected.TimeSeconds);
            Assert.True(expected.KnownEnemies.SequenceEqual(replayed.KnownEnemies),
                $"At t={expected.TimeSeconds} s live {string.Join("; ", expected.KnownEnemies)} but replayed {string.Join("; ", replayed.KnownEnemies)}");
        }

        Assert.DoesNotContain(live, snapshot => snapshot.KnownEnemies.Any(k => k.AgentId == "blue" && k.Source != ContactSource.FiredUpon));
    }
}
