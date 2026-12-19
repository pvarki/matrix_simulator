using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Backlog 0015 B4, from the review of PR #104 (Hugo, 2026-12-19): a sighting beats a guess from fire. A report says
/// whether it is a sighting or a guess, and a mate's sighting is news to a member that only guesses where its attacker
/// is, however new that guess is: the guess is set anew at every shot, so by its time alone it would always win.
/// <para>
/// Open flat ground 240 m × 320 m. The reference squad stands in a row facing north, 3 m apart, from rj at (100, 141)
/// east to t1 at (124, 141), with a voice range of 10 m. One red fighter stands 100 m south of rj, behind the squad,
/// and fires at rj with a rifle that never hits. Nobody in the squad looks south but t1, which is ordered to.
/// </para>
/// </summary>
public class SightingBeatsFireGuessTests
{
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);
    private static readonly Vec2 Leader = new(100, 141);
    private static readonly Vec2 Red = new(100, 41);

    [Fact]
    public void B4_a_leader_under_fire_that_only_guesses_where_its_attacker_is_learns_of_it_from_a_mate_that_sees_it()
    {
        var sim = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine with { VoiceRangeMeters = 10 })
            .WithCombatRules(SpecBelief.Rules)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 320).Build())
            .WithSquad(SpecSquad.Reference(), Leader)
            .WithFighter("red", Red, Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .Build()
            .Order("red", new Watch(Leader - Red))
            .Order("t1", new Watch(Red - Leader));
        sim.RunUntil(s => s.Simulation.KnowsOf("red", "rj"), OneMinute, "red spots rj");
        sim.Order("red", new FireAt("rj"));

        // t1 spots red and reports it; rj, 24 m away, does not hear t1 and has only its guess from the shots.
        sim.RunUntil(s => s.ReportsOf("red").Count > 0, OneMinute, "t1 reports red");
        Assert.Equal("t1", sim.ReportsOf("red")[0].AgentId);
        Assert.True(SpecTracking.Contact(sim, "rj", "red") is { Source: ContactSource.FiredUpon }, "the layout: rj only guesses where red is");

        // The sighting is passed on to rj while red keeps firing at it.
        sim.RunFor(TimeSpan.FromSeconds(30));

        var known = SpecTracking.Contact(sim, "rj", "red")!;
        Assert.True(known.Source != ContactSource.FiredUpon,
            $"rj still only guesses where red is ({known.Position}, {known.Position.DistanceTo(Red):0.#} m off), " +
            $"{sim.TimeSeconds - sim.ReportsOf("red")[0].Time:0.#} s after t1 reported it; reports of red: " +
            string.Join(", ", sim.ReportsOf("red").Select(r => $"{r.AgentId} t={r.Time:0.#}")));
    }
}
