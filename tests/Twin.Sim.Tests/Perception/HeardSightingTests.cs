using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Perception;
using Twin.Testing;

namespace Twin.Sim.Tests.Perception;

/// <summary>
/// What a fighter heard of an enemy, against fire it then receives from it (backlog 0015 B4, review of PR #104; Hugo,
/// 2026-12-19). A report says whether it is a sighting or a guess from fire, and the hearer remembers which. A sighting
/// it heard is kept while the shot can have come from there: while the heard position is within the guess's radius plus
/// its own radius of the guess. Fire that cannot have come from there replaces it with the guess, and a guess it heard
/// is always replaced. The same rule for a fighter's own last sighting is in <see cref="FireAgainstSightingTests"/>.
/// Checked on <see cref="ContactAgeing.FiredUpon"/> with the belief set directly through <see cref="Perceive"/>.
/// <para>
/// Open flat ground 400 m × 400 m: blue at (20, 20), red 200 m east of it at (220, 20), in the open, so a guess lies at
/// most about 49 m from red (<see cref="SpecBelief.FiredUponRadius"/> over an open line).
/// </para>
/// </summary>
public class HeardSightingTests
{
    private const double HeardRadius = 20;
    private static readonly Vec2 Blue = new(20, 20);
    private static readonly Vec2 Red = new(220, 20);

    private static ScenarioRun Pair() =>
        Scenario.ForCombat().WithCombatRules(SpecBelief.Rules).WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 400).Build())
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", Red, Side.Red, RulesOfEngagement.HoldFire)
            .Build();

    private static Contact Heard(ScenarioRun sim, Vec2 position, ReportKind kind)
    {
        Perceive.Reported(sim.Unit("blue"), "red", position, HeardRadius, 5, kind);
        return sim.Unit("blue").Belief.ByEnemy["red"];
    }

    [Fact]
    public void Fire_from_where_a_heard_sighting_can_lie_keeps_what_the_fighter_heard()
    {
        // Blue was told red is 15 m from where it is: inside the report's own radius, so every guess is within the two
        // radii together of the heard position.
        var sim = Pair();
        var heard = Heard(sim, Red + new Vec2(15, 0), ReportKind.Sighting);

        for (var shot = 0; shot < 50; shot++)
        {
            ContactAgeing.FiredUpon(sim.Simulation, sim.Unit("blue"), sim.Unit("red"));
        }

        Assert.Equal(heard, sim.Unit("blue").Belief.ByEnemy["red"]);
        // Nothing changed, so nothing is logged: the replay rebuilds a fired-upon contact from every FiredUpon event.
        Assert.DoesNotContain(sim.Events, e => e is FiredUpon);
    }

    [Fact]
    public void Fire_that_cannot_have_come_from_a_heard_sighting_replaces_it_with_the_guess()
    {
        // Blue was told red is 200 m north of blue, about 283 m from where red fires: far outside both radii together.
        var sim = Pair();
        var heardAt = new Vec2(20, 220);
        Heard(sim, heardAt, ReportKind.Sighting);
        var radius = SpecBelief.FiredUponRadius(Red.DistanceTo(Blue), openLine: true);
        Assert.True(heardAt.DistanceTo(Red) > (2 * radius) + HeardRadius, "the layout: far outside the guess's and the report's radius");

        ContactAgeing.FiredUpon(sim.Simulation, sim.Unit("blue"), sim.Unit("red"));

        var known = sim.Unit("blue").Belief.ByEnemy["red"];
        Assert.Equal(ContactSource.FiredUpon, known.Source);
        Assert.True(known.Position.DistanceTo(Red) <= radius + 1e-6,
            $"the guess, {known.Position}, is {known.Position.DistanceTo(Red):0.#} m from red; its radius is {radius:0.#} m");
    }

    [Fact]
    public void Fire_replaces_a_guess_the_fighter_heard_with_its_own_guess()
    {
        // A mate's guess from fire is no sighting: blue's own guess from the shot it receives replaces it, also when the
        // heard guess is exactly where red is.
        var sim = Pair();
        Heard(sim, Red, ReportKind.Guess);

        ContactAgeing.FiredUpon(sim.Simulation, sim.Unit("blue"), sim.Unit("red"));

        Assert.Equal(ContactSource.FiredUpon, sim.Unit("blue").Belief.ByEnemy["red"].Source);
    }

    [Fact]
    public void A_forgotten_enemy_leaves_nothing_heard_of_it()
    {
        // The news time and the kind of what a unit heard go with the contact: an enemy met again is not judged by a
        // report of the one it forgot (review of PR #104).
        var sim = Pair();
        Heard(sim, Red, ReportKind.Guess);
        sim.Unit("blue").HeardNewsAt["red"] = 5;

        Perceive.Dropped(sim.Unit("blue"), "red");

        Assert.False(sim.Unit("blue").HeardNewsAt.ContainsKey("red"), "the news time of the forgotten report is still there");
        Assert.False(sim.Unit("blue").HeardKind.ContainsKey("red"), "the kind of the forgotten report is still there");
    }
}
