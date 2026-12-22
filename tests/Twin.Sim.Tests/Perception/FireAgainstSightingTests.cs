using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Perception;
using Twin.Testing;

namespace Twin.Sim.Tests.Perception;

/// <summary>
/// Fire received against a sighting (backlog 0015 B4, review of PR #104; Hugo, 2026-12-19). A fighter that has seen an
/// enemy and is then fired on by it, without seeing it, keeps the position it saw while the shot can have come from
/// there: while that position is within the guess's radius, which is the farthest the guess can lie from the shooter
/// (<see cref="SpecBelief.FiredUponRadius"/>). A shot that cannot have come from there replaces it with the guess.
/// Checked on <see cref="ContactAgeing.FiredUpon"/> with the belief set directly through <see cref="Perceive"/>.
/// <para>
/// Open flat ground 400 m × 400 m: blue at (20, 20), red 200 m east of it at (220, 20), in the open, so the guess has
/// the smaller error of an open line: its radius is about 49 m.
/// </para>
/// </summary>
public class FireAgainstSightingTests
{
    private static readonly Vec2 Blue = new(20, 20);
    private static readonly Vec2 Red = new(220, 20);

    private static ScenarioRun Pair() =>
        Scenario.ForCombat().WithCombatRules(SpecBelief.Rules).WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 400).Build())
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", Red, Side.Red, RulesOfEngagement.HoldFire)
            .Build();

    private static Contact LastSeenAt(ScenarioRun sim, Vec2 position)
    {
        Perceive.Observed(sim.Unit("blue"), "red", position, Posture.Standing, 5);
        Perceive.LostSight(sim.Unit("blue"), "red", 6);
        return sim.Unit("blue").Belief.ByEnemy["red"];
    }

    [Fact]
    public void Fire_from_where_the_fighter_last_saw_the_enemy_keeps_the_position_it_saw()
    {
        var sim = Pair();
        var seen = LastSeenAt(sim, Red);

        // Fifty shots, each with its own draw: none of them can have come from anywhere else.
        for (var shot = 0; shot < 50; shot++)
        {
            ContactAgeing.FiredUpon(sim.Simulation, sim.Unit("blue"), sim.Unit("red"));
        }

        var known = sim.Unit("blue").Belief.ByEnemy["red"];
        Assert.Equal(ContactSource.LastSeen, known.Source);
        Assert.Equal(seen.Position, known.Position);
    }

    [Fact]
    public void Fire_that_cannot_have_come_from_where_the_fighter_last_saw_the_enemy_replaces_it_with_the_guess()
    {
        // Blue last saw red 200 m north of itself, about 283 m from where red fires now: far outside any guess's radius.
        var sim = Pair();
        var seenAt = new Vec2(20, 220);
        LastSeenAt(sim, seenAt);
        var radius = SpecBelief.FiredUponRadius(Red.DistanceTo(Blue), openLine: true);
        Assert.True(seenAt.DistanceTo(Red) > 2 * radius, "the layout: far outside the radius of any guess");

        ContactAgeing.FiredUpon(sim.Simulation, sim.Unit("blue"), sim.Unit("red"));

        var known = sim.Unit("blue").Belief.ByEnemy["red"];
        Assert.Equal(ContactSource.FiredUpon, known.Source);
        Assert.True(known.Position.DistanceTo(Red) <= radius + 1e-6,
            $"the guess, {known.Position}, is {known.Position.DistanceTo(Red):0.#} m from red; its radius is {radius:0.#} m");
        Assert.Equal(radius, known.Radius, 6);
    }
}
