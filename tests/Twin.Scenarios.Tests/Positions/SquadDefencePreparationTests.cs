using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// A defending squad prepares its exchange positions (backlog 0013, stage E1). Once the squad holds its primary
/// positions (backlog 0009) and its leader is happy with them, the leader tells every member to remember its position.
/// It then places the squad for the left exchange positions: the same area, the threat turned 60° to the left. When it is
/// happy with those, the members remember them and walk back to their primary positions. The right exchange positions
/// follow in the same way. A flank that a friendly unit already holds is skipped. An enemy seen during the preparation
/// stops it; <see cref="Stop"/> ends it and the members forget their positions.
/// <para>
/// The ground, as in <c>SquadDefendAreaTests</c>: an open, flat field 400 m square. The reference squad stands in a row
/// along x from (150, 150); the area is a 50 m circle around (162, 150), so the leader is in it; the threat is to the
/// north, 60° wide. "Left" and "right" are as seen facing the threat (<see cref="SpecDefence"/>): west is left. The
/// squad runs with <see cref="SpecDefence.PreparingDoctrine"/>.
/// </para>
/// <para>
/// "The leader is happy" with a placement (<b>[PROPOSAL]</b> in the ticket): its last report on the placement has been
/// logged (<see cref="SquadDefenceReady"/> with no move after it) and every member has settled in its calm improvement
/// (backlog 0008), or <see cref="SpecDefence.SettleWaitSeconds"/> have passed since that report.
/// </para>
/// </summary>
public class SquadDefencePreparationTests
{
    private const double RadiusMeters = 50;
    private const double ThreatWidthDegrees = 60;
    private const double Tolerance = 0.01;

    /// <summary>A member this close to a remembered spot stands in it.</summary>
    private const double AtSpotMeters = 0.5;

    /// <summary>A member whose two spots lie farther apart than this has a real walk between them.</summary>
    private const double WalkMeters = 5;

    private static readonly Vec2 North = new(0, 1);
    private static readonly Vec2 SquadAt = new(150, 150);
    private static readonly Vec2 Centre = new(162, 150);
    private static readonly DefenceArea Area = DefenceArea.Circle(Centre, RadiusMeters);
    private static readonly ObservationSector Threat = new(North, ThreatWidthDegrees);
    private static readonly TimeSpan Preparation = TimeSpan.FromMinutes(20);
    private static readonly SquadSpec Reference = SpecSquad.Reference();
    private static readonly IReadOnlyList<string> Members = Reference.Members.Select(m => m.UnitId).ToList();

    private static ScenarioRun Squad(Func<TestMap, TestMap>? ground = null, Func<Scenario, Scenario>? more = null)
    {
        var map = TestMap.Create(widthMeters: 400, heightMeters: 400);
        var scenario = Scenario.ForSquad()
            .WithSquadDoctrine(SpecDefence.PreparingDoctrine)
            .WithTerrain((ground?.Invoke(map) ?? map).Build())
            .WithSquad(Reference, SquadAt);
        return (more?.Invoke(scenario) ?? scenario).Build();
    }

    /// <summary>The squad ordered to defend <see cref="Area"/> against <see cref="Threat"/>.</summary>
    private static ScenarioRun Ordered(Func<TestMap, TestMap>? ground = null, Func<Scenario, Scenario>? more = null) =>
        Squad(ground, more).Order("rj", new DefendArea(Area, Threat));

    private static List<CommandIssued> Commands(ScenarioRun sim, string command) =>
        [.. sim.Events.OfType<CommandIssued>().Where(e => e.Command == command)];

    private static List<SquadDefenceAssigned> Assignments(ScenarioRun sim, PositionKind kind) =>
        [.. sim.Events.OfType<SquadDefenceAssigned>().Where(e => e.Kind == kind)];

    private static SquadPositionsRemembered? Remembered(ScenarioRun sim, PositionKind kind) =>
        sim.Events.OfType<SquadPositionsRemembered>().SingleOrDefault(e => e.Kind == kind);

    private static string TeamOf(string unitId) => Reference.Members.Single(m => m.UnitId == unitId).Team;

    /// <summary>When <paramref name="unitId"/> acted on <paramref name="command"/>: at once for the leader who gave it.</summary>
    private static double? ActedAt(ScenarioRun sim, string unitId, CommandIssued command) =>
        unitId == command.AgentId ? command.Time : sim.ReceivedBy(unitId, command)?.Time;

    /// <summary>
    /// The squad is back in its primary positions after its <paramref name="returns"/>-th command to go back: every member
    /// has acted on it and stands idle and crouching in its remembered primary spot.
    /// </summary>
    private static bool BackInPrimary(ScenarioRun sim, int returns)
    {
        var commands = Commands(sim, SpecDefence.ReturnToPositionsCommand);
        if (commands.Count < returns)
        {
            return false;
        }

        var command = commands[returns - 1];
        return Members.All(id =>
        {
            var unit = sim.Unit(id);
            return ActedAt(sim, id, command) is not null &&
                unit.RememberedPositions.TryGetValue(PositionKind.Primary, out var primary) &&
                unit.Position.Xy.DistanceTo(primary.Spot) <= AtSpotMeters &&
                unit.IsIdle && unit.Posture == Posture.Crouching;
        });
    }

    /// <summary>
    /// The squad prepared on both flanks and back in its primary positions after the right exchange positions, run once
    /// for every fact that only reads it (they must not order, step or run it on).
    /// </summary>
    private static readonly SharedRun Prepared = SharedRun.Start("the squad back in its primary positions after the right exchange positions", PrepareBothFlanks);

    private static ScenarioRun PrepareBothFlanks() =>
        Ordered().RunUntil(s => BackInPrimary(s, 2), Preparation, "the squad back in its primary positions after the right exchange positions");

    /// <summary>A blue fighter, not in the squad, 150 m left (west) of the area's centre: it holds the left flank.</summary>
    private static readonly SharedRun LeftFlankHeld = SharedRun.Start("with the left flank held, the squad back in its primary positions after the right exchange positions", () =>
        Ordered(more: s => s.WithFighter("n1", Centre + new Vec2(-150, 0), Side.Blue, RulesOfEngagement.HoldFire))
            .RunUntil(s => BackInPrimary(s, 1), Preparation, "the squad back in its primary positions after the right exchange positions"));

    // Criterion 1: the primary positions are remembered once the leader is happy with them.

    [Fact]
    public void EX1_once_its_primary_positions_are_settled_the_leader_tells_the_squad_to_remember_them()
    {
        var sim = Prepared.Require();

        var remembered = Assert.IsType<SquadPositionsRemembered>(Remembered(sim, PositionKind.Primary));
        var ready = sim.Events.OfType<SquadDefenceReady>().Last(e => e.Kind == PositionKind.Primary);
        var command = Commands(sim, SpecDefence.RememberPositionsCommand).First();
        Assert.Equal(("rj", "r1"), (remembered.AgentId, remembered.SquadId));
        Assert.Equal(remembered.Time, command.Time);
        Assert.True(remembered.Time >= ready.Time,
            $"the squad was told to remember at t={remembered.Time:0.#} s, before the leader's last report at t={ready.Time:0.#} s");
        Assert.True(remembered.Time <= ready.Time + SpecDefence.SettleWaitSeconds + sim.Simulation.Config.TickSeconds,
            $"the squad was told to remember {remembered.Time - ready.Time:0.#} s after the leader's last report, more than {SpecDefence.SettleWaitSeconds} s");
    }

    [Fact]
    public void EX1_the_leader_lists_every_member_at_the_spot_it_holds_observing_its_teams_share()
    {
        var sim = Prepared.Require();

        var remembered = Assert.IsType<SquadPositionsRemembered>(Remembered(sim, PositionKind.Primary));
        var assigned = Assignments(sim, PositionKind.Primary).Last();
        Assert.Equal(Members, remembered.Members.Select(m => m.AgentId));
        Assert.All(remembered.Members, m =>
        {
            var stood = sim.PositionAt(m.AgentId, remembered.Time);
            Assert.True(m.Spot.DistanceTo(stood) <= AtSpotMeters, $"{m.AgentId} is listed at {m.Spot} but stood at {stood}");
            Assert.Equal(assigned.Slices.Single(s => s.Team == TeamOf(m.AgentId)).Sector, m.Sector);
        });
    }

    [Fact]
    public void EX1_no_member_moves_from_the_spot_it_remembered_before_the_next_step()
    {
        var sim = Prepared.Require();

        var remembered = Assert.IsType<SquadPositionsRemembered>(Remembered(sim, PositionKind.Primary));
        var next = Assignments(sim, PositionKind.LeftExchange).First();
        Assert.DoesNotContain(sim.Events.OfType<PositionImproved>(), e => e.Time >= remembered.Time && e.Time < next.Time);
    }

    [Fact]
    public void EX1_each_member_remembers_its_spot_when_the_command_reaches_it_with_the_squads_delays()
    {
        var sim = Prepared.Require();

        var command = Commands(sim, SpecDefence.RememberPositionsCommand).First();
        const double Experienced = SpecSquad.ExperiencedReactionSeconds;
        const double Inexperienced = SpecSquad.InexperiencedReactionSeconds;
        const double Relay = SpecSquad.RelaySeconds;
        sim.ShouldHaveActedOn("j2", command, Experienced);                          // experienced: straight from the leader
        sim.ShouldHaveActedOn("k2", command, Experienced);
        sim.ShouldHaveActedOn("vj", command, Experienced);
        sim.ShouldHaveActedOn("j1", command, Inexperienced);                        // the leader's own team
        sim.ShouldHaveActedOn("pj", command, Inexperienced);                        // a team leader
        sim.ShouldHaveActedOn("k1", command, Inexperienced + Relay + Inexperienced); // through pj
        sim.ShouldHaveActedOn("kk", command, Experienced + Relay + Inexperienced);   // through vj
        sim.ShouldHaveActedOn("t1", command, Experienced + Relay + Inexperienced);
    }

    [Fact]
    public void EX1_a_member_remembers_nothing_before_the_command_reaches_it()
    {
        var sim = Ordered().RunUntil(
            s => Commands(s, SpecDefence.RememberPositionsCommand).Count > 0, Preparation, "the leader tells the squad to remember");
        var command = Commands(sim, SpecDefence.RememberPositionsCommand).Single();

        Assert.True(sim.Unit("rj").RememberedPositions.ContainsKey(PositionKind.Primary), "the leader remembers its own position at once");
        Assert.Empty(sim.Unit("k1").RememberedPositions); // k1 hears it through pj, 8 s later

        sim.RunUntil(s => s.ReceivedBy("k1", command) is not null, TimeSpan.FromSeconds(15), "k1 acts on the command");

        var remembered = Assert.IsType<SquadPositionsRemembered>(Remembered(sim, PositionKind.Primary));
        var listed = remembered.Members.Single(m => m.AgentId == "k1");
        var stored = sim.Unit("k1").RememberedPositions[PositionKind.Primary];
        Assert.True(stored.Spot.DistanceTo(listed.Spot) <= Tolerance, $"k1 remembers {stored.Spot}, the leader listed {listed.Spot}");
        Assert.Equal(listed.Sector, stored.Sector);
    }

    // Criterion 2: the left exchange positions.

    [Fact]
    public void EX2_the_leader_then_places_the_squad_for_a_threat_turned_60_degrees_to_the_left()
    {
        var sim = Prepared.Require();

        var left = Assignments(sim, PositionKind.LeftExchange).First();
        var remember = Commands(sim, SpecDefence.RememberPositionsCommand).First();
        var lastHeard = Members.Max(id => ActedAt(sim, id, remember) ?? double.PositiveInfinity);
        Assert.Equal("rj", left.AgentId);
        Assert.Equal(Centre, left.Centre);
        Assert.Equal(SpecDefence.ExchangeTurnDegrees, SpecDefence.TurnDegrees(North, left.Threat.Centre), Tolerance);
        Assert.Equal(ThreatWidthDegrees, left.Threat.WidthDegrees);
        Assert.True(left.Time >= lastHeard,
            $"the left exchange positions were assigned at t={left.Time:0.#} s, before the last member heard the command to remember at t={lastHeard:0.#} s");
    }

    [Fact]
    public void EX2_every_member_chooses_a_new_position_in_its_slice_of_the_ordered_area()
    {
        var sim = Prepared.Require();

        var left = Assignments(sim, PositionKind.LeftExchange).First();
        Assert.All(Members, id =>
        {
            var chosen = sim.Events.OfType<PositionChosen>().First(e => e.AgentId == id && e.Time >= left.Time).Position;
            var slice = left.Slices.Single(s => s.Team == TeamOf(id));
            var across = SpecDefence.Across(chosen, Centre, left.Threat.Centre);
            Assert.True(Area.Contains(chosen), $"{id} chose {chosen}, outside the area");
            Assert.True(across >= slice.FromMeters - Tolerance && across <= slice.ToMeters + Tolerance,
                $"{id} ({slice.Team}) chose {chosen}, {across:0.#} m left of the centre facing the turned threat: outside its slice {slice.FromMeters:0.#} to {slice.ToMeters:0.#} m");
        });
    }

    // Criterion 3: the left exchange positions are remembered; the squad goes back to its primary positions.

    [Fact]
    public void EX3_once_settled_the_members_remember_the_left_exchange_positions()
    {
        var sim = Prepared.Require();

        var remembered = Assert.IsType<SquadPositionsRemembered>(Remembered(sim, PositionKind.LeftExchange));
        var ready = sim.Events.OfType<SquadDefenceReady>().Last(e => e.Kind == PositionKind.LeftExchange);
        Assert.True(remembered.Time >= ready.Time, "the squad was told to remember before the leader's last report on the left exchange positions");
        Assert.Equal(Members, remembered.Members.Select(m => m.AgentId));
        Assert.All(remembered.Members, m =>
        {
            var stored = sim.Unit(m.AgentId).RememberedPositions[PositionKind.LeftExchange];
            Assert.True(stored.Spot.DistanceTo(m.Spot) <= Tolerance, $"{m.AgentId} remembers {stored.Spot}, the leader listed {m.Spot}");
            Assert.Equal(m.Sector, stored.Sector);
        });
    }

    [Fact]
    public void EX3_then_every_member_walks_back_to_its_remembered_primary_spot()
    {
        var sim = Prepared.Require();

        var leftRemembered = Assert.IsType<SquadPositionsRemembered>(Remembered(sim, PositionKind.LeftExchange));
        var back = Commands(sim, SpecDefence.ReturnToPositionsCommand).First();
        var right = Assignments(sim, PositionKind.RightExchange).First();
        Assert.True(back.Time >= leftRemembered.Time, "the squad was sent back before it remembered the left exchange positions");
        // The leader starts the right exchange positions only when everyone is back: just before, everyone stood in its spot.
        var before = right.Time - sim.Simulation.Config.TickSeconds;
        Assert.All(Members, id =>
        {
            var primary = sim.Unit(id).RememberedPositions[PositionKind.Primary].Spot;
            var stood = sim.PositionAt(id, before);
            Assert.True(stood.DistanceTo(primary) <= 1, $"{id} stood at {stood}, {stood.DistanceTo(primary):0.#} m from its primary spot {primary}");
        });
    }

    [Fact]
    public void EX3_knowing_of_no_enemy_a_member_walks_back_upright()
    {
        var sim = Prepared.Require();

        var back = Commands(sim, SpecDefence.ReturnToPositionsCommand).First();
        var right = Assignments(sim, PositionKind.RightExchange).First();
        var walkers = Members.Where(id =>
        {
            var spots = sim.Unit(id).RememberedPositions;
            return spots[PositionKind.LeftExchange].Spot.DistanceTo(spots[PositionKind.Primary].Spot) > WalkMeters;
        }).ToList();
        Assert.NotEmpty(walkers);
        Assert.All(walkers, id =>
        {
            var heard = ActedAt(sim, id, back) ?? double.PositiveInfinity;
            Assert.Contains(sim.Events.OfType<PostureChanged>(),
                e => e.AgentId == id && e.Posture == Posture.Standing && e.Time >= heard && e.Time <= right.Time);
        });
    }

    [Fact]
    public void EX3_back_in_its_primary_spot_each_member_crouches_and_observes_its_primary_sector()
    {
        var sim = Prepared.Require();

        Assert.All(Members, id =>
        {
            var unit = sim.Unit(id);
            var primary = unit.RememberedPositions[PositionKind.Primary];
            Assert.True(unit.Position.Xy.DistanceTo(primary.Spot) <= AtSpotMeters, $"{id} at {unit.Position.Xy}, not in its primary spot {primary.Spot}");
            Assert.Equal(Posture.Crouching, unit.Posture);
            Assert.Equal(primary.Sector, Assert.Single(unit.ObservationSectors));
        });
    }

    // Criterion 4: the right exchange positions follow.

    [Fact]
    public void EX4_the_right_exchange_positions_follow_with_the_threat_turned_60_degrees_to_the_right()
    {
        var sim = Prepared.Require();

        var right = Assignments(sim, PositionKind.RightExchange).First();
        var back = Commands(sim, SpecDefence.ReturnToPositionsCommand).First();
        Assert.True(right.Time > back.Time, "the right exchange positions were assigned before the squad went back from the left ones");
        Assert.Equal(Centre, right.Centre);
        Assert.Equal(-SpecDefence.ExchangeTurnDegrees, SpecDefence.TurnDegrees(North, right.Threat.Centre), Tolerance);
        Assert.Equal(ThreatWidthDegrees, right.Threat.WidthDegrees);
    }

    [Fact]
    public void EX4_the_squad_remembers_primary_left_and_right_positions_in_that_order_and_goes_back_after_each_exchange()
    {
        var sim = Prepared.Require();

        Assert.Equal(
            [PositionKind.Primary, PositionKind.LeftExchange, PositionKind.RightExchange],
            sim.Events.OfType<SquadPositionsRemembered>().Select(e => e.Kind));
        var backs = Commands(sim, SpecDefence.ReturnToPositionsCommand);
        Assert.Equal(2, backs.Count);
        Assert.True(backs[1].Time >= Remembered(sim, PositionKind.RightExchange)!.Time, "the squad was sent back before it remembered the right exchange positions");
    }

    [Fact]
    public void EX4_every_member_remembers_its_primary_left_and_right_positions()
    {
        var sim = Prepared.Require();

        Assert.All(Members, id => Assert.Equal(
            [PositionKind.Primary, PositionKind.LeftExchange, PositionKind.RightExchange],
            sim.Unit(id).RememberedPositions.Keys.Order()));
    }

    // Criterion 5: a flank already held is skipped.

    [Fact]
    public void EX5_a_friendly_fighter_on_the_left_flank_skips_the_left_exchange_positions()
    {
        var sim = LeftFlankHeld.Require();

        var skipped = Assert.Single(sim.Events.OfType<SquadExchangeSkipped>());
        Assert.Equal(("rj", "r1", PositionKind.LeftExchange, "n1"), (skipped.AgentId, skipped.SquadId, skipped.Kind, skipped.HeldBy));
        Assert.Empty(Assignments(sim, PositionKind.LeftExchange));
        Assert.Null(Remembered(sim, PositionKind.LeftExchange));
    }

    [Fact]
    public void EX5_the_right_exchange_positions_still_follow()
    {
        var sim = LeftFlankHeld.Require();

        Assert.Equal(
            [PositionKind.Primary, PositionKind.RightExchange],
            sim.Events.OfType<SquadPositionsRemembered>().Select(e => e.Kind));
        Assert.Single(Commands(sim, SpecDefence.ReturnToPositionsCommand));
    }

    [Fact]
    public void EX5_a_friendly_fighter_behind_the_squad_holds_no_flank()
    {
        var sim = Ordered(more: s => s.WithFighter("n1", Centre + new Vec2(0, -140), Side.Blue, RulesOfEngagement.HoldFire))
            .RunUntil(s => Assignments(s, PositionKind.LeftExchange).Count > 0, Preparation, "the left exchange positions assigned");

        Assert.Empty(sim.Events.OfType<SquadExchangeSkipped>());
    }

    // Criterion 6: an enemy seen during the preparation stops it.

    /// <summary>
    /// Red lies prone 140 m north of the area's centre behind a 0.8 m mound that hides it prone but not standing. It stands
    /// up the moment the leader tells the squad to remember its primary positions, and the squad then sees it. Both sides
    /// hold fire, so no one shoots and no one goes into the contact drill.
    /// </summary>
    private static readonly SharedRun SeenDuringPreparation = SharedRun.Start("the leader tells the squad to remember", () =>
        {
            var sim = Ordered(
                ground: m => m.WithMound(fromX: 100, fromY: 282, toX: 225, toY: 284, height: 0.8),
                more: s => s.WithFighter("red", new Vec2(162, 290), Side.Red, RulesOfEngagement.HoldFire));
            sim.Order("red", new SetPosture(Posture.Prone));
            sim.RunUntil(s => Remembered(s, PositionKind.Primary) is not null, Preparation, "the leader tells the squad to remember");
            Assert.False(sim.Simulation.KnowsOf("rj", "red"), "the leader saw red before it stood up");
            return sim;
        })
        .Stage("the leader knows of red", sim =>
        {
            sim.Order("red", new SetPosture(Posture.Standing));
            sim.RunUntil(s => s.Simulation.KnowsOf("rj", "red"), TimeSpan.FromSeconds(30), "the leader knows of red");
        })
        .Stage("five minutes after the leader knows of red", sim => sim.RunFor(TimeSpan.FromMinutes(5)));

    [Fact]
    public void EX6_an_enemy_seen_during_the_preparation_stops_it()
    {
        var sim = SeenDuringPreparation.Require();

        Assert.DoesNotContain(sim.Events.OfType<SquadDefenceAssigned>(), e => e.Kind != PositionKind.Primary);
        Assert.Single(sim.Events.OfType<SquadPositionsRemembered>());
        Assert.Empty(Commands(sim, SpecDefence.ReturnToPositionsCommand));
    }

    [Fact]
    public void EX6_the_positions_remembered_before_the_enemy_was_seen_are_kept()
    {
        var sim = SeenDuringPreparation.Require();

        Assert.All(Members, id => Assert.True(sim.Unit(id).RememberedPositions.ContainsKey(PositionKind.Primary), $"{id} forgot its primary position"));
    }

    // Criterion 7: Stop ends the preparation, and the members forget their positions.

    /// <summary>What <see cref="Stopped"/> records: when <see cref="Stop"/> was given, and who still remembered anything one tick after it.</summary>
    private static readonly StopRecord AtStop = new();

    private sealed class StopRecord
    {
        public double StoppedAt { get; set; }

        public List<string> StillRemembering { get; set; } = [];
    }

    private const string OneTickAfterStop = "one tick after Stop";

    /// <summary>
    /// Stopped once every member remembers its primary position: who still remembered anything one tick after
    /// <see cref="Stop"/>, then the run two minutes on.
    /// </summary>
    private static readonly SharedRun Stopped = SharedRun.Start("every member remembers", () => Ordered().RunUntil(
            s => Members.All(id => s.Unit(id).RememberedPositions.ContainsKey(PositionKind.Primary)), Preparation, "every member remembers"))
        .Stage(OneTickAfterStop, sim =>
        {
            AtStop.StoppedAt = sim.TimeSeconds;
            sim.Order("rj", new Stop()).Step();
            AtStop.StillRemembering = Members.Where(id => sim.Unit(id).RememberedPositions.Count > 0).ToList();
        })
        .Stage("two minutes after Stop", sim => sim.RunFor(TimeSpan.FromMinutes(2)));

    [Fact]
    public void EX7_stop_ends_the_preparation_and_the_members_forget_their_positions()
    {
        Stopped.Require(OneTickAfterStop);
        Assert.Empty(AtStop.StillRemembering);
    }

    [Fact]
    public void EX7_after_stop_the_leader_starts_no_further_step()
    {
        var sim = Stopped.Require();
        var stoppedAt = AtStop.StoppedAt;

        Assert.DoesNotContain(sim.Events.OfType<SquadDefenceAssigned>(), e => e.Time > stoppedAt);
        Assert.DoesNotContain(sim.Events.OfType<CommandIssued>(), e => e.Time > stoppedAt &&
            e.Command is SpecDefence.RememberPositionsCommand or SpecDefence.ReturnToPositionsCommand);
    }

    // Criterion 8: determinism and the event log.

    [Fact]
    public void EX8_the_same_preparation_gives_byte_identical_logs_and_the_same_state_hash()
    {
        var first = Prepared.Require();
        var second = PrepareBothFlanks(); // a run of its own

        var text = EventLog.ToJsonLines(first.Events);
        Assert.Contains(nameof(SquadPositionsRemembered), text, StringComparison.Ordinal);
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes(text), System.Text.Encoding.UTF8.GetBytes(EventLog.ToJsonLines(second.Events)));
        Assert.Equal(first.Simulation.ComputeStateHash(), second.Simulation.ComputeStateHash());
    }

    [Fact]
    public void EX8_the_remembered_positions_and_the_kinds_survive_a_round_trip_through_the_log()
    {
        var events = Prepared.Require().Events;
        var text = EventLog.ToJsonLines(events);

        var read = EventLog.FromJsonLines(text);

        Assert.Equal(text, EventLog.ToJsonLines(read));
        var before = events.OfType<SquadPositionsRemembered>().ToList();
        var after = read.OfType<SquadPositionsRemembered>().ToList();
        Assert.Equal(before.Select(e => e.Kind), after.Select(e => e.Kind));
        Assert.All(before.Zip(after), pair => Assert.True(pair.First.Members.SequenceEqual(pair.Second.Members), "the remembered spots changed in the round trip"));
        Assert.Equal(events.OfType<SquadDefenceAssigned>().Select(e => e.Kind), read.OfType<SquadDefenceAssigned>().Select(e => e.Kind));
        Assert.Equal(events.OfType<SquadDefenceReady>().Select(e => e.Kind), read.OfType<SquadDefenceReady>().Select(e => e.Kind));
    }

    [Fact]
    public void EX8_a_skipped_flank_survives_a_round_trip_through_the_log()
    {
        var events = LeftFlankHeld.Require().Events;

        var read = EventLog.FromJsonLines(EventLog.ToJsonLines(events));

        Assert.Equal(Assert.Single(events.OfType<SquadExchangeSkipped>()), Assert.Single(read.OfType<SquadExchangeSkipped>()));
    }
}
