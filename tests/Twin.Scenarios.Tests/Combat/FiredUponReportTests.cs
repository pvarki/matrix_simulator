using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Fire received, from the review of backlog 0015 B3: the drill reports the attacker the agent believes nearest, where it
/// believes it (B3.4); fire is never ignored, however far it comes from (the memory time); and over an open line the
/// guess is better (the open-line factor). Values: <see cref="SpecBelief"/>.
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
    public void Fire_from_far_away_is_remembered_for_the_memory_time_so_the_drill_reports_it_where_it_believes_it()
    {
        // Observation on. Red, hidden, fires one round from 700 m: the contact starts at 0.4 × 700 = 280 m, past the forget
        // radius, but fire is never ignored: blue remembers it for the memory time after the shot, reports red where it
        // believes it, and forgets it only then. The replay follows it all.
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
        var shot = sim.ShotsBy("red").Single();
        var contact = SpecTracking.Contact(sim, "blue", "red");
        Assert.NotNull(contact);
        Assert.Equal(ContactSource.FiredUpon, contact.Source);
        Assert.Equal(contact.Position, sim.Events.OfType<ContactReported>().Single().Believed);

        sim.RunUntil(s =>
        {
            live.Add(s.Simulation.Snapshot());
            return s.TimeSeconds >= shot.Time + SpecBelief.FiredUponMemorySeconds - 5;
        }, TimeSpan.FromMinutes(2), "shortly before the memory time ends");
        Assert.NotNull(SpecTracking.Contact(sim, "blue", "red"));
        sim.RunUntil(s =>
        {
            live.Add(s.Simulation.Snapshot());
            return SpecTracking.Contact(s, "blue", "red") is null;
        }, TimeSpan.FromSeconds(10), "blue forgets red");

        Assert.InRange(sim.TimeSeconds, shot.Time + SpecBelief.FiredUponMemorySeconds,
            shot.Time + SpecBelief.FiredUponMemorySeconds + SpecV01.DtSeconds + 1e-9);
        var log = EventLog.FromJsonLines(EventLog.ToJsonLines(sim.Events));
        foreach (var expected in live)
        {
            var replayed = EventReplay.SnapshotAt(log, expected.TimeSeconds);
            Assert.True(expected.KnownEnemies.SequenceEqual(replayed.KnownEnemies),
                $"At t={expected.TimeSeconds} s live {string.Join("; ", expected.KnownEnemies)} but replayed {string.Join("; ", replayed.KnownEnemies)}");
        }
    }

    /// <summary>The seeds of <see cref="SpecBelief.Seeds"/>, for the theories.</summary>
    public static TheoryData<ulong> Seeds => [.. SpecBelief.Seeds];

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Over_an_open_line_the_error_is_smaller(ulong seed)
    {
        // Observation on. Open flat ground, as across a lake: red fires from 1200 m with nothing in between, so blue would
        // see the muzzle flash. Blue faces away, so it does not spot red: its contact is from the fire alone, with the
        // errors scaled by the open-line factor.
        var red = new Vec2(1241, 21);
        var world = TestMap.Create(widthMeters: 1300, heightMeters: 100).Build();
        var sim = Scenario.ForCombat().WithCombatRules(SpecBelief.Rules).WithSeed(seed).WithTerrain(world)
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", red, Side.Red, RulesOfEngagement.HoldFire,
                SpecSuppression.NeverHits(SpecShooting.Rifle) with { MaxRangeMeters = 1300 })
            .Build()
            .Order("blue", new Watch(new Vec2(-1, 0)))
            .Order("red", new Watch(Blue - red));
        var rules = SpecBelief.Rules;
        Assert.True(LineOfSight.Between(world, sim.Unit("blue").EyePosition, sim.Unit("red").AimPoint, rules)
            .IsVisible(rules, muzzleFlash: true), "the layout: an open line from blue to red");
        sim.RunUntil(s => s.Simulation.KnowsOf("red", "blue"), TimeSpan.FromMinutes(5), "red spots blue");
        sim.Order("red", new FireAt("blue"));

        sim.RunUntil(s => s.ShotsBy("red").Any(), OneMinute, "red fires");

        var contact = SpecTracking.Contact(sim, "blue", "red");
        Assert.NotNull(contact);
        Assert.Equal(ContactSource.FiredUpon, contact.Source);
        var range = red.DistanceTo(Blue);
        var factor = SpecBelief.OpenLineErrorFactor;
        Assert.InRange(SpecBelief.BearingErrorDegrees(Blue, contact.Position, red), 0, (factor * SpecBelief.FiredUponBearingErrorDegrees) + 1e-6);
        Assert.InRange(contact.Position.DistanceTo(Blue), range * (1 - (factor * SpecBelief.FiredUponRangeErrorFraction)) - 1e-6,
            range * (1 + (factor * SpecBelief.FiredUponRangeErrorFraction)) + 1e-6);
        Assert.Equal(SpecBelief.FiredUponRadius(range, openLine: true), contact.Radius!.Value, 6);
    }
}
