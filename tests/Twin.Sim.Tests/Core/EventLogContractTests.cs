using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The v1 event log format, pinned by a committed golden log (<c>Data/event-log-v1.jsonl</c>, ADR 0014).
/// <para>
/// The golden log is append-only: its existing lines are never changed or removed; a change that needs that is a
/// format change and a new schema version. An additive change within v1, such as a new event type, appends lines with
/// a time after 100 s, so the round trip and the snapshot at t = 100 still pass unchanged.
/// </para>
/// <para>
/// The story in the golden log, by line (all ids invented): blue1 (Blue, line 1), blue2 (no side, line 2) and red1
/// (Red, line 3) are placed; blue1 forms squad s1 with teams a and b led by blue1 and blue2, in file (4), and watches
/// north with sectors north 90° and east 45° and the air (5). blue1 commands the squad (6), blue2 receives it (7);
/// at t = 0.15000000000000002 blue1 plans a path costing 25.5 s and starts moving (8, 9), moves (10), asks to cross
/// line1 (11) and is granted (12). blue2 times out at line2 (13) and is blocked (14, 15). blue1 reaches (30, 40, 1.25)
/// and goes idle (16 to 18), spots red1 at (60, 80) and reports it by voice (19, 20); blue2 hears of it at (61, 79)
/// (21). The squad halts (22), resumes (23), changes to wedge (24) and halts again (25). red1 fires an aimed miss at
/// blue1 (26), heard by blue1 as a rifle (27) and blue2 as a machine gun (28), then three snap rounds that hit (29).
/// blue2 reports contact (30), starts snap shots (31), is suppressed (32) and goes prone (33). blue1 estimates two
/// fighters and a heavy machine gun (34); blue2 asks for orders (35), blue1 repeats them (36), blue2 deploys to the
/// edge (37). blue1 is out of action (38, 39); blue2 takes the squad and team a (40, 41). blue2's suppression ends
/// (42) and heavy suppression starts (43); blue2 is wounded (44) and watches east with one 120° sector (45). red1
/// crouches at exactly t = 100 (46) and moves at t = 100.5 (47), after the snapshot time. Backlog 0005 appends: blue2
/// tells blue1 it cannot fire (48), asks to move team b to a firing position (49) and is granted (50). Backlog 0007
/// appends: blue2 chooses a defensive position (51); chooses another with no cover anywhere, after looking at 40 spots
/// with 1180 sight lines (52, the effort fields are optional: line 51 has none); and finds no position with a field of
/// fire in a third area (53). Backlog 0006 appends: blue2's squad holds its objective and its advance ends (54), and
/// blue1 follows red1 to (62, 80) (55). Backlog 0008 appends: blue2
/// improves its position into a forest edge 25 m outside its area, at the threshold 0.75 (56).
/// Backlog 0009 appends: blue2 divides a defence area around (10, 20) between its squad's two teams, team a on the left,
/// against a threat to the east (57).
/// Stage D3 of 0009 appends: blue2 finds the place its squad stands in not good enough, the machine gunner counting
/// three times (58), and places the squad again in the place in front of it, naming its estimate and the other place's
/// (59; the place, the estimate and the alternatives are optional: line 57 has none).
/// Backlog 0013 appends: blue2 tells its squad to remember its primary positions, blue2 in (12, 20) observing east (60);
/// places the squad for its left exchange positions against a threat to the north (61) and finds them good enough (62;
/// the kind is optional and not written for primary positions: lines 57 to 59 have none); and skips the right exchange
/// positions, the flank held by blue1 (63). Its stage E2 appends: blue2 logs that its squad is prepared, having remembered
/// its primary, left exchange and backup positions, in that order (64).
/// Backlog 0022 appends the run's metadata, RunStarted (65). Backlog 0015 B2 appends: blue1 loses sight of red1 (66), so
/// its contact is last seen from then on. Backlog 0011 O1 appends: blue2 changes squad s1 to the open line (67).
/// Backlog 0015 B3 appends: blue2 is fired upon by red1 and believes it at (58, 83), 12 m uncertain (68); blue2 reports
/// contact with red1, which is at (60, 80) and which it believes at (58, 83) (69; `believed` is optional: line 30 has
/// none); blue1 forgets red1 (70).
/// Backlog 0014 appends: blue2's pit pit-1 at (12, 20) reaches half protection, the replay's marker (71). Its stage P2
/// appends: blue2 chooses a defensive position in a pit dug for an hour, its score's pit term 0.75 (72; the term is
/// optional and written only when not 0: lines 51 to 56 have none).
/// Backlog 0006's part A2g appends: blue2 asks its platoon leader for leave to bound into the enemy's sight (73) and is
/// denied (74). Its part A4 appends: blue2 reports that team a cannot bound (75), and reports to its platoon leader that
/// the squad cannot move (76).
/// Backlog 0016 appends: blue2 fires a direction burst of five rounds at red1's known position, (60, 80) (77).
/// ADR 0020 step 1 appends: an order to move red1 off the map, to (5000, 80), is rejected (78).
<<<<<<< 4eb5e636aced1a0cc0c99278106282b7baa71783
/// Backlog 0027 appends the platoon radio net: blue2 queues advance report 1 on net p1 (79), it goes on the air (80),
/// ends (81) and reaches the platoon leader pl1 (82; pl1 is not placed: radio events change no agent's replayed
/// state); blue2's message 2 is cut short (83); red1, who carries no radio, is refused an order message (84).
/// Its task 2 appends: pl1 misses blue2's message 3, jammed (85), and blue3 relays it as message 4 (86).
=======
/// Backlog 0015 B4 appends: blue1 hears blue2 report red1 where blue2 believes it, (58, 83), 18 m uncertain, while red1
/// is at (60, 80) (79; `radius` and `actual` are optional: line 21 has neither).
/// Backlog 0027 appends the platoon radio net: blue2 queues advance report 1 on net p1 (80), it goes on the air (81),
/// ends (82) and reaches the platoon leader pl1 (83; pl1 is not placed: radio events change no agent's replayed
/// state); blue2's message 2 is cut short (84); red1, who carries no radio, is refused an order message (85).
>>>>>>> f10740a113ff2c096c3abc02796c59383c2ab35e
/// </para>
/// </summary>
public class EventLogContractTests
{
    private static string GoldenV1 => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Core", "Data", "event-log-v1.jsonl"));

    [Fact]
    public void The_golden_v1_log_reads_and_writes_back_byte_identically()
    {
        var text = GoldenV1;

        Assert.Equal(text, EventLog.ToJsonLines(EventLog.FromJsonLines(text)));
    }

    [Fact]
    public void The_golden_v1_log_replays_to_the_known_snapshot()
    {
        var snapshot = EventReplay.SnapshotAt(EventLog.FromJsonLines(GoldenV1), 100);

        Assert.Equal(
            [
                new AgentSnapshot(
                    "blue1",
                    new Vec3(30, 40, 1.25),         // line 16
                    UnitActivity.Idle,              // line 18
                    Health.OutOfAction,             // line 38
                    Posture.Standing,               // never changed
                    Suppressed: false,
                    HeavilySuppressed: false,
                    DrillStage: ContactDrillStage.None,
                    AwaitingOrders: false,
                    Side: Side.Blue),               // line 1
                new AgentSnapshot(
                    "blue2",
                    new Vec3(12, 20, 1.5),          // line 2
                    UnitActivity.Blocked,           // line 14
                    Health.Wounded,                 // line 44
                    Posture.Prone,                  // line 33
                    Suppressed: true,               // line 43
                    HeavilySuppressed: true,        // line 43
                    DrillStage: ContactDrillStage.SnapShots, // line 31
                    AwaitingOrders: true,           // line 30, kept by line 31
                    Side: null),                    // line 2
                new AgentSnapshot(
                    "red1",
                    new Vec3(60, 80, 2),            // line 3; line 47 is after t = 100
                    UnitActivity.Idle,              // line 3
                    Health.Unhurt,
                    Posture.Crouching,              // line 46, exactly at t = 100
                    Side: Side.Red),                // line 3
            ],
            snapshot.Agents);

        var squad = Assert.Single(snapshot.Squads);
        Assert.Equal("s1", squad.Id);                              // line 4
        Assert.Equal("blue2", squad.LeaderId);                     // line 40, after line 38 emptied it
        Assert.Equal(["blue2", "blue2"], squad.TeamLeaderIds);     // line 4 (team b), line 41 (team a)
        Assert.Equal(SquadFormation.Wedge, squad.Formation);       // line 24
        Assert.True(squad.Halted);                                 // line 25, after line 23

        Assert.Equal(
            [
                // line 19; an observed contact is refreshed every tick, so its time is the snapshot's (backlog 0015 B2), and its
                // posture is the one blue1 sees: line 46 (B3)
                new KnownEnemySnapshot("blue1", "red1", new Vec2(60, 80))
                {
                    Source = ContactSource.Observed, TimeSeconds = 100, Radius = 0, Posture = Posture.Crouching,
                },
                new KnownEnemySnapshot("blue2", "red1", new Vec2(61, 79)) { Source = ContactSource.Reported, TimeSeconds = 11, Radius = 0 }, // line 21
            ],
            snapshot.KnownEnemies);

        Assert.Equal(["blue1", "blue2", "red1"], snapshot.Watches.Select(w => w.AgentId));
        var blue1 = snapshot.Watches[0];
        Assert.Equal(new Vec2(0, 1), blue1.Direction);                                       // line 5
        Assert.True(blue1.Sectors.SequenceEqual(
            [new ObservationSector(new Vec2(0, 1), 90), new ObservationSector(new Vec2(1, 0), 45)])); // line 5
        Assert.True(blue1.WatchesAir);                                                       // line 5
        var blue2 = snapshot.Watches[1];
        Assert.Equal(new Vec2(1, 0), blue2.Direction);                                       // line 45
        Assert.True(blue2.Sectors.SequenceEqual([new ObservationSector(new Vec2(1, 0), 120)])); // line 45
        Assert.False(blue2.WatchesAir);                                                      // line 45
        var red1 = snapshot.Watches[2];
        Assert.Equal(Unit.InitialWatchDirection, red1.Direction);                            // line 3, never changed
        Assert.Empty(red1.Sectors);
        Assert.False(red1.WatchesAir);
    }

    [Fact]
    public void The_golden_v1_log_replays_contact_sources_and_times()
    {
        // Backlog 0015 B2.6: after line 66 blue1's contact of red1 is last seen where line 55 tracked it, from the time it
        // lost sight; blue2's stays the report of line 21. (Changed with B3: at 118.5, before line 68.)
        var snapshot = EventReplay.SnapshotAt(EventLog.FromJsonLines(GoldenV1), 118.5);

        Assert.Equal(
            [
                new KnownEnemySnapshot("blue1", "red1", new Vec2(62, 80)) { Source = ContactSource.LastSeen, TimeSeconds = 118, Radius = 0 },
                new KnownEnemySnapshot("blue2", "red1", new Vec2(61, 79)) { Source = ContactSource.Reported, TimeSeconds = 11, Radius = 0 },
            ],
            snapshot.KnownEnemies);
    }

    [Fact]
    public void The_golden_v1_log_replays_fired_upon_and_forgotten_contacts()
    {
        // Backlog 0015 B3.6: line 68 sets blue2's contact of red1 where blue2 believes it, with its radius, from its time;
        // line 70 forgets blue1's. The contact report of line 69 carries the believed position but sets no contact.
        var log = EventLog.FromJsonLines(GoldenV1);

        Assert.Equal(
            [new KnownEnemySnapshot("blue2", "red1", new Vec2(58, 83)) { Source = ContactSource.FiredUpon, TimeSeconds = 119, Radius = 12 }],
            EventReplay.SnapshotAt(log, 122).KnownEnemies);
        var report = Assert.IsType<ContactReported>(log.Single(e => e is ContactReported { Time: 120 }));
        Assert.Equal(new Vec2(60, 80), report.AttackerPosition);
        Assert.Equal(new Vec2(58, 83), report.Believed);
        Assert.Null(Assert.IsType<ContactReported>(log.First(e => e is ContactReported)).Believed); // line 30
    }

    [Fact]
    public void The_golden_v1_log_replays_a_report_with_its_radius_and_keeps_the_truth_beside_it()
    {
        // Backlog 0015 B4.9: line 79 sets blue1's contact of red1 where blue2 reported it, with the report's radius, from
        // its time; `actual` is where red1 truly was. Line 21, written before B4, has no radius (0) and no actual.
        var log = EventLog.FromJsonLines(GoldenV1);

        Assert.Equal(
            [
                new KnownEnemySnapshot("blue1", "red1", new Vec2(58, 83)) { Source = ContactSource.Reported, TimeSeconds = 130, Radius = 18 },
                new KnownEnemySnapshot("blue2", "red1", new Vec2(58, 83)) { Source = ContactSource.FiredUpon, TimeSeconds = 119, Radius = 12 },
            ],
            EventReplay.SnapshotAt(log, 130).KnownEnemies);
        var report = Assert.IsType<SpotReceived>(log.Single(e => e is SpotReceived { Time: 130 }));
        Assert.Equal(18, report.Radius);
        Assert.Equal(new Vec2(60, 80), report.Actual);
        var older = Assert.IsType<SpotReceived>(log.First(e => e is SpotReceived)); // line 21
        Assert.Null(older.Radius);
        Assert.Null(older.Actual);
    }

    [Fact]
    public void Every_event_type_appears_in_the_golden_v1_log()
    {
        var all = typeof(SimEvent).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(SimEvent)) && !t.IsAbstract)
            .Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        var logged = EventLog.FromJsonLines(GoldenV1).Select(e => e.GetType().Name).ToHashSet(StringComparer.Ordinal);

        var missing = all.Except(logged).Order(StringComparer.Ordinal).ToList();
        var unexpected = logged.Except(all).Order(StringComparer.Ordinal).ToList();

        Assert.True(missing.Count == 0 && unexpected.Count == 0,
            $"Missing from the golden log: [{string.Join(", ", missing)}]; unexpected: [{string.Join(", ", unexpected)}]. " +
            "Append a line for each new type after t = 100 (ADR 0014).");
    }

    [Fact]
    public void A_line_of_another_schema_version_is_rejected()
    {
        var line = "{\"v\":2,\"type\":\"SuppressionEnded\",\"time\":1,\"agent\":\"blue1\"}\n";

        var error = Assert.Throws<InvalidDataException>(() => EventLog.FromJsonLines(line));

        Assert.Contains("version", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Older_v1_lines_without_optional_fields_read_as_defaults()
    {
        var text =
            "{\"v\":1,\"type\":\"ShotFired\",\"time\":1,\"agent\":\"red1\",\"target\":\"blue1\",\"hit\":true}\n" +
            "{\"v\":1,\"type\":\"SuppressionStarted\",\"time\":1,\"agent\":\"blue1\"}\n" +
            "{\"v\":1,\"type\":\"SquadFormed\",\"time\":0,\"agent\":\"blue1\",\"squad\":\"s1\",\"teams\":[\"a\"],\"teamLeaders\":[\"blue1\"]}\n";

        var events = EventLog.FromJsonLines(text);

        var shot = Assert.IsType<ShotFired>(events[0]);
        Assert.Equal(FireMode.Aimed, shot.Mode);
        Assert.Equal(1, shot.Rounds);
        Assert.False(Assert.IsType<SuppressionStarted>(events[1]).Heavy);
        Assert.Equal(SquadFormation.File, Assert.IsType<SquadFormed>(events[2]).Formation);
    }

    [Fact]
    public void A_point_with_too_few_coordinates_is_reported_as_invalid_data()
    {
        var line = "{\"v\":1,\"type\":\"AgentMoved\",\"time\":1,\"agent\":\"blue1\",\"position\":[1,2]}\n";

        Assert.Throws<InvalidDataException>(() => EventLog.FromJsonLines(line));
    }

    [Fact]
    public void A_sector_with_too_few_numbers_is_reported_as_invalid_data()
    {
        var line = "{\"v\":1,\"type\":\"WatchChanged\",\"time\":1,\"agent\":\"blue1\",\"direction\":[0,1],\"sectors\":[[1,2]],\"air\":false}\n";

        Assert.Throws<InvalidDataException>(() => EventLog.FromJsonLines(line));
    }

    [Fact]
    public void Writing_a_non_finite_number_names_the_event_and_the_field()
    {
        SimEvent[] moved = [new AgentPlaced(0, "blue1", new Vec3(0, 0, 0)), new AgentMoved(1, "blue1", new Vec3(double.NaN, 0, 0))];
        SimEvent[] planned = [new PathPlanned(1, "blue1", [new Vec2(0, 0)], double.PositiveInfinity)];

        var movedError = Assert.Throws<ArgumentException>(() => EventLog.ToJsonLines(moved));
        var plannedError = Assert.Throws<ArgumentException>(() => EventLog.ToJsonLines(planned));

        foreach (var expected in new[] { "AgentMoved", "position", "event 1", "finite" })
        {
            Assert.Contains(expected, movedError.Message, StringComparison.Ordinal);
        }

        foreach (var expected in new[] { "PathPlanned", "cost", "event 0", "finite" })
        {
            Assert.Contains(expected, plannedError.Message, StringComparison.Ordinal);
        }
    }
}
