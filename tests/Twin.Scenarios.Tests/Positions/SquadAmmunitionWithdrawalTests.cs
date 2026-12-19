using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// A prepared defending squad's ammunition makes it withdraw (backlog 0023, decided 2026-12-19). At or below a fifth of its
/// rounds the squad withdraws as soon as its leader knows of an enemy, however far away, unless it holds with
/// <see cref="DefendArea.NoRetreat"/>. Below half, the ammunition weakens its defence points in the retreat check
/// (<see cref="DefenceFightPoints.AmmunitionFactor"/>), so fewer enemies make it withdraw.
/// <para>
/// The ground is that of <see cref="SquadWithdrawalTests"/>: an open, flat field, 400 m wide and 760 m deep. The
/// reference squad stands in a row along x from (188, 300); the area is a 50 m circle around (200, 300), the threat to
/// the north, 60° wide. Every member carries the same share of its weapon's full load
/// (<see cref="Scenario.WithSquad"/>), so the squad's ammunition is that share.
/// </para>
/// <para>
/// The red force: <see cref="RedCount"/> fighters holding fire, in a line 1.5 m apart centred on (200, 730), prone behind
/// a 0.8 m mound while the squad prepares. Standing up there, every red fighter is at least 350 m from every member:
/// beyond the last retreat limit, so the points alone never make the squad withdraw. No one shoots.
/// </para>
/// </summary>
public class SquadAmmunitionWithdrawalTests
{
    private const double RadiusMeters = 50;
    private const double ThreatWidthDegrees = 60;

    /// <summary>A member still within this of its primary spot has stayed in its primary position.</summary>
    private const double StayedMeters = 2;

    /// <summary>
    /// The red force: eight. Nine defenders in the open on level ground, each in a remembered position, score
    /// 9 × 1.5 = 13.5 defence points; an enemy d m away scores <c>2 − d / 300</c> attack points.
    /// <list type="bullet">
    /// <item>With full ammunition, eight never pass the limit: at most 8 × 2 = 16 attack points against
    /// 13.5 × 1.5 = 20.25, the lowest limit.</item>
    /// <item>With <see cref="LowShare"/> (factor 1/3), the squad scores 4.5: the eight pass the limit as they walk in to
    /// about 98 m (at 95 m, 8 × 1.683 = 13.5 against 4.5 × 2.85 = 12.8), well before they halt.</item>
    /// </list>
    /// </summary>
    private const int RedCount = 8;

    private const double RedSpacingMeters = 1.5;

    /// <summary>The reds walk in to halt this far north of the frontmost remembered primary spot.</summary>
    private const double HaltAheadMeters = 50;

    /// <summary>Out of ammunition: a tenth of every member's load (0.1 ≤ <see cref="SpecDefenceFight.AmmunitionWithdrawAt"/>).</summary>
    private const double OutShare = 0.1;

    /// <summary>
    /// Low on ammunition: three tenths of every member's load, above <see cref="SpecDefenceFight.AmmunitionWithdrawAt"/> and
    /// below <see cref="SpecDefenceFight.AmmunitionCountsBelow"/>: factor (0.3 − 0.2) / (0.5 − 0.2) = 1/3.
    /// </summary>
    private const double LowShare = 0.3;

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

    /// <summary>A squad out of ammunition decides within this of its leader knowing of an enemy, or of an order.</summary>
    private static readonly TimeSpan DecidesWithin = TimeSpan.FromSeconds(10);

    /// <summary>The reds' longest walk in to their halt line at the open walking speed, plus a minute.</summary>
    private static readonly TimeSpan WalkingIn = TimeSpan.FromSeconds(
        ((RedLineCentre.Y - (Centre.Y - RadiusMeters - SpecDefence.FreeMarginMeters + HaltAheadMeters)) / SpecV01.Infantry.OpenMps) + 60);

    private static readonly TimeSpan ToBackup = SpecWithdrawal.ToBackupTimeout(RadiusMeters);

    /// <summary>
    /// The squad, carrying <paramref name="ammunition"/> of its full load, ordered to defend with the reds lying prone
    /// behind the mound, run until its leader logs that the squad is prepared. The leader knows of no red fighter then.
    /// </summary>
    private static ScenarioRun Prepared(double ammunition, bool noRetreat)
    {
        var map = TestMap.Create(widthMeters: 400, heightMeters: 760)
            .WithMound(fromX: 150, fromY: MoundFromY, toX: 250, toY: MoundToY, height: 0.8);
        var sim = Scenario.ForSquad()
            .WithSquadDoctrine(SpecDefenceFight.FightingDoctrine)
            .WithTerrain(map.Build())
            .WithSquad(Reference, SquadAt, ammunition: ammunition)
            .WithFireLine("red", RedLineCentre, South, RedCount, RedSpacingMeters, Side.Red, RulesOfEngagement.HoldFire)
            .Build();
        foreach (var id in Reds)
        {
            sim.Order(id, new SetPosture(Posture.Prone));
        }

        sim.Order("rj", new DefendArea(Area, Threat, NoRetreat: noRetreat));
        sim.RunUntilLogged<SquadDefencePrepared>(Preparation, "the squad prepared");
        Assert.DoesNotContain(Reds, id => sim.Simulation.KnowsOf("rj", id));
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

    /// <summary>Sends every red fighter straight south to the halt line. Returns where each will halt.</summary>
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

    private static void RunUntilHalted(ScenarioRun sim, Dictionary<string, Vec2> halts) =>
        sim.RunUntil(s => halts.All(h => s.Unit(h.Key).IsIdle && s.Unit(h.Key).Position.Xy.DistanceTo(h.Value) <= 1), WalkingIn,
            "every red fighter halted at the halt line");

    private static List<SquadWithdrawalDecided> DecisionsBetween(ScenarioRun sim, double from, double until) =>
        [.. SpecWithdrawal.Decisions(sim).Where(e => e.Time >= from && e.Time <= until)];

    private static List<SquadWithdrawalDecided> DecisionsUntil(ScenarioRun sim, double until) =>
        [.. SpecWithdrawal.Decisions(sim).Where(e => e.Time <= until)];

    private static double Nearest(ScenarioRun sim) =>
        SpecWithdrawal.NearestMeters(Members.Select(id => sim.Unit(id).Position.Xy), Reds.Select(id => sim.Unit(id).Position.Xy));

    /// <summary>The members not within <see cref="StayedMeters"/> of their remembered primary spots.</summary>
    private static List<string> AwayFromPrimary(ScenarioRun sim) =>
        [.. Members.Where(id => sim.Unit(id).Position.Xy.DistanceTo(sim.Unit(id).RememberedPositions[PositionKind.Primary].Spot) > StayedMeters)];

    // ---- The shared runs ----

    /// <summary>
    /// Out of ammunition: the squad with <see cref="OutShare"/> of its rounds, prepared, watched for <see cref="Watching"/>
    /// with no enemy known (<c>QuietUntil</c>); then the reds stand up 350 m or more away and the run goes on until the
    /// leader decides, then until every member stands in its backup spot.
    /// </summary>
    private static readonly Lazy<(ScenarioRun Sim, double QuietFrom, double QuietUntil, double NearestMeters, SquadWithdrawalDecided Decided)> OutOfRounds = new(() =>
    {
        var sim = Prepared(OutShare, noRetreat: false);
        var quietFrom = sim.TimeSeconds;
        sim.RunFor(Watching);
        var quietUntil = sim.TimeSeconds;
        Assert.Empty(DecisionsUntil(sim, quietUntil)); // with no enemy known, no withdrawal: checked first so the next step means something
        StandUp(sim);
        var nearest = Nearest(sim);
        var decided = sim.RunUntilLogged<SquadWithdrawalDecided>(DecidesWithin, "the leader decides to withdraw, out of ammunition");
        SpecWithdrawal.RunToRemembered(sim, Members, PositionKind.Backup, ToBackup);
        return (sim, quietFrom, quietUntil, nearest, decided);
    });

    /// <summary>Out of ammunition with <see cref="DefendArea.NoRetreat"/>: the reds stand up and the squad is watched.</summary>
    private static readonly Lazy<(ScenarioRun Sim, double From, double Until)> OutOfRoundsNoRetreat = new(() =>
    {
        var sim = Prepared(OutShare, noRetreat: true);
        var from = sim.TimeSeconds;
        StandUp(sim);
        sim.RunFor(Watching);
        return (sim, from, sim.TimeSeconds);
    });

    /// <summary>
    /// Low on ammunition: the squad with <see cref="LowShare"/> of its rounds, the reds standing up far away and watched
    /// for <see cref="Watching"/> (<c>FarUntil</c>); then they walk in, and the run goes on until the leader decides.
    /// </summary>
    private static readonly Lazy<(ScenarioRun Sim, double FarFrom, double FarUntil, double FarNearestMeters, SquadWithdrawalDecided Decided)> LowOnRounds = new(() =>
    {
        var sim = Prepared(LowShare, noRetreat: false);
        var farFrom = sim.TimeSeconds;
        StandUp(sim);
        sim.RunFor(Watching);
        var farUntil = sim.TimeSeconds;
        var farNearest = Nearest(sim);
        Assert.Empty(DecisionsUntil(sim, farUntil)); // above a fifth, enemies beyond 300 m make no withdrawal
        WalkIn(sim);
        var decided = sim.RunUntilLogged<SquadWithdrawalDecided>(e => e.Time > farUntil, WalkingIn, "the leader decides to withdraw from the reds walking in");
        return (sim, farFrom, farUntil, farNearest, decided);
    });

    /// <summary>
    /// The same eight reds against a squad with full ammunition: they stand up, walk in and halt, and the squad is watched
    /// (<c>Until</c>). Then the platoon leader orders a withdrawal, whose decision logs the squad's defence points.
    /// </summary>
    private static readonly Lazy<(ScenarioRun Sim, double From, double Until, SquadWithdrawalDecided Ordered)> FullRounds = new(() =>
    {
        var sim = Prepared(ammunition: 1, noRetreat: false);
        var from = sim.TimeSeconds;
        StandUp(sim);
        RunUntilHalted(sim, WalkIn(sim));
        sim.RunFor(Watching);
        var until = sim.TimeSeconds;
        Assert.Empty(DecisionsUntil(sim, until)); // the eight do not make a squad with full ammunition withdraw
        sim.Order("rj", new Withdraw());
        var ordered = sim.RunUntilLogged<SquadWithdrawalDecided>(e => e.Time > until, DecidesWithin, "the leader decides to withdraw on the order");
        return (sim, from, until, ordered);
    });

    // ---- At or below a fifth: withdraw from any enemy known ----

    /// <summary>0023 ammunition: a squad out of ammunition that knows of no enemy does not withdraw.</summary>
    [Fact]
    public void A_squad_out_of_ammunition_that_knows_of_no_enemy_does_not_withdraw()
    {
        var run = OutOfRounds.Value;

        Assert.True(run.QuietUntil - run.QuietFrom >= Watching.TotalSeconds, $"the squad was watched for {run.QuietUntil - run.QuietFrom:0.#} s only");
        Assert.Empty(DecisionsBetween(run.Sim, 0, run.QuietUntil));
    }

    /// <summary>
    /// 0023 ammunition: at or below a fifth of its rounds, the leader withdraws the squad as soon as it knows of an enemy,
    /// even one beyond 300 m, and logs that it is out of ammunition.
    /// </summary>
    [Fact]
    public void A_squad_out_of_ammunition_withdraws_from_an_enemy_beyond_300_m()
    {
        var run = OutOfRounds.Value;

        Assert.True(run.NearestMeters > NeverBeyondMeters, $"the ground: the nearest red fighter stood {run.NearestMeters:0.#} m from the squad");
        Assert.Equal(("rj", "r1"), (run.Decided.AgentId, run.Decided.SquadId));
        Assert.Equal(WithdrawalReason.LowAmmunition, run.Decided.Reason);
        Assert.True(run.Decided.Time > run.QuietUntil, $"the leader decided at t={run.Decided.Time:0.#} s, before the reds stood up");
    }

    /// <summary>0023 ammunition: the decision logs the squad's share of rounds left.</summary>
    [Fact]
    public void The_decision_logs_the_squads_share_of_rounds_left()
    {
        var decided = OutOfRounds.Value.Decided;

        Assert.Equal(OutShare, decided.Ammunition, 1e-9);
    }

    /// <summary>0023 ammunition: out of ammunition, every member in action goes to its backup spot.</summary>
    [Fact]
    public void Out_of_ammunition_every_member_in_action_goes_to_its_backup_spot()
    {
        var sim = OutOfRounds.Value.Sim;

        Assert.Empty(SpecWithdrawal.AwayFromRemembered(sim, Members, PositionKind.Backup));
    }

    /// <summary>0023 ammunition: with "no retreat" a squad out of ammunition does not withdraw on its own.</summary>
    [Fact]
    public void With_no_retreat_a_squad_out_of_ammunition_does_not_withdraw()
    {
        var run = OutOfRoundsNoRetreat.Value;

        Assert.All(Reds, id => Assert.True(run.Sim.Simulation.KnowsOf("rj", id), $"the leader does not know of {id}"));
        Assert.True(run.Until - run.From >= Watching.TotalSeconds, $"the squad was watched for {run.Until - run.From:0.#} s only");
        Assert.Empty(DecisionsUntil(run.Sim, run.Until));
        Assert.Empty(AwayFromPrimary(run.Sim));
    }

    // ---- Below half: the ammunition weakens the defence points ----

    /// <summary>
    /// 0023 ammunition: above a fifth of its rounds, a squad low on ammunition does not withdraw from enemies beyond 300 m.
    /// </summary>
    [Fact]
    public void A_squad_low_on_but_not_out_of_ammunition_does_not_withdraw_from_enemies_beyond_300_m()
    {
        var run = LowOnRounds.Value;

        Assert.True(run.FarNearestMeters > NeverBeyondMeters, $"the ground: the nearest red fighter stood {run.FarNearestMeters:0.#} m from the squad");
        Assert.True(run.FarUntil - run.FarFrom >= Watching.TotalSeconds, $"the squad was watched for {run.FarUntil - run.FarFrom:0.#} s only");
        Assert.Empty(DecisionsUntil(run.Sim, run.FarUntil));
    }

    /// <summary>0023 ammunition (the control): eight enemies walking in close do not make a squad with full ammunition withdraw.</summary>
    [Fact]
    public void Eight_enemies_close_do_not_make_a_squad_with_full_ammunition_withdraw()
    {
        var run = FullRounds.Value;

        Assert.True(Nearest(run.Sim) <= 100, $"the ground: the nearest red fighter halted {Nearest(run.Sim):0.#} m from the squad");
        Assert.Empty(DecisionsUntil(run.Sim, run.Until));
    }

    /// <summary>
    /// 0023 ammunition: the same eight enemies walking in make a squad with three tenths of its rounds withdraw, because
    /// outnumbered.
    /// </summary>
    [Fact]
    public void The_same_eight_enemies_make_a_squad_low_on_ammunition_withdraw_because_outnumbered()
    {
        var decided = LowOnRounds.Value.Decided;

        Assert.Equal(WithdrawalReason.Outnumbered, decided.Reason);
        Assert.True(decided.DistanceMeters <= NeverBeyondMeters, $"the leader decided at {decided.DistanceMeters:0.#} m");
        Assert.True(decided.AttackPoints > decided.DefencePoints * decided.Limit,
            $"{decided.AttackPoints:0.##} attack points do not pass {decided.DefencePoints:0.##} defence points × the limit {decided.Limit:0.##}");
        Assert.Equal(LowShare, decided.Ammunition, 1e-9);
    }

    /// <summary>
    /// 0023 ammunition: with three tenths of its rounds the squad's defence points are a third of those it scores with
    /// full ammunition in the same positions.
    /// </summary>
    [Fact]
    public void Low_on_ammunition_the_squad_scores_a_third_of_its_full_defence_points()
    {
        var low = LowOnRounds.Value.Decided;
        var full = FullRounds.Value.Ordered;

        Assert.Equal(WithdrawalReason.Ordered, full.Reason);
        Assert.True(full.DefencePoints > 0, $"with full ammunition the squad scored {full.DefencePoints} defence points");
        Assert.Equal(full.DefencePoints / 3, low.DefencePoints, 1e-6);
    }
}
