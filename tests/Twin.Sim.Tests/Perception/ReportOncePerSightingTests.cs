using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Perception;
using Twin.Testing;

namespace Twin.Sim.Tests.Perception;

/// <summary>
/// One draw per sighting (backlog 0015 B4.11), checked on what a speaker says (<see cref="ReportError.Say"/>) while its
/// belief is set directly through <see cref="Perceive"/>, the writer of belief. The speaker says the same position again
/// while its belief stays within <see cref="SpecSpotting.Doctrine"/>'s track report distance (10 m) of where it drew;
/// a belief replaced by anything (tracking, a report, fire) farther than that, or a forgotten enemy, draws anew.
/// </summary>
public class ReportOncePerSightingTests
{
    private static readonly Vec2 Red = new(100, 150);

    private static ScenarioRun Squad() =>
        Scenario.ForSquadSpotting().WithTerrain(TestTerrain.Flat(400)).WithSquad(SpecSquad.Reference(), new Vec2(20, 20)).Build();

    private static Vec2 Say(ScenarioRun sim, string speakerId) =>
        ReportError.Say(sim.Simulation, sim.Unit(speakerId), sim.Unit(speakerId).Belief.ByEnemy["red"]).Position;

    [Fact]
    public void A_speaker_says_the_same_position_again_while_its_belief_stays_within_10_m()
    {
        var sim = Squad();
        Perceive.Observed(sim.Unit("rj"), "red", Red, Posture.Standing, 5);
        var first = Say(sim, "rj");

        Perceive.Observed(sim.Unit("rj"), "red", Red + new Vec2(6, 0), Posture.Standing, 6);

        Assert.Equal(first, Say(sim, "rj"));
    }

    [Fact]
    public void A_belief_replaced_by_a_report_far_off_draws_anew_around_the_new_belief()
    {
        // The case the reviewer found: the speaker's belief moves 100 m without a move report of its own (here a mate's
        // report, then seeing the enemy there). It must not repeat its old words.
        var sim = Squad();
        Perceive.Observed(sim.Unit("rj"), "red", Red, Posture.Standing, 5);
        var first = Say(sim, "rj");
        var moved = Red + new Vec2(100, 0);

        Perceive.Reported(sim.Unit("rj"), "red", moved, 6);
        Perceive.Observed(sim.Unit("rj"), "red", moved, Posture.Standing, 7);
        var second = Say(sim, "rj");

        Assert.NotEqual(first, second);
        var rj = sim.Unit("rj").Position.Xy;
        Assert.InRange(SpecBelief.BearingErrorDegrees(rj, second, moved), 0, SpecBelief.ReportBearingErrorDegrees + 1e-6);
    }

    [Fact]
    public void A_forgotten_enemy_seen_again_at_the_same_place_draws_anew()
    {
        var sim = Squad();
        Perceive.Observed(sim.Unit("rj"), "red", Red, Posture.Standing, 5);
        var first = Say(sim, "rj");

        Perceive.Dropped(sim.Unit("rj"), "red");
        Perceive.Observed(sim.Unit("rj"), "red", Red, Posture.Standing, 6);

        Assert.NotEqual(first, Say(sim, "rj"));
    }

    [Fact]
    public void A_last_seen_enemy_is_said_with_the_words_of_its_sighting()
    {
        var sim = Squad();
        Perceive.Observed(sim.Unit("rj"), "red", Red, Posture.Standing, 5);
        var first = Say(sim, "rj");

        Perceive.LostSight(sim.Unit("rj"), "red", 6);

        Assert.Equal(first, Say(sim, "rj"));
    }

    [Fact]
    public void Each_speaker_draws_its_own_words()
    {
        var sim = Squad();
        Perceive.Observed(sim.Unit("rj"), "red", Red, Posture.Standing, 5);
        Perceive.Observed(sim.Unit("j1"), "red", Red, Posture.Standing, 5);

        Assert.NotEqual(Say(sim, "rj"), Say(sim, "j1"));
    }
}
