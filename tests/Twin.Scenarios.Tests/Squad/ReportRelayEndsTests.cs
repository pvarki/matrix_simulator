using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Backlog 0015 B4, found in the review of PR #104: the passing on of a report ends, and a report of a move reaches a
/// leader that does not see the enemy.
/// <para>
/// Open flat ground 240 m × 320 m. The reference squad stands in a row 3 m apart from rj at (100, 41) east to t1 at
/// (124, 41), holding fire, with no order. A wall 20 m high at x 90–112, y 46–50 hides everything north of it from rj,
/// j1, j2 and pj; k2, vj, kk and t1 see past its east end. One red fighter, holding fire, stands 140 m north of rj.
/// </para>
/// </summary>
public class ReportRelayEndsTests
{
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);
    private static readonly Vec2 Red = new(100, 181);

    private static ScenarioRun Squad(CombatRules rules, double voiceRangeMeters) =>
        Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine with { VoiceRangeMeters = voiceRangeMeters })
            .WithCombatRules(rules)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 320)
                .WithMound(fromX: 90, fromY: 46, toX: 112, toY: 50, height: 20).Build())
            .WithSquad(SpecSquad.Reference(), new Vec2(100, 41))
            .WithFighter("red", Red, Side.Red, RulesOfEngagement.HoldFire)
            .Build();

    /// <summary>Fails if anyone reported red in the last two minutes: by then there is nothing new to say of it.</summary>
    private static void AssertNobodyStillReports(ScenarioRun sim)
    {
        var late = sim.ReportsOf("red").Where(r => r.Time > sim.TimeSeconds - 120).ToList();
        Assert.True(late.Count == 0,
            $"{sim.ReportsOf("red").Count} reports of red in all, {late.Count} in the last two minutes; the last: " +
            string.Join(", ", late.TakeLast(5).Select(r => $"{r.AgentId} t={r.Time:0.#}")));
    }

    [Fact]
    public void B4_with_exact_reports_nobody_keeps_reporting_an_enemy_that_stands_still()
    {
        // Four members see red and report the same position, a few seconds apart; rj hears them all.
        var sim = Squad(SpecBelief.ExactReports, voiceRangeMeters: 30);
        sim.RunUntilKnows("rj", "red", OneMinute);

        sim.RunFor(FiveMinutes);

        AssertNobodyStillReports(sim);
    }

    [Fact]
    public void B4_a_move_report_reaches_a_leader_out_of_the_spotters_voice_range_and_then_ends()
    {
        // With a voice range of 10 m rj hears none of the four who see red: the reports reach it through j2.
        var sim = Squad(SpecBelief.Rules, voiceRangeMeters: 10);
        sim.RunUntilKnows("rj", "red", OneMinute);

        var to = new Vec2(230, 181); // 130 m east: far more than the report error
        sim.Order("red", new MoveTo(to));
        sim.RunUntil(s => s.Unit("red").Position.Xy.DistanceTo(to) <= 0.5, FiveMinutes, "red gets there");
        sim.RunFor(FiveMinutes);

        var known = SpecTracking.KnownPosition(sim, "rj", "red")!.Value;
        var bound = SpecBelief.ReportErrorBound(sim.Unit("t1").Position.Xy.DistanceTo(to)) + SpecTracking.TrackReportMeters;
        Assert.True(known.DistanceTo(to) <= bound,
            $"rj believes red at {known}, {known.DistanceTo(to):0.#} m from where it stands, {to}; a report puts it within {bound:0.#} m");
        AssertNobodyStillReports(sim);
    }
}
