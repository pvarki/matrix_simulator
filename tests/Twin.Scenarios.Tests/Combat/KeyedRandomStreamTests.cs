using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Keyed random streams (backlog 0015 R1, ADR 0018): every agent draws from its own streams, so what happens elsewhere
/// on the map does not change its luck. Two duels on one map, 900 m apart: farther than a rifle reaches (600 m), so
/// neither pair can engage the other.
/// </summary>
public class KeyedRandomStreamTests
{
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);

    private static ScenarioRun Duels(bool withSecondDuel)
    {
        var scenario = Scenario.ForCombat()
            .WithSeed(1)
            .WithTerrain(TestMap.Create(widthMeters: 200, heightMeters: 1000).Build())
            .WithFighter("blue", new Vec2(21, 21), Side.Blue, RulesOfEngagement.FreeFire)
            .WithFighter("red", new Vec2(171, 21), Side.Red, RulesOfEngagement.FreeFire);
        if (withSecondDuel)
        {
            scenario = scenario
                .WithFighter("blue2", new Vec2(21, 921), Side.Blue, RulesOfEngagement.FreeFire)
                .WithFighter("red2", new Vec2(171, 921), Side.Red, RulesOfEngagement.FreeFire);
        }

        return scenario.Build().RunFor(FiveMinutes);
    }

    private static List<(double Time, string Target, bool Hit)> Shots(ScenarioRun sim, string shooterId) =>
        sim.ShotsBy(shooterId).Select(s => (s.Time, s.TargetId, s.Hit)).ToList();

    [Fact]
    public void R1_2_a_second_fire_fight_far_away_does_not_change_the_first_fights_hits()
    {
        // With one shared generator the second duel's rolls interleave with the first duel's, so the first duel's hits
        // change. With a stream per shooter they cannot.
        var alone = Duels(withSecondDuel: false);
        var withOther = Duels(withSecondDuel: true);

        Assert.True(alone.ShotsBy("blue").Count + alone.ShotsBy("red").Count > 0, "precondition: the first duel fires");
        Assert.True(withOther.ShotsBy("blue2").Count + withOther.ShotsBy("red2").Count > 0, "precondition: the second duel fires");
        Assert.Equal(Shots(alone, "blue"), Shots(withOther, "blue"));
        Assert.Equal(Shots(alone, "red"), Shots(withOther, "red"));
    }
}
