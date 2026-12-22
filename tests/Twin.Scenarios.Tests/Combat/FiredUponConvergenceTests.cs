using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Fired-upon contacts converge (backlog 0015, sprint task 2a, FC1–FC7): a new shot from a shooter the fighter already
/// holds a fired-upon contact of does not replace that belief but is fused with it, each weighted by <c>1/radius²</c>,
/// the old radius first grown by its age. The fused radius is <see cref="SpecBelief.FusedRadius"/>. Values:
/// <see cref="SpecBelief"/>.
/// <para>
/// The layout of <see cref="FiredUponContactTests"/>: open ground 120 m × 100 m. A wall 1.2 m high along x = 88–90,
/// y 10–80, hides red, standing just east of it on x = 91, from blue at (41, 21), while red, standing, sees blue over it.
/// Red starts at <see cref="A"/>, 50 m due east of blue, and fires a round every 2 s with a rifle that never hits. Blue
/// holds fire, so it runs no drill and stays where it is.
/// </para>
/// </summary>
public class FiredUponConvergenceTests
{
    private static readonly Vec2 Blue = new(41, 21);
    private static readonly Vec2 A = new(91, 21);
    private static readonly Vec2 B = new(91, 71);
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);

    /// <summary>The ground, with the wall from y = 10 to <paramref name="wallToY"/>.</summary>
    private static RasterWorld Ground(double wallToY = 80) => TestMap.Create(widthMeters: 120, heightMeters: 100)
        .WithMound(fromX: 87, fromY: 10, toX: 89, toY: wallToY, height: 1.2).Build();

    /// <summary>
    /// Observation on, with <paramref name="rules"/>: red watches blue until it has spotted it, then fires at it. Blue
    /// watches away from <paramref name="blueWatchesAwayFrom"/>, if given, so it spots nothing there.
    /// </summary>
    private static ScenarioRun HiddenShooter(CombatRules rules, ulong seed = 1, RasterWorld? world = null, Vec2? blueWatchesAwayFrom = null)
    {
        var sim = Scenario.ForCombat().WithCombatRules(rules).WithSeed(seed).WithTerrain(world ?? Ground())
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", A, Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .Build()
            .Order("red", new Watch(Blue - A));
        if (blueWatchesAwayFrom is { } away)
        {
            sim.Order("blue", new Watch(Blue - away));
        }

        sim.RunUntil(s => s.Simulation.KnowsOf("red", "blue"), OneMinute, "red spots blue");
        return sim.Order("red", new FireAt("blue"));
    }

    /// <summary>
    /// The pause: red ceases fire, walks to <paramref name="to"/>, watches blue until it sees it again, waits there for
    /// <paramref name="wait"/> if given, and fires. Returns blue's contact of red as it was just before that shot, and
    /// the shot.
    /// </summary>
    private static (KnownEnemySnapshot Before, ShotFired Shot) FiresAgainFrom(ScenarioRun sim, Vec2 to, TimeSpan? wait = null)
    {
        sim.Order("red", new CeaseFire());
        sim.Step();
        sim.Order("red", new MoveTo(to));
        sim.RunUntil(s => s.Unit("red").Position.Xy.DistanceTo(to) < 0.1, TimeSpan.FromMinutes(2), "red walks on");
        sim.Order("red", new Watch(Blue - to));
        sim.RunUntil(s => SpecTracking.Contact(s, "red", "blue")?.Source == ContactSource.Observed, OneMinute, "red sees blue");
        if (wait is { } longer)
        {
            sim.RunFor(longer);
        }

        sim.Order("red", new FireAt("blue"));
        var before = SpecTracking.Contact(sim, "blue", "red");
        Assert.True(before?.Source == ContactSource.FiredUpon, "the layout: the pause is short enough for blue to remember red");
        var shot = sim.RunUntilNextShot("red");
        return (before, shot);
    }

    [Fact]
    public void FC1_after_ten_shots_the_mean_error_of_the_believed_position_over_the_seeds_is_smaller_than_after_one()
    {
        var afterOne = new List<double>();
        var afterTen = new List<double>();
        foreach (var seed in SpecBelief.Seeds)
        {
            var sim = HiddenShooter(SpecBelief.Rules, seed);
            sim.RunUntilNextShot("red");
            afterOne.Add(SpecTracking.Contact(sim, "blue", "red")!.Position.DistanceTo(A));
            for (var shot = 2; shot <= 10; shot++)
            {
                sim.RunUntilNextShot("red");
            }

            afterTen.Add(SpecTracking.Contact(sim, "blue", "red")!.Position.DistanceTo(A));
        }

        Assert.True(afterTen.Average() < afterOne.Average(),
            $"The mean error after ten shots ({afterTen.Average():F2} m) should be smaller than after one ({afterOne.Average():F2} m).");
    }

    [Fact]
    public void FC2_each_shot_after_the_first_shrinks_the_radius_to_the_fused_radius_of_the_grown_old_radius_and_the_shot()
    {
        var sim = HiddenShooter(SpecBelief.Rules);
        var alone = SpecBelief.FiredUponRadius(A.DistanceTo(Blue));
        sim.RunUntilNextShot("red");

        for (var n = 2; n <= 5; n++)
        {
            var before = SpecTracking.Contact(sim, "blue", "red")!;
            var shot = sim.RunUntilNextShot("red");

            var contact = SpecTracking.Contact(sim, "blue", "red")!;
            Assert.Equal(ContactSource.FiredUpon, contact.Source);
            Assert.Equal(shot.Time, contact.TimeSeconds);
            Assert.Equal(SpecBelief.FusedRadius(SpecBelief.RadiusAt(before, shot.Time), alone), contact.Radius!.Value, 6);
            Assert.True(contact.Radius.Value < alone, $"After shot {n} the radius {contact.Radius} m should be below a single shot's {alone} m.");
        }
    }

    [Fact]
    public void FC3_after_a_pause_a_shooter_that_moved_is_believed_nearer_where_it_fires_from_now_on_average_over_the_seeds()
    {
        // Three shots from A; then red walks behind the wall to B, 50 m north, and fires once from there. The old belief
        // has grown for the whole pause, so the new shot decides almost alone. No reset rule is involved. A mean over the
        // seeds, as in FC1: a single guess from B can itself land nearer A (range error 40 % of 71 m).
        var toA = new List<double>();
        var toB = new List<double>();
        foreach (var seed in SpecBelief.Seeds)
        {
            var sim = HiddenShooter(SpecBelief.Rules, seed);
            for (var i = 0; i < 3; i++)
            {
                sim.RunUntilNextShot("red");
            }

            FiresAgainFrom(sim, B);

            var believed = SpecTracking.Contact(sim, "blue", "red")!.Position;
            toA.Add(believed.DistanceTo(A));
            toB.Add(believed.DistanceTo(B));
        }

        Assert.True(toB.Average() < toA.Average(),
            $"Blue should believe red nearer {B} (mean {toB.Average():F2} m) than {A} (mean {toA.Average():F2} m).");
    }

    [Fact]
    public void FC3_after_a_pause_the_radius_is_fused_from_the_old_radius_grown_over_the_pause_and_the_new_shot()
    {
        var sim = HiddenShooter(SpecBelief.Rules);
        for (var i = 0; i < 3; i++)
        {
            sim.RunUntilNextShot("red");
        }

        // The single shot's radius is an upper bound (backlog 0015 B3.5), larger than before, so red waits ten seconds
        // more for the old radius to grow well past it.
        var (before, shot) = FiresAgainFrom(sim, B, TimeSpan.FromSeconds(10));

        var alone = SpecBelief.FiredUponRadius(B.DistanceTo(Blue));
        var grown = SpecBelief.RadiusAt(before, shot.Time);
        Assert.True(grown > 2 * alone, $"the layout: over the pause the old radius has grown to {grown} m, well past the new shot's {alone} m");
        Assert.Equal(SpecBelief.FusedRadius(grown, alone), SpecTracking.Contact(sim, "blue", "red")!.Radius!.Value, 6);
    }

    /// <summary>
    /// The first shot comes from cover at <see cref="A"/>; then red walks north along the wall to (91, 90) and fires
    /// again. With the wall ending at y = 80 that spot is in the open: blue, watching the other way, does not spot red, but
    /// the line is open, so the shot's errors are halved. Returns blue's contact before the second shot, the shot, and the run.
    /// </summary>
    private static (ScenarioRun Sim, KnownEnemySnapshot Before, ShotFired Shot) SecondShotFromNorthOfA(bool wallHidesIt)
    {
        var c = new Vec2(91, 90);
        var world = Ground(wallToY: wallHidesIt ? 100 : 80);
        var sim = HiddenShooter(SpecBelief.Rules, world: world, blueWatchesAwayFrom: c);
        sim.RunUntilNextShot("red");
        var (before, shot) = FiresAgainFrom(sim, c);
        var rules = SpecBelief.Rules;
        Assert.True(wallHidesIt != LineOfSight.Between(world, sim.Unit("blue").EyePosition, sim.Unit("red").AimPoint, rules)
            .IsVisible(rules, muzzleFlash: true), $"the layout: the line from blue to red is {(wallHidesIt ? "blocked" : "open")}");
        Assert.True(SpecTracking.Contact(sim, "blue", "red")?.Source == ContactSource.FiredUpon,
            "the layout: blue knows red from its fire alone");
        return (sim, before, shot);
    }

    [Fact]
    public void FC4_a_shot_over_an_open_line_is_fused_with_its_halved_error_radius()
    {
        var (sim, before, shot) = SecondShotFromNorthOfA(wallHidesIt: false);

        var range = sim.Unit("red").Position.Xy.DistanceTo(Blue);
        Assert.Equal(
            SpecBelief.FusedRadius(SpecBelief.RadiusAt(before, shot.Time), SpecBelief.FiredUponRadius(range, openLine: true)),
            SpecTracking.Contact(sim, "blue", "red")!.Radius!.Value, 6);
    }

    [Fact]
    public void FC4_a_shot_over_an_open_line_leaves_a_smaller_fused_radius_than_the_same_shot_from_cover()
    {
        var (open, _, _) = SecondShotFromNorthOfA(wallHidesIt: false);
        var (covered, beforeCovered, shotCovered) = SecondShotFromNorthOfA(wallHidesIt: true);

        var openRadius = SpecTracking.Contact(open, "blue", "red")!.Radius!.Value;
        var coveredRadius = SpecTracking.Contact(covered, "blue", "red")!.Radius!.Value;
        var range = covered.Unit("red").Position.Xy.DistanceTo(Blue);
        Assert.Equal(SpecBelief.FusedRadius(SpecBelief.RadiusAt(beforeCovered, shotCovered.Time), SpecBelief.FiredUponRadius(range)), coveredRadius, 6);
        Assert.True(openRadius < coveredRadius,
            $"The fused radius after an open-line shot ({openRadius} m) should be below that after a covered one ({coveredRadius} m).");
    }

    [Fact]
    public void FC5_fire_received_by_another_fighter_does_not_change_what_this_fighter_believes()
    {
        // The same ground twice, 400 m long: the layout above in the south, a copy of it 300 m north (green fired on by
        // grey over its own wall), and a ridge 10 m high between them, so the pairs neither see nor fire past each other.
        // With and without the northern pair, blue's believed positions and radii are the same (ADR 0018).
        var north = new Vec2(0, 300);
        RasterWorld World() => TestMap.Create(widthMeters: 120, heightMeters: 400)
            .WithMound(fromX: 87, fromY: 10, toX: 89, toY: 80, height: 1.2)
            .WithMound(fromX: 0, fromY: 150, toX: 120, toY: 160, height: 10)
            .WithMound(fromX: 87, fromY: 310, toX: 89, toY: 380, height: 1.2).Build();
        var alone = HiddenShooter(SpecBelief.Rules, world: World());
        var together = Scenario.ForCombat().WithCombatRules(SpecBelief.Rules).WithSeed(1).WithTerrain(World())
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", A, Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithFighter("green", Blue + north, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("grey", A + north, Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .Build()
            .Order("red", new Watch(Blue - A))
            .Order("grey", new Watch(Blue - A));
        together.RunUntil(s => s.Simulation.KnowsOf("red", "blue"), OneMinute, "red spots blue");
        Assert.True(together.Simulation.KnowsOf("grey", "green"), "the layout: grey spots green when red spots blue");
        together.Order("red", new FireAt("blue")).Order("grey", new FireAt("green"));

        for (var i = 0; i < 5; i++)
        {
            alone.RunUntilNextShot("red");
            together.RunUntilNextShot("red");
        }

        Assert.True(together.Events.OfType<FiredUpon>().Count(e => e.AgentId == "green" && e.EnemyId == "grey") >= 4,
            "the layout: green is fired upon by grey meanwhile");
        Assert.DoesNotContain(together.Events.OfType<FiredUpon>(), e => (e.AgentId == "blue") != (e.EnemyId == "red"));
        Assert.Equal(
            alone.Events.OfType<FiredUpon>().Where(e => e.AgentId == "blue"),
            together.Events.OfType<FiredUpon>().Where(e => e.AgentId == "blue"));
    }

    [Fact]
    public void FC6_with_error_sizes_zero_a_shooter_that_moved_is_believed_exactly_where_it_fires_from_now()
    {
        // B3.3 covers a shooter that stays. Here the old belief (A, its radius grown over the pause) and the new exact
        // guess (B) differ: the exact guess wins outright.
        var sim = HiddenShooter(SpecBelief.Exact);
        sim.RunUntilNextShot("red");

        FiresAgainFrom(sim, B);

        var contact = SpecTracking.Contact(sim, "blue", "red")!;
        var truth = sim.Unit("red").Position.Xy;
        Assert.True(contact.Position.DistanceTo(truth) <= 1e-6, $"blue should believe red at {truth}, not at {contact.Position}");
        Assert.Equal(0, contact.Radius);
    }

    [Fact]
    public void FC7_the_logged_fired_upon_event_of_each_later_shot_carries_the_contacts_position_and_radius()
    {
        var sim = HiddenShooter(SpecBelief.Rules);
        sim.RunUntilNextShot("red");

        for (var n = 2; n <= 4; n++)
        {
            var shot = sim.RunUntilNextShot("red");

            var contact = SpecTracking.Contact(sim, "blue", "red")!;
            var logged = sim.Events.OfType<FiredUpon>().Last(e => e.AgentId == "blue");
            Assert.Equal(shot.Time, logged.Time);
            Assert.Equal("red", logged.EnemyId);
            Assert.Equal(contact.Position, logged.Believed);
            Assert.Equal(contact.Radius, logged.Radius);
        }
    }
}
