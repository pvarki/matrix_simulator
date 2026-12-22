using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Perception;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Sim.Tests.Squads;

/// <summary>
/// A report a member hears, against what it holds of the enemy (backlog 0015 B4, review of PR #104; Hugo, 2026-12-22),
/// checked on steps of the report system with the beliefs and the pending reports set directly.
/// <list type="bullet">
/// <item>A reported guess from fire is treated as fire the hearer receives itself: it replaces a position that comes
/// from a sighting only when that position is outside the guess's radius, plus the heard sighting's own radius. The news
/// times do not decide it.</item>
/// <item>A sighting replaces a guess also when both name the same position, as they do with exact reports, and the
/// relay still ends.</item>
/// <item>Only a relay on its way stops a new relay; a member's own report that is still due does not.</item>
/// </list>
/// <para>
/// The layout of <see cref="ReportRelayRulesTests"/>: open flat ground 240 m × 320 m, the reference squad in a row facing
/// north, 3 m apart, from rj at (100, 141) east to t1 at (124, 141), voice range 10 m, so t1's words reach the three
/// members next to it and not rj. One red fighter stands 100 m south of rj, behind the squad, holding fire.
/// </para>
/// </summary>
public class ReportAgainstSightingTests
{
    private const double VoiceRangeMeters = 10;
    private const double GuessRadius = 40;
    private const double HeardRadius = 20;
    private static readonly Vec2 Leader = new(100, 141);
    private static readonly Vec2 Red = new(100, 41);

    /// <summary>Where t1 guesses red is from its fire.</summary>
    private static readonly Vec2 Guess = Red + new Vec2(30, 0);

    private static ScenarioRun Row(CombatRules rules) =>
        Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine with { VoiceRangeMeters = VoiceRangeMeters })
            .WithCombatRules(rules)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 320).Build())
            .WithSquad(SpecSquad.Reference(), Leader)
            .WithFighter("red", Red, Side.Red, RulesOfEngagement.HoldFire)
            .Build();

    /// <summary>The squad's members from the leader outward along the row.</summary>
    private static List<Unit> FromTheLeader(ScenarioRun sim) =>
        [.. sim.Squad("r1").Members.Select(m => sim.Unit(m.UnitId)).OrderBy(u => u.Position.Xy.DistanceTo(Leader))];

    /// <summary>
    /// Ten seconds in, t1 holds a guess of red from fire it received at <paramref name="guessedAt"/>, and its report of
    /// it is due: the next step speaks it. Returns the member next to t1, which hears it.
    /// </summary>
    private static Unit HearerOfT1sGuess(ScenarioRun sim, Func<double, double> guessedAt)
    {
        sim.RunFor(TimeSpan.FromSeconds(10));
        var row = FromTheLeader(sim);
        Assert.Equal("t1", row[^1].Id);
        Perceive.FiredUpon(sim.Unit("t1"), "red", Guess, GuessRadius, guessedAt(sim.TimeSeconds));
        sim.Squad("r1").PendingReports.Add(new Squad.SpotReport("t1", "red", Guess, Due: sim.TimeSeconds, IsRelay: false));
        return row[^2];
    }

    [Fact]
    public void A_guess_a_member_hears_leaves_a_sighting_it_heard_in_place_while_that_lies_within_the_two_radii_of_the_guess()
    {
        // The guess is the newer news: by the news times it would replace the sighting.
        var sim = Row(SpecBelief.Rules);
        var hearer = HearerOfT1sGuess(sim, now => now);
        Perceive.Reported(hearer, "red", Guess + new Vec2(-50, 0), HeardRadius, sim.TimeSeconds - 5, ReportKind.Sighting);
        var held = hearer.Belief.ByEnemy["red"];

        sim.Step();

        Assert.Contains(sim.Events.OfType<SpotReported>(), e => e.AgentId == "t1");
        Assert.Equal(held, hearer.Belief.ByEnemy["red"]);
        Assert.Equal(ReportKind.Sighting, hearer.HeardKind["red"]);
        Assert.DoesNotContain(sim.Events.OfType<SpotReceived>(), e => e.AgentId == hearer.Id);
    }

    [Fact]
    public void A_guess_a_member_hears_replaces_a_sighting_it_heard_that_lies_outside_the_two_radii_of_the_guess()
    {
        // The sighting is the newer news: by the news times it would stay.
        var sim = Row(SpecBelief.Rules);
        var hearer = HearerOfT1sGuess(sim, now => now - 5);
        Perceive.Reported(hearer, "red", Guess + new Vec2(-90, 0), HeardRadius, sim.TimeSeconds, ReportKind.Sighting);
        hearer.HeardNewsAt["red"] = sim.TimeSeconds;

        sim.Step();

        var contact = hearer.Belief.ByEnemy["red"];
        Assert.Equal(ContactSource.Reported, contact.Source);
        Assert.Equal(Guess, contact.Position);
        Assert.Equal(ReportKind.Guess, hearer.HeardKind["red"]);
        Assert.Contains(sim.Events.OfType<SpotReceived>(), e => e.AgentId == hearer.Id && e.ReporterId == "t1");
    }

    [Fact]
    public void A_guess_a_member_hears_leaves_the_place_it_last_saw_the_enemy_while_that_lies_within_the_radius_of_the_guess()
    {
        // The guess is the newer news: by the news times it would replace the last sighting.
        var sim = Row(SpecBelief.Rules);
        var hearer = HearerOfT1sGuess(sim, now => now);
        Perceive.Observed(hearer, "red", Guess + new Vec2(-30, 0), Posture.Standing, sim.TimeSeconds - 5);
        Perceive.LostSight(hearer, "red", sim.TimeSeconds - 5);
        var held = hearer.Belief.ByEnemy["red"];
        Assert.Equal(ContactSource.LastSeen, held.Source);

        sim.Step();

        Assert.Contains(sim.Events.OfType<SpotReported>(), e => e.AgentId == "t1");
        Assert.Equal(held, hearer.Belief.ByEnemy["red"]);
        Assert.DoesNotContain(sim.Events.OfType<SpotReceived>(), e => e.AgentId == hearer.Id);
    }

    [Fact]
    public void A_guess_a_member_hears_replaces_the_place_it_last_saw_the_enemy_when_that_lies_outside_the_radius_of_the_guess()
    {
        // The last sighting is the newer news: by the news times it would stay.
        var sim = Row(SpecBelief.Rules);
        var hearer = HearerOfT1sGuess(sim, now => now - 5);
        Perceive.Observed(hearer, "red", Guess + new Vec2(-70, 0), Posture.Standing, sim.TimeSeconds);
        Perceive.LostSight(hearer, "red", sim.TimeSeconds);

        sim.Step();

        var contact = hearer.Belief.ByEnemy["red"];
        Assert.Equal(ContactSource.Reported, contact.Source);
        Assert.Equal(Guess, contact.Position);
        Assert.Equal(ReportKind.Guess, hearer.HeardKind["red"]);
    }

    [Fact]
    public void With_exact_reports_a_sighting_replaces_a_guess_at_the_same_position_and_the_relay_ends()
    {
        // Every member but t1 has heard a guess that happens to name the place red is. t1 sees red and says so: the
        // position is the same, the kind is not.
        var sim = Row(SpecBelief.Exact);
        var row = FromTheLeader(sim);
        Assert.Equal("rj", row[0].Id);
        Assert.Equal("t1", row[^1].Id);
        foreach (var member in row.Where(u => u.Id != "t1"))
        {
            Perceive.Reported(member, "red", Red, 0, sim.TimeSeconds, ReportKind.Guess);
        }

        Perceive.Observed(sim.Unit("t1"), "red", Red, Posture.Standing, sim.TimeSeconds);
        sim.Squad("r1").PendingReports.Add(new Squad.SpotReport("t1", "red", Red, Due: sim.TimeSeconds, IsRelay: false));

        sim.Step();

        var next = row[^2];
        Assert.Equal(ReportKind.Sighting, next.HeardKind["red"]);
        Assert.Equal(Red, next.Belief.ByEnemy["red"].Position);
        Assert.Contains(sim.Events.OfType<SpotReceived>(), e => e.AgentId == next.Id && e.ReporterId == "t1");

        sim.RunFor(TimeSpan.FromMinutes(1));

        Assert.True(Perceive.IsSighting(row[0], row[0].Belief.ByEnemy["red"]), "the sighting has reached rj");
        Assert.DoesNotContain(sim.Squad("r1").PendingReports, r => r.EnemyId == "red");
    }

    [Fact]
    public void A_members_own_report_that_is_still_due_does_not_stop_a_report_from_being_relayed()
    {
        var sim = Row(SpecBelief.Rules);
        var row = FromTheLeader(sim);
        Assert.Equal("t1", row[^1].Id);
        // A member in the middle of the row sees red too, and its own report of it is due later.
        Perceive.Observed(row[4], "red", Red, Posture.Standing, sim.TimeSeconds);
        sim.Squad("r1").PendingReports.Add(new Squad.SpotReport(row[4].Id, "red", Red, Due: sim.TimeSeconds + 60, IsRelay: false));
        Perceive.Observed(sim.Unit("t1"), "red", Red, Posture.Standing, sim.TimeSeconds);
        sim.Squad("r1").PendingReports.Add(new Squad.SpotReport("t1", "red", Red, Due: sim.TimeSeconds, IsRelay: false));

        sim.Step();

        Assert.Contains(sim.Squad("r1").PendingReports, r => r is { EnemyId: "red", IsRelay: true });
    }

    [Fact]
    public void A_relay_on_its_way_stops_a_new_relay_of_the_same_kind()
    {
        var sim = Row(SpecBelief.Rules);
        var row = FromTheLeader(sim);
        Assert.Equal("t1", row[^1].Id);
        sim.Squad("r1").PendingReports.Add(new Squad.SpotReport(row[4].Id, "red", Red, Due: sim.TimeSeconds + 60, IsRelay: true));
        Perceive.Observed(sim.Unit("t1"), "red", Red, Posture.Standing, sim.TimeSeconds);
        sim.Squad("r1").PendingReports.Add(new Squad.SpotReport("t1", "red", Red, Due: sim.TimeSeconds, IsRelay: false));

        sim.Step();

        Assert.Single(sim.Squad("r1").PendingReports, r => r is { EnemyId: "red", IsRelay: true });
    }
}
