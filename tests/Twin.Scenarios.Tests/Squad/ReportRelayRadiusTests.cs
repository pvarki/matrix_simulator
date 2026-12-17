using Twin.Sim.Events;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Backlog 0015 B4, found in review: a relay passes a report on word for word, with the larger of the report's radius and
/// the relaying member's own contact's radius, grown to the time it speaks. So a relay is never more precise than the
/// first report, nor than the member who relays it.
/// </summary>
public class ReportRelayRadiusTests
{
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);

    private static List<SpotReceived> Heard(ScenarioRun sim, SpotReported report) =>
        [.. sim.Events.OfType<SpotReceived>().Where(e => e.ReporterId == report.AgentId && e.EnemyId == report.EnemyId && e.Time == report.Time)];

    [Fact]
    public void B4_3_a_relay_gives_the_larger_of_the_reports_radius_and_its_own()
    {
        // t1 reports red; vj relays it, then j1, and rj hears j1 (SpottingLayouts.BesideTheFileTail; SP9).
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

        var first = sim.ReportsOf("red")[0];
        var firstRadius = Heard(sim, first)[0].Radius!.Value;
        Assert.NotEmpty(relays);
        foreach (var (relay, own) in relays)
        {
            var expected = Math.Max(firstRadius, SpecBelief.RadiusAt(own, relay.Time));
            Assert.All(Heard(sim, relay), received => Assert.Equal(expected, received.Radius!.Value, 6));
        }
    }
}
