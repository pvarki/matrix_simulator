using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// The spot report (backlog 0004 S5a1: SP8, SP9). A member that spots an enemy stops and crouches at once and reports
/// it after its command reaction delay (1 s experienced, 3 s inexperienced). The report is spoken: squad mates within
/// 30 m learn of the enemy and its position at once. If the leader did not hear it, the member nearest the leader of
/// those who heard it or see the enemy speaks after the relay delay (2 s), again and again until the leader has the news
/// (review decision, 2026-11-18): one that has only heard repeats the report, one that sees the enemy says its own
/// sighting (backlog 0015 B4). A member reports an enemy it spotted once, and one that heard of an enemy and then sees
/// it reports its own sighting once.
/// </summary>
public class SpotReportTests
{
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);

    [Fact]
    public void SP8_the_spotter_crouches_as_soon_as_it_spots_the_enemy()
    {
        var sim = SpottingLayouts.FlankAtRest();
        var spotted = sim.RedStandsUp().RunUntilSpotted("j2", "red", OneMinute);

        sim.RunUntil(s => s.TimeSeconds >= spotted.Time + SpecShooting.Rules.PostureChangeSeconds + s.Simulation.Config.TickSeconds - 1e-9,
            OneMinute, "a posture change later");

        sim.Unit("j2").Should().BeIn(Posture.Crouching);
    }

    [Fact]
    public void SP8_an_experienced_spotter_reports_after_its_reaction_delay()
    {
        var sim = SpottingLayouts.FlankAtRest();
        var spotted = sim.RedStandsUp().RunUntilSpotted("j2", "red", OneMinute);

        sim.RunUntil(s => s.ReportsOf("red").Count > 0, OneMinute, "a report of red");

        var report = sim.ReportsOf("red")[0];
        Assert.Equal("j2", report.AgentId);
        Assert.Equal(ReportMethod.Voice, report.Method);
        // Backlog 0015 B4: the report carries the report error around where j2 sees red (ReportErrorTests).
        var here = sim.Unit("j2").Position.Xy;
        var red = sim.Unit("red").Position.Xy;
        Assert.InRange(SpecBelief.BearingErrorDegrees(here, report.EnemyPosition, red), 0, SpecBelief.ReportBearingErrorDegrees + 1e-6);
        Assert.InRange(report.EnemyPosition.DistanceTo(here), red.DistanceTo(here) * (1 - SpecBelief.ReportRangeErrorFraction) - 1e-6,
            red.DistanceTo(here) * (1 + SpecBelief.ReportRangeErrorFraction) + 1e-6);
        sim.ShouldBeAt(report, SpecSquad.ExperiencedReactionSeconds, spotted.Time, "j2's report");
    }

    [Fact]
    public void SP8_an_inexperienced_spotter_reports_after_its_longer_reaction_delay()
    {
        var sim = SpottingLayouts.BesideTheFileTail();
        var spotted = sim.RedStandsUp().RunUntilAnyoneSpots("red", OneMinute);
        Assert.Equal("t1", spotted.AgentId);
        Assert.Equal(SpecSquad.Inexperienced, sim.Unit("t1").Combatant!.Experience);

        sim.RunUntil(s => s.ReportsOf("red").Count > 0, OneMinute, "a report of red");

        sim.ShouldBeAt(sim.ReportsOf("red")[0], SpecSquad.InexperiencedReactionSeconds, spotted.Time, "t1's report");
    }

    [Fact]
    public void SP8_squad_mates_within_voice_range_learn_of_the_enemy_with_the_report()
    {
        var sim = SpottingLayouts.FlankAtRest();
        sim.RedStandsUp().RunUntil(s => s.ReportsOf("red").Count > 0, OneMinute, "a report of red");
        var report = sim.ReportsOf("red")[0];

        foreach (var id in new[] { "rj", "j1", "pj", "kk", "k1" })
        {
            var received = sim.ReceivedFrom(id, "j2");
            Assert.True(received is not null, $"{id} is within {SpecSpotting.VoiceRangeMeters} m of j2 and should hear its report");
            Assert.Equal(report.Time, received.Time);
            Assert.Equal("red", received.EnemyId);
            Assert.Equal(report.EnemyPosition, received.EnemyPosition);
            Assert.True(sim.Simulation.KnowsOf(id, "red"), $"{id} should know of red");

            // Backlog 0015 B2.3: a reported contact at the reported position, from the time of the report.
            var contact = SpecTracking.Contact(sim, id, "red")!;
            Assert.Equal(ContactSource.Reported, contact.Source);
            Assert.Equal(report.EnemyPosition, contact.Position);
            Assert.Equal(report.Time, contact.TimeSeconds);
            Assert.Null(contact.Posture); // B3: a report carries no posture (B4 decides)
        }
    }

    [Fact]
    public void SP8_squad_mates_out_of_voice_range_do_not_hear_the_report()
    {
        var sim = SpottingLayouts.FlankAtRest();

        // Checked right after j2's report: later vj and t1 hear of red from the others, who say their own sightings once
        // they see it (backlog 0015 B4.12).
        sim.RedStandsUp().RunUntil(s => s.ReportsOf("red").Any(r => r.AgentId == "j2"), TimeSpan.FromMinutes(2), "j2 reports red");

        // k2 is out of range too, but it watches south and spots red itself.
        foreach (var id in new[] { "vj", "t1" })
        {
            Assert.Null(sim.ReceivedFrom(id, "j2"));
            Assert.False(sim.Simulation.KnowsOf(id, "red"), $"{id} is more than {SpecSpotting.VoiceRangeMeters} m from j2 and should not know of red");
        }
    }

    [Fact]
    public void SP8_the_leader_hearing_the_report_needs_no_relay_and_those_who_heard_it_say_only_their_own_sighting_once()
    {
        var sim = SpottingLayouts.FlankAtRest();

        sim.RedStandsUp().RunFor(TimeSpan.FromMinutes(2));

        // j2 reports once, and nobody repeats its words. A member that heard it says only its own sighting, once, and
        // only after it has spotted red itself (backlog 0015 B4.12). (k2, out of range, spots red and reports it itself.)
        var reports = sim.ReportsOf("red");
        var first = Assert.Single(reports, r => r.AgentId == "j2");
        foreach (var id in new[] { "rj", "j1", "pj", "kk", "k1" })
        {
            Assert.NotNull(sim.ReceivedFrom(id, "j2"));
            var own = reports.Where(r => r.AgentId == id).ToList();
            Assert.True(own.Count <= 1, $"{id} should report red at most once, not {own.Count} times");
            foreach (var report in own)
            {
                var spotted = sim.SpottedBy(id, "red");
                Assert.True(spotted is not null && spotted.Time <= report.Time, $"{id} reported red at t={report.Time} s before spotting it");
                Assert.NotEqual(first.EnemyPosition, report.EnemyPosition); // its own sighting, not j2's words
            }
        }
    }

    [Fact]
    public void SP8_squad_mates_who_hear_the_report_stop_and_crouch()
    {
        var sim = SpottingLayouts.FlankAtRest();
        sim.RedStandsUp().RunUntil(s => s.ReportsOf("red").Count > 0, OneMinute, "a report of red");
        var reportedAt = sim.TimeSeconds;

        sim.RunUntil(s => s.TimeSeconds >= reportedAt + SpecShooting.Rules.PostureChangeSeconds + s.Simulation.Config.TickSeconds - 1e-9,
            OneMinute, "a posture change later");

        foreach (var id in new[] { "j1", "pj", "kk", "k1" })
        {
            sim.Unit(id).Should().BeIn(Posture.Crouching).HaveGroundSpeed(0);
        }
    }

    [Fact]
    public void SP9_a_report_that_does_not_reach_the_leader_is_repeated_every_relay_time()
    {
        // Voice range 11 m, below the 12 m interval: nobody hears vj, who spotted red.
        var sim = SpottingLayouts.RightOfFile(voiceRangeMeters: 11);
        sim.RedStandsUp().RunUntil(s => s.ReportsOf("red").Count >= 3, OneMinute, "three reports of red");

        var reports = sim.ReportsOf("red");
        Assert.All(reports.Take(3), r => Assert.Equal("vj", r.AgentId));
        sim.ShouldBeAt(reports[1], SpecSquad.RelaySeconds, reports[0].Time, "vj's first repeat");
        sim.ShouldBeAt(reports[2], SpecSquad.RelaySeconds, reports[1].Time, "vj's second repeat");
        Assert.False(sim.Simulation.KnowsOf("rj", "red"));
    }

    [Fact]
    public void SP9_a_leader_out_of_voice_range_does_not_hear_the_spotters_report()
    {
        var sim = SpottingLayouts.BesideTheFileTail();

        sim.RedStandsUp().RunUntil(s => s.ReportsOf("red").Count > 0, OneMinute, "a report of red");

        Assert.Equal("t1", sim.ReportsOf("red")[0].AgentId);
        Assert.Null(sim.ReceivedFrom("rj", "t1"));
        Assert.False(sim.Simulation.KnowsOf("rj", "red"), "rj is 60 m from t1");
    }

    [Fact]
    public void SP9_the_report_is_passed_on_toward_the_leader_by_the_hearer_nearest_to_it()
    {
        // t1 (x 340) is heard by kk (352) and vj (364); vj, the nearer to rj (400), speaks 2 s later (it sees red, so it
        // says its own sighting) and is heard by j2 (376) and j1 (388); j1 repeats that 2 s after, and rj hears it
        // (SpottingLayouts.BesideTheFileTail).
        var sim = SpottingLayouts.BesideTheFileTail();
        sim.RedStandsUp().RunUntilKnows("rj", "red", OneMinute);

        var reports = sim.ReportsOf("red");
        Assert.Equal(["t1", "vj", "j1"], reports.Select(r => r.AgentId).ToArray());
        sim.ShouldBeAt(reports[1], SpecSquad.RelaySeconds, reports[0].Time, "vj's relay");
        sim.ShouldBeAt(reports[2], SpecSquad.RelaySeconds, reports[1].Time, "j1's relay");
        var heard = sim.ReceivedFrom("rj", "j1");
        Assert.NotNull(heard);
        Assert.Equal(reports[2].Time, heard.Time);
    }
}
