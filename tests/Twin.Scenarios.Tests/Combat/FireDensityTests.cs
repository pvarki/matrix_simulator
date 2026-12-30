using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Backlog 0029 part 1 (FD1–FD6, decided 2026-12-30): the better the chance to hit, the denser the fire. Once the fire
/// fight has begun, fire at an enemy too far to hit well only deters: it goes on, but hardly touches the ammunition. Before
/// that nobody opens fire at an enemy that far off. An order to fire overrides both.
/// <para>
/// Blue stands at (50, 100) on flat open ground, alone, under free fire. Its rounds neither hit nor suppress, so red stays
/// as it is and only the range, the posture and the forest differ. The fire fight begins when red, on an order, fires its
/// only round at blue, which is as harmless. Shots are counted from 30 s on, after blue's contact drill.
/// </para>
/// </summary>
public class FireDensityTests
{
    private const double CountFromSeconds = 30;

    private static readonly Vec2 Blue = new(50, 100);
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);
    private static readonly WeaponProfile Rifle = SpecCoverFire.Harmless(SpecShooting.Rifle);

    // Ten times the rounds, so that running low does not thin out the fire being measured.
    private static readonly WeaponProfile PlentyOfRounds = Rifle with { Rounds = 10 * SpecShooting.Rifle.Rounds };

    private static ScenarioRun Range(double redMeters, WeaponProfile weapon, double forestMeters = 0)
    {
        var map = TestMap.Create(widthMeters: 600, heightMeters: 200);
        if (forestMeters > 0)
        {
            map.Fill(TerrainClass.Forest, fromX: Blue.X + 20, fromY: 0, toX: Blue.X + 20 + forestMeters, toY: 200);
        }

        return Scenario.ForCombat()
            .WithCombatRules(SpecDefenceFire.Rules)
            .WithTerrain(map.Build())
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.FreeFire, weapon)
            .WithFighter("red", Blue + new Vec2(redMeters, 0), Side.Red, RulesOfEngagement.HoldFire, Rifle with { Rounds = 1 })
            .Build();
    }

    /// <summary>Red fires its only round at blue and takes <paramref name="posture"/>: the fire fight has begun.</summary>
    private static ScenarioRun BeginTheFireFight(ScenarioRun sim, Posture posture = Posture.Standing)
    {
        sim.Order("red", new FireAt("blue"));
        sim.RunUntil(s => s.ShotsBy("red").Count > 0, TimeSpan.FromSeconds(10), "red fires its round");
        sim.Order("red", new CeaseFire()).Order("red", new SetPosture(posture));
        sim.RunUntil(s => s.TimeSeconds >= CountFromSeconds, TimeSpan.FromSeconds(CountFromSeconds + 1), "blue's drill is over");
        Assert.True(sim.Simulation.CanSee("blue", "red"), "precondition: blue sees red");
        return sim;
    }

    /// <summary>The rounds blue fires at red in <paramref name="duration"/>, once the fire fight has begun.</summary>
    private static int RoundsFired(
        TimeSpan duration, double redMeters, WeaponProfile? weapon = null, Posture posture = Posture.Standing, double forestMeters = 0)
    {
        var sim = BeginTheFireFight(Range(redMeters, weapon ?? PlentyOfRounds, forestMeters), posture);
        var before = sim.ShotsBy("blue").Count;
        sim.RunFor(duration);
        return sim.ShotsBy("blue").Count - before;
    }

    [Fact]
    public void FD1_the_nearer_the_enemy_the_denser_the_fire()
    {
        double[] ranges = [100, 150, 200, 250];

        var rounds = ranges.Select(meters => RoundsFired(FiveMinutes, meters)).ToList();

        for (var i = 1; i < rounds.Count; i++)
        {
            Assert.True(rounds[i] < rounds[i - 1],
                $"rounds in five minutes at {string.Join(", ", ranges)} m: {string.Join(", ", rounds)}; each should be fewer than the one before");
        }
    }

    [Fact]
    public void FD1_a_prone_enemy_draws_less_fire_than_a_standing_one()
    {
        var standing = RoundsFired(FiveMinutes, redMeters: 150);
        var prone = RoundsFired(FiveMinutes, redMeters: 150, posture: Posture.Prone);

        // Lying prone cuts the chance to hit to 0.4.
        Assert.True(prone < standing, $"prone {prone} rounds, standing {standing}");
    }

    [Fact]
    public void FD1_an_enemy_seen_through_forest_draws_less_than_half_the_fire_of_one_in_the_open()
    {
        var open = RoundsFired(FiveMinutes, redMeters: 100);
        var forest = RoundsFired(FiveMinutes, redMeters: 100, forestMeters: 30);

        // 30 m of forest cuts the chance to hit to 0.3.
        Assert.True(forest > 0 && forest < open / 2.0, $"through forest {forest} rounds, in the open {open}");
    }

    [Fact]
    public void FD2_at_an_enemy_fifty_meters_away_a_soldier_fires_at_nearly_its_weapons_rate()
    {
        var rounds = RoundsFired(FiveMinutes, redMeters: 50);

        var fullRate = FiveMinutes.TotalSeconds / Rifle.SecondsPerShot;
        Assert.True(rounds >= SpecDefenceFire.NearRateShare * fullRate, $"{rounds} rounds in five minutes; the full rate is {fullRate}");
    }

    [Fact]
    public void FD3_once_the_fire_fight_has_begun_a_soldier_only_deters_an_enemy_three_hundred_meters_away()
    {
        var rounds = RoundsFired(TenMinutes, redMeters: 300, Rifle);

        Assert.InRange(rounds, SpecDefenceFire.DeterrentRoundsMin, SpecDefenceFire.DeterrentRoundsMax);
    }

    [Fact]
    public void FD4_before_the_fire_fight_a_soldier_does_not_open_fire_at_an_enemy_three_hundred_meters_away()
    {
        var sim = Range(redMeters: 300, Rifle);
        Assert.True(sim.Simulation.CanSee("blue", "red"), "precondition: blue sees red");

        sim.RunFor(FiveMinutes);

        Assert.Empty(sim.ShotsBy("blue"));
    }

    [Fact]
    public void FD4_a_soldier_opens_fire_at_an_enemy_one_hundred_and_fifty_meters_away()
    {
        var sim = Range(redMeters: 150, Rifle);

        sim.RunUntil(s => s.ShotsBy("blue").Count > 0, TimeSpan.FromSeconds(10), "blue opens fire on its own");
    }

    [Fact]
    public void FD5_on_an_order_a_soldier_fires_at_its_weapons_rate_at_an_enemy_three_hundred_meters_away()
    {
        var sim = Range(redMeters: 300, Rifle).Order("blue", new FireAt("red"));

        sim.RunFor(TimeSpan.FromMinutes(2));

        // One shot every 2 s: 60 in two minutes, give or take one at either end.
        Assert.InRange(sim.ShotsBy("blue").Count, 58, 61);
    }

    [Fact]
    public void FD6_ten_minutes_of_fire_at_two_hundred_meters_leave_a_rifleman_half_its_rounds()
    {
        var sim = BeginTheFireFight(Range(redMeters: 200, Rifle), Posture.Crouching);

        sim.RunFor(TenMinutes);

        var left = sim.Unit("blue").RoundsLeft;
        Assert.True(left >= Rifle.Rounds / 2, $"{left} of {Rifle.Rounds} rounds left");
    }
}
