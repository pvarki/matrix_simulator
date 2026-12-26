using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Breaking contact (*irti*), backlog 0006 part A2e, BC1–BC6 (resolves Q13 together with part A2f): the platoon leader's
/// order <see cref="BreakContact"/> takes the squad back by bounds toward a rally point, one team at a time while the
/// others fire, until it is out of contact; then it moves to the rally point in formation and holds there, and the contact
/// is dropped. A reconnoitring squad fired on strikes a weak enemy and breaks contact from a strong one on its own (BC5).
/// <para>
/// The layout: open ground 240 m × 400 m with a bank across it: an east–west rise along y = 101, 3 m high at its crest,
/// its slopes 0.3 (20 m wide at its foot). The reference squad stands in a row facing north from rj at (100, 161), 3 m
/// apart (x 100–124). Four red fighters holding fire (a strong enemy, 0004 UF8) stand 160 m north, at x 70, 90, 110 and
/// 130 on y = 321. The rally point (100, 41) lies 60 m behind the bank, out of the red fighters' sight, so the axis runs
/// south along x = 100. The squad's weapons never hit. The order is given once rj knows of every red fighter.
/// </para>
/// </summary>
public class BreakContactTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan BreakingContact = TimeSpan.FromMinutes(30);
    private static readonly Vec2 Leader = new(100, 161);
    private static readonly Vec2 RallyPoint = new(100, 41);
    private static readonly Vec2 South = new(0, -1);
    private static readonly string[] Teams = [SpecSquad.CommandTeam, SpecSquad.PointTeam, SpecSquad.SupportTeam];

    private static readonly (string Id, Vec2 At)[] StrongReds =
    [
        ("red-a", new Vec2(70, 321)), ("red-b", new Vec2(90, 321)), ("red-c", new Vec2(110, 321)), ("red-d", new Vec2(130, 321)),
    ];

    /// <summary>The bank: 3 m high at y = 101, falling 0.3 m per metre to either side.</summary>
    private static double Bank(Vec2 p) => Math.Max(0, 3 - (0.3 * Math.Abs(p.Y - 101)));

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    private static ScenarioRun Squad((string Id, Vec2 At)[]? reds = null)
    {
        reds ??= StrongReds;
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 400).WithHeights(Bank).Build())
            .WithSquad(SpecSquad.Reference(), Leader, rules: RulesOfEngagement.ReturnFire, weapons: NeverHits);
        foreach (var (id, at) in reds)
        {
            scenario.WithFighter(id, at, Side.Red, RulesOfEngagement.HoldFire);
        }

        var sim = scenario.Build();
        if (reds.Length > 0)
        {
            sim.RunUntil(s => reds.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of every red fighter");
        }

        return sim;
    }

    /// <summary>
    /// The layout with the break-contact order given; returns once the order has taken effect, with the number of bounds
    /// ordered before it (rj may have struck at the first red fighters it learned of, while its estimate was still weak).
    /// </summary>
    private static (ScenarioRun Sim, int BoundsBefore) Breaking()
    {
        var sim = Squad().Order("rj", new BreakContact(RallyPoint)).Step();
        return (sim, SpecAdvance.Bounds(sim).Count);
    }

    private static bool ContactBroken(ScenarioRun sim) =>
        sim.Events.OfType<AdvanceEnded>().Any(e => e.Reason == AdvanceEndReason.ContactBroken);

    private static AdvanceEnded RunUntilContactBroken(ScenarioRun sim)
    {
        sim.RunUntil(ContactBroken, BreakingContact, "the squad breaks contact");
        return sim.Events.OfType<AdvanceEnded>().First(e => e.Reason == AdvanceEndReason.ContactBroken);
    }

    private const string OrderTakesEffect = "the break-contact order takes effect";
    private const string ThreeBoundsBack = "three bounds back ordered";
    private const string ContactIsBroken = "the squad gets out of the enemy's sight and breaks contact";
    private const string RjArrives = "rj arrives at the rally point";
    private const string TwoMinutesThere = "two minutes at the rally point";
    private const string SevenMinutesThere = "seven minutes at the rally point";

    /// <summary>
    /// One break-contact run for every BC2 and BC3 fact, which only read it (they must not order, step or run it on), in
    /// stages: from the order until three bounds back are ordered and on until contact is broken, on until rj arrives at the
    /// rally point, then two and seven minutes there. What a fact checks at a moment of the run (on every tick until contact
    /// is broken, at rj's arrival, two minutes after it) is recorded at that moment. A fact first requires the last stage
    /// it needs.
    /// </summary>
    private static readonly Lazy<BrokenRun> Broken = new(RunBreakingContact);

    /// <summary>What <see cref="Broken"/> records; each value is set by the stage that reaches its moment.</summary>
    private sealed class BrokenRun
    {
        public SharedRun Run { get; set; } = null!;

        /// <summary>The run, at the last stage it reached.</summary>
        public ScenarioRun Sim => Run.Sim;

        /// <summary>The bounds ordered before the break-contact order took effect.</summary>
        public int BoundsBefore { get; set; }

        /// <summary>When the order took effect.</summary>
        public double OrderedAt { get; set; }

        /// <summary>
        /// BC2: every tick until contact was broken on which two teams bounded together, or a bound was ordered while the
        /// team that moved last was not ready to fire.
        /// </summary>
        public List<string> Violations { get; } = [];

        /// <summary>Each bound after the order until contact was broken, with every team's place at the tick it was ordered.</summary>
        public List<(SpecAdvance.Bound Bound, IReadOnlyDictionary<string, Vec2> Places)> BoundsBack { get; } = [];

        /// <summary>The last time until contact was broken that a member was in sight of an enemy.</summary>
        public double LastInSight { get; set; }

        /// <summary>True if the squad was shot at between the order and breaking contact.</summary>
        public bool ShotAt { get; set; }

        /// <summary>The end of the advance: contact broken.</summary>
        public AdvanceEnded End { get; set; } = null!;

        /// <summary>The bounds ordered when contact was broken.</summary>
        public int BoundsAtEnd { get; set; }

        /// <summary>Where rj was when it arrived at the rally point.</summary>
        public Vec2 RjOnArrival { get; set; }

        /// <summary>The bounds ordered when rj arrived.</summary>
        public int BoundsOnArrival { get; set; }

        /// <summary>Every member's place two minutes after rj arrived.</summary>
        public IReadOnlyDictionary<string, Vec2> HeldAt { get; set; } = null!;

        /// <summary>The bounds ordered two minutes after rj arrived.</summary>
        public int BoundsHeld { get; set; }
    }

    private static BrokenRun RunBreakingContact()
    {
        var checkedBounds = 0;
        var result = new BrokenRun();
        result.Run = SharedRun.Start(OrderTakesEffect, () =>
        {
            var (sim, boundsBefore) = Breaking();
            (result.BoundsBefore, result.OrderedAt, result.LastInSight) = (boundsBefore, sim.TimeSeconds, sim.TimeSeconds);
            checkedBounds = boundsBefore;
            return sim;
        });

        // Recorded on every tick from the order until contact is broken.
        void Record(ScenarioRun s)
        {
            var moving = SpecAdvance.TeamsMoving(s);
            if (moving.Count > 1)
            {
                result.Violations.Add($"t={s.TimeSeconds:0.##}: {string.Join(", ", moving)} bound together");
            }

            var bounds = SpecAdvance.Bounds(s);
            for (; checkedBounds < bounds.Count; checkedBounds++)
            {
                if (checkedBounds == result.BoundsBefore)
                {
                    continue;
                }

                // Checked at the tick the new bound is ordered: the team that moved last must be ready to fire.
                var notReady = SpecAdvance.NotReadyToFire(s, bounds[checkedBounds - 1]);
                if (notReady.Count > 0)
                {
                    result.Violations.Add($"t={s.TimeSeconds:0.##}: {bounds[checkedBounds].Team} ordered while " +
                        $"{string.Join(", ", notReady)} of the {bounds[checkedBounds - 1].Team} team were not ready to fire");
                }
            }

            for (var i = result.BoundsBefore + result.BoundsBack.Count; i < bounds.Count; i++)
            {
                result.BoundsBack.Add((bounds[i], Teams.ToDictionary(t => t, t => SpecAdvance.Place(s, t))));
            }

            if (SpecBreakContact.InSightOfAnEnemy(s))
            {
                result.LastInSight = s.TimeSeconds;
            }
        }

        result.Run
            .Stage(ThreeBoundsBack, sim => sim.RunUntil(s =>
            {
                Record(s);
                return result.BoundsBack.Count >= 3 || ContactBroken(s);
            }, BreakingContact, ThreeBoundsBack))
            .Stage(ContactIsBroken, sim =>
            {
                if (!ContactBroken(sim))
                {
                    // Within the same 30 minutes from the order as a run of its own.
                    sim.RunUntil(s =>
                    {
                        Record(s);
                        return ContactBroken(s);
                    }, BreakingContact - TimeSpan.FromSeconds(sim.TimeSeconds - result.OrderedAt), ContactIsBroken);
                }

                result.End = sim.Events.OfType<AdvanceEnded>().First(e => e.Reason == AdvanceEndReason.ContactBroken);
                result.ShotAt = SpecBreakContact.ShotAtSince(sim, result.OrderedAt);
                result.BoundsAtEnd = SpecAdvance.Bounds(sim).Count;
            })
            .Stage(RjArrives, sim =>
            {
                sim.RunUntil(s => s.Events.OfType<Arrived>().Any(e => e.AgentId == "rj" && e.Time >= result.End.Time), FiveMinutes, RjArrives);
                result.RjOnArrival = sim.Unit("rj").Position.Xy;
                result.BoundsOnArrival = SpecAdvance.Bounds(sim).Count;
            })
            .Stage(TwoMinutesThere, sim =>
            {
                sim.RunFor(TwoMinutes);
                result.HeldAt = sim.Squad("r1").Members.ToDictionary(m => m.UnitId, m => sim.Unit(m.UnitId).Position.Xy);
                result.BoundsHeld = SpecAdvance.Bounds(sim).Count;
            })
            .Stage(SevenMinutesThere, sim => sim.RunFor(FiveMinutes));
        return result;
    }

    /// <summary>Breaks contact, then runs until rj has arrived at the rally point and the squad has stood there for two minutes.</summary>
    private static ScenarioRun AtTheRallyPoint()
    {
        var (sim, _) = Breaking();
        var end = RunUntilContactBroken(sim);
        sim.RunUntil(s => s.Events.OfType<Arrived>().Any(e => e.AgentId == "rj" && e.Time >= end.Time), FiveMinutes,
            "rj arrives at the rally point");
        return sim.RunFor(TwoMinutes);
    }

    // ---- BC1: the order ----

    [Fact]
    public void BC1_only_a_squad_leader_breaks_contact_and_only_to_a_point_on_the_map()
    {
        var sim = Squad();

        Assert.Throws<OrderRejectedException>(() => sim.Order("k1", new BreakContact(RallyPoint)));
        Assert.Throws<OrderRejectedException>(() => sim.Order("red-a", new BreakContact(RallyPoint)));
        Assert.Throws<OrderRejectedException>(() => sim.Order("nobody", new BreakContact(RallyPoint)));
        Assert.Throws<OrderRejectedException>(() => sim.Order("rj", new BreakContact(new Vec2(100, 450))));
    }

    [Fact]
    public void BC1_with_no_enemy_known_the_squad_moves_to_the_rally_point_in_formation_without_bounds()
    {
        var sim = Squad(reds: []).Order("rj", new BreakContact(RallyPoint));

        sim.RunUntil(s => s.Events.OfType<Arrived>().Any(e => e.AgentId == "rj"), FiveMinutes, "rj arrives");

        sim.Unit("rj").Should().BeAt(RallyPoint, toleranceMeters: 2);
        Assert.Empty(SpecAdvance.Bounds(sim));
    }

    [Fact]
    public void BC1_breaking_contact_ends_an_advance_under_way()
    {
        var sim = Squad().Order("rj", new TakeObjective(new Vec2(100, 241)));
        var boundsBefore = SpecAdvance.Bounds(sim).Count;
        sim.RunUntil(s => SpecAdvance.Bounds(s).Count > boundsBefore, BreakingContact, "the advance's first bound");
        var endedBefore = sim.Events.OfType<AdvanceEnded>().Count();

        sim.Order("rj", new BreakContact(RallyPoint)).Step();

        var end = Assert.Single(sim.Events.OfType<AdvanceEnded>().Skip(endedBefore));
        Assert.Equal(AdvanceEndReason.Order, end.Reason);
    }

    // ---- BC2: by bounds back, the others firing ----

    [Fact]
    public void BC2_the_teams_bound_back_one_at_a_time_and_the_next_bound_waits_until_the_team_that_moved_is_ready_to_fire()
    {
        var run = Broken.Value;
        run.Run.Require(ContactIsBroken);

        Assert.True(run.BoundsAtEnd - run.BoundsBefore >= 3, "the squad should break contact by bounds, every team at least once");
        Assert.True(run.Violations.Count == 0, string.Join("\n", run.Violations));
    }

    [Fact]
    public void BC2_every_bound_ends_behind_the_rearmost_team_toward_the_rally_point_and_no_farther_than_the_longest_bound()
    {
        Broken.Value.Run.Require(ContactIsBroken);
        var record = Broken.Value.BoundsBack;

        Assert.NotEmpty(record);
        foreach (var (bound, places) in record)
        {
            var rearmost = places.Values.OrderByDescending(p => SpecAdvance.Along(p, Leader, South)).First();
            if (rearmost.DistanceTo(RallyPoint) <= SpecAdvance.ObjectiveRadiusMeters)
            {
                continue; // at the rally point the bounds fill it, as at an objective (AD3, last sentence)
            }

            var behind = SpecAdvance.Along(bound.Point, Leader, South) - SpecAdvance.Along(rearmost, Leader, South);
            Assert.True(behind >= SpecAdvance.BoundMinAheadMeters - 1,
                $"t={bound.Time:0.##}: {bound.Team}'s bound to {bound.Point} ends {behind:0.#} m behind the rearmost team at {rearmost}");
            var length = bound.Point.DistanceTo(places[bound.Team]);
            Assert.True(length <= SpecAdvance.BoundMaxMeters + 1,
                $"t={bound.Time:0.##}: {bound.Team}'s bound to {bound.Point} is {length:0.#} m long");
        }
    }

    [Fact]
    public void BC2_while_a_team_bounds_back_the_teams_in_place_fire_at_the_enemy()
    {
        Broken.Value.Run.Require(ThreeBoundsBack); // until three bounds back, or contact broken before them
        var sim = Broken.Value.Sim;
        var bounds = Broken.Value.BoundsBack.Take(3).Select(b => b.Bound).ToList();
        Assert.True(bounds.Count == 3, "the squad should bound back at least three times before it is out of contact");

        // The first two bounds: between a bound's order and the next, a member of another team fires at a red fighter.
        for (var i = 0; i < 2; i++)
        {
            var (bound, next) = (bounds[i], bounds[i + 1]);
            var team = SpecAdvance.TeamMembers(sim, bound.Team);
            Assert.True(sim.Events.OfType<ShotFired>().Any(e => e.Time >= bound.Time && e.Time <= next.Time &&
                    !team.Contains(e.AgentId) && sim.Squad("r1").Contains(e.AgentId) && e.TargetId.StartsWith("red-", StringComparison.Ordinal)),
                $"nobody outside the {bound.Team} team fired at the enemy between t={bound.Time:0.##} and t={next.Time:0.##}");
        }
    }

    // ---- BC3: out of contact, then to the rally point ----

    [Fact]
    public void BC3_the_squad_breaks_contact_once_no_member_has_been_in_sight_of_an_enemy_for_60_s()
    {
        var run = Broken.Value;
        run.Run.Require(ContactIsBroken);
        var (end, lastInSight) = (run.End, run.LastInSight);

        Assert.False(run.ShotAt, "the layout: the red fighters hold fire");
        Assert.True(end.Time - lastInSight >= SpecBreakContact.OutOfContactSeconds - 0.5,
            $"contact broken at t={end.Time:0.##}, {end.Time - lastInSight:0.#} s after a member was last in sight of an enemy");
    }

    [Fact]
    public void BC3_out_of_contact_the_squad_bounds_no_more_and_moves_to_the_rally_point_in_formation()
    {
        var run = Broken.Value;
        run.Run.Require(RjArrives);

        Assert.True(run.RjOnArrival.DistanceTo(RallyPoint) <= 2, $"rj arrived at {run.RjOnArrival}, not at the rally point {RallyPoint}");
        Assert.Equal(run.BoundsAtEnd, run.BoundsOnArrival);
    }

    [Fact]
    public void BC3_at_the_rally_point_the_squad_holds_and_waits_for_the_platoon_leader()
    {
        Broken.Value.Run.Require(SevenMinutesThere);
        var (sim, before, bounds) = (Broken.Value.Sim, Broken.Value.HeldAt, Broken.Value.BoundsHeld); // five minutes after HeldAt

        foreach (var (id, at) in before)
        {
            sim.Unit(id).Should().BeAt(at, toleranceMeters: 1);
            sim.Unit(id).Should().BeAt(RallyPoint, toleranceMeters: SpecAdvance.ObjectiveRadiusMeters);
        }

        Assert.Equal(bounds, SpecAdvance.Bounds(sim).Count);
    }

    // ---- BC4: the contact is dropped ----

    [Fact]
    public void BC4_after_breaking_contact_a_movement_order_moves_normally_in_formation_without_bounds()
    {
        // East along the back of the bank, out of the red fighters' sight. Ordered in contact, the move would go by bounds
        // (AW16b); the contact was broken, so it is a normal move.
        var sim = AtTheRallyPoint();
        var bounds = SpecAdvance.Bounds(sim).Count;
        var orderedAt = sim.TimeSeconds;

        sim.Order("rj", new MoveTo(new Vec2(200, 41)));
        sim.RunUntil(s => s.Events.OfType<Arrived>().Any(e => e.AgentId == "rj" && e.Time > orderedAt), FiveMinutes, "rj arrives");

        sim.Unit("rj").Should().BeAt(new Vec2(200, 41), toleranceMeters: 2);
        Assert.Equal(bounds, SpecAdvance.Bounds(sim).Count);
    }

    [Fact]
    public void BC4_seeing_an_enemy_of_the_broken_contact_again_is_a_new_contact_and_the_squad_halts()
    {
        // Back north over the bank, toward the red fighters the squad broke contact with.
        var sim = AtTheRallyPoint();
        var orderedAt = sim.TimeSeconds;

        sim.Order("rj", new MoveTo(Leader));

        sim.RunUntil(s => s.Events.OfType<SquadHalted>().Any(e => e.Time > orderedAt && e.EnemyId.StartsWith("red-", StringComparison.Ordinal)),
            FiveMinutes, "the squad halts on seeing a red fighter again");
    }

    // ---- BC5: a reconnoitring squad fired on (refines RC2b) ----

    // Open flat ground 320 m × 500 m. The reference squad stands in a row from rj at (100, 141) and is ordered to reconnoitre
    // (100, 481). Red fighters stand in the open north-east of it from (170, 261), 10 m apart; the first fires on the squad
    // (it faces it, free to fire), the others hold fire. As in ReconnaissanceContactTests, 100 m farther north, so the
    // squad has room to withdraw south-west.

    /// <summary>
    /// The middle of where <paramref name="agentId"/> believes the reds of <see cref="ReconnoitringFiredOn"/> are, of those it
    /// knows; null if it knows none.
    /// </summary>
    private static Vec2? BelievedMiddleOfReds(ScenarioRun sim, string agentId, int reds)
    {
        var known = Enumerable.Range(0, reds)
            .Select(i => SpecTracking.KnownPosition(sim, agentId, $"red-{(char)('a' + i)}"))
            .OfType<Vec2>()
            .ToList();
        return known.Count == 0 ? null : new Vec2(known.Average(p => p.X), known.Average(p => p.Y));
    }

    private static ScenarioRun ReconnoitringFiredOn(int reds)
    {
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 320, heightMeters: 500).Build())
            .WithSquad(SpecSquad.Reference(), new Vec2(100, 141), rules: RulesOfEngagement.ReturnFire, weapons: NeverHits);
        for (var i = 0; i < reds; i++)
        {
            scenario.WithFighter($"red-{(char)('a' + i)}", new Vec2(170 + (i * 10), 261), Side.Red,
                i == 0 ? RulesOfEngagement.FreeFire : RulesOfEngagement.HoldFire);
        }

        var sim = scenario.Build().Order("rj", new Reconnoitre(new Vec2(100, 481))).Order("red-a", new Watch(new Vec2(0, -1)));
        sim.RunUntil(s => s.Events.OfType<ShotFired>().Any(e => e.AgentId == "red-a"), TwoMinutes, "red-a fires at the squad");
        return sim;
    }

    private static int StrikesBy(ScenarioRun sim) => sim.Events.OfType<CommandIssued>()
        .Count(e => e.AgentId == "rj" && e.Command.StartsWith(nameof(TakeObjective), StringComparison.Ordinal));

    [Fact]
    public void BC5_a_reconnoitring_squad_fired_on_by_a_weak_enemy_strikes_it()
    {
        var sim = ReconnoitringFiredOn(reds: 2);

        sim.RunUntil(s => StrikesBy(s) > 0, TimeSpan.FromMinutes(1), "rj strikes the two red fighters");
    }

    [Fact]
    public void BC5_a_reconnoitring_squad_fired_on_by_a_strong_enemy_breaks_contact_on_its_own_bounding_straight_away_from_it()
    {
        // rj chooses the way back once, when it decides to break contact, from where it then believes the enemy is
        // (backlog 0015 B4: reported contacts carry an error). So every bound is measured along the way away from rj's
        // belief at its first bound, not from the reds' true middle (Arttu, 2026-12-14).
        var sim = ReconnoitringFiredOn(reds: 4);
        var start = sim.Unit("rj").Position.Xy;
        var boundsBefore = SpecAdvance.Bounds(sim).Count;
        var seen = new List<(SpecAdvance.Bound Bound, IReadOnlyDictionary<string, Vec2> Places, Vec2 Away)>();
        Vec2? away = null;

        sim.RunUntil(s =>
        {
            var bounds = SpecAdvance.Bounds(s);
            for (var i = boundsBefore + seen.Count; i < bounds.Count; i++)
            {
                var believed = BelievedMiddleOfReds(s, "rj", reds: 4);
                Assert.True(believed is not null, $"t={s.TimeSeconds:0.##}: rj bounds away without knowing any red");
                away ??= (start - believed!.Value).Normalized();
                seen.Add((bounds[i], Teams.ToDictionary(t => t, t => SpecAdvance.Place(s, t)), away.Value));
            }

            return seen.Count >= 3;
        }, TimeSpan.FromMinutes(20), "rj orders three bounds after the squad is fired on");

        Assert.Equal(0, StrikesBy(sim));
        foreach (var (bound, places, way) in seen)
        {
            var rearmost = places.Values.Max(p => SpecAdvance.Along(p, start, way));
            var behind = SpecAdvance.Along(bound.Point, start, way) - rearmost;
            Assert.True(behind >= SpecAdvance.BoundMinAheadMeters - 1,
                $"t={bound.Time:0.##}: {bound.Team}'s bound to {bound.Point} ends {behind:0.#} m farther from the enemy than the rearmost team");
        }
    }
}
