using Twin.Sim.Belief;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// One draw per sighting (backlog 0015 B4.11; Hugo, 2026-12-15): a speaker says the same position of an enemy in every
/// first-hand report, the leader's briefing at the end of a halt included, until it reports a move (B4.10). Layout:
/// <see cref="SpottingLayouts.RightOfFile"/> with a voice range below the interval, so nobody hears anybody, and the
/// leader watching toward red, so it spots and reports red itself. Values: <see cref="SpecBelief"/>, observation on.
/// </summary>
public class ReportOncePerSightingTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);

    /// <summary>The seeds of <see cref="SpecBelief.Seeds"/>, for the theories.</summary>
    public static TheoryData<ulong> Seeds => [.. SpecBelief.Seeds];

    [Theory]
    [MemberData(nameof(Seeds))]
    public void B4_11_a_leader_that_saw_the_enemy_briefs_the_position_it_reported(ulong seed)
    {
        // rj (400, 101) watches toward red (361, 41) and spots it; its report is heard by nobody (voice range 11 m, file
        // interval 12 m). rj halts the squad, then resumes: its briefing tells each member who did not know red the
        // position rj already said, not a new draw.
        var sim = SpottingLayouts.RightOfFile(voiceRangeMeters: 11, seed);
        sim.Order("rj", new Watch((new Vec2(361, 41) - sim.Unit("rj").Position.Xy).Normalized())).RedStandsUp();
        sim.RunUntil(s => s.ReportsOf("red").Any(r => r.AgentId == "rj"), TwoMinutes, "rj reports red");
        var said = sim.ReportsOf("red").First(r => r.AgentId == "rj");
        Assert.True(SpecTracking.Contact(sim, "rj", "red") is { Source: ContactSource.Observed }, "the layout: rj sees red");
        var unaware = SpottingLayouts.Members.Where(id => SpecTracking.Contact(sim, id, "red") is null).ToList();
        Assert.NotEmpty(unaware);

        sim.Order("rj", new ResumeMovement()).Step();

        var resumedAt = sim.Events.OfType<SquadResumed>().Single().Time;
        Assert.All(unaware, id =>
        {
            var received = sim.ReceivedFrom(id, "rj");
            Assert.True(received is not null && received.Time == resumedAt, $"{id} should be told of red by rj at resume");
            Assert.Equal(said.EnemyPosition, received.EnemyPosition);
        });
    }
}
