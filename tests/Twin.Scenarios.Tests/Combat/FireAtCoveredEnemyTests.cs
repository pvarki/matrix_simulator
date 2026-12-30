using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Backlog 0029 part 1, denser fire (decided 2026-12-30): a platoon's attack on a squad should take about half a normal load
/// of ammunition. So forest, a pit or a low posture thin out the fire (<see cref="FireDensityTests"/>), but far less than the
/// same loss of hit chance by distance does.
/// <para>Blue stands at (50, 100) on flat ground under free fire, alone; red holds fire. Blue's rounds do no harm.</para>
/// </summary>
public class FireAtCoveredEnemyTests
{
    private static readonly Vec2 Blue = new(50, 100);
    private static readonly WeaponProfile Rifle =
        SpecCoverFire.Harmless(SpecShooting.Rifle) with { Rounds = 10 * SpecShooting.Rifle.Rounds };

    /// <summary>The rounds blue fires in ten minutes at red, standing <paramref name="redMeters"/> off.</summary>
    private static int Rounds(double redMeters, double forestMeters = 0, bool pit = false)
    {
        var map = TestMap.Create(widthMeters: 600, heightMeters: 200);
        if (forestMeters > 0)
        {
            map.Fill(TerrainClass.Forest, fromX: Blue.X + 10, fromY: 0, toX: Blue.X + 10 + forestMeters, toY: 200);
        }

        var red = Blue + new Vec2(redMeters, 0);
        var scenario = Scenario.ForCombat()
            .WithCombatRules(SpecDefenceFire.Rules)
            .WithTerrain(map.Build())
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.FreeFire, Rifle)
            .WithFighter("red", red, Side.Red, RulesOfEngagement.HoldFire, Rifle);
        var sim = (pit ? scenario.WithPit(red, TimeSpan.FromHours(3)) : scenario).Build();
        sim.RunFor(TimeSpan.FromMinutes(10));
        return sim.ShotsBy("blue").Count;
    }

    [Fact]
    public void An_enemy_behind_thirty_meters_of_forest_draws_at_least_a_third_of_the_fire_of_one_in_the_open()
    {
        var (forest, open) = (Rounds(redMeters: 100, forestMeters: 30), Rounds(redMeters: 100));

        Assert.True(forest >= open / 3.0, $"through forest {forest} rounds, in the open {open}");
    }

    [Fact]
    public void A_dug_in_enemy_eighty_meters_away_draws_a_round_a_minute_or_more()
    {
        var rounds = Rounds(redMeters: 80, pit: true);

        Assert.True(rounds >= 10, $"{rounds} rounds in ten minutes");
    }
}
