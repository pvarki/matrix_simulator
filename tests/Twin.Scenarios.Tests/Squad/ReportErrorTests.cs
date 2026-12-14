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
    public void B4_3_a_relay_passes_the_report_on_word_for_word_with_the_relays_own_radius()
    {
        // t1 reports red; vj relays it, then j1, and rj hears j1 (SpottingLayouts.BesideTheFileTail; SP9). Neither relay
        // sees red itself.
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
        foreach (var (relay, own) in relays)
        {
            Assert.Equal(ContactSource.Reported, own.Source);
            var heard = Heard(sim, relay);
            Assert.NotEmpty(heard);
            Assert.All(heard, received =>
            {
                Assert.Equal(reports[0].EnemyPosition, received.EnemyPosition);
                Assert.Equal(SpecBelief.RadiusAt(own, relay.Time), received.Radius!.Value, 6); // the relay's own radius, grown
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
    public void B4_3_the_drills_contact_report_passes_on_the_fired_upon_guess_with_its_radius()
    {
        // The row of ContactReportTests: blue cannot spot red in time, so the squad learns of red only from contact reports.
        // The reporter's contact is a guess from fire (B3); the report adds no error to it, and its hearers get the guess
        // with the reporter's own radius, grown to the time of the report.
        var sim = Scenario.ForSquadSpotting()
            .WithCombatRules(ContactReportTests.BlindBlue)
            .WithSquadDoctrine(SpecSpotting.Doctrine with { VoiceRangeMeters = 10 })
            .WithTerrain(TestMap.Create(widthMeters: 100, heightMeters: 100).Build())
            .WithSquad(SpecSquad.Reference(), new Vec2(21, 61), rules: RulesOfEngagement.ReturnFire)
            .WithFighter("red", new Vec2(50, 41), Side.Red, RulesOfEngagement.FreeFire, ContactReportTests.HiddenRifle,
                experience: Experience.SpecialForces)
            .Build()
            .Order("red", new Watch(new Vec2(0, 1)));

        sim.RunUntil(s => s.Events.OfType<ContactReported>().Any(e => e.AgentId != "red"), OneMinute, "a member reports contact");
        var contact = sim.Events.OfType<ContactReported>().First(e => e.AgentId != "red");
        sim.RunUntil(s => s.ReportsOf("red").Any(r => r.AgentId == contact.AgentId), OneMinute, "the contact report is spoken");

        var spoken = sim.ReportsOf("red").First(r => r.AgentId == contact.AgentId);
        var own = SpecTracking.Contact(sim, contact.AgentId, "red")!;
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
