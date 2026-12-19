using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Perception;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Sim.Tests.Squads;

/// <summary>
/// Who passes a report on, and what stops it (backlog 0015 B4, review of PR #104; Hugo, 2026-12-19). The two rules the
/// scenario tests leave out, checked on one step of the report system with the beliefs and the pending reports set
/// directly: a pending guess from fire does not stop a sighting from being relayed, and a member that has not heard the
/// report and has no sighting of its own is not picked to relay it, however new its own guess is.
/// <para>
/// Open flat ground 240 m × 320 m. The reference squad stands in a row facing north, 3 m apart, from rj at (100, 141)
/// east to t1 at (124, 141), with a voice range of 10 m: t1's words reach the three members next to it, not rj. One red
/// fighter stands 100 m south of rj, behind the squad, holding fire; nobody looks that way.
/// </para>
/// </summary>
public class ReportRelayRulesTests
{
    private const double VoiceRangeMeters = 10;
    private static readonly Vec2 Leader = new(100, 141);
    private static readonly Vec2 Red = new(100, 41);

    private static ScenarioRun Row() =>
        Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine with { VoiceRangeMeters = VoiceRangeMeters })
            .WithCombatRules(SpecBelief.Rules)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 320).Build())
            .WithSquad(SpecSquad.Reference(), Leader)
            .WithFighter("red", Red, Side.Red, RulesOfEngagement.HoldFire)
            .Build();

    /// <summary>The squad's members from the leader outward along the row.</summary>
    private static List<Unit> FromTheLeader(ScenarioRun sim) =>
        [.. sim.Squad("r1").Members.Select(m => sim.Unit(m.UnitId)).OrderBy(u => u.Position.Xy.DistanceTo(Leader))];

    /// <summary>t1 sees red now and its first report of it is due: the next step speaks it.</summary>
    private static Squad.SpotReport SightingDueNow(ScenarioRun sim)
    {
        Perceive.Observed(sim.Unit("t1"), "red", Red, Posture.Standing, sim.TimeSeconds);
        return new Squad.SpotReport("t1", "red", Red, Due: sim.TimeSeconds, IsRelay: false);
    }

    [Fact]
    public void A_pending_guess_from_fire_does_not_stop_a_sighting_from_being_relayed()
    {
        var sim = Row();
        var row = FromTheLeader(sim);
        Assert.Equal("rj", row[0].Id);
        Assert.Equal("t1", row[^1].Id);
        // A member in the middle of the row guessed where red is from its fire, and its report is on its way to rj.
        var guess = new Squad.SpotReport(row[4].Id, "red", Red + new Vec2(30, 0), Due: sim.TimeSeconds + 60, IsRelay: true)
        {
            Kind = Belief.ReportKind.Guess,
        };
        sim.Squad("r1").PendingReports.Add(guess);
        sim.Squad("r1").PendingReports.Add(SightingDueNow(sim));

        sim.Step();

        Assert.Contains(sim.Squad("r1").PendingReports, r => r is { EnemyId: "red", IsRelay: true, Kind: Belief.ReportKind.Sighting });
    }

    [Fact]
    public void A_member_that_did_not_hear_the_report_and_has_no_sighting_of_its_own_is_not_picked_to_relay_it()
    {
        var sim = Row();
        var row = FromTheLeader(sim);
        Assert.Equal("t1", row[^1].Id);
        // The member next to rj, 21 m from t1, only guesses where red is from fire it received just now: news as new as
        // t1's sighting, but it does not hear t1 and has seen nothing.
        var guesser = row[1];
        Assert.True(guesser.Position.Xy.DistanceTo(row[^1].Position.Xy) > VoiceRangeMeters, "the layout: it does not hear t1");
        Perceive.FiredUpon(guesser, "red", Red + new Vec2(30, 0), 40, sim.TimeSeconds);
        sim.Squad("r1").PendingReports.Add(SightingDueNow(sim));

        sim.Step();

        // Of the members that heard t1, the one nearest rj passes the report on.
        var heard = row.Where(u => u.Id != "t1" && u.Position.Xy.DistanceTo(row[^1].Position.Xy) <= VoiceRangeMeters).ToList();
        Assert.NotEmpty(heard);
        var relay = Assert.Single(sim.Squad("r1").PendingReports, r => r.EnemyId == "red");
        Assert.True(relay.IsRelay);
        Assert.Equal(heard[0].Id, relay.ReporterId);
    }
}
