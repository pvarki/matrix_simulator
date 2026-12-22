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
/// Who passes a report on, three cases found in the review of the second review's rules (backlog 0015 B4.7, B4.12,
/// B4.15; PR #104, 2026-12-22), checked on steps of the report system with the beliefs and the pending reports set
/// directly.
/// <list type="bullet">
/// <item>A member that keeps its sighting against a guess it hears has heard the guess (B4.15), so it can pass the news
/// on, and it then says the sighting it holds. Otherwise the guess would stop at it and never reach the leader.</item>
/// <item>A member that heard of the enemy earlier, and whose contact fire has since replaced with its own guess, has
/// not heard a report it was out of range of, however new the news it once heard.</item>
/// <item>A member whose own report and turn to relay fall due in the same step speaks once, and it is its own report
/// that is said, with the weapon class it names.</item>
/// </list>
/// <para>
/// The layout of <see cref="ReportRelayRulesTests"/>: open flat ground 240 m × 320 m, the reference squad in a row facing
/// north, 3 m apart, from rj at (100, 141) east to t1 at (124, 141), voice range 10 m, so t1's words reach the three
/// members next to it and not rj. One red fighter stands 100 m south of rj, behind the squad, holding fire.
/// </para>
/// </summary>
public class ReportRelayPickTests
{
    private const double VoiceRangeMeters = 10;
    private const double GuessRadius = 40;
    private static readonly Vec2 Leader = new(100, 141);
    private static readonly Vec2 Red = new(100, 41);
    private static readonly Vec2 Guess = Red + new Vec2(30, 0);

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

    /// <summary>
    /// Ten seconds in, t1 holds a guess of red from fire it received five seconds ago, and its report of it is due: the
    /// next step speaks it. Returns the row, and the members that hear t1, the nearest to rj first.
    /// </summary>
    private static (List<Unit> Row, List<Unit> Hearers) T1sGuessIsDue(ScenarioRun sim)
    {
        sim.RunFor(TimeSpan.FromSeconds(10));
        var row = FromTheLeader(sim);
        Assert.Equal("rj", row[0].Id);
        Assert.Equal("t1", row[^1].Id);
        Perceive.FiredUpon(sim.Unit("t1"), "red", Guess, GuessRadius, sim.TimeSeconds - 5);
        sim.Squad("r1").PendingReports.Add(new Squad.SpotReport("t1", "red", Guess, Due: sim.TimeSeconds, IsRelay: false));
        var hearers = row.Where(u => u.Id != "t1" && u.Position.Xy.DistanceTo(row[^1].Position.Xy) <= VoiceRangeMeters).ToList();
        Assert.Equal(3, hearers.Count);
        return (row, hearers);
    }

    [Fact]
    public void A_member_that_keeps_its_sighting_against_a_guess_it_hears_passes_the_news_on_as_the_sighting_it_holds()
    {
        var sim = Row();
        var (row, hearers) = T1sGuessIsDue(sim);
        // Everyone who hears t1 was told earlier that red was seen 50 m from the guess, within the two radii together.
        var seenAt = Guess + new Vec2(-50, 0);
        foreach (var hearer in hearers)
        {
            Perceive.Reported(hearer, "red", seenAt, 20, sim.TimeSeconds - 8, ReportKind.Sighting);
        }

        sim.Step();

        // The hearer nearest rj passes it on, not t1 again.
        var relay = Assert.Single(sim.Squad("r1").PendingReports, r => r.EnemyId == "red");
        Assert.True(relay.IsRelay);
        Assert.Equal(hearers[0].Id, relay.ReporterId);

        sim.RunFor(TimeSpan.FromSeconds(SpecSquad.RelaySeconds + 1));

        // It says the sighting it holds: the next member toward rj, out of t1's range, is told of a sighting there.
        var next = row[row.IndexOf(hearers[0]) - 1];
        var received = sim.Events.OfType<SpotReceived>().FirstOrDefault(e => e.AgentId == next.Id && e.ReporterId == hearers[0].Id);
        Assert.NotNull(received);
        Assert.Equal(seenAt, received.EnemyPosition);
    }

    [Fact]
    public void A_member_whose_heard_contact_fire_replaced_with_its_own_guess_is_not_picked_to_relay_a_report_it_did_not_hear()
    {
        var sim = Row();
        var (row, hearers) = T1sGuessIsDue(sim);
        // The member next to rj, out of t1's range, heard of red three seconds ago; then fire replaced what it heard with
        // its own guess. The news it once heard is newer than t1's guess.
        var guesser = row[1];
        Assert.True(guesser.Position.Xy.DistanceTo(row[^1].Position.Xy) > VoiceRangeMeters, "the layout: it does not hear t1");
        Perceive.Reported(guesser, "red", Red + new Vec2(-80, 0), 20, sim.TimeSeconds - 3, ReportKind.Sighting);
        guesser.HeardNewsAt["red"] = sim.TimeSeconds - 3;
        Perceive.FiredUpon(guesser, "red", Red + new Vec2(-60, 0), GuessRadius, sim.TimeSeconds - 1);

        sim.Step();

        var relay = Assert.Single(sim.Squad("r1").PendingReports, r => r.EnemyId == "red");
        Assert.True(relay.IsRelay);
        Assert.Equal(hearers[0].Id, relay.ReporterId);
    }

    [Fact]
    public void A_member_whose_own_report_and_turn_to_relay_fall_due_together_says_its_own_report_once_with_its_weapon_class()
    {
        var sim = Row();
        var row = FromTheLeader(sim);
        var speaker = row[4];
        Perceive.Observed(speaker, "red", Red, Posture.Standing, sim.TimeSeconds);
        // Its turn to relay was queued first; its own contact report, which names the weapon, falls due in the same step.
        sim.Squad("r1").PendingReports.Add(new Squad.SpotReport(speaker.Id, "red", Red, Due: sim.TimeSeconds, IsRelay: true));
        sim.Squad("r1").PendingReports.Add(
            new Squad.SpotReport(speaker.Id, "red", Red, Due: sim.TimeSeconds, IsRelay: false, Class: WeaponClass.HeavyMachineGun));

        sim.Step();

        Assert.Single(sim.Events.OfType<SpotReported>(), e => e.AgentId == speaker.Id);
        Assert.True(row[3].KnowsHeavyMachineGun, "the member next to the speaker hears which weapon it is");
    }
}
