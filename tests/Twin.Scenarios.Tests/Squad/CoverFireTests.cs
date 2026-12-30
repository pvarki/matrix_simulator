using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// The machine gunner covers a bound with direction fire (backlog 0016, CF1–CF7, CF9; decided by the developer,
/// 2026-12-14). While another team of its squad bounds, the machine gunner fires its bursts at aim points across a cover
/// zone: the known enemies within 25 m of the enemy nearest the bounding team and the gunner, and 5 m beyond, cut into
/// parts of at most 5 m. With each bound the squad leader commands the zone (<c>CoverBound</c>); until the command arrives
/// the gunner covers the zone it works out itself. With an enemy in sight in the zone, every other burst is aimed at it. A
/// burst at an aim point suppresses the enemy near it, seen or not, and nobody far from it. Return fire at its own attacker
/// comes first, as do hold fire and 0003's fire sector; rounds left lower the fire's score (backlog 0024: no fixed reserve,
/// but a far zone gets no burst once rounds run low).
/// When own troops block the zone, fire shifts to the rest of the enemy group; when they block the whole group, the gunner
/// steps aside to a place it can fire from, and its team bounds next (developer, 2026-12-14), unless it comes level first
/// (backlog 0006 A2g; developer, 2026-12-16).
/// <para>
/// The layout: open flat ground 240 m × 320 m, as in <see cref="CaterpillarAdvanceTests"/>. The reference squad stands in
/// a row facing north from rj at (100, 41), 3 m apart: the command team (rj, j1, j2) at x 100–106, the point team (pj,
/// k1, k2) at x 109–115, the support team (vj, kk, t1) at x 118–124. Its weapons never hit. It is ordered to defend where
/// it stands before contact (0006 AW10), so it holds in its row and does not strike on its own. Two red fighters holding
/// fire stand 240 m north, right of the squad: red-a at (170, 281) and red-b at (180, 281). Once rj and kk know of them, a
/// test orders the objective, (100, 141); the first bound toward it goes to the point team, which kk covers. 0003's fire
/// sector is narrowed to 10° (see <see cref="SpecCoverFire.NarrowFireSector"/>), except in the test of the fire sector.
/// </para>
/// <para>
/// Seen from kk at (121, 41), with the point team at its places, the zone is anchored at red-a and reaches 5 m beyond
/// red-a and red-b, across kk's line of fire to red-a: from about (165.10, 282.00), the end nearer the point team, to
/// about (184.50, 278.04). Its four aim points lie about 4.95 m apart. With two more red fighters further east, red-c at
/// (200, 281) and red-d at (220, 281), the rest of the group runs along the same line from about (193.90, 276.12) to
/// about (222.90, 270.20).
/// </para>
/// </summary>
public class CoverFireTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Advance = TimeSpan.FromMinutes(25);
    private static readonly Vec2 Leader = new(100, 41);
    private static readonly Vec2 Gunner = new(121, 41);
    private static readonly Vec2 Objective = new(100, 141);
    private static readonly Vec2 RedA = new(170, 281);
    private static readonly Vec2 RedB = new(180, 281);
    private static readonly Vec2 ZoneFrom = new(165.10, 282.00);
    private static readonly Vec2 ZoneTo = new(184.50, 278.04);
    private static readonly Vec2 RestFrom = new(193.90, 276.12);
    private static readonly Vec2 RestTo = new(222.90, 270.20);

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    /// <summary>
    /// The layout, run until rj and kk know of every red fighter. <paramref name="hidden"/> red fighters go prone behind a
    /// low mound in front of them once known, out of the squad's sight; <paramref name="neverSeen"/> ones lie there from
    /// the start. Red fighters carry <paramref name="redWeapon"/> (default: a rifle that never hits).
    /// </summary>
    private static ScenarioRun Squad(
        (string Id, Vec2 At)[]? reds = null, bool narrowSector = true, Func<SquadMemberSpec, WeaponProfile>? weapons = null,
        RulesOfEngagement squadRules = RulesOfEngagement.ReturnFire, Func<TestMap, TestMap>? terrain = null,
        string[]? hidden = null, string[]? neverSeen = null, (string Id, Vec2 At)? friend = null, WeaponProfile? redWeapon = null)
    {
        reds ??= [("red-a", RedA), ("red-b", RedB)];
        hidden ??= [];
        neverSeen ??= [];
        var map = TestMap.Create(widthMeters: 240, heightMeters: 320);
        if (hidden.Length > 0 || neverSeen.Length > 0)
        {
            map.WithMound(fromX: 160, fromY: 276, toX: 240, toY: 279, height: 0.6); // hides a fighter lying prone at y 281
        }

        if (terrain is not null)
        {
            map = terrain(map);
        }

        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecCoverFire.Doctrine)
            // Exact reports: cover fire is specified for them so far (backlog 0015 B4, open question).
            .WithCombatRules(narrowSector ? SpecCoverFire.NarrowFireSector(SpecBelief.ExactReports) : SpecBelief.ExactReports)
            .WithTerrain(map.Build())
            .WithSquad(SpecSquad.Reference(), Leader, rules: squadRules, weapons: weapons ?? NeverHits);
        foreach (var (id, at) in reds)
        {
            scenario.WithFighter(id, at, Side.Red, RulesOfEngagement.HoldFire, redWeapon ?? SpecSuppression.NeverHits(SpecShooting.Rifle));
        }

        if (friend is { } blue)
        {
            scenario.WithFighter(blue.Id, blue.At, Side.Blue, RulesOfEngagement.HoldFire);
        }

        var sim = scenario.Build().Order("rj", new Defend(Leader));
        foreach (var id in neverSeen)
        {
            sim.Order(id, new SetPosture(Posture.Prone));
        }

        var known = reds.Select(r => r.Id).Except(neverSeen).ToList();
        sim.RunUntil(s => known.All(id => s.Simulation.KnowsOf("rj", id) && s.Simulation.KnowsOf("kk", id)), TwoMinutes,
            "rj and kk know of every red fighter");
        foreach (var id in hidden)
        {
            sim.Order(id, new SetPosture(Posture.Prone));
        }

        // Fire taken while they were in sight wears off before the bound, so suppression during it is the cover fire's.
        sim.RunUntil(s => hidden.All(id => !s.Simulation.CanSee("kk", id) && !s.Unit(id).IsSuppressed), TwoMinutes,
            "the hidden red fighters are out of kk's sight and not suppressed");
        return sim;
    }

    /// <summary>Orders the objective (default <see cref="Objective"/>); returns the time of the order.</summary>
    private static double OrderObjective(ScenarioRun sim, Vec2? objective = null) =>
        sim.Order("rj", new TakeObjective(objective ?? Objective)).TimeSeconds;

    /// <summary>The bounds ordered since <paramref name="time"/>.</summary>
    private static List<SpecAdvance.Bound> BoundsSince(ScenarioRun sim, double time) =>
        SpecAdvance.Bounds(sim).Where(b => b.Time >= time).ToList();

    /// <summary>
    /// Orders the objective (default <see cref="Objective"/>) and runs until the second bound: the first, the point team's,
    /// is then over (AD2).
    /// </summary>
    private static (SpecAdvance.Bound First, SpecAdvance.Bound Second) FirstBound(ScenarioRun sim, Vec2? objective = null)
    {
        var ordered = OrderObjective(sim, objective);
        sim.RunUntil(s => BoundsSince(s, ordered).Count >= 2, Advance, "rj has ordered two bounds");
        var bounds = BoundsSince(sim, ordered);
        Assert.Equal(SpecSquad.PointTeam, bounds[0].Team);
        return (bounds[0], bounds[1]);
    }

    /// <summary>The two bounds of <see cref="FirstBoundRun"/>, set by its second stage.</summary>
    private static readonly BoundRecord FirstBoundAt = new();

    private sealed class BoundRecord
    {
        public SpecAdvance.Bound? First { get; set; }

        public SpecAdvance.Bound? Second { get; set; }
    }

    /// <summary>
    /// The layout with the objective ordered, run until the second bound as <see cref="FirstBound"/> does, once for every
    /// fact that only reads it (they must not order, step or run it on).
    /// </summary>
    private static readonly SharedRun FirstBoundRun = SharedRun.Start(RedsKnown, () => Squad())
        .Stage(SecondBound, sim => (FirstBoundAt.First, FirstBoundAt.Second) = FirstBound(sim));

    private const string RedsKnown = "rj and kk know of every red fighter";
    private const string SecondBound = "rj has ordered two bounds";

    /// <summary><see cref="FirstBoundRun"/>, once it reached the second bound.</summary>
    private static (ScenarioRun Sim, SpecAdvance.Bound First, SpecAdvance.Bound Second) FirstBoundRunAtTheSecondBound()
    {
        var sim = FirstBoundRun.Require(SecondBound);
        return (sim, FirstBoundAt.First!, FirstBoundAt.Second!);
    }

    // A bound is ordered after fire in its tick (ADR 0013), so the bound's bursts come after its tick and before the next's.
    private static List<DirectionFired> BurstsDuring(ScenarioRun sim, SpecAdvance.Bound first, SpecAdvance.Bound second) =>
        SpecCoverFire.Bursts(sim, "kk").Where(e => e.Time > first.Time && e.Time < second.Time).ToList();

    private static List<ShotFired> ShotsDuring(ScenarioRun sim, SpecAdvance.Bound first, SpecAdvance.Bound second) =>
        sim.ShotsBy("kk").Where(e => e.Time > first.Time && e.Time < second.Time).ToList();

    /// <summary>
    /// When the first bound is over: the leader's next order after it, a team coming level (backlog 0006 A2g) or the second
    /// bound. Coming level moves kk, so where kk stood while it covered the first bound is read at this time.
    /// </summary>
    private static double FirstBoundOver(ScenarioRun sim, SpecAdvance.Bound first, SpecAdvance.Bound second) =>
        SpecComingLevel.Levels(sim).Where(l => l.Time > first.Time).Select(l => l.Time).Append(second.Time).Min();

    /// <summary>
    /// True if kk's team came level between the two bounds (backlog 0006 A2g, CL4): its member was kept from firing by a
    /// fighter outside the squad, so coming level takes the place of 0016 CF5b's next bound (developer, 2026-12-16).
    /// </summary>
    private static bool SupportTeamCameLevel(ScenarioRun sim, SpecAdvance.Bound first, SpecAdvance.Bound second) =>
        SpecComingLevel.Levels(sim).Any(l => l.Team == SpecSquad.SupportTeam && l.Time > first.Time && l.Time <= second.Time);

    private static SpecCoverFire.Cover CoverOf(ScenarioRun sim, SpecAdvance.Bound bound) =>
        Assert.Single(SpecCoverFire.Covers(sim), c => Math.Abs(c.Time - bound.Time) < 1e-9);

    // ---- CF1, CF3: cover fire during a bound ----

    [Fact]
    public void During_a_bound_the_machine_gunner_fires_direction_bursts_across_the_cover_zone()
    {
        var (sim, first, second) = FirstBoundRunAtTheSecondBound();

        var bursts = BurstsDuring(sim, first, second);
        Assert.NotEmpty(bursts);
        Assert.All(bursts, b => Assert.True(SpecCoverFire.DistanceToSegment(b.AimPoint, ZoneFrom, ZoneTo) < 0.5,
            $"a burst at {b.AimPoint} lies off the zone"));
        Assert.True(bursts.Select(b => b.AimPoint).Distinct().Count() >= 2, "kk walks its bursts across the zone");
    }

    [Fact]
    public void With_an_enemy_in_sight_in_the_zone_every_other_burst_is_aimed_at_it()
    {
        var (sim, first, second) = FirstBoundRunAtTheSecondBound(); // kk sees red-a and red-b

        // kk's bursts in the bound, in order: true for a direction burst, false for an aimed one.
        var direction = BurstsDuring(sim, first, second).Select(b => (b.Time, Direction: true))
            .Concat(ShotsDuring(sim, first, second).Select(e => (e.Time, Direction: false)))
            .OrderBy(b => b.Time).Select(b => b.Direction).ToList();
        Assert.True(direction.Count >= 6, $"kk fired {direction.Count} bursts in the bound");
        for (var i = 0; i < direction.Count; i++)
        {
            Assert.True(direction[i] == (i % 2 == 0), $"burst {i} should be {(i % 2 == 0 ? "a direction" : "an aimed")} burst");
        }

        // The aimed ones go at the enemy in sight nearest the bounding team's end of the zone.
        Assert.All(ShotsDuring(sim, first, second), e => Assert.Equal((FireMode.Aimed, "red-a"), (e.Mode, e.TargetId)));
    }

    [Fact]
    public void The_machine_gunner_fires_no_direction_fire_while_no_team_bounds()
    {
        var sim = Squad(); // the squad defends where it stands: no bounds
        sim.RunUntil(s => s.ShotsBy("kk").Count > 0, TwoMinutes, "kk fires at the red fighters it sees");

        sim.RunFor(TimeSpan.FromSeconds(90));

        Assert.Empty(SpecAdvance.Bounds(sim));
        Assert.Empty(SpecCoverFire.Bursts(sim, "kk"));
    }

    // ---- CF4: the squad leader commands the zone ----

    [Fact]
    public void With_a_bound_the_squad_leader_commands_the_machine_gunner_to_cover_it()
    {
        var (sim, first, _) = FirstBoundRunAtTheSecondBound();

        var cover = CoverOf(sim, first);
        Assert.Equal("rj", cover.Command.AgentId);
        Assert.Equal("kk", cover.Gunner);
        Assert.Equal(SpecSquad.PointTeam, cover.Team);
        Assert.NotNull(sim.ReceivedBy("kk", cover.Command));
    }

    [Fact]
    public void The_commanded_zone_lies_around_the_enemy_nearest_the_bounding_team_and_the_gunner()
    {
        var (sim, first, _) = FirstBoundRunAtTheSecondBound();

        var cover = CoverOf(sim, first);
        Assert.True(cover.From.DistanceTo(ZoneFrom) < 0.5, $"the zone starts at {cover.From}, not about {ZoneFrom}");
        Assert.True(cover.To.DistanceTo(ZoneTo) < 0.5, $"the zone ends at {cover.To}, not about {ZoneTo}");
    }

    [Fact]
    public void Once_the_command_arrives_the_machine_gunner_walks_its_bursts_across_the_commanded_zone()
    {
        var (sim, first, second) = FirstBoundRunAtTheSecondBound();
        var cover = CoverOf(sim, first);
        var received = sim.ReceivedBy("kk", cover.Command);
        Assert.NotNull(received);

        var after = BurstsDuring(sim, first, second).Where(b => b.Time >= received.Time).ToList();

        Assert.True(after.Count >= cover.AimPoints.Count, $"kk fired {after.Count} bursts after the command");
        for (var i = 0; i < after.Count; i++)
        {
            var expected = cover.AimPoints[i % cover.AimPoints.Count]; // from the end nearer the team, and again
            Assert.True(after[i].AimPoint.DistanceTo(expected) < 0.01, $"burst {i} at {after[i].AimPoint}, not {expected}");
        }
    }

    [Fact]
    public void Before_the_command_arrives_the_machine_gunner_covers_the_zone_it_works_out_itself()
    {
        var (sim, first, second) = FirstBoundRunAtTheSecondBound();
        var received = sim.ReceivedBy("kk", CoverOf(sim, first).Command);
        Assert.NotNull(received);

        var before = BurstsDuring(sim, first, second).Where(b => b.Time < received.Time).ToList();

        Assert.NotEmpty(before);
        Assert.All(before, b => Assert.True(SpecCoverFire.DistanceToSegment(b.AimPoint, ZoneFrom, ZoneTo) < 0.5,
            $"a burst at {b.AimPoint} lies off the zone"));
    }

    [Fact]
    public void No_cover_command_comes_with_the_machine_gunners_own_teams_bound()
    {
        var sim = Squad();
        var ordered = OrderObjective(sim);

        sim.RunUntil(s => BoundsSince(s, ordered).Any(b => b.Team == SpecSquad.SupportTeam), Advance, "the support team bounds");

        var bounds = BoundsSince(sim, ordered);
        var support = bounds.First(b => b.Team == SpecSquad.SupportTeam);
        Assert.DoesNotContain(SpecCoverFire.Covers(sim), c => Math.Abs(c.Time - support.Time) < 1e-9);
        Assert.All(bounds.Where(b => b.Team != SpecSquad.SupportTeam), b => CoverOf(sim, b)); // the others' bounds are covered
    }

    // ---- CF6: the effect, against the truth ----

    [Fact]
    public void Direction_fire_suppresses_a_hidden_enemy_near_its_aim_point_and_nobody_farther_off()
    {
        // red-a is known and then hidden; red-c lies hidden 50 m east of it from the start, and nobody knows of it.
        var sim = Squad(reds: [("red-a", RedA), ("red-c", new Vec2(220, 281))], hidden: ["red-a"], neverSeen: ["red-c"]);

        var (first, second) = FirstBound(sim);

        Assert.NotEmpty(BurstsDuring(sim, first, second));
        Assert.Empty(ShotsDuring(sim, first, second)); // nobody in sight: none aimed
        Assert.Contains(sim.Events.OfType<SuppressionStarted>(), e => e.AgentId == "red-a" && e.Time >= first.Time);
        Assert.DoesNotContain(sim.Events.OfType<SuppressionStarted>(), e => e.AgentId == "red-c");
        Assert.False(sim.Simulation.KnowsOf("kk", "red-c"));
    }

    // ---- CF2, CF5, CF7: what comes first, and what stops it ----

    [Fact]
    public void The_machine_gunner_returns_fire_at_its_own_attacker_before_covering_the_bound()
    {
        // red-a watches the squad and, once it has spotted kk, fires at it during the point team's bound, with rounds that
        // neither hit nor suppress, so kk is free to answer.
        var sim = Squad(redWeapon: SpecCoverFire.Harmless(SpecShooting.Rifle));
        sim.Order("red-a", new Watch(Gunner - RedA));
        var ordered = OrderObjective(sim);
        sim.RunUntil(s => BoundsSince(s, ordered).Count > 0 && s.SpottedBy("red-a", "kk") is not null, TwoMinutes,
            "the point team bounds and red-a has spotted kk");
        sim.Order("red-a", new FireAt("kk"));
        sim.RunUntil(s => s.Events.OfType<ContactReported>().Any(e => e.AgentId == "kk" && e.AttackerId == "red-a"), TwoMinutes,
            "kk is under red-a's fire");
        var underFire = sim.TimeSeconds;
        Assert.Single(BoundsSince(sim, ordered)); // still the point team's bound

        sim.RunUntil(s => BoundsSince(s, ordered).Count >= 2, Advance, "the point team's bound ends");

        var end = BoundsSince(sim, ordered)[1].Time;
        Assert.Contains(sim.ShotsBy("kk"), e => e.TargetId == "red-a" && e.Time > underFire && e.Time < end);
        Assert.DoesNotContain(SpecCoverFire.Bursts(sim, "kk"), b => b.Time > underFire && b.Time < end);
    }

    [Fact]
    public void With_no_place_nearby_clear_of_own_troops_the_machine_gunner_holds_its_fire_and_its_team_comes_level()
    {
        // 0003's fire sector at its default 30°: a blue fighter stands in kk's line of fire to the zone, 120 m out. No place
        // within 10 m to either side of kk clears it. The blue fighter is not of the squad, so kk's team comes level.
        var sim = Squad(narrowSector: false, friend: ("blue-ahead", new Vec2(150, 160)));

        var (first, second) = FirstBound(sim);

        Assert.Empty(BurstsDuring(sim, first, second));
        var kk = sim.PositionAt("kk", FirstBoundOver(sim, first, second));
        Assert.True(kk.DistanceTo(Gunner) < 1, $"kk moved to {kk}");
        Assert.True(SupportTeamCameLevel(sim, first, second), "kk's team did not come level");
    }

    [Fact]
    public void When_own_troops_block_the_zone_the_machine_gunner_shifts_its_fire_to_the_rest_of_the_group()
    {
        // A blue fighter 80 m out, 6° east of north from kk: within 10° of every aim point of the zone, but not of the rest.
        // It walks there from out of kk's lines of fire only once kk knows of all four red fighters, so kk always has one
        // to fire at and takes no firing position of its own before the bound (0005). The objective lies west, so the
        // point team bounds away from kk's lines of fire and blocks neither the zone nor the rest.
        var ahead = new Vec2(129.4, 120.6);
        var sim = Squad(reds: [("red-a", RedA), ("red-b", RedB), ("red-c", new Vec2(200, 281)), ("red-d", new Vec2(220, 281))],
            friend: ("blue-ahead", new Vec2(112, 120.6)));
        sim.Order("blue-ahead", new MoveTo(ahead));
        sim.RunUntil(s => s.Unit("blue-ahead").Position.Xy.DistanceTo(ahead) < 0.01, TwoMinutes, "blue-ahead is in place");

        var (first, second) = FirstBound(sim, new Vec2(20, 141));

        var bursts = BurstsDuring(sim, first, second);
        Assert.NotEmpty(bursts);
        Assert.All(bursts, b => Assert.True(SpecCoverFire.DistanceToSegment(b.AimPoint, RestFrom, RestTo) < 0.5,
            $"a burst at {b.AimPoint} lies off the rest of the group"));
        Assert.True(sim.PositionAt("kk", second.Time).DistanceTo(Gunner) < 1, "kk has something to fire at, so it stays");
        Assert.Equal(SpecSquad.CommandTeam, second.Team); // the turns go on as before
    }

    [Fact]
    public void When_own_troops_block_the_whole_group_the_machine_gunner_steps_aside_and_its_team_comes_level()
    {
        // A blue fighter 30 m out, in the middle of kk's line of fire to the zone: within 10° of every aim point. A few
        // metres to either side clear part of the zone. The blue fighter is not of the squad, so kk's team comes level.
        var sim = Squad(friend: ("blue-ahead", new Vec2(127.5, 70.3)));

        var (first, second) = FirstBound(sim);

        var aside = sim.PositionAt("kk", FirstBoundOver(sim, first, second));
        Assert.InRange(aside.DistanceTo(Gunner), 1, SpecCoverFire.SidestepMeters);
        Assert.NotEmpty(BurstsDuring(sim, first, second));
        Assert.True(SupportTeamCameLevel(sim, first, second), "kk's team did not come level");
    }

    [Fact]
    public void When_the_bounding_team_blocks_the_whole_group_the_machine_gunner_steps_aside_and_its_team_bounds_next()
    {
        // The objective lies north-east, so the point team bounds to about (120, 53), 12 m in front of kk, into its line of
        // fire to the zone. After a bound a squad member blocks nobody's fire for coming level (0006 A2g, CL4), so no team
        // comes level, and kk's team bounds next, before the command team whose turn it would be.
        var sim = Squad();

        var (first, second) = FirstBound(sim, new Vec2(150, 141));

        Assert.DoesNotContain(SpecComingLevel.Levels(sim), l => l.Time > first.Time && l.Time <= second.Time);
        var aside = sim.PositionAt("kk", second.Time);
        Assert.InRange(aside.DistanceTo(Gunner), 1, SpecCoverFire.SidestepMeters);
        Assert.NotEmpty(BurstsDuring(sim, first, second));
        Assert.Equal(SpecSquad.SupportTeam, second.Team);
    }

    [Fact]
    public void No_direction_fire_at_a_zone_the_terrain_hides_from_the_machine_gunner()
    {
        // A bank 2 m high 20 m in front of kk, x 124–128, hides the red fighters and the whole zone from kk (and t1), not
        // from the others; kk knows of the red fighters from their reports.
        var sim = Squad(terrain: map => map.WithMound(fromX: 124, fromY: 60, toX: 128, toY: 62, height: 2));
        Assert.False(sim.Simulation.CanSee("kk", "red-a"));
        Assert.False(sim.Simulation.CanSee("kk", "red-b"));

        var (first, second) = FirstBound(sim);

        var kk = sim.PositionAt("kk", FirstBoundOver(sim, first, second));
        Assert.True(kk.DistanceTo(Gunner) < 1, $"kk moved to {kk}");
        Assert.Empty(BurstsDuring(sim, first, second));
    }

    [Fact]
    public void Cover_fire_at_a_far_zone_stops_before_the_last_rounds()
    {
        // 30 rounds, six bursts of 5; the zone lies about 245 m from kk. Until backlog 0024 (2026-12-17) fire without an
        // order kept a fixed 6 (20 %). Now cover fire is scored like any fire, against a tenth of the firing threshold, and
        // the ammunition factor is the cube of the share of rounds left (follow-up of 2026-12-17): a zone this far is no
        // longer worth a burst before the last rounds are gone, which are kept for close enemies. kk may fire a few bursts
        // at red-a before it hides.
        var sim = Squad(reds: [("red-a", RedA)], hidden: ["red-a"], weapons: m => m.UnitId == "kk"
            ? SpecSuppression.NeverHits(SpecSuppression.MachineGun with { Rounds = 30 })
            : NeverHits(m));

        FirstBound(sim);

        Assert.NotEmpty(SpecCoverFire.Bursts(sim, "kk"));
        Assert.True(sim.Unit("kk").RoundsLeft > 0, "kk fired its last rounds at a zone about 245 m away");
    }

    [Fact]
    public void Direction_fire_is_heard_like_any_burst()
    {
        var (sim, first, second) = FirstBoundRunAtTheSecondBound();

        var bursts = BurstsDuring(sim, first, second);
        Assert.NotEmpty(bursts);
        Assert.All(bursts, b => Assert.Contains(sim.Events.OfType<ShotHeard>(),
            e => e.AgentId == "red-a" && e.ShooterId == "kk" && Math.Abs(e.Time - b.Time) < 1e-9));
    }

    [Fact]
    public void A_squad_holding_fire_gives_no_cover_fire()
    {
        var sim = Squad(squadRules: RulesOfEngagement.HoldFire);

        FirstBound(sim);

        Assert.Empty(SpecCoverFire.Bursts(sim, "kk"));
    }
}
