using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Breaking contact refined by the developer on the review of A2e (backlog 0006 part A2e2, 2026-12-04), with the
/// platoon leader's default intent, *to the point* (BC8): at the rally point still in contact the squad leader decides as in
/// A2 (BC3b); a new contact after the contact was broken halts the squad and the squad leader decides as in A2 (BC4b); only
/// members following the squad count toward its contact (BC9). Also a criterion the A2e tests left uncovered: no bound goes
/// past the rally point (BC2). The intent *entirely* is in <c>BreakContactEntirelyTests</c>.
/// <para>
/// The layout is <see cref="BreakContactTests"/>': open ground 240 m × 400 m with a 3 m bank along y = 101; the reference
/// squad in a row from rj at (100, 161) facing north; red fighters holding fire 160 m north on y = 321 (four: a strong
/// enemy; two: a weak one). The squad's weapons never hit, and carry ten times the rounds. The rally point behind the bank, (100, 41), is out of the red
/// fighters' sight; the one in front of it, (100, 116), is in their sight.
/// </para>
/// </summary>
public class BreakContactRefinedTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan BreakingContact = TimeSpan.FromMinutes(30);
    private static readonly Vec2 Leader = new(100, 161);
    private static readonly Vec2 RallyPointBehindTheBank = new(100, 41);
    private static readonly Vec2 RallyPointInSight = new(100, 116);
    private static readonly Vec2 South = new(0, -1);

    private static readonly (string Id, Vec2 At)[] StrongReds =
    [
        ("red-a", new Vec2(70, 321)), ("red-b", new Vec2(90, 321)), ("red-c", new Vec2(110, 321)), ("red-d", new Vec2(130, 321)),
    ];

    private static readonly (string Id, Vec2 At)[] WeakReds = [("red-a", new Vec2(90, 321)), ("red-b", new Vec2(110, 321))];

    private static double Bank(Vec2 p) => Math.Max(0, 3 - (0.3 * Math.Abs(p.Y - 101)));

    /// <summary>
    /// Weapons that never hit, with ten times the rounds (developer, 2026-12-04): half an hour of breaking contact
    /// would otherwise bring every member down to its ammunition reserve (0003), so the squad could not fire at a new
    /// contact whatever its leader decides. These tests are about the leader's decisions; a squad out of ammunition
    /// withdrawing is backlog 0008.
    /// </summary>
    private static WeaponProfile NeverHitsWithPlentyOfRounds(SquadMemberSpec member)
    {
        var weapon = SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);
        return weapon with { Rounds = 10 * weapon.Rounds };
    }

    private static ScenarioRun Squad((string Id, Vec2 At)[] reds)
    {
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 400).WithHeights(Bank).Build())
            .WithSquad(SpecSquad.Reference(), Leader, rules: RulesOfEngagement.ReturnFire, weapons: NeverHitsWithPlentyOfRounds);
        foreach (var (id, at) in reds)
        {
            scenario.WithFighter(id, at, Side.Red, RulesOfEngagement.HoldFire);
        }

        var sim = scenario.Build();
        sim.RunUntil(s => reds.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of every red fighter");
        return sim;
    }

    private static bool ContactBroken(ScenarioRun sim, double after = 0) =>
        sim.Events.OfType<AdvanceEnded>().Any(e => e.Reason == AdvanceEndReason.ContactBroken && e.Time >= after);

    /// <summary>The strikes rj has ordered: an objective of its own (A2), logged as a <c>TakeObjective</c> command.</summary>
    private static int StrikesBy(ScenarioRun sim, double after = 0) => sim.Events.OfType<CommandIssued>()
        .Count(e => e.AgentId == "rj" && e.Time > after && e.Command.StartsWith(nameof(TakeObjective), StringComparison.Ordinal));

    private static bool FiredAtARed(ScenarioRun sim, double after) => sim.Events.OfType<ShotFired>()
        .Any(e => e.Time > after && sim.Squad("r1").Contains(e.AgentId) && e.TargetId.StartsWith("red-", StringComparison.Ordinal));

    /// <summary>Runs until the break-contact advance toward a rally point in sight ends with the squad holding it.</summary>
    private static double RunUntilHeldInContact(ScenarioRun sim, double orderedAt)
    {
        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(e => e.Time > orderedAt && e.Reason == AdvanceEndReason.ObjectiveHeld),
            BreakingContact, "the squad reaches the rally point in sight of the enemy");
        return sim.Events.OfType<AdvanceEnded>().First(e => e.Time > orderedAt && e.Reason == AdvanceEndReason.ObjectiveHeld).Time;
    }

    /// <summary>
    /// Breaks contact to the rally point behind the bank, waits until the squad has arrived and stood there for two minutes,
    /// then orders the red fighters south to the crest of the bank, where the squad sees them again. Returns the time of
    /// that order.
    /// </summary>
    private static double RedsFollowOverTheBank(ScenarioRun sim, (string Id, Vec2 At)[] reds)
    {
        BreakContactBehindTheBank(sim);
        return FollowOverTheBank(sim, reds);
    }

    /// <summary>The first part of <see cref="RedsFollowOverTheBank"/>: breaks contact to the rally point behind the bank.</summary>
    private static void BreakContactBehindTheBank(ScenarioRun sim)
    {
        var orderedAt = sim.TimeSeconds;
        sim.Order("rj", new BreakContact(RallyPointBehindTheBank));
        sim.RunUntil(s => ContactBroken(s, orderedAt), BreakingContact, "the squad breaks contact");
    }

    /// <summary>The rest of <see cref="RedsFollowOverTheBank"/>, from the moment contact is broken.</summary>
    private static double FollowOverTheBank(ScenarioRun sim, (string Id, Vec2 At)[] reds)
    {
        var brokenAt = sim.Events.OfType<AdvanceEnded>().First(e => e.Reason == AdvanceEndReason.ContactBroken).Time;
        sim.RunUntil(s => s.Events.OfType<Arrived>().Any(e => e.AgentId == "rj" && e.Time >= brokenAt), FiveMinutes,
            "rj arrives at the rally point");
        sim.RunFor(TwoMinutes);

        var followAt = sim.TimeSeconds;
        foreach (var (id, at) in reds)
        {
            sim.Order(id, new MoveTo(new Vec2(at.X, 101)));
        }

        return followAt;
    }

    private static void RunUntilRjKnowsOfARedAgain(ScenarioRun sim, (string Id, Vec2 At)[] reds) =>
        sim.RunUntil(s => reds.Any(r => s.Simulation.KnowsOf("rj", r.Id)), FiveMinutes, "rj learns of a red fighter on the bank");

    // ---- BC3b: at the rally point, still in contact (to the point) ----

    [Fact]
    public void BC3b_to_the_point_a_squad_at_its_rally_point_still_in_contact_with_a_strong_enemy_holds_and_fires_there()
    {
        var sim = Squad(StrongReds);
        var orderedAt = sim.TimeSeconds;
        sim.Order("rj", new BreakContact(RallyPointInSight));
        var heldAt = RunUntilHeldInContact(sim, orderedAt);
        var bounds = SpecAdvance.Bounds(sim).Count;

        sim.RunFor(FiveMinutes);

        Assert.False(ContactBroken(sim), "the squad is still in the enemy's sight: it has not broken contact");
        Assert.Equal(bounds, SpecAdvance.Bounds(sim).Count);
        Assert.Equal(0, StrikesBy(sim, heldAt));
        Assert.True(FiredAtARed(sim, heldAt), "the squad should fire at the red fighters from the rally point");
        foreach (var member in sim.Squad("r1").Members)
        {
            sim.Unit(member.UnitId).Should().BeAt(RallyPointInSight, toleranceMeters: SpecAdvance.ObjectiveRadiusMeters + 5);
        }
    }

    [Fact]
    public void BC3b_to_the_point_a_squad_at_its_rally_point_still_in_contact_with_a_weak_enemy_strikes_it()
    {
        var sim = Squad(WeakReds);
        var orderedAt = sim.TimeSeconds;
        sim.Order("rj", new BreakContact(RallyPointInSight));
        var heldAt = RunUntilHeldInContact(sim, orderedAt);

        sim.RunUntil(s => StrikesBy(s, heldAt) > 0, TwoMinutes, "rj strikes the weak enemy from the rally point (A2)");
    }

    // ---- BC4b: a new contact after the contact was broken (to the point) ----

    [Fact]
    public void BC4b_to_the_point_a_new_contact_with_a_weak_enemy_after_breaking_contact_is_struck()
    {
        var sim = Squad(WeakReds);
        var followAt = RedsFollowOverTheBank(sim, WeakReds);
        RunUntilRjKnowsOfARedAgain(sim, WeakReds);

        sim.RunUntil(s => StrikesBy(s, followAt) > 0, TwoMinutes, "rj strikes the weak enemy on the bank (A2)");
    }

    private const string RjKnowsOfEveryRed = "rj knows of every red fighter";
    private const string SquadBreaksContact = "the squad breaks contact";
    private const string RedsComeOverTheBank = "rj arrives at the rally point, and two minutes later the reds come over the bank";
    private const string RjLearnsOfARedAgain = "rj learns of a red fighter on the bank";
    private const string TwoMinutesOn = "two minutes after rj learns of a red fighter again";

    /// <summary>What <see cref="StrongRedsFollow"/> records; each value is set by the stage that reaches its moment.</summary>
    private static readonly FollowRecord Followed = new();

    private sealed class FollowRecord
    {
        /// <summary>The bounds ordered before the break-contact order.</summary>
        public int BoundsBefore { get; set; }

        /// <summary>When the reds were ordered to follow.</summary>
        public double FollowAt { get; set; }

        /// <summary>The bounds ordered when rj knew of a red fighter again.</summary>
        public int BoundsKnownAgain { get; set; }
    }

    /// <summary>
    /// The strong red fighters following the squad over the bank, run once in stages for the facts that only read it (they
    /// must not order, step or run it on): <see cref="RedsFollowOverTheBank"/>, then until rj knows of a red fighter again,
    /// then two minutes on.
    /// </summary>
    private static readonly SharedRun StrongRedsFollow = SharedRun.Start(RjKnowsOfEveryRed, () => Squad(StrongReds))
        .Stage(SquadBreaksContact, sim =>
        {
            Followed.BoundsBefore = SpecAdvance.Bounds(sim).Count;
            BreakContactBehindTheBank(sim);
        })
        .Stage(RedsComeOverTheBank, sim => Followed.FollowAt = FollowOverTheBank(sim, StrongReds))
        .Stage(RjLearnsOfARedAgain, sim =>
        {
            RunUntilRjKnowsOfARedAgain(sim, StrongReds);
            Followed.BoundsKnownAgain = SpecAdvance.Bounds(sim).Count;
        })
        .Stage(TwoMinutesOn, sim => sim.RunFor(TwoMinutes));

    [Fact]
    public void BC4b_to_the_point_a_new_contact_with_a_strong_enemy_after_breaking_contact_holds_and_fires_without_bounding_back()
    {
        var sim = StrongRedsFollow.Require(TwoMinutesOn);
        var (followAt, bounds) = (Followed.FollowAt, Followed.BoundsKnownAgain);

        Assert.Equal(0, StrikesBy(sim, followAt));
        Assert.Equal(bounds, SpecAdvance.Bounds(sim).Count);
        Assert.True(FiredAtARed(sim, followAt), "the squad should fire at the red fighters on the bank");
    }

    // ---- BC9: only members following the squad count ----

    /// <summary>
    /// Before the order, t1 is told to watch north on its own (a <see cref="Watch"/> order straight to it detaches it from the
    /// squad, 0004 S1). It stays in the open in the red fighters' sight while the squad breaks contact behind the bank.
    /// </summary>
    private static ScenarioRun BreakingWithADetachedMember()
    {
        var sim = Squad(StrongReds).Order("t1", new Watch(new Vec2(0, 1))).Step();
        Assert.False(sim.Squad("r1").IsFollowing("t1"), "precondition: t1 is detached from the squad");
        return sim.Order("rj", new BreakContact(RallyPointBehindTheBank)).Step();
    }

    private const string T1DetachedAndOrderGiven = "t1 detached and the break-contact order given";
    private const string BreaksContactWithoutT1 = "the squad breaks contact without t1";

    /// <summary>Where t1 stood when the break-contact order of <see cref="BrokenWithoutT1"/> was given.</summary>
    private static readonly T1Record T1 = new();

    private sealed class T1Record
    {
        public Vec2 At { get; set; }
    }

    /// <summary>
    /// <see cref="BreakingWithADetachedMember"/> run until the squad breaks contact, once in stages for the BC9 facts,
    /// which only read it.
    /// </summary>
    private static readonly SharedRun BrokenWithoutT1 = SharedRun.Start(T1DetachedAndOrderGiven, () =>
        {
            var sim = BreakingWithADetachedMember();
            T1.At = sim.Unit("t1").Position.Xy;
            return sim;
        })
        .Stage(BreaksContactWithoutT1, sim => sim.RunUntil(s => ContactBroken(s), BreakingContact, BreaksContactWithoutT1));

    [Fact]
    public void BC9_a_detached_member_in_the_enemy_s_sight_does_not_keep_the_squad_in_contact()
    {
        var sim = BrokenWithoutT1.Require(BreaksContactWithoutT1);
        var t1At = T1.At;

        sim.Unit("t1").Should().BeAt(t1At, toleranceMeters: 2); // a detached member takes no part in the bounds (BC9)
        Assert.True(StrongReds.Any(r => sim.Simulation.CanSee("t1", r.Id)),
            $"the layout: t1 should still be in the red fighters' sight; it is at {sim.Unit("t1").Position}, {sim.Unit("t1").Posture}");
    }

    [Fact]
    public void BC9_a_detached_member_keeps_its_own_enemies_when_the_squad_drops_the_contact()
    {
        var sim = BrokenWithoutT1.Require(BreaksContactWithoutT1);

        Assert.True(StrongReds.All(r => sim.Simulation.KnowsOf("t1", r.Id)), "t1 should still know of the red fighters it sees");
        Assert.False(sim.Simulation.KnowsOf("rj", "red-a"), "the squad dropped the contact (BC4)");
    }

    // ---- BC2: no bound goes past the rally point ----

    [Fact]
    public void BC2_to_the_point_no_bound_goes_past_the_rally_point()
    {
        // The same break-contact order as the first part of the strong reds following over the bank; that run goes on.
        var sim = StrongRedsFollow.Require(SquadBreaksContact);
        var boundsBefore = Followed.BoundsBefore;
        var brokenAt = sim.Events.OfType<AdvanceEnded>().First(e => e.Reason == AdvanceEndReason.ContactBroken).Time;

        var limit = SpecAdvance.Along(RallyPointBehindTheBank, Leader, South) + SpecAdvance.ObjectiveRadiusMeters;
        var bounds = SpecAdvance.Bounds(sim).Skip(boundsBefore).Where(b => b.Time <= brokenAt).ToList();
        Assert.NotEmpty(bounds);
        foreach (var bound in bounds)
        {
            Assert.True(SpecAdvance.Along(bound.Point, Leader, South) <= limit + 1,
                $"t={bound.Time:0.##}: {bound.Team}'s bound to {bound.Point} goes past the rally point {RallyPointBehindTheBank}");
        }
    }
}
