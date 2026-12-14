using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Report error (backlog 0015 B4, ADR 0019; Hugo, 2026-12-14). An error is drawn only where something seen is put into
/// words for the first time: a member that observes an enemy and reports it draws the report error once from its
/// <c>ReportError</c> stream, around where it believes the enemy. Everything else is passed on word for word: relays,
/// repeats and the drill's contact report add no error. A report is never more precise than the speaker's own belief:
/// the hearers get the report error size, or the speaker's own radius for a report it did not see itself. Values:
/// <see cref="SpecBelief"/>. Layouts: <see cref="SpottingLayouts"/>, observation on.
/// </summary>
public class ReportErrorTests
{
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);

    /// <summary>The seeds of <see cref="SpecBelief.Seeds"/>, for the theories.</summary>
    public static TheoryData<ulong> Seeds => [.. SpecBelief.Seeds];

    /// <summary>The first report of red, and where its speaker believed red when it spoke (red stands still).</summary>
    private static (SpotReported Report, Vec2 Speaker, Vec2 Believed) FirstReport(ScenarioRun sim)
    {
        sim.RunUntil(s => s.ReportsOf("red").Count > 0, OneMinute, "a report of red");
        var report = sim.ReportsOf("red")[0];
        var believed = SpecTracking.Contact(sim, report.AgentId, "red");
        Assert.True(believed is { Source: ContactSource.Observed }, $"the layout: {report.AgentId} observes red when it reports it");
        return (report, sim.Unit(report.AgentId).Position.Xy, believed.Position);
    }

    /// <summary>The <see cref="SpotReceived"/> of <paramref name="report"/>: every squad mate who heard it.</summary>
    private static List<SpotReceived> Heard(ScenarioRun sim, SpotReported report) =>
        [.. sim.Events.OfType<SpotReceived>().Where(e => e.ReporterId == report.AgentId && e.EnemyId == report.EnemyId && e.Time == report.Time)];

    [Theory]
    [MemberData(nameof(Seeds))]
    public void B4_1_a_spot_report_places_the_enemy_within_the_report_error_of_where_the_spotter_believes_it(ulong seed)
    {
        var sim = SpottingLayouts.FlankAtRest(seed).RedStandsUp();

        var (report, speaker, believed) = FirstReport(sim);

        var range = believed.DistanceTo(speaker);
        Assert.InRange(SpecBelief.BearingErrorDegrees(speaker, report.EnemyPosition, believed), 0, SpecBelief.ReportBearingErrorDegrees + 1e-6);
        Assert.InRange(report.EnemyPosition.DistanceTo(speaker), range * (1 - SpecBelief.ReportRangeErrorFraction) - 1e-6,
            range * (1 + SpecBelief.ReportRangeErrorFraction) + 1e-6);
    }

    [Fact]
    public void B4_2_every_squad_mate_who_hears_a_report_gets_the_same_position_and_radius_and_no_posture()
    {
        var sim = SpottingLayouts.FlankAtRest().RedStandsUp();

        var (report, speaker, believed) = FirstReport(sim);

        var heard = Heard(sim, report);
        Assert.True(heard.Count >= 2, $"the layout: several squad mates hear {report.AgentId}");
        var radius = SpecBelief.ReportRadius(believed.DistanceTo(speaker));
        var truth = sim.Unit("red").Position.Xy;
        foreach (var received in heard)
        {
            Assert.Equal(report.EnemyPosition, received.EnemyPosition);
            Assert.Equal(radius, received.Radius!.Value, 6);
            Assert.Equal(truth, received.Actual); // the log keeps the truth beside the report (B4.9)
            var contact = SpecTracking.Contact(sim, received.AgentId, "red")!;
            Assert.Equal(ContactSource.Reported, contact.Source);
            Assert.Equal(report.EnemyPosition, contact.Position);
            Assert.Equal(radius, contact.Radius!.Value, 6);
            Assert.Null(contact.Posture); // a report carries no posture (B4.8)
        }
    }

    [Fact]
    public void B4_2_with_error_sizes_zero_every_hearer_gets_where_the_spotter_believes_the_enemy()
    {
        var sim = SpottingLayouts.FlankAtRest(rules: SpecBelief.Exact).RedStandsUp();

        var (report, _, believed) = FirstReport(sim);

        Assert.Equal(believed, report.EnemyPosition);
        var heard = Heard(sim, report);
        Assert.NotEmpty(heard);
        Assert.All(heard, received =>
        {
            Assert.Equal(believed, received.EnemyPosition);
            Assert.Equal(0, received.Radius!.Value, 6);
        });
    }

    [Fact]
    public void B4_3_a_relay_passes_the_report_on_word_for_word_with_at_least_the_relays_own_radius()
    {
        // t1 reports red; vj relays it, then j1, and rj hears j1 (SpottingLayouts.BesideTheFileTail; SP9). A relay may see
        // red itself (vj does here) and still passes the report on word for word. Its hearers' radius is never smaller
        // than the report's first radius or the relay's own (Hugo, 2026-12-14: a report is never more precise than the
        // speaker's belief).
        var sim = SpottingLayouts.BesideTheFileTail();
        sim.RedStandsUp().RunUntil(s => s.ReportsOf("red").Count > 0, OneMinute, "a report of red");
        var relays = new List<(SpotReported Relay, KnownEnemySnapshot Own)>();
        sim.RunUntil(s =>
        {
            foreach (var relay in s.ReportsOf("red").Skip(1 + relays.Count).Where(r => r.Time == s.TimeSeconds))
            {
                relays.Add((relay, SpecTracking.Contact(s, relay.AgentId, "red")!));
            }

            return s.Simulation.KnowsOf("rj", "red");
        }, OneMinute, "rj learns of red");

        var reports = sim.ReportsOf("red");
        Assert.Equal(["t1", "vj", "j1"], reports.Select(r => r.AgentId).ToArray());
        Assert.All(reports, r => Assert.Equal(reports[0].EnemyPosition, r.EnemyPosition)); // no new error on a relay
        Assert.Equal(2, relays.Count);
        var firstHeard = Heard(sim, reports[0]);
        Assert.NotEmpty(firstHeard);
        var firstRadius = firstHeard[0].Radius!.Value;
        foreach (var (relay, own) in relays)
        {
            var heard = Heard(sim, relay);
            Assert.NotEmpty(heard);
            Assert.All(heard, received =>
            {
                Assert.Equal(reports[0].EnemyPosition, received.EnemyPosition);
                Assert.True(received.Radius!.Value >= firstRadius - 1e-6,
                    $"{relay.AgentId}'s relay radius {received.Radius:0.##} is smaller than the first report's {firstRadius:0.##}");
                Assert.True(received.Radius!.Value >= SpecBelief.RadiusAt(own, relay.Time) - 1e-6,
                    $"{relay.AgentId}'s relay radius {received.Radius:0.##} is smaller than its own contact's");
            });
        }

        Assert.Equal(reports[0].EnemyPosition, SpecTracking.Contact(sim, "rj", "red")!.Position);
    }

    [Fact]
    public void B4_3_a_repeated_report_carries_the_same_position()
    {
        // Voice range 11 m: nobody hears vj, who keeps repeating its report (SP9).
        var sim = SpottingLayouts.RightOfFile(voiceRangeMeters: 11);

        sim.RedStandsUp().RunUntil(s => s.ReportsOf("red").Count >= 3, OneMinute, "three reports of red");

        var reports = sim.ReportsOf("red").Take(3).ToList();
        Assert.All(reports, r => Assert.Equal("vj", r.AgentId));
        Assert.All(reports, r => Assert.Equal(reports[0].EnemyPosition, r.EnemyPosition));
    }

    [Fact]
    public void B4_10_a_spotters_reports_keep_their_position_until_the_enemy_moves_more_than_10_m()
    {
        // Voice range 11 m: nobody hears vj, who repeats its report (SpottingLayouts.RightOfFile). Red then walks 5 m east,
        // and vj's reports keep the position it first said. Red walks 20 m more, and vj's next report is a move report
        // (ET2): a new draw around where vj sees red then.
        var sim = SpottingLayouts.RightOfFile(voiceRangeMeters: 11);
        sim.RedStandsUp().RunUntil(s => s.ReportsOf("red").Count(r => r.AgentId == "vj") >= 2, OneMinute, "two reports by vj");
        var first = sim.ReportsOf("red").First(r => r.AgentId == "vj").EnemyPosition;

        sim.Order("red", new MoveTo(sim.Unit("red").Position.Xy + new Vec2(5, 0))).RunFor(TimeSpan.FromSeconds(10));

        Assert.All(sim.ReportsOf("red").Where(r => r.AgentId == "vj"), r => Assert.Equal(first, r.EnemyPosition));

        sim.Order("red", new MoveTo(sim.Unit("red").Position.Xy + new Vec2(20, 0)));
        var before = sim.ReportsOf("red").Count(r => r.AgentId == "vj");
        var end = sim.TimeSeconds + 60;
        while (sim.ReportsOf("red").Count(r => r.AgentId == "vj") == before)
        {
            Assert.True(sim.TimeSeconds < end, "vj should report red's move within a minute");
            sim.Step();
        }

        var moved = sim.ReportsOf("red").Last(r => r.AgentId == "vj");
        var believed = SpecTracking.Contact(sim, "vj", "red")!;
        Assert.Equal(ContactSource.Observed, believed.Source);
        Assert.NotEqual(first, moved.EnemyPosition);
        var vj = sim.Unit("vj").Position.Xy;
        var range = believed.Position.DistanceTo(vj);
        Assert.InRange(SpecBelief.BearingErrorDegrees(vj, moved.EnemyPosition, believed.Position), 0, SpecBelief.ReportBearingErrorDegrees + 1e-6);
        Assert.InRange(moved.EnemyPosition.DistanceTo(vj), range * (1 - SpecBelief.ReportRangeErrorFraction) - 1e-6,
            range * (1 + SpecBelief.ReportRangeErrorFraction) + 1e-6);
    }

    [Fact]
    public void B4_5_a_leader_who_only_heard_of_the_enemy_briefs_its_reported_contact_as_it_is()
    {
        // SpottingLayouts.FlankAtRest: rj halts the squad when it hears j2's report, and resumes at once, before it sees red
        // itself. Its briefing draws no error: the members who did not know red get rj's contact, with rj's radius.
        var sim = SpottingLayouts.FlankAtRest().RedStandsUp().RunUntilKnows("rj", "red", OneMinute);
        var leaders = SpecTracking.Contact(sim, "rj", "red")!;
        Assert.True(leaders.Source == ContactSource.Reported, "the layout: rj only heard of red");
        var unaware = SpottingLayouts.Members.Where(id => SpecTracking.Contact(sim, id, "red") is null).ToList();

        sim.Order("rj", new ResumeMovement()).Step();

        var resumedAt = sim.Events.OfType<SquadResumed>().Single().Time;
        var checkedMembers = 0;
        foreach (var id in unaware.Where(id => SpecTracking.Contact(sim, id, "red")?.Source != ContactSource.Observed))
        {
            var received = sim.ReceivedFrom(id, "rj");
            Assert.True(received is not null, $"{id} should be told of red by rj at resume");
            Assert.Equal(resumedAt, received.Time);
            Assert.Equal(leaders.Position, received.EnemyPosition);
            Assert.Equal(SpecBelief.RadiusAt(leaders, resumedAt), received.Radius!.Value, 6);
            checkedMembers++;
        }

        Assert.True(checkedMembers > 0, "the layout: some members did not know red when the halt ended");
    }

    [Fact]
    public void B4_3_the_drills_contact_report_passes_on_the_fired_upon_guess_with_its_radius()
    {
        // The row of ContactReportTests: blue cannot spot red in time, so the squad learns of red only from contact reports.
        // The reporter's contact is a guess from fire (B3); the report adds no error to it, and its hearers get the guess
        // the reporter held when it spoke, with its radius grown to the time of the report. (The reporter can be fired on
        // again in the same step, after it speaks, so the test keeps the contact it held at the end of the step before.)
        var sim = Scenario.ForSquadSpotting()
            .WithCombatRules(ContactReportTests.BlindBlue)
            .WithSquadDoctrine(SpecSpotting.Doctrine with { VoiceRangeMeters = 10 })
            .WithTerrain(TestMap.Create(widthMeters: 100, heightMeters: 100).Build())
            .WithSquad(SpecSquad.Reference(), new Vec2(21, 61), rules: RulesOfEngagement.ReturnFire)
            .WithFighter("red", new Vec2(50, 41), Side.Red, RulesOfEngagement.FreeFire, ContactReportTests.HiddenRifle,
                experience: Experience.SpecialForces)
            .Build()
            .Order("red", new Watch(new Vec2(0, 1)));

        var held = new SortedDictionary<string, KnownEnemySnapshot>(StringComparer.Ordinal); // contacts of red, step before
        sim.RunUntil(s =>
        {
            var reported = s.Events.OfType<ContactReported>().FirstOrDefault(e => e.AgentId != "red");
            if (reported is not null && s.ReportsOf("red").Any(r => r.AgentId == reported.AgentId))
            {
                return true;
            }

            held.Clear();
            foreach (var known in s.Simulation.Snapshot().KnownEnemies.Where(k => k.EnemyId == "red"))
            {
                held[known.AgentId] = known;
            }

            return false;
        }, OneMinute, "a member's contact report is spoken");

        var contact = sim.Events.OfType<ContactReported>().First(e => e.AgentId != "red");
        var spoken = sim.ReportsOf("red").First(r => r.AgentId == contact.AgentId);
        Assert.True(held.ContainsKey(contact.AgentId), $"{contact.AgentId} had no contact of red before it spoke");
        var own = held[contact.AgentId];
        Assert.Equal(ContactSource.FiredUpon, own.Source);
        Assert.Equal(own.Position, spoken.EnemyPosition); // the guess as it is, no report error on top
        var heard = Heard(sim, spoken);
        Assert.NotEmpty(heard);
        Assert.All(heard, received =>
        {
            Assert.Equal(own.Position, received.EnemyPosition);
            Assert.Equal(SpecBelief.RadiusAt(own, spoken.Time), received.Radius!.Value, 6);
        });
    }

    [Fact]
    public void B4_6_a_report_about_an_enemy_the_hearer_observes_changes_nothing()
    {
        // After j2's first report, red walks 20 m east, which j2 sees and reports again (a move report, ET2). A squad mate
        // in voice range that observes red itself keeps its own observed contact, where red is, and hears nothing.
        var sim = SpottingLayouts.FlankAtRest().RedStandsUp();
        FirstReport(sim);
        sim.RunFor(TimeSpan.FromSeconds(30));
        sim.Order("red", new MoveTo(sim.Unit("red").Position.Xy + new Vec2(20, 0)));
        var checkedObservers = 0;
        var end = sim.TimeSeconds + 120;

        while (sim.TimeSeconds < end)
        {
            var before = sim.Simulation.Snapshot().KnownEnemies.Where(k => k.EnemyId == "red").ToList();
            var reportsBefore = sim.ReportsOf("red").Count;
            sim.Step();
            foreach (var report in sim.ReportsOf("red").Skip(reportsBefore))
            {
                var speaker = sim.Unit(report.AgentId).Position.Xy;
                foreach (var observer in before.Where(k => k.AgentId != report.AgentId && k.Source == ContactSource.Observed &&
                             sim.Unit(k.AgentId).Position.Xy.DistanceTo(speaker) <= SpecSpotting.VoiceRangeMeters))
                {
                    var now = SpecTracking.Contact(sim, observer.AgentId, "red")!;
                    if (now.Source != ContactSource.Observed)
                    {
                        continue; // it lost sight in this step
                    }

                    checkedObservers++;
                    Assert.DoesNotContain(sim.Events.OfType<SpotReceived>(), e => e.AgentId == observer.AgentId && e.Time == report.Time);
                    Assert.True(now.Position.DistanceTo(sim.Unit("red").Position.Xy) <= SpecTracking.TrackStepMeters + 1e-6,
                        $"{observer.AgentId} sees red and should believe it where it is, not at the report's {report.EnemyPosition}");
                }
            }
        }

        Assert.True(checkedObservers > 0, "the layout: a squad mate that observes red hears a report of it");
    }

    [Fact]
    public void B4_7_a_relay_stops_once_the_leader_has_heard_the_report()
    {
        // The relays of t1's report reach rj (B4_3). Afterwards nobody passes that report on again; a member that spots red
        // itself reports what it sees, with its own error.
        var sim = SpottingLayouts.BesideTheFileTail();
        sim.RedStandsUp().RunUntilKnows("rj", "red", OneMinute);
        var heardAt = sim.TimeSeconds;
        var first = sim.ReportsOf("red")[0];

        sim.RunFor(TimeSpan.FromSeconds(30));

        Assert.DoesNotContain(sim.ReportsOf("red"), r => r.Time > heardAt && r.EnemyPosition == first.EnemyPosition);
    }

    [Fact]
    public void B4_4_a_reported_contact_starts_at_the_report_error_size_grows_and_is_not_forgotten()
    {
        // Red goes prone again behind the mound right after j2's report, so the squad mates who only heard of it keep a
        // reported contact. It grows well past the forget radius and is still there.
        var sim = SpottingLayouts.FlankAtRest().RedStandsUp();
        var (report, speaker, believed) = FirstReport(sim);
        sim.Order("red", new SetPosture(Posture.Prone));
        var radius = SpecBelief.ReportRadius(believed.DistanceTo(speaker));
        var pastForgetting = report.Time + (2 * SpecBelief.ForgetRadiusMeters / SpecBelief.RadiusGrowthMetersPerSecond);

        sim.RunUntil(s => s.TimeSeconds >= pastForgetting, TimeSpan.FromMinutes(10), "the radius well past the forget radius");

        var reported = sim.Simulation.Snapshot().KnownEnemies
            .Where(k => k.EnemyId == "red" && k.Source == ContactSource.Reported && k.TimeSeconds == report.Time).ToList();
        Assert.True(reported.Count > 0, "the layout: some squad mates know red only from j2's report");
        Assert.All(reported, contact =>
        {
            Assert.Equal(radius, contact.Radius!.Value, 6);
            Assert.True(SpecBelief.RadiusAt(contact, sim.TimeSeconds) > SpecBelief.ForgetRadiusMeters);
        });
        Assert.DoesNotContain(sim.Events.OfType<ContactForgotten>(), e => reported.Any(r => r.AgentId == e.AgentId));
    }

    [Fact]
    public void Reported_contacts_rebuilt_from_the_log_match_the_live_state_at_every_tick()
    {
        // Backlog 0015 B4.9: SpotReceived carries the radius, so the replay follows reported contacts through the relays.
        var sim = SpottingLayouts.BesideTheFileTail();
        sim.RedStandsUp();
        var live = new List<WorldSnapshot>();
        sim.RunUntil(s =>
        {
            live.Add(s.Simulation.Snapshot());
            return s.Simulation.KnowsOf("rj", "red") && s.TimeSeconds > live[0].TimeSeconds + 60;
        }, TimeSpan.FromMinutes(2), "a minute after rj learns of red");

        var log = EventLog.FromJsonLines(EventLog.ToJsonLines(sim.Events));
        foreach (var expected in live)
        {
            var replayed = EventReplay.SnapshotAt(log, expected.TimeSeconds);
            Assert.True(expected.KnownEnemies.SequenceEqual(replayed.KnownEnemies),
                $"At t={expected.TimeSeconds} s live {string.Join("; ", expected.KnownEnemies)} but replayed {string.Join("; ", replayed.KnownEnemies)}");
        }
    }
}
