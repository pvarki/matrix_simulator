using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// A prepared defending squad withdraws to its backup positions (backlog 0023, criteria 12-16). The leader withdraws on
/// its own when the attack points of the enemies within some distance pass the squad's defence points times that
/// distance's limit; never beyond 300 m, and never with <see cref="DefendArea.NoRetreat"/>. A platoon leader's
/// <see cref="Withdraw"/> is always obeyed, but only by the leader of a squad that remembers backup positions.
/// <para>
/// The ground: an open, flat field, 400 m wide and 760 m deep. The reference squad (nine members) stands in a row along
/// x from (188, 300); the area is a 50 m circle around (200, 300), the threat to the north, 60° wide. The squad runs with
/// <see cref="SpecDefenceFight.FightingDoctrine"/>, so it prepares its exchange and backup positions (backlog 0013)
/// before anything else happens. Its backup positions lie 100 to 200 m south of its primary line.
/// </para>
/// <para>
/// The red force: <see cref="RedCount"/> fighters holding fire, in a line across the threat 1.5 m apart, centred on
/// (200, 730). They lie prone behind a 0.8 m mound 8 m in front of them, which hides them prone but not standing, while
/// the squad prepares; then they stand up and the squad sees them. A primary spot lies at most 50 m (the radius) plus
/// 30 m (0008's free margin) north of the centre, so every member is then at least 350 m from every red fighter. The
/// squad holds fire too: no one shoots, no one is hit, no one goes into the contact drill.
/// </para>
/// </summary>
public class SquadWithdrawalTests
{
    private const double RadiusMeters = 50;
    private const double ThreatWidthDegrees = 60;

    /// <summary>A member still within this of its primary spot has stayed in its primary position.</summary>
    private const double StayedMeters = 2;

    /// <summary>
    /// The strong red force. In the open and on level ground, an enemy d m from the squad scores
    /// <c>2 − d / 300</c> attack points (<see cref="SpecDefenceFight.CloseFactorAtZero"/>, falling to 1 at
    /// <see cref="SpecDefenceFight.CloseRangeMeters"/>). Nine defenders in the open, on level ground, each in a remembered
    /// position, score 9 × 1.5 = 13.5 defence points (<see cref="SpecDefenceFight.RememberedPositionFactor"/>).
    /// <list type="bullet">
    /// <item>At 50 m from the squad: 30 × 1.833 = 55 attack points against 13.5 × 1.5 = 20.25. Passed 2.7 times over.</item>
    /// <item>Even counted from 120 m: 30 × 1.6 = 48 against 13.5 × 3.4 = 45.9. Still passed.</item>
    /// <item>With all 30 at the same distance d between 100 and 200 m, the sum passes the limit once d falls below about
    /// 125 m (60 − 0.1·d &gt; 13.5 · (1 + 0.02·d)), so the leader decides on the reds' way in.</item>
    /// <item>At 350 m: 30 attack points; beyond 300 m there is no limit.</item>
    /// </list>
    /// </summary>
    private const int RedCount = 30;

    private const double RedSpacingMeters = 1.5;

    /// <summary>
    /// Halted, the reds stand within this of the nearest member: 50 m ahead of the frontmost primary spot, and at most
    /// 58 m to its side (a spot within the radius and free margin across, the reds' line 43.5 m wide), so within 77 m.
    /// </summary>
    private const double CloseMeters = 100;

    /// <summary>The reds walk in to halt this far north of the frontmost remembered primary spot.</summary>
    private const double HaltAheadMeters = 50;

    /// <summary>Beyond the last retreat limit's distance (300 m) the squad never withdraws on its own (0023, decided).</summary>
    private static readonly double NeverBeyondMeters = SpecDefenceFight.RetreatLimits.Max(l => l.DistanceMeters);

    private static readonly Vec2 North = new(0, 1);
    private static readonly Vec2 South = new(0, -1);
    private static readonly Vec2 Centre = new(200, 300);
    private static readonly Vec2 SquadAt = new(188, 300);
    private static readonly DefenceArea Area = DefenceArea.Circle(Centre, RadiusMeters);
    private static readonly ObservationSector Threat = new(North, ThreatWidthDegrees);
    private static readonly Vec2 RedLineCentre = new(200, 730);
    private const double MoundFromY = 720;
    private const double MoundToY = 722;

    private static readonly SquadSpec Reference = SpecSquad.Reference();
    private static readonly IReadOnlyList<string> Members = Reference.Members.Select(m => m.UnitId).ToList();
    private static readonly IReadOnlyList<string> Reds = Enumerable.Range(1, RedCount).Select(i => $"red-{i:000}").ToList();

    private static readonly TimeSpan Preparation = TimeSpan.FromMinutes(30);

    /// <summary>The leader learns of the reds within this of their standing up (they are in plain sight).</summary>
    private static readonly TimeSpan Spotting = TimeSpan.FromSeconds(30);

    /// <summary>How long the squad is watched for a withdrawal that must not come.</summary>
    private static readonly TimeSpan Watching = TimeSpan.FromMinutes(2);

    /// <summary>A platoon leader's order takes effect on the next tick; the leader decides on it at once.</summary>
    private static readonly TimeSpan OrderTakesEffect = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The reds' longest walk in: from their line to a halt line as far south as it can be (the frontmost primary spot no
    /// farther south than the area's back edge and the free margin), at the open walking speed, plus a minute.
    /// </summary>
    private static readonly TimeSpan WalkingIn = TimeSpan.FromSeconds(
        ((RedLineCentre.Y - (Centre.Y - RadiusMeters - SpecDefence.FreeMarginMeters + HaltAheadMeters)) / SpecV01.Infantry.OpenMps) + 60);

    private static readonly TimeSpan ToBackup = SpecWithdrawal.ToBackupTimeout(RadiusMeters);

    /// <summary>
    /// The squad ordered to defend, with <paramref name="reds"/> red fighters lying prone behind the mound, run until its
    /// leader logs that the squad is prepared (every member remembers its backup position).
    /// </summary>
    private static ScenarioRun Prepared(bool noRetreat, int reds)
    {
        var map = TestMap.Create(widthMeters: 400, heightMeters: 760)
            .WithMound(fromX: 150, fromY: MoundFromY, toX: 250, toY: MoundToY, height: 0.8);
        var scenario = Scenario.ForSquad()
            .WithSquadDoctrine(SpecDefenceFight.FightingDoctrine)
            .WithTerrain(map.Build())
            .WithSquad(Reference, SquadAt);
        if (reds > 0)
        {
            scenario.WithFireLine("red", RedLineCentre, South, reds, RedSpacingMeters, Side.Red, RulesOfEngagement.HoldFire);
        }

        var sim = scenario.Build();
        foreach (var id in Reds.Take(reds))
        {
            sim.Order(id, new SetPosture(Posture.Prone));
        }

        sim.Order("rj", new DefendArea(Area, Threat, NoRetreat: noRetreat));
        sim.RunUntilLogged<SquadDefencePrepared>(Preparation, "the squad prepared");
        Assert.DoesNotContain(Reds.Take(reds), id => sim.Simulation.KnowsOf("rj", id));
        return sim;
    }

    /// <summary>Every red fighter stands up; runs until the leader knows of all of them.</summary>
    private static void StandUp(ScenarioRun sim)
    {
        foreach (var id in Reds)
        {
            sim.Order(id, new SetPosture(Posture.Standing));
        }

        sim.RunUntil(s => Reds.All(id => s.Simulation.KnowsOf("rj", id)), Spotting, "the leader knows of every red fighter");
    }

    /// <summary>
    /// Sends every red fighter straight south to the halt line, <see cref="HaltAheadMeters"/> north of the frontmost
    /// remembered primary spot. Returns where each will halt.
    /// </summary>
    private static Dictionary<string, Vec2> WalkIn(ScenarioRun sim)
    {
        var haltY = Members.Max(id => sim.Unit(id).RememberedPositions[PositionKind.Primary].Spot.Y) + HaltAheadMeters;
        var halts = Reds.ToDictionary(id => id, id => new Vec2(sim.Unit(id).Position.Xy.X, haltY));
        foreach (var (id, halt) in halts)
        {
            sim.Order(id, new MoveTo(halt));
        }

        return halts;
    }

    private static Dictionary<string, Vec2> Places(ScenarioRun sim, IEnumerable<string> ids) =>
        ids.ToDictionary(id => id, id => sim.Unit(id).Position.Xy);

    /// <summary>
    /// A stretch of a run in which the squad must not withdraw: from <paramref name="From"/> to <paramref name="Until"/>,
    /// with where the members and the red fighters stood at its end and the members' remembered primary spots. The run
    /// may be continued after it, so facts read only events up to <paramref name="Until"/> and these places.
    /// </summary>
    private sealed record Holding(
        ScenarioRun Sim, double From, double Until, IReadOnlyDictionary<string, Vec2> MembersAt, IReadOnlyDictionary<string, Vec2> RedsAt,
        IReadOnlyDictionary<string, Vec2> PrimarySpots)
    {
        public static Holding Of(ScenarioRun sim, double from) => new(
            sim, from, sim.TimeSeconds, Places(sim, Members), Places(sim, Reds),
            Members.ToDictionary(id => id, id => sim.Unit(id).RememberedPositions[PositionKind.Primary].Spot));

        public List<SquadWithdrawalDecided> Decisions() => [.. SpecWithdrawal.Decisions(Sim).Where(e => e.Time <= Until)];
    }

    /// <summary>
    /// A withdrawal: the decision logged after <paramref name="From"/>, and the run continued until every member in action
    /// stood in its backup spot.
    /// </summary>
    private sealed record Withdrawal(ScenarioRun Sim, double From, SquadWithdrawalDecided Decided);

    private static Withdrawal RunWithdrawal(ScenarioRun sim, double from, TimeSpan decision, string description)
    {
        var decided = sim.RunUntilLogged<SquadWithdrawalDecided>(e => e.Time >= from, decision, description);
        sim.RunUntil(s => SpecWithdrawal.AllInActionAtRemembered(s, Members, PositionKind.Backup), ToBackup,
            "every member in action in its backup spot");
        return new Withdrawal(sim, from, decided);
    }

    // ---- The shared runs ----

    /// <summary>
    /// Criterion 13: the prepared squad, the red force standing up 350 m or more away and watched for
    /// <see cref="Watching"/>. <see cref="CloseIn"/> continues this run.
    /// </summary>
    private static readonly Lazy<Holding> FarAway = new(() =>
    {
        var sim = Prepared(noRetreat: false, RedCount);
        StandUp(sim);
        var from = sim.TimeSeconds;
        sim.RunFor(Watching);
        return Holding.Of(sim, from);
    });

    /// <summary>
    /// Criterion 12: <see cref="FarAway"/> continued: the red force walks in, and the squad withdraws. A squad that already
    /// withdrew from the red force far away (a criterion 13 failure) fails here at once, not by a timeout.
    /// </summary>
    private static readonly Lazy<Withdrawal> CloseIn = new(() =>
    {
        var sim = FarAway.Value.Sim;
        Assert.Empty(FarAway.Value.Decisions()); // criterion 13 first: no withdrawal from the red force beyond 300 m
        var from = sim.TimeSeconds;
        WalkIn(sim);
        return RunWithdrawal(sim, from, WalkingIn, "the leader decides to withdraw from the reds walking in");
    });

    /// <summary>
    /// Criterion 14: as <see cref="CloseIn"/> but with <see cref="DefendArea.NoRetreat"/>: the red force walks in to its
    /// halt line, and the squad is watched for <see cref="Watching"/> after the last red fighter halted.
    /// <see cref="WithdrawnDespiteNoRetreat"/> continues this run.
    /// </summary>
    private static readonly Lazy<Holding> NoRetreatClose = new(() =>
    {
        var sim = Prepared(noRetreat: true, RedCount);
        StandUp(sim);
        var from = sim.TimeSeconds;
        var halts = WalkIn(sim);
        sim.RunUntil(s => halts.All(h => s.Unit(h.Key).IsIdle && s.Unit(h.Key).Position.Xy.DistanceTo(h.Value) <= 1), WalkingIn,
            "every red fighter halted at the halt line");
        sim.RunFor(Watching);
        return Holding.Of(sim, from);
    });

    /// <summary>Criterion 15, with "no retreat": <see cref="NoRetreatClose"/> continued with the platoon leader's <see cref="Withdraw"/>.</summary>
    private static readonly Lazy<Withdrawal> WithdrawnDespiteNoRetreat = new(() =>
    {
        var sim = NoRetreatClose.Value.Sim;
        var from = sim.TimeSeconds;
        sim.Order("rj", new Withdraw());
        return RunWithdrawal(sim, from, OrderTakesEffect, "the leader decides to withdraw on the platoon leader's order");
    });

    /// <summary>
    /// Criterion 15, no enemy: the prepared squad, no red force, given the platoon leader's <see cref="Withdraw"/>. Before
    /// that, the same order to a member who is not the leader (criterion 16): what it threw, and the withdrawal decisions
    /// logged in the <see cref="OrderTakesEffect"/> after it. A squad that could withdraw makes that rejection meaningful.
    /// </summary>
    private static readonly Lazy<(Withdrawal Run, Exception? ToMember, int DecidedOnMemberOrder)> WithdrawnOnOrder = new(() =>
    {
        var sim = Prepared(noRetreat: false, reds: 0);
        var toMember = Record.Exception(() => sim.Order("k1", new Withdraw()));
        sim.RunFor(OrderTakesEffect);
        var decidedOnMemberOrder = SpecWithdrawal.Decisions(sim).Count;
        var from = sim.TimeSeconds;
        sim.Order("rj", new Withdraw());
        return (RunWithdrawal(sim, from, OrderTakesEffect, "the leader decides to withdraw on the platoon leader's order"), toMember, decidedOnMemberOrder);
    });

    // ---- Criterion 12: many enemies close ----

    /// <summary>0023 criterion 12: many enemies close make the leader decide on its own to withdraw, because outnumbered.</summary>
    [Fact]
    public void Many_enemies_close_make_the_leader_decide_to_withdraw_because_the_squad_is_outnumbered()
    {
        var run = CloseIn.Value;

        var decided = run.Decided;
        Assert.Equal(("rj", "r1"), (decided.AgentId, decided.SquadId));
        Assert.Equal(WithdrawalReason.Outnumbered, decided.Reason);
        Assert.True(decided.Time >= run.From, $"the leader decided at t={decided.Time:0.#} s, before the reds walked in at t={run.From:0.#} s");
    }

    /// <summary>
    /// 0023 criterion 12: the decision logs attack points that pass the defence points times the limit, at a distance
    /// within 300 m, and the limit it logs is the retreat limit at that distance.
    /// </summary>
    [Fact]
    public void The_leader_decides_to_withdraw_with_the_attack_points_past_the_limit_within_300_m()
    {
        var decided = CloseIn.Value.Decided;

        Assert.True(decided.DistanceMeters > 0 && decided.DistanceMeters <= NeverBeyondMeters,
            $"the leader decided at {decided.DistanceMeters:0.#} m, not within {NeverBeyondMeters} m");
        Assert.Equal(DefenceFightPoints.RetreatLimit(SpecDefenceFight.Rules, decided.DistanceMeters), decided.Limit, 1e-9);
        Assert.True(decided.DefencePoints > 0, $"the squad scored {decided.DefencePoints} defence points");
        Assert.True(decided.AttackPoints > decided.DefencePoints * decided.Limit,
            $"{decided.AttackPoints:0.##} attack points do not pass {decided.DefencePoints:0.##} defence points × the limit {decided.Limit:0.##}");
    }

    /// <summary>0023 criterion 12: on its decision the leader commands the squad to withdraw.</summary>
    [Fact]
    public void On_its_decision_the_leader_commands_the_squad_to_withdraw()
    {
        var run = CloseIn.Value;

        var tick = run.Sim.Simulation.Config.TickSeconds;
        Assert.Contains(run.Sim.Events.OfType<CommandIssued>(), e =>
            e.AgentId == "rj" && e.Command == SpecDefenceFight.WithdrawCommand &&
            e.Time >= run.Decided.Time && e.Time <= run.Decided.Time + tick);
    }

    /// <summary>0023 criterion 12: withdrawing from many enemies close, every member in action goes to its backup spot.</summary>
    [Fact]
    public void Withdrawing_from_many_enemies_close_every_member_in_action_goes_to_its_backup_spot()
    {
        var sim = CloseIn.Value.Sim;

        Assert.Empty(SpecWithdrawal.AwayFromRemembered(sim, Members, PositionKind.Backup));
    }

    // ---- Criterion 13: the same enemies beyond 300 m ----

    /// <summary>0023 criterion 13: the same red force 350 m or more away makes no withdrawal.</summary>
    [Fact]
    public void The_same_enemies_beyond_300_m_make_no_withdrawal()
    {
        var held = FarAway.Value;

        var nearest = SpecWithdrawal.NearestMeters(held.MembersAt.Values, held.RedsAt.Values);
        Assert.True(nearest > NeverBeyondMeters, $"the ground: the nearest red fighter stood {nearest:0.#} m from the squad");
        Assert.True(held.Until - held.From >= Watching.TotalSeconds, $"the squad was watched for {held.Until - held.From:0.#} s only");
        Assert.Empty(held.Decisions());
    }

    /// <summary>0023 criterion 13: facing the same red force beyond 300 m, the squad stays in its primary positions.</summary>
    [Fact]
    public void Facing_the_same_enemies_beyond_300_m_the_squad_stays_in_its_primary_positions()
    {
        var held = FarAway.Value;

        AssertStayedInPrimary(held);
    }

    // ---- Criterion 14: no retreat ----

    /// <summary>0023 criterion 14: with "no retreat", the leader does not withdraw from the many enemies close of criterion 12.</summary>
    [Fact]
    public void With_no_retreat_the_leader_does_not_withdraw_from_many_enemies_close()
    {
        var held = NoRetreatClose.Value;

        var nearest = SpecWithdrawal.NearestMeters(held.MembersAt.Values, held.RedsAt.Values);
        Assert.True(nearest <= CloseMeters, $"the ground: the nearest red fighter stood {nearest:0.#} m from the squad, more than {CloseMeters} m");
        Assert.Empty(held.Decisions());
    }

    /// <summary>0023 criterion 14: with "no retreat", the squad stays in its primary positions with many enemies close.</summary>
    [Fact]
    public void With_no_retreat_the_squad_stays_in_its_primary_positions_with_many_enemies_close()
    {
        var held = NoRetreatClose.Value;

        AssertStayedInPrimary(held);
    }

    // ---- Criterion 15: the platoon leader's Withdraw ----

    /// <summary>0023 criterion 15: with no enemy, a platoon leader's withdraw order makes the leader decide to withdraw, as ordered.</summary>
    [Fact]
    public void A_platoon_leaders_withdraw_order_makes_the_leader_withdraw_as_ordered_with_no_enemy()
    {
        var run = WithdrawnOnOrder.Value.Run;

        Assert.Equal(("rj", "r1"), (run.Decided.AgentId, run.Decided.SquadId));
        Assert.Equal(WithdrawalReason.Ordered, run.Decided.Reason);
        Assert.Single(SpecWithdrawal.Decisions(run.Sim));
    }

    /// <summary>0023 criterion 15: on a platoon leader's withdraw order, every member in action goes to its backup spot.</summary>
    [Fact]
    public void On_a_platoon_leaders_withdraw_order_every_member_in_action_goes_to_its_backup_spot()
    {
        var sim = WithdrawnOnOrder.Value.Run.Sim;

        Assert.Empty(SpecWithdrawal.AwayFromRemembered(sim, Members, PositionKind.Backup));
    }

    /// <summary>
    /// 0023 criteria 15 and 20: a withdrawal ordered with no enemy in reach still logs only finite numbers (the v1 log holds
    /// no others, ADR 0014): its attack points, defence points, distance and limit. The run's log round-trips.
    /// </summary>
    [Fact]
    public void A_withdrawal_ordered_with_no_enemy_logs_finite_points_and_round_trips_in_the_event_log()
    {
        var run = WithdrawnOnOrder.Value.Run;

        var decided = run.Decided;
        Assert.All(
            new[] { decided.AttackPoints, decided.DefencePoints, decided.DistanceMeters, decided.Limit },
            value => Assert.True(double.IsFinite(value), $"the ordered withdrawal logged {value}: {decided}"));
        var log = EventLog.FromJsonLines(EventLog.ToJsonLines(run.Sim.Events));
        Assert.Equal(decided, Assert.Single(log.OfType<SquadWithdrawalDecided>()));
    }

    /// <summary>0023 criterion 15: a platoon leader's withdraw order is obeyed even with "no retreat".</summary>
    [Fact]
    public void A_platoon_leaders_withdraw_order_is_obeyed_even_with_no_retreat()
    {
        var run = WithdrawnDespiteNoRetreat.Value;

        Assert.Equal(("rj", "r1"), (run.Decided.AgentId, run.Decided.SquadId));
        Assert.Equal(WithdrawalReason.Ordered, run.Decided.Reason);
        Assert.Single(SpecWithdrawal.Decisions(run.Sim));
    }

    /// <summary>0023 criterion 15: ordered to withdraw with "no retreat", every member in action goes to its backup spot.</summary>
    [Fact]
    public void Ordered_to_withdraw_with_no_retreat_every_member_in_action_goes_to_its_backup_spot()
    {
        var sim = WithdrawnDespiteNoRetreat.Value.Sim;

        Assert.Empty(SpecWithdrawal.AwayFromRemembered(sim, Members, PositionKind.Backup));
    }

    // ---- Criterion 16: Withdraw is rejected without backup positions ----

    /// <summary>0023 criterion 16: a withdraw order to the leader of a squad that is not defending is rejected.</summary>
    [Fact]
    public void Withdraw_to_the_leader_of_a_squad_that_is_not_defending_is_rejected()
    {
        var sim = Scenario.ForSquad()
            .WithSquadDoctrine(SpecDefenceFight.FightingDoctrine)
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 760).Build())
            .WithSquad(Reference, SquadAt)
            .Build();

        Assert.Throws<OrderRejectedException>(() => sim.Order("rj", new Withdraw()));
    }

    /// <summary>
    /// 0023 criterion 16: a withdraw order to the leader of a squad that defends without preparing (so it remembers no
    /// backup positions) is rejected.
    /// </summary>
    [Fact]
    public void Withdraw_to_a_squad_defending_without_preparation_is_rejected()
    {
        var doctrine = SpecDefenceFight.FightingDoctrine with { DefencePreparation = SpecDefence.Preparation with { Enabled = false } };
        var sim = Scenario.ForSquad()
            .WithSquadDoctrine(doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 760).Build())
            .WithSquad(Reference, SquadAt)
            .Build()
            .Order("rj", new DefendArea(Area, Threat));
        sim.RunUntilLogged<SquadDefenceReady>(TimeSpan.FromMinutes(5), "the leader reports the squad ready");
        Assert.All(Members, id => Assert.Empty(sim.Unit(id).RememberedPositions));

        Assert.Throws<OrderRejectedException>(() => sim.Order("rj", new Withdraw()));
    }

    /// <summary>
    /// 0023 criterion 16: a withdraw order while the squad is still preparing, before it remembers its backup positions,
    /// is rejected.
    /// </summary>
    [Fact]
    public void Withdraw_before_the_squad_remembers_its_backup_positions_is_rejected()
    {
        var sim = Scenario.ForSquad()
            .WithSquadDoctrine(SpecDefenceFight.FightingDoctrine)
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 760).Build())
            .WithSquad(Reference, SquadAt)
            .Build()
            .Order("rj", new DefendArea(Area, Threat));
        sim.RunUntilLogged<SquadPositionsRemembered>(e => e.Kind == PositionKind.Primary, Preparation, "the squad remembers its primary positions");
        Assert.All(Members, id => Assert.False(sim.Unit(id).RememberedPositions.ContainsKey(PositionKind.Backup), $"{id} already remembers a backup position"));

        Assert.Throws<OrderRejectedException>(() => sim.Order("rj", new Withdraw()));
    }

    /// <summary>
    /// 0023 criterion 16: a withdraw order to a member of a prepared squad who is not the squad leader is rejected, and
    /// no withdrawal follows it.
    /// </summary>
    [Fact]
    public void Withdraw_to_a_member_who_is_not_the_squad_leader_is_rejected()
    {
        var (_, toMember, decidedOnMemberOrder) = WithdrawnOnOrder.Value;

        Assert.IsType<OrderRejectedException>(toMember);
        Assert.Equal(0, decidedOnMemberOrder);
    }

    /// <summary>0023 criterion 16: a withdraw order to an unknown unit is rejected.</summary>
    [Fact]
    public void Withdraw_to_an_unknown_unit_is_rejected()
    {
        var sim = Scenario.ForSquad()
            .WithSquadDoctrine(SpecDefenceFight.FightingDoctrine)
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 760).Build())
            .WithSquad(Reference, SquadAt)
            .Build();

        Assert.Throws<OrderRejectedException>(() => sim.Order("nobody", new Withdraw()));
    }

    private static void AssertStayedInPrimary(Holding held) =>
        Assert.All(Members, id =>
        {
            var primary = held.PrimarySpots[id];
            var stood = held.MembersAt[id];
            Assert.True(stood.DistanceTo(primary) <= StayedMeters,
                $"{id} stood at {stood}, {stood.DistanceTo(primary):0.#} m from its primary spot {primary}, at t={held.Until:0.#} s");
        });
}
