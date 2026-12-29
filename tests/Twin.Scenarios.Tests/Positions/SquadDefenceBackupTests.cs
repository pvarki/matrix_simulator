using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// A defending squad prepares its backup positions (backlog 0013, stage E2). After the exchange positions on both flanks
/// (stage E1) the leader places the squad 100 to 200 m behind its primary positions, facing the primary threat, in the
/// same steps as an exchange: when it is happy with them, the members remember them and the squad goes back to its
/// primary positions. Back there, the squad is ready to defend: the leader logs <see cref="SquadDefencePrepared"/>. The
/// order covers the forest edge for the backup positions (decided 2026-12-07): the members may leave the forest for them.
/// <para>
/// Two grounds, both with the threat to the north, 60° wide ("left" is west, as in <see cref="SpecDefence"/>):
/// <list type="bullet">
/// <item>The open field: flat and open, 400 by 500 m. The reference squad stands in a row along x from (150, 380), the
/// area is a 50 m circle around (162, 380), so the leader is in it, and the backup band lies on the field.</item>
/// <item>The forest: 400 by 600 m, forest north of y = 390 and open land south of it. The squad stands in a row from
/// (190, 440), and the area is a 40 m circle around (200, 440), wholly in the forest. The primary line lies at most 40 m
/// ahead of the area's centre, so the backup band reaches at most 380 m north: wholly in the open. Blue fighters 150 m
/// west and east of the area's centre hold both flanks.</item>
/// </list>
/// </para>
/// </summary>
public class SquadDefenceBackupTests
{
    private const double ThreatWidthDegrees = 60;
    private const double Tolerance = 0.01;

    /// <summary>A member this close to a remembered spot stands in it.</summary>
    private const double AtSpotMeters = 0.5;

    private static readonly Vec2 North = new(0, 1);
    private static readonly ObservationSector Threat = new(North, ThreatWidthDegrees);

    private static readonly Vec2 OpenSquadAt = new(150, 380);
    private static readonly Vec2 OpenCentre = new(162, 380);
    private const double OpenRadiusMeters = 50;

    private const double ForestEdgeY = 390;
    private static readonly Vec2 ForestSquadAt = new(190, 440);
    private static readonly Vec2 ForestCentre = new(200, 440);
    private const double ForestRadiusMeters = 40;

    private static readonly TimeSpan Preparation = TimeSpan.FromMinutes(30);
    private static readonly SquadSpec Reference = SpecSquad.Reference();
    private static readonly IReadOnlyList<string> Members = Reference.Members.Select(m => m.UnitId).ToList();

    private static readonly PositionKind[] AllKinds =
        [PositionKind.Primary, PositionKind.LeftExchange, PositionKind.RightExchange, PositionKind.Backup];

    /// <summary>The reference squad on <paramref name="map"/>, its leader ordered to defend <paramref name="area"/> against <see cref="Threat"/>.</summary>
    private static ScenarioRun Ordered(TestMap map, Vec2 squadAt, DefenceArea area, Func<Scenario, Scenario>? more = null)
    {
        var scenario = Scenario.ForSquad()
            .WithSquadDoctrine(SpecDefence.PreparingDoctrine)
            .WithTerrain(map.Build())
            .WithSquad(Reference, squadAt);
        return (more?.Invoke(scenario) ?? scenario).Build().Order("rj", new DefendArea(area, Threat));
    }

    /// <summary>
    /// The open field: the squad prepared on both flanks and behind, run on for two minutes after the leader logged that
    /// it is prepared. Shared by every fact that only reads it.
    /// </summary>
    private static readonly SharedRun OpenPrepared = SharedRun.Start("the squad prepared on the open field", () =>
        {
            var sim = Ordered(TestMap.Create(widthMeters: 400, heightMeters: 500), OpenSquadAt, DefenceArea.Circle(OpenCentre, OpenRadiusMeters));
            sim.RunUntilLogged<SquadDefencePrepared>(Preparation, "the squad prepared");
            return sim;
        })
        .Stage("two minutes after the squad prepared", sim => sim.RunFor(TimeSpan.FromMinutes(2)));

    /// <summary>The forest with both flanks held: the squad prepared, stopped on the tick the leader logged it. Shared.</summary>
    private static readonly SharedRun ForestPrepared = SharedRun.Start("the squad prepared in the forest", PrepareInTheForest);

    private static ScenarioRun PrepareInTheForest()
    {
        var map = TestMap.Create(widthMeters: 400, heightMeters: 600)
            .Fill(TerrainClass.Forest, fromX: 0, fromY: ForestEdgeY, toX: 400, toY: 600);
        var sim = Ordered(map, ForestSquadAt, DefenceArea.Circle(ForestCentre, ForestRadiusMeters), s => s
            .WithFighter("n1", ForestCentre + new Vec2(-150, 0), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("n2", ForestCentre + new Vec2(150, 0), Side.Blue, RulesOfEngagement.HoldFire));
        sim.RunUntilLogged<SquadDefencePrepared>(Preparation, "the squad prepared");
        return sim;
    }

    private static List<CommandIssued> Commands(ScenarioRun sim, string command) =>
        [.. sim.Events.OfType<CommandIssued>().Where(e => e.Command == command)];

    private static List<SquadDefenceAssigned> Assignments(ScenarioRun sim, PositionKind kind) =>
        [.. sim.Events.OfType<SquadDefenceAssigned>().Where(e => e.Kind == kind)];

    private static SquadPositionsRemembered Remembered(ScenarioRun sim, PositionKind kind) =>
        Assert.Single(sim.Events.OfType<SquadPositionsRemembered>(), e => e.Kind == kind);

    private static string TeamOf(string unitId) => Reference.Members.Single(m => m.UnitId == unitId).Team;

    /// <summary>When <paramref name="unitId"/> acted on <paramref name="command"/>: at once for the leader who gave it.</summary>
    private static double? ActedAt(ScenarioRun sim, string unitId, CommandIssued command) =>
        unitId == command.AgentId ? command.Time : sim.ReceivedBy(unitId, command)?.Time;

    /// <summary>The primary line, measured from <paramref name="centre"/>: from the spots the leader listed for the primary positions.</summary>
    private static double PrimaryLine(ScenarioRun sim, Vec2 centre) =>
        SpecDefence.PrimaryLine(Remembered(sim, PositionKind.Primary).Members.Select(m => m.Spot), centre, North);

    private static IWorldQuery World(ScenarioRun sim) => Assert.IsAssignableFrom<IWorldQuery>(sim.Terrain);

    private static bool InTheForest(IWorldQuery world, Vec2 point) => world.ClassAt(point.X, point.Y) == TerrainClass.Forest;

    // Criterion 9: after the right exchange positions, the backup place 100 to 200 m behind the primary line.

    [Fact]
    public void BU1_after_the_right_exchange_positions_the_leader_places_the_squad_for_its_backup_positions_against_the_primary_threat()
    {
        var sim = OpenPrepared.Require();

        var backup = Assignments(sim, PositionKind.Backup).First();
        var backs = Commands(sim, SpecDefence.ReturnToPositionsCommand);
        Assert.Equal("rj", backup.AgentId);
        Assert.True(backs.Count >= 2 && backup.Time > backs[1].Time,
            $"the backup positions were assigned at t={backup.Time:0.#} s, before the squad was sent back from the right exchange positions");
        Assert.True(backup.Time > Remembered(sim, PositionKind.RightExchange).Time, "the backup positions were assigned before the right exchange positions were remembered");
        Assert.Equal(0, SpecDefence.TurnDegrees(North, backup.Threat.Centre), Tolerance);
        Assert.Equal(ThreatWidthDegrees, backup.Threat.WidthDegrees);
    }

    [Fact]
    public void BU1_the_leader_places_the_squad_for_its_backup_positions_only_once_it_is_back_in_its_primary_positions()
    {
        var sim = OpenPrepared.Require();

        var backup = Assignments(sim, PositionKind.Backup).First();
        var before = backup.Time - sim.Simulation.Config.TickSeconds;
        Assert.All(Members, id =>
        {
            var primary = sim.Unit(id).RememberedPositions[PositionKind.Primary].Spot;
            var stood = sim.PositionAt(id, before);
            Assert.True(stood.DistanceTo(primary) <= 1, $"{id} stood at {stood}, {stood.DistanceTo(primary):0.#} m from its primary spot {primary}");
        });
    }

    [Fact]
    public void BU1_the_backup_place_lies_100_to_200_m_behind_the_primary_line()
    {
        var sim = OpenPrepared.Require();

        var backup = Assignments(sim, PositionKind.Backup).First();
        var place = Assert.IsType<DefencePlace>(backup.Place);
        var line = PrimaryLine(sim, OpenCentre);
        var offset = SpecDefence.Along(backup.Centre, OpenCentre, North);
        var (back, front) = (offset + place.BackMeters, offset + place.FrontMeters);
        Assert.True(back >= line - SpecDefence.BackupFarMeters - Tolerance,
            $"the backup place reaches back to {line - back:0.#} m behind the primary line, more than {SpecDefence.BackupFarMeters} m");
        Assert.True(front <= line - SpecDefence.BackupNearMeters + Tolerance,
            $"the backup place reaches forward to {line - front:0.#} m behind the primary line, less than {SpecDefence.BackupNearMeters} m");
    }

    [Fact]
    public void BU1_across_the_threat_the_backup_place_lies_straight_behind_the_area_and_within_its_width()
    {
        var sim = OpenPrepared.Require();

        var backup = Assignments(sim, PositionKind.Backup).First();
        var place = Assert.IsType<DefencePlace>(backup.Place);
        var offset = SpecDefence.Across(backup.Centre, OpenCentre, North);
        Assert.Equal(0, offset, Tolerance);
        Assert.True(offset + place.FromMeters >= -OpenRadiusMeters - Tolerance && offset + place.ToMeters <= OpenRadiusMeters + Tolerance,
            $"the backup place runs from {offset + place.FromMeters:0.#} to {offset + place.ToMeters:0.#} m across the threat, wider than the area (±{OpenRadiusMeters} m)");
    }

    [Fact]
    public void BU1_every_member_first_chooses_a_position_in_its_slice_of_the_backup_band()
    {
        var sim = OpenPrepared.Require();

        var backup = Assignments(sim, PositionKind.Backup).First();
        var line = PrimaryLine(sim, OpenCentre);
        Assert.All(Members, id =>
        {
            var chosen = sim.Events.OfType<PositionChosen>().First(e => e.AgentId == id && e.Time >= backup.Time).Position;
            var behind = line - SpecDefence.Along(chosen, OpenCentre, North);
            var across = SpecDefence.Across(chosen, backup.Centre, North);
            var slice = backup.Slices.Single(s => s.Team == TeamOf(id));
            Assert.True(behind >= SpecDefence.BackupNearMeters - Tolerance && behind <= SpecDefence.BackupFarMeters + Tolerance,
                $"{id} chose {chosen}, {behind:0.#} m behind the primary line");
            Assert.True(across >= slice.FromMeters - Tolerance && across <= slice.ToMeters + Tolerance,
                $"{id} ({slice.Team}) chose {chosen}, {across:0.#} m left of the backup place's centre: outside its slice {slice.FromMeters:0.#} to {slice.ToMeters:0.#} m");
        });
    }

    // Criterion 10: the backup positions remembered, back to the primary positions, and the squad prepared.

    [Fact]
    public void BU2_once_settled_the_members_remember_the_backup_positions()
    {
        var sim = OpenPrepared.Require();

        var remembered = Remembered(sim, PositionKind.Backup);
        var ready = sim.Events.OfType<SquadDefenceReady>().Last(e => e.Kind == PositionKind.Backup);
        Assert.True(remembered.Time >= ready.Time, "the squad was told to remember before the leader's last report on the backup positions");
        Assert.True(remembered.Time <= ready.Time + SpecDefence.SettleWaitSeconds + sim.Simulation.Config.TickSeconds,
            $"the squad was told to remember {remembered.Time - ready.Time:0.#} s after the leader's last report, more than {SpecDefence.SettleWaitSeconds} s");
        Assert.Equal(Members, remembered.Members.Select(m => m.AgentId));
        Assert.All(remembered.Members, m =>
        {
            var stored = sim.Unit(m.AgentId).RememberedPositions[PositionKind.Backup];
            Assert.True(stored.Spot.DistanceTo(m.Spot) <= Tolerance, $"{m.AgentId} remembers {stored.Spot}, the leader listed {m.Spot}");
            Assert.Equal(m.Sector, stored.Sector);
        });
    }

    [Fact]
    public void BU2_then_the_squad_goes_back_to_its_primary_positions()
    {
        var sim = OpenPrepared.Require();

        var remembered = Remembered(sim, PositionKind.Backup);
        var backs = Commands(sim, SpecDefence.ReturnToPositionsCommand);
        var prepared = Assert.Single(sim.Events.OfType<SquadDefencePrepared>());
        Assert.Equal(3, backs.Count);
        Assert.True(backs[2].Time >= remembered.Time, "the squad was sent back before it remembered the backup positions");
        Assert.All(Members, id =>
        {
            var primary = sim.Unit(id).RememberedPositions[PositionKind.Primary].Spot;
            var stood = sim.PositionAt(id, prepared.Time);
            Assert.True(stood.DistanceTo(primary) <= AtSpotMeters,
                $"{id} stood at {stood}, {stood.DistanceTo(primary):0.#} m from its primary spot {primary}, when the squad was prepared");
        });
    }

    [Fact]
    public void BU2_back_in_its_primary_positions_the_leader_logs_once_that_the_squad_is_prepared()
    {
        var sim = OpenPrepared.Require();

        var prepared = Assert.Single(sim.Events.OfType<SquadDefencePrepared>());
        var back = Commands(sim, SpecDefence.ReturnToPositionsCommand)[^1];
        Assert.Equal(("rj", "r1"), (prepared.AgentId, prepared.SquadId));
        Assert.All(Members, id =>
        {
            var acted = ActedAt(sim, id, back);
            Assert.True(acted is { } at && at <= prepared.Time,
                $"{id} acted on the last command to go back at t={acted:0.#} s; the squad was prepared at t={prepared.Time:0.#} s");
        });
    }

    [Fact]
    public void BU2_the_squad_is_prepared_with_its_primary_left_right_and_backup_positions_in_that_order()
    {
        var sim = OpenPrepared.Require();

        var prepared = Assert.Single(sim.Events.OfType<SquadDefencePrepared>());
        Assert.Equal(AllKinds, prepared.Kinds);
        Assert.Equal(AllKinds, sim.Events.OfType<SquadPositionsRemembered>().Select(e => e.Kind));
        Assert.All(Members, id => Assert.Equal(AllKinds, sim.Unit(id).RememberedPositions.Keys.Order()));
    }

    [Fact]
    public void BU2_once_prepared_the_squad_holds_its_primary_positions_and_nothing_further_follows()
    {
        var sim = OpenPrepared.Require();

        var prepared = Assert.Single(sim.Events.OfType<SquadDefencePrepared>());
        Assert.True(sim.TimeSeconds >= prepared.Time + 119, $"the run ended {sim.TimeSeconds - prepared.Time:0.#} s after the squad was prepared");
        Assert.DoesNotContain(sim.Events.OfType<SquadDefenceAssigned>(), e => e.Time > prepared.Time);
        Assert.DoesNotContain(sim.Events.OfType<CommandIssued>(), e => e.Time > prepared.Time &&
            e.Command is SpecDefence.RememberPositionsCommand or SpecDefence.ReturnToPositionsCommand);
        Assert.All(Members, id =>
        {
            var unit = sim.Unit(id);
            var primary = unit.RememberedPositions[PositionKind.Primary];
            Assert.True(unit.Position.Xy.DistanceTo(primary.Spot) <= AtSpotMeters, $"{id} at {unit.Position.Xy}, not in its primary spot {primary.Spot}");
            Assert.Equal(Posture.Crouching, unit.Posture);
            Assert.Equal(primary.Sector, Assert.Single(unit.ObservationSectors));
        });
    }

    // Criterion 11: with both flanks held, only the backup step follows the primary positions.

    [Fact]
    public void BU3_with_both_flanks_held_the_leader_skips_both_exchange_positions()
    {
        var sim = ForestPrepared.Require();

        Assert.Equal(
            [(PositionKind.LeftExchange, "n1"), (PositionKind.RightExchange, "n2")],
            sim.Events.OfType<SquadExchangeSkipped>().Select(e => (e.Kind, e.HeldBy)));
        Assert.DoesNotContain(sim.Events.OfType<SquadDefenceAssigned>(), e => e.Kind is PositionKind.LeftExchange or PositionKind.RightExchange);
    }

    [Fact]
    public void BU3_only_the_backup_positions_follow_the_primary_ones()
    {
        var sim = ForestPrepared.Require();

        PositionKind[] kinds = [PositionKind.Primary, PositionKind.Backup];
        Assert.Equal(kinds, sim.Events.OfType<SquadPositionsRemembered>().Select(e => e.Kind));
        Assert.Single(Commands(sim, SpecDefence.ReturnToPositionsCommand));
        Assert.Equal(kinds, Assert.Single(sim.Events.OfType<SquadDefencePrepared>()).Kinds);
    }

    // Criterion 12: backup positions in the open behind a forest.

    [Fact]
    public void BU4_behind_a_forest_every_member_remembers_a_backup_spot_in_the_open()
    {
        var sim = ForestPrepared.Require();
        var world = World(sim);

        var line = PrimaryLine(sim, ForestCentre);
        Assert.True(ForestCentre.Y + line - SpecDefence.BackupNearMeters < ForestEdgeY,
            $"the ground: the backup band reaches {ForestCentre.Y + line - SpecDefence.BackupNearMeters:0.#} m north, into the forest");
        var remembered = Remembered(sim, PositionKind.Backup);
        Assert.Equal(Members, remembered.Members.Select(m => m.AgentId));
        // A member's first choice lies in the band (BU1). Its calm improvement (backlog 0008) may then take it up to the free
        // margin outside the band in the open, as outside any area it holds, so the spot it remembers may lie that far out.
        Assert.All(remembered.Members, m =>
        {
            var behind = line - SpecDefence.Along(m.Spot, ForestCentre, North);
            Assert.False(InTheForest(world, m.Spot), $"{m.AgentId} remembers {m.Spot}, in the forest");
            Assert.True(
                behind >= SpecDefence.BackupNearMeters - SpecDefence.FreeMarginMeters - Tolerance &&
                behind <= SpecDefence.BackupFarMeters + SpecDefence.FreeMarginMeters + Tolerance,
                $"{m.AgentId} remembers {m.Spot}, {behind:0.#} m behind the primary line: farther outside the backup band than the free margin");
        });
    }

    [Fact]
    public void BU4_no_member_finds_the_backup_band_out_of_reach()
    {
        var sim = ForestPrepared.Require();

        var backup = Assignments(sim, PositionKind.Backup).First();
        Assert.DoesNotContain(sim.Events.OfType<PositionNotFound>(),
            e => e.Time >= backup.Time && e.Reason == PositionNotFoundReason.NoReachablePoint);
    }

    [Fact]
    public void BU4_every_member_has_walked_out_of_the_forest_when_the_command_to_go_back_reaches_it()
    {
        var sim = ForestPrepared.Require();
        var world = World(sim);

        var back = Assert.Single(Commands(sim, SpecDefence.ReturnToPositionsCommand));
        Assert.All(Members, id =>
        {
            var acted = ActedAt(sim, id, back);
            Assert.True(acted is not null, $"{id} never acted on the command to go back");
            var stood = sim.PositionAt(id, acted ?? double.NaN);
            Assert.False(InTheForest(world, stood), $"{id} stood at {stood}, in the forest, when it acted on the command to go back");
        });
    }

    [Fact]
    public void BU4_then_every_member_walks_back_into_the_forest_to_its_primary_spot()
    {
        var sim = ForestPrepared.Require();
        var world = World(sim);

        var prepared = Assert.Single(sim.Events.OfType<SquadDefencePrepared>());
        Assert.All(Members, id =>
        {
            var primary = sim.Unit(id).RememberedPositions[PositionKind.Primary].Spot;
            var stood = sim.PositionAt(id, prepared.Time);
            Assert.True(InTheForest(world, primary), $"the ground: {id}'s primary spot {primary} is not in the forest");
            Assert.True(stood.DistanceTo(primary) <= AtSpotMeters,
                $"{id} stood at {stood}, {stood.DistanceTo(primary):0.#} m from its primary spot {primary}, when the squad was prepared");
        });
    }

    // Criterion 13: determinism and the event log.

    [Fact]
    public void BU5_the_same_preparation_gives_byte_identical_logs_and_the_same_state_hash()
    {
        var first = ForestPrepared.Require();
        var second = PrepareInTheForest(); // a run of its own

        var text = EventLog.ToJsonLines(first.Events);
        Assert.Contains(nameof(SquadDefencePrepared), text, StringComparison.Ordinal);
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes(text), System.Text.Encoding.UTF8.GetBytes(EventLog.ToJsonLines(second.Events)));
        Assert.Equal(first.Simulation.ComputeStateHash(), second.Simulation.ComputeStateHash());
    }

    [Fact]
    public void BU5_the_prepared_squad_and_its_backup_placement_survive_a_round_trip_through_the_log()
    {
        var events = OpenPrepared.Require().Events;
        var text = EventLog.ToJsonLines(events);

        var read = EventLog.FromJsonLines(text);

        Assert.Equal(text, EventLog.ToJsonLines(read));
        var before = Assert.Single(events.OfType<SquadDefencePrepared>());
        var after = Assert.Single(read.OfType<SquadDefencePrepared>());
        Assert.Equal((before.Time, before.AgentId, before.SquadId), (after.Time, after.AgentId, after.SquadId));
        Assert.Equal(before.Kinds, after.Kinds);
        Assert.Equal(
            events.OfType<SquadDefenceAssigned>().Select(e => (e.Kind, e.Centre)),
            read.OfType<SquadDefenceAssigned>().Select(e => (e.Kind, e.Centre)));
    }
}
