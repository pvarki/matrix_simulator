using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Fired-upon contacts (backlog 0015 B3, ADR 0019 "Belief in v1"): a fighter shot at by an enemy it does not observe
/// believes the shooter at its true position plus a bearing and range error, drawn once per shot received from the
/// fighter's <c>FiredUponError</c> random stream; the contact's radius starts at the error size, grows while
/// nothing new arrives, and the contact is forgotten past the forget radius (values: <see cref="SpecBelief"/>).
/// <para>
/// Open ground 120 m × 100 m. A wall 1.2 m high along x = 88–90 (the cells centred on x = 89), y 10–80, hides red, standing just east of it on x = 91,
/// from blue at (41, 21) in any posture, while red, standing, sees blue over it: the wall is near red and far from blue.
/// Red starts at <see cref="A"/>, 50 m due east of blue.
/// </para>
/// </summary>
public class FiredUponContactTests
{
    private static readonly Vec2 Blue = new(41, 21);
    private static readonly Vec2 A = new(91, 21);
    private static readonly Vec2 B = new(91, 71);
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);

    /// <summary>The seeds of <see cref="SpecBelief.Seeds"/>, for the theories.</summary>
    public static TheoryData<ulong> Seeds => [.. SpecBelief.Seeds];

    private static TestMap Ground() => TestMap.Create(widthMeters: 120, heightMeters: 100)
        .WithMound(fromX: 87, fromY: 10, toX: 89, toY: 80, height: 1.2);

    private static Vec3 At(RasterWorld world, Vec2 p, double above) => p.WithZ(world.GroundHeight(p.X, p.Y) + above);

    /// <summary>
    /// Observation on, with <paramref name="rules"/>: red watches blue until it has spotted it, then fires at it with a
    /// rifle that never hits, a round every 2 s. Blue holds fire, so it runs no drill and stays where it is.
    /// </summary>
    private static ScenarioRun HiddenShooter(CombatRules rules, ulong seed = 1)
    {
        var sim = Scenario.ForCombat().WithCombatRules(rules).WithSeed(seed).WithTerrain(Ground().Build())
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", A, Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .Build()
            .Order("red", new Watch(Blue - A));
        sim.RunUntil(s => s.Simulation.KnowsOf("red", "blue"), OneMinute, "red spots blue");
        return sim.Order("red", new FireAt("blue"));
    }

    private static ShotFired NextShot(ScenarioRun sim)
    {
        var before = sim.ShotsBy("red").Count;
        sim.RunUntil(s => s.ShotsBy("red").Count > before, OneMinute, "red fires");
        return sim.ShotsBy("red")[^1];
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void B3_1_a_fighter_shot_at_by_an_enemy_it_does_not_observe_believes_it_within_the_error_of_where_it_is(ulong seed)
    {
        var sim = HiddenShooter(SpecBelief.Rules, seed);

        var shot = NextShot(sim);

        var contact = SpecTracking.Contact(sim, "blue", "red");
        Assert.NotNull(contact);
        Assert.Equal(ContactSource.FiredUpon, contact.Source);
        Assert.Equal(shot.Time, contact.TimeSeconds);
        var here = sim.Unit("blue").Position.Xy;
        var truth = sim.Unit("red").Position.Xy;
        var range = truth.DistanceTo(here);
        Assert.InRange(SpecBelief.BearingErrorDegrees(here, contact.Position, truth), 0, SpecBelief.FiredUponBearingErrorDegrees + 1e-6);
        Assert.InRange(contact.Position.DistanceTo(here), range * (1 - SpecBelief.FiredUponRangeErrorFraction) - 1e-6,
            range * (1 + SpecBelief.FiredUponRangeErrorFraction) + 1e-6);
        Assert.Equal(SpecBelief.FiredUponRadius(range), contact.Radius!.Value, 6);
        Assert.Null(contact.Posture); // blue never saw red: fire tells no posture
        var logged = sim.Events.OfType<FiredUpon>().Last(e => e.AgentId == "blue");
        Assert.Equal("red", logged.EnemyId);
        Assert.Equal(contact.Position, logged.Believed);
    }

    [Fact]
    public void B3_2_the_error_is_drawn_once_per_shot_received_so_between_shots_the_believed_position_stays()
    {
        var sim = HiddenShooter(SpecBelief.Rules);
        NextShot(sim);
        var first = SpecTracking.Contact(sim, "blue", "red")!;
        var before = sim.ShotsBy("red").Count;

        while (true)
        {
            sim.Step();
            if (sim.ShotsBy("red").Count > before)
            {
                break;
            }

            Assert.Equal(first.Position, SpecTracking.Contact(sim, "blue", "red")!.Position);
        }

        var second = SpecTracking.Contact(sim, "blue", "red")!;
        Assert.NotEqual(first.Position, second.Position); // a new draw for the new shot
        Assert.Equal(2, sim.Events.OfType<FiredUpon>().Count(e => e.AgentId == "blue"));
    }

    [Fact]
    public void B3_3_with_error_sizes_zero_the_contact_is_where_the_shooter_is_at_each_shot()
    {
        var sim = HiddenShooter(SpecBelief.Exact);

        for (var i = 0; i < 3; i++)
        {
            NextShot(sim);
            var contact = SpecTracking.Contact(sim, "blue", "red")!;
            Assert.Equal(ContactSource.FiredUpon, contact.Source);
            Assert.True(contact.Position.DistanceTo(sim.Unit("red").Position.Xy) <= 1e-6,
                $"blue should believe red at {sim.Unit("red").Position.Xy}, not at {contact.Position}");
            Assert.Equal(0, contact.Radius);
        }
    }

    [Fact]
    public void B3_5_the_radius_grows_while_nothing_new_arrives_and_the_contact_is_forgotten_past_the_forget_radius()
    {
        var sim = HiddenShooter(SpecBelief.Rules);
        var shot = NextShot(sim);
        sim.Order("red", new CeaseFire()); // red stops firing
        var contact = SpecTracking.Contact(sim, "blue", "red")!;
        var forgetAt = shot.Time + ((SpecBelief.ForgetRadiusMeters - contact.Radius!.Value) / SpecBelief.RadiusGrowthMetersPerSecond);

        sim.RunUntil(s => s.TimeSeconds >= forgetAt - 5, TimeSpan.FromMinutes(5), "shortly before the contact is forgotten");
        var aged = SpecTracking.Contact(sim, "blue", "red");
        Assert.NotNull(aged);
        Assert.Equal(contact, aged); // nothing new: the contact as the shot set it
        Assert.True(SpecBelief.RadiusAt(aged, sim.TimeSeconds) < SpecBelief.ForgetRadiusMeters);

        sim.RunUntil(s => SpecTracking.Contact(s, "blue", "red") is null, TimeSpan.FromSeconds(10), "blue forgets red");

        Assert.InRange(sim.TimeSeconds, forgetAt, forgetAt + SpecV01.DtSeconds + 1e-9);
        Assert.Single(sim.Events.OfType<ContactForgotten>(), e => e.AgentId == "blue" && e.EnemyId == "red");
        Assert.False(sim.Simulation.KnowsOf("blue", "red"));
    }

    [Fact]
    public void Fired_upon_contacts_rebuilt_from_the_log_match_the_live_state_until_they_are_forgotten()
    {
        // Backlog 0015 B3.6: the FiredUpon and ContactForgotten events let the replay follow fired-upon contacts.
        var sim = HiddenShooter(SpecBelief.Rules);
        var live = new List<WorldSnapshot>();
        for (var i = 0; i < 3; i++)
        {
            NextShot(sim);
            live.Add(sim.Simulation.Snapshot());
        }

        sim.Order("red", new CeaseFire());
        sim.RunUntil(s =>
        {
            live.Add(s.Simulation.Snapshot());
            return SpecTracking.Contact(s, "blue", "red") is null;
        }, TimeSpan.FromMinutes(5), "blue forgets red");

        var log = EventLog.FromJsonLines(EventLog.ToJsonLines(sim.Events));
        foreach (var expected in live)
        {
            var replayed = EventReplay.SnapshotAt(log, expected.TimeSeconds);
            Assert.True(expected.KnownEnemies.SequenceEqual(replayed.KnownEnemies),
                $"At t={expected.TimeSeconds} s live {string.Join("; ", expected.KnownEnemies)} but replayed {string.Join("; ", replayed.KnownEnemies)}");
        }
    }

    [Fact]
    public void B3_4_the_drill_takes_cover_against_where_it_believes_the_attacker_is()
    {
        // Observation off (exact belief, nothing forgotten). Red fires one round from A that hits: blue is pinned for 60 s,
        // and the drill waits. Meanwhile red walks behind the wall to B, 50 m north of A. When the pin ends, blue believes
        // red is at A, where the shot came from. A building south-east of blue (cells 47–51 × 13–17) gives cover from A
        // west of it, but not from B: blue takes that cover, against the direction it believes, not the true one.
        var world = Ground().Fill(TerrainClass.Building, fromX: 47, fromY: 13, toX: 51, toY: 17).Build();
        var sim = Scenario.ForCombat().WithTerrain(world)
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.ReturnFire)
            .WithFighter("red", A, Side.Red, RulesOfEngagement.HoldFire,
                SpecShooting.Rifle with { HitProbabilityAtZero = 1, HitFalloffMeters = 1e9, Rounds = 1 })
            .Build()
            .Order("red", new FireAt("blue"));
        var rules = SpecShooting.Rules;
        Assert.True(LineOfSight.Between(world, At(world, A, SpecShooting.Standing.EyeHeight), At(world, Blue, SpecShooting.Standing.AimHeight), rules)
            .IsVisible(rules), "the layout: red sees blue over the wall");
        Assert.False(LineOfSight.Between(world, At(world, Blue, SpecShooting.Standing.EyeHeight), At(world, A, SpecShooting.Standing.AimHeight), rules)
            .IsVisible(rules, muzzleFlash: true), "the layout: blue cannot see red behind the wall");

        sim.RunUntil(s => s.ShotsBy("red").Any(), OneMinute, "red fires");
        sim.Step();
        Assert.Equal(Health.Pinned, sim.Unit("blue").Health);
        sim.Order("red", new MoveTo(B));
        sim.RunUntil(s => s.Unit("red").Position.Xy.DistanceTo(B) <= 0.5, OneMinute, "red walks to B");
        Assert.Equal(Health.Pinned, sim.Unit("blue").Health);
        var believed = SpecTracking.Contact(sim, "blue", "red")!;
        Assert.Equal(ContactSource.FiredUpon, believed.Source);
        Assert.True(believed.Position.DistanceTo(A) <= 1e-6, $"blue should believe red at {A}, not at {believed.Position}");

        sim.RunUntil(s => s.Unit("blue").DrillStage == ContactDrillStage.MovingToCover, TimeSpan.FromMinutes(2), "blue moves to cover");
        sim.RunUntil(s => s.Unit("blue").DrillStage != ContactDrillStage.MovingToCover, TimeSpan.FromMinutes(2), "blue reaches cover");

        var cover = sim.Unit("blue").Position.Xy;
        Assert.False(LineOfSight.Between(world, At(world, A, SpecShooting.Standing.EyeHeight), At(world, cover, SpecShooting.Prone.AimHeight), rules)
            .IsVisible(rules), $"blue's cover at {cover} should hide it from {A}, where it believes red");
        Assert.True(LineOfSight.Between(world, At(world, B, SpecShooting.Standing.EyeHeight), At(world, cover, SpecShooting.Prone.AimHeight), rules)
            .IsVisible(rules), $"the layout: the cover at {cover} does not hide blue from {B}, where red is");
    }
}
