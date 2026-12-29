using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Soldiers dig pits (backlog 0014, stage P1). A soldier with nothing else to do digs a pit where it stands: standing
/// still and idle, not firing for 30 s, not suppressed, not in the contact drill. The pit's protection halves the gap to
/// 90% every 30 minutes of digging. Pits stay on the map; anyone who stands in one is in it, is protected by it and
/// deepens it, and two soldiers in one pit dig it no faster than one. In a pit the target's size factor for its posture
/// becomes min(size factor, 1 − protection). A pit that reaches 50% is logged (<see cref="PitDug"/>) for the replay's
/// marker.
/// <para>
/// The ground is flat and open, 400 by 200 m; the combat tick is 0.5 s (<see cref="SpecV01.TickRateHz"/>). Nobody digs
/// unless a test asks (<see cref="Scenario.WithDigging"/>); pits a scenario places (<see cref="Scenario.WithPit"/>)
/// protect either way.
/// </para>
/// </summary>
public class DiggingTests
{
    private const double Tick = SpecV01.DtSeconds;

    /// <summary>Pits within this distance of where a soldier started count as its own: no one else digs that close.</summary>
    private const double NearMeters = 20;

    private static readonly Vec2 Here = new(100, 100);
    private static readonly Vec2 Shooter = new(100, 100);
    private static readonly Vec2 Target = new(200, 100);

    private static Scenario Ground() => Scenario.ForCombat().WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 200).Build());

    private static Scenario Digging() => Ground().WithDigging();

    /// <summary>How long the pits within <see cref="NearMeters"/> of <paramref name="at"/> have been dug, together.</summary>
    private static double DugNear(ScenarioRun sim, Vec2 at) =>
        sim.Pits.Where(p => p.Centre.DistanceTo(at) <= NearMeters).Sum(p => p.DugSeconds);

    /// <summary>The growth of a sampled value from one tick to the next, with the time of the later tick.</summary>
    private static IEnumerable<(double Time, double Growth)> Growth(double before, IReadOnlyList<(double Time, double Value)> samples)
    {
        var previous = before;
        foreach (var (time, value) in samples)
        {
            yield return (time, value - previous);
            previous = value;
        }
    }

    private static bool FiredWithinQuiet(IReadOnlyList<double> shots, double time) =>
        shots.Any(s => s <= time && time - s < SpecDigging.QuietAfterShotSeconds - (Tick / 2));

    /// <summary>A soldier alone on the field, idle for an hour; its pit as it stood after 30 minutes.</summary>
    private sealed record HalfHour(int Pits, Vec2 Centre, double DugSeconds, double Protection);

    private const string AloneHalfHour = "a soldier alone, idle for half an hour";

    /// <summary>The pit of <see cref="Alone"/> after half an hour, set by its first stage.</summary>
    private static readonly AloneRecord AloneAt = new();

    private sealed class AloneRecord
    {
        public HalfHour AtHalfHour { get; set; } = null!;
    }

    private static readonly SharedRun Alone = SharedRun.Start(AloneHalfHour, () =>
        {
            var sim = Digging().WithFighter("a", Here, Side.Blue, RulesOfEngagement.HoldFire).Build().RunFor(TimeSpan.FromMinutes(30));
            var pit = sim.Pits.Count > 0 ? sim.Pits[0] : null;
            AloneAt.AtHalfHour = new HalfHour(sim.Pits.Count, pit?.Centre ?? new Vec2(double.NaN, double.NaN), pit?.DugSeconds ?? 0, pit?.Protection ?? 0);
            return sim;
        })
        .Stage("a soldier alone, idle for an hour", sim => sim.RunFor(TimeSpan.FromMinutes(30)));

    // Criterion 1: an idle soldier digs a pit where it stands.

    [Fact]
    public void DG1_a_soldier_standing_idle_digs_a_pit_where_it_stands()
    {
        Alone.Require(AloneHalfHour);
        var atHalfHour = AloneAt.AtHalfHour;

        Assert.Equal(1, atHalfHour.Pits);
        Assert.True(atHalfHour.Centre.DistanceTo(Here) <= 1e-9, $"the pit is at {atHalfHour.Centre}, not where the soldier stands");
    }

    [Fact]
    public void DG1_after_30_minutes_of_digging_its_pit_protects_by_45_percent()
    {
        Alone.Require(AloneHalfHour);
        var atHalfHour = AloneAt.AtHalfHour;

        Assert.InRange(atHalfHour.DugSeconds, 1800 - Tick, 1800);
        Assert.Equal(SpecDigging.Protection(atHalfHour.DugSeconds), atHalfHour.Protection, 12);
        Assert.Equal(0.45, atHalfHour.Protection, 3);
    }

    [Fact]
    public void DG1_after_an_hour_its_pit_protects_by_67_5_percent()
    {
        var pit = Assert.Single(Alone.Require().Pits);

        Assert.InRange(pit.DugSeconds, 3600 - Tick, 3600);
        Assert.Equal(SpecDigging.Protection(pit.DugSeconds), pit.Protection, 12);
        Assert.Equal(0.675, pit.Protection, 3);
    }

    // Criterion 2: a soldier doing something else does not dig.

    [Fact]
    public void DG2_a_soldier_on_the_move_does_not_dig_and_digs_where_it_stops()
    {
        var destination = new Vec2(250, 100);
        var sim = Digging().WithFighter("a", new Vec2(50, 100), Side.Blue, RulesOfEngagement.HoldFire).Build()
            .Order("a", new MoveTo(destination));

        var samples = sim.Sample(TimeSpan.FromMinutes(5), s => (s.Unit("a").Activity, Pits: s.Pits.Count));

        Assert.Equal(UnitActivity.Moving, samples[0].Value.Activity);
        Assert.All(samples.TakeWhile(x => x.Value.Activity == UnitActivity.Moving), x =>
            Assert.True(x.Value.Pits == 0, $"a pit appeared at {x.Time:0.#} s while the soldier was on the move"));
        var pit = Assert.Single(sim.Pits);
        Assert.True(pit.Centre.DistanceTo(destination) <= 0.01, $"the pit is at {pit.Centre}, not where the soldier stopped");
    }

    [Fact]
    public void DG2_a_soldier_changing_posture_does_not_dig_and_digs_again_once_down()
    {
        var sim = Digging().WithFighter("a", Here, Side.Blue, RulesOfEngagement.HoldFire).Build().RunFor(TimeSpan.FromMinutes(1));
        var before = Assert.Single(sim.Pits).DugSeconds;

        sim.Order("a", new SetPosture(Posture.Prone));
        var samples = sim.Sample(TimeSpan.FromSeconds(5), s => (s.Unit("a").Activity, Dug: s.Pits.Single().DugSeconds));

        Assert.Contains(samples, x => x.Value.Activity == UnitActivity.ChangingPosture);
        var growth = Growth(before, [.. samples.Select(x => (x.Time, Value: x.Value.Dug))]).ToList();
        for (var i = 0; i < samples.Count; i++)
        {
            var expected = samples[i].Value.Activity == UnitActivity.ChangingPosture ? 0 : Tick;
            Assert.True(
                Math.Abs(growth[i].Growth - expected) <= 1e-9,
                $"at {samples[i].Time:0.#} s ({samples[i].Value.Activity}) the pit deepened by {growth[i].Growth} s, not {expected} s");
        }
    }

    [Fact]
    public void DG2_a_soldier_under_fire_digs_only_while_it_is_not_suppressed_pinned_in_the_drill_or_firing()
    {
        // A quiet minute, then r opens fire on b 150 m off; b returns it.
        var sim = Digging()
            .WithFighter("b", Here, Side.Blue, RulesOfEngagement.ReturnFire)
            .WithFighter("r", new Vec2(250, 100), Side.Red, RulesOfEngagement.HoldFire)
            .Build();
        static (UnitActivity Activity, bool IsSuppressed, ContactDrillStage DrillStage, double Dug) Read(ScenarioRun s)
        {
            var b = s.Unit("b");
            return (b.Activity, b.IsSuppressed, b.DrillStage, DugNear(s, Here));
        }

        var samples = sim.Sample(TimeSpan.FromMinutes(1), Read).ToList();
        sim.Order("r", new FireAt("b"));
        samples.AddRange(sim.Sample(TimeSpan.FromMinutes(6), Read));

        var shots = sim.ShotsBy("b").Select(e => e.Time).ToList();
        Assert.Contains(samples, x => x.Value.IsSuppressed);
        Assert.Contains(samples, x => x.Value.DrillStage != ContactDrillStage.None);
        Assert.NotEmpty(shots);
        var growth = Growth(0, [.. samples.Select(x => (x.Time, Value: x.Value.Dug))]).ToList();
        var dug = 0;
        for (var i = 0; i < samples.Count; i++)
        {
            var (time, (activity, suppressed, drill, _)) = samples[i];
            var busy = activity != UnitActivity.Idle || suppressed || drill != ContactDrillStage.None || FiredWithinQuiet(shots, time);
            var expected = busy ? 0 : Tick;
            dug += busy ? 0 : 1;
            Assert.True(
                Math.Abs(growth[i].Growth - expected) <= 1e-9,
                $"at {time:0.#} s ({activity}, suppressed {suppressed}, drill {drill}) the soldier dug {growth[i].Growth} s, not {expected} s");
        }

        Assert.True(dug > 0, "the ground: the soldier was never free to dig");
    }

    [Fact]
    public void DG2_a_soldier_that_fired_digs_again_only_30_s_after_its_last_shot()
    {
        var sim = Digging()
            .WithFighter("b", Here, Side.Blue, RulesOfEngagement.FreeFire)
            .WithFighter("t", Here + new Vec2(60, 0), Side.Red, RulesOfEngagement.HoldFire)
            .Build();

        var samples = sim.Sample(TimeSpan.FromMinutes(5), s => DugNear(s, Here));

        var shots = sim.ShotsBy("b").Select(e => e.Time).ToList();
        Assert.NotEmpty(shots);
        Assert.True(sim.Unit("t").Health == Health.OutOfAction, "the ground: the fight is not over in five minutes");
        var growth = Growth(0, samples).ToList();
        Assert.All(growth.Where(g => FiredWithinQuiet(shots, g.Time)), g =>
            Assert.True(g.Growth == 0, $"the soldier dug {g.Growth} s at {g.Time:0.#} s, within 30 s of a shot"));
        Assert.Contains(growth, g => g.Time >= shots[^1] + SpecDigging.QuietAfterShotSeconds && g.Growth > 0);
    }

    // Criterion 3: pits stay, and others use them.

    /// <summary>What <see cref="Reused"/> records; each value is set by the stage that reaches its moment.</summary>
    private sealed class ReuseRecord
    {
        public Pit? Pit { get; set; }

        public string? PitId => Pit?.Id;

        public double DugWhenLeft { get; set; }

        public double ProtectionWhenLeft { get; set; }

        public double DugWhenArrived { get; set; }

        public string? ArrivedIn { get; set; }

        public double DugFiveMinutesLater { get; set; }
    }

    private static readonly ReuseRecord ReuseAt = new();

    /// <summary>
    /// a digs at <see cref="Here"/> for ten minutes and moves 30 m east; then c, who dug for itself 40 m north, comes to a's
    /// pit and stays there five minutes.
    /// </summary>
    private static readonly SharedRun Reused = SharedRun.Start("a and c dig for ten minutes", () => Digging()
            .WithFighter("a", Here, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("c", Here + new Vec2(0, 40), Side.Blue, RulesOfEngagement.HoldFire)
            .Build()
            .RunFor(TimeSpan.FromMinutes(10)))
        .Stage("a has moved east", sim =>
        {
            var east = Here + new Vec2(30, 0);
            sim.Order("a", new MoveTo(east))
                .RunUntil(s => s.Unit("a").IsIdle && s.Unit("a").Position.Xy.DistanceTo(east) <= 0.01, TimeSpan.FromMinutes(2), "a has moved east");
            ReuseAt.Pit = sim.Pits.FirstOrDefault(p => p.Centre.DistanceTo(Here) <= 1e-9);
            ReuseAt.DugWhenLeft = ReuseAt.Pit?.DugSeconds ?? double.NaN;
            ReuseAt.ProtectionWhenLeft = ReuseAt.Pit?.Protection ?? double.NaN;
        })
        .Stage("c is in a's pit", sim =>
        {
            sim.Order("c", new MoveTo(Here))
                .RunUntil(s => s.Unit("c").IsIdle && s.Unit("c").Position.Xy.DistanceTo(Here) <= 0.01, TimeSpan.FromMinutes(2), "c is in a's pit");
            ReuseAt.DugWhenArrived = ReuseAt.Pit?.DugSeconds ?? double.NaN;
            ReuseAt.ArrivedIn = sim.PitOf("c")?.Id;
        })
        .Stage("five minutes after c came to a's pit", sim =>
        {
            sim.RunFor(TimeSpan.FromMinutes(5));
            ReuseAt.DugFiveMinutesLater = ReuseAt.Pit?.DugSeconds ?? double.NaN;
        });

    [Fact]
    public void DG3_a_pit_stays_with_its_protection_when_its_soldier_leaves()
    {
        var sim = Reused.Require();
        var reuse = ReuseAt;

        Assert.NotNull(reuse.PitId);
        Assert.InRange(reuse.DugWhenLeft, 600 - Tick, 600);
        Assert.Equal(SpecDigging.Protection(reuse.DugWhenLeft), reuse.ProtectionWhenLeft, 12);
        Assert.InRange(reuse.DugWhenArrived, reuse.DugWhenLeft, reuse.DugWhenLeft + Tick); // nobody dug in it meanwhile
        Assert.NotEqual(reuse.PitId, sim.PitOf("a")?.Id);
    }

    [Fact]
    public void DG3_another_soldier_standing_in_the_pit_is_in_it_and_deepens_it()
    {
        Reused.Require();
        var reuse = ReuseAt;

        Assert.Equal(reuse.PitId, reuse.ArrivedIn);
        Assert.Equal(300, reuse.DugFiveMinutesLater - reuse.DugWhenArrived, 9);
    }

    [Fact]
    public void DG3_every_pit_dug_stays_on_the_map()
    {
        // a's first pit, c's own pit 40 m north and a's second pit 30 m east.
        Assert.Equal(3, Reused.Require().Pits.Count);
    }

    // Criterion 4: two in one pit.

    [Fact]
    public void DG4_two_soldiers_in_the_same_pit_dig_it_no_faster_than_one()
    {
        var sim = Digging()
            .WithFighter("a", Here, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("b", Here + new Vec2(0.6, 0), Side.Blue, RulesOfEngagement.HoldFire)
            .Build()
            .RunFor(TimeSpan.FromMinutes(10));

        var pit = Assert.Single(sim.Pits);
        Assert.InRange(pit.DugSeconds, 600 - Tick, 600);
        Assert.Equal(pit.Id, sim.PitOf("a")?.Id);
        Assert.Equal(pit.Id, sim.PitOf("b")?.Id);
    }

    // Criterion 6: in a fight, the hit chance uses the target's pit.

    /// <summary>The chance a's aimed shot at b has now, by the hit model, with b's pit protecting by <paramref name="pit"/>.</summary>
    private static double Chance(ScenarioRun sim, string shooterId, string targetId, double pit)
    {
        var shooter = sim.Unit(shooterId);
        var target = sim.Unit(targetId);
        return HitModel.Probability(
            SpecShooting.Rifle, SpecShooting.Rules, shooter.EyePosition.DistanceTo(target.AimPoint), 1, target.Posture,
            shooterSuppressed: false, shooterWounded: false, Experience.Regular, FireMode.Aimed, targetPitProtection: pit);
    }

    [Fact]
    public void DG6_a_target_standing_in_a_pit_is_harder_to_hit_and_loses_that_when_it_leaves()
    {
        var dug = TimeSpan.FromHours(3);
        var sim = Ground()
            .WithPit(Target, dug)
            .WithFighter("r", Shooter, Side.Red, RulesOfEngagement.HoldFire)
            .WithFighter("b", Target, Side.Blue, RulesOfEngagement.HoldFire)
            .Build()
            .Step();

        Assert.NotNull(sim.PitOf("b"));
        Assert.Equal(Chance(sim, "r", "b", SpecDigging.Protection(dug.TotalSeconds)), sim.Simulation.HitChance("r", "b"), 12);
        Assert.True(sim.Simulation.HitChance("r", "b") < Chance(sim, "r", "b", pit: 0), "the pit does not make b harder to hit");

        var away = Target + new Vec2(0, 30);
        sim.Order("b", new MoveTo(away))
            .RunUntil(s => s.Unit("b").IsIdle && s.Unit("b").Position.Xy.DistanceTo(away) <= 0.01, TimeSpan.FromMinutes(2), "b has left its pit");

        Assert.Null(sim.PitOf("b"));
        Assert.Equal(Chance(sim, "r", "b", pit: 0), sim.Simulation.HitChance("r", "b"), 12);
    }

    /// <summary>
    /// How many of r's shots it takes to hit b in three minutes of r firing at b 100 m off: the index of the first hit, or one
    /// more than the shots fired if none hit.
    /// </summary>
    private static int ShotsUntilHit(ulong seed, bool inAPit)
    {
        var scenario = Ground().WithSeed(seed)
            .WithFighter("r", Shooter, Side.Red, RulesOfEngagement.FreeFire)
            .WithFighter("b", Target, Side.Blue, RulesOfEngagement.HoldFire);
        var sim = (inAPit ? scenario.WithPit(Target, TimeSpan.FromHours(4)) : scenario).Build().RunFor(TimeSpan.FromMinutes(3));
        var shots = sim.ShotsBy("r");
        var first = shots.ToList().FindIndex(s => s.Hit);
        return first < 0 ? shots.Count + 1 : first + 1;
    }

    [Fact]
    public void DG6_with_the_same_draws_a_target_in_a_deep_pit_is_hit_no_sooner_than_in_the_open_and_mostly_later()
    {
        // The same seed gives both runs the same draws until the first hit, and a pit only lowers the chance of each shot,
        // so the target in the pit is hit by the same shot at the earliest. Over several seeds it takes far more shots.
        var inTheOpen = new List<int>();
        var inAPit = new List<int>();
        for (ulong seed = 1; seed <= 6; seed++)
        {
            inTheOpen.Add(ShotsUntilHit(seed, inAPit: false));
            inAPit.Add(ShotsUntilHit(seed, inAPit: true));
            Assert.True(inAPit[^1] >= inTheOpen[^1], $"seed {seed}: hit by shot {inAPit[^1]} in the pit, {inTheOpen[^1]} in the open");
        }

        Assert.True(
            inAPit.Sum() >= 2 * inTheOpen.Sum(),
            $"shots until the first hit, in a pit [{string.Join(", ", inAPit)}], in the open [{string.Join(", ", inTheOpen)}]");
    }

    // Invalid input.

    [Fact]
    public void A_pit_cannot_have_been_dug_for_a_negative_time() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Ground().WithPit(Here, TimeSpan.FromSeconds(-1)).Build());

    [Fact]
    public void The_pit_or_the_hit_chance_of_an_unknown_unit_is_an_error()
    {
        var sim = Ground().WithFighter("r", Shooter, Side.Red, RulesOfEngagement.HoldFire).Build();

        Assert.Throws<KeyNotFoundException>(() => sim.PitOf("nobody"));
        Assert.Throws<KeyNotFoundException>(() => sim.Simulation.HitChance("r", "nobody"));
        Assert.Throws<KeyNotFoundException>(() => sim.Simulation.HitChance("nobody", "r"));
    }

    // Criterion 7: the pit is logged once it is dug in.

    [Fact]
    public void DG7_a_pit_is_logged_once_when_its_protection_first_reaches_half()
    {
        var sim = Alone.Require();
        var pit = Assert.Single(sim.Pits);

        var dug = Assert.Single(sim.Events.OfType<PitDug>());
        Assert.InRange(dug.Time, SpecDigging.DugInSeconds, SpecDigging.DugInSeconds + (2 * Tick));
        Assert.Equal("a", dug.AgentId);
        Assert.Equal(pit.Id, dug.PitId);
        Assert.Equal(pit.Centre, dug.Position);
    }

    // Criterion 8: determinism.

    private static ScenarioRun Dug(ulong seed = 1)
    {
        var sim = Digging().WithSeed(seed)
            .WithFighter("a", Here, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("b", Here + new Vec2(0, 40), Side.Blue, RulesOfEngagement.HoldFire)
            .Build()
            .RunFor(TimeSpan.FromMinutes(5));
        return sim.Order("b", new MoveTo(Here + new Vec2(50, 40))).RunFor(TimeSpan.FromMinutes(35));
    }

    [Fact]
    public void DG8_the_same_digging_run_twice_gives_byte_identical_logs_and_the_same_state_hash()
    {
        var first = Dug();
        var second = Dug();

        Assert.Contains(first.Events, e => e is PitDug);
        Assert.Equal(EventLog.ToJsonLines(first.Events), EventLog.ToJsonLines(second.Events));
        Assert.Equal(first.Simulation.ComputeStateHash(), second.Simulation.ComputeStateHash());
    }

    [Fact]
    public void DG8_the_state_hash_covers_the_pits()
    {
        static ulong Hash(Func<Scenario, Scenario> pits) =>
            pits(Ground().WithFighter("a", Here, Side.Blue, RulesOfEngagement.HoldFire)).Build().Simulation.ComputeStateHash();

        var none = Hash(s => s);
        var anHour = Hash(s => s.WithPit(new Vec2(300, 100), TimeSpan.FromHours(1)));
        var twoHours = Hash(s => s.WithPit(new Vec2(300, 100), TimeSpan.FromHours(2)));
        var elsewhere = Hash(s => s.WithPit(new Vec2(300, 150), TimeSpan.FromHours(1)));

        Assert.Equal(4, new[] { none, anHour, twoHours, elsewhere }.Distinct().Count());
    }
}
