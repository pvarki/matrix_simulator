using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Target scoring (backlog 0024, decided 2026-12-17). For free fire, fire-area fire and machine-gun cover fire a soldier
/// scores every enemy it may engage, hit chance × closeness × ammunition × friendly factor × sector bonus, and fires at
/// the best one if its score reaches a firing threshold; otherwise it holds fire. Closeness is 50 m / max(distance, 5 m);
/// ammunition is rounds left / rounds carried (no hard reserve any more); the sector bonus is 3 inside the soldier's fire
/// area and 1 outside it (enemies outside it can be shot); the friendly factor counts only living own soldiers in front,
/// falling from 1 at 2 m or more sideways off the line of fire to 0 on it, and an enemy closer than 10 m is shot whatever
/// the team-mates. The threshold is tunable: these tests pin behaviour, not its value.
/// <para>
/// Blue stands at (50, 100) on open flat ground under free fire, alone (no squad); every red holds fire. Observation is
/// off (<see cref="SpecShooting.Rules"/>), so blue knows every enemy it sees at once.
/// </para>
/// </summary>
public class TargetScoringTests
{
    private static readonly Vec2 Blue = new(50, 100);
    private static readonly Vec2 North = new(0, 1);
    private static readonly TimeSpan TenSeconds = TimeSpan.FromSeconds(10);

    // Rifle: 150 rounds carried. 15 left is 10 %, below the old reserve of 20 % (30 rounds).
    private const int FewRounds = 15;

    // A fire area 60° wide, centred north: an enemy due east is outside it.
    private const double AreaWidthDegrees = 60;

    private static Scenario Blues(double mapWidth = 400, double mapHeight = 200) =>
        Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: mapWidth, heightMeters: mapHeight).Build())
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.FreeFire);

    private static void AssertSees(ScenarioRun sim, string target) =>
        Assert.True(sim.Simulation.CanSee("blue", target), $"precondition: blue sees {target}");

    private static void AssertOutsideFireArea(ScenarioRun sim, string target) =>
        Assert.False(sim.Unit("blue").FireArea!.Covers(sim.Unit(target).Position.Xy - Blue), $"precondition: {target} is outside blue's fire area");

    private static void AssertInsideFireArea(ScenarioRun sim, string target) =>
        Assert.True(sim.Unit("blue").FireArea!.Covers(sim.Unit(target).Position.Xy - Blue), $"precondition: {target} is inside blue's fire area");

    [Fact]
    public void A_soldier_low_on_ammunition_still_fires_at_a_close_enemy_outside_its_fire_area()
    {
        var sim = Blues()
            .WithRoundsLeft("blue", FewRounds)
            .WithFireArea("blue", North, AreaWidthDegrees)
            .WithFighter("red", Blue + new Vec2(20, 0), Side.Red, RulesOfEngagement.HoldFire)
            .Build();

        sim.RunFor(TenSeconds);

        AssertSees(sim, "red");
        AssertOutsideFireArea(sim, "red");
        Assert.Contains(sim.ShotsBy("blue"), s => s.TargetId == "red");
    }

    [Fact]
    public void A_soldier_low_on_ammunition_does_not_fire_at_a_far_enemy()
    {
        var sim = Blues()
            .WithRoundsLeft("blue", FewRounds)
            .WithFighter("red", Blue + new Vec2(300, 0), Side.Red, RulesOfEngagement.HoldFire)
            .Build();

        sim.RunFor(TimeSpan.FromSeconds(30));

        AssertSees(sim, "red");
        Assert.Empty(sim.ShotsBy("blue"));
    }

    [Fact]
    public void Of_two_enemies_at_the_same_distance_a_soldier_fires_first_at_the_one_in_its_fire_area()
    {
        // red-1 sorts first by id, so a tie broken by id alone would pick the one outside the area.
        var sim = Blues()
            .WithFireArea("blue", North, AreaWidthDegrees)
            .WithFighter("red-1", Blue + new Vec2(100, 0), Side.Red, RulesOfEngagement.HoldFire)
            .WithFighter("red-2", Blue + new Vec2(0, 100), Side.Red, RulesOfEngagement.HoldFire)
            .Build();

        var first = sim.RunUntilNextShot("blue", TenSeconds);

        AssertSees(sim, "red-1");
        AssertOutsideFireArea(sim, "red-1");
        AssertInsideFireArea(sim, "red-2");
        Assert.Equal("red-2", first.TargetId);
    }

    [Fact]
    public void A_much_closer_enemy_outside_the_fire_area_beats_a_far_one_inside_it()
    {
        var sim = Blues(mapHeight: 450)
            .WithFireArea("blue", North, AreaWidthDegrees)
            .WithFighter("red-near", Blue + new Vec2(20, 0), Side.Red, RulesOfEngagement.HoldFire)
            .WithFighter("red-far", Blue + new Vec2(0, 300), Side.Red, RulesOfEngagement.HoldFire)
            .Build();

        var first = sim.RunUntilNextShot("blue", TenSeconds);

        AssertSees(sim, "red-near");
        AssertSees(sim, "red-far");
        AssertOutsideFireArea(sim, "red-near");
        AssertInsideFireArea(sim, "red-far");
        Assert.Equal("red-near", first.TargetId);
    }

    [Fact]
    public void A_living_team_mate_just_in_front_on_the_line_of_fire_stops_a_shot_at_an_enemy_fifty_meters_away()
    {
        var sim = Blues()
            .WithFighter("blue-2", Blue + new Vec2(1, 0), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", Blue + new Vec2(50, 0), Side.Red, RulesOfEngagement.HoldFire)
            .Build();

        sim.RunFor(TimeSpan.FromSeconds(30));

        AssertSees(sim, "red");
        Assert.Empty(sim.ShotsBy("blue"));
    }

    [Fact]
    public void An_enemy_closer_than_ten_meters_is_shot_past_a_living_team_mate_on_the_line_of_fire()
    {
        var sim = Blues()
            .WithFighter("blue-2", Blue + new Vec2(1, 0), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", Blue + new Vec2(8, 0), Side.Red, RulesOfEngagement.HoldFire)
            .Build();

        sim.RunFor(TenSeconds);

        AssertSees(sim, "red");
        Assert.Contains(sim.ShotsBy("blue"), s => s.TargetId == "red");
    }

    [Fact]
    public void A_dead_team_mate_on_the_line_of_fire_does_not_stop_the_shot()
    {
        // Blue-2 stands on the line to red, halfway. Red-2, 30 m north of blue-2, puts it out of action: its first round
        // hits and pins it; prone, it is a smaller target, so the second hit may take a few rounds. A building between blue
        // and red-2 hides red-2 from blue, so red is the only enemy blue could fire at. Red is 40° off red-2's line to
        // blue-2, outside red-2's own fire sector.
        var mate = Blue + new Vec2(25, 0);
        var world = TestMap.Create(widthMeters: 400, heightMeters: 200)
            .Fill(TerrainClass.Building, fromX: 55, fromY: 108, toX: 69, toY: 128)
            .Build();
        var sim = Scenario.ForCombat()
            .WithTerrain(world)
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.FreeFire)
            .WithFighter("blue-2", mate, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", Blue + new Vec2(50, 0), Side.Red, RulesOfEngagement.HoldFire)
            .WithFighter("red-2", mate + new Vec2(0, 30), Side.Red, RulesOfEngagement.HoldFire,
                SpecShooting.Rifle with { HitProbabilityAtZero = 1, HitFalloffMeters = 1e9, Rounds = 10 })
            .Build()
            .Order("red-2", new FireAt("blue-2"));

        sim.RunUntil(s => s.Unit("blue-2").Health == Health.OutOfAction, TimeSpan.FromMinutes(1), "blue-2 out of action");
        var fallen = sim.TimeSeconds;
        sim.RunFor(TimeSpan.FromSeconds(30));

        AssertSees(sim, "red");
        Assert.False(sim.Simulation.CanSee("blue", "red-2"), "precondition: the building hides red-2 from blue");
        Assert.Contains(sim.ShotsBy("blue"), s => s.TargetId == "red" && s.Time > fallen);
    }

    [Fact]
    public void A_living_team_mate_fifteen_degrees_off_the_line_at_fifty_meters_does_not_change_the_fire()
    {
        // 15° off at 50 m is about 13 m sideways from the line of fire: well past the 2 m at which a team-mate stops
        // counting. Blue fires exactly as it does with nobody there.
        var mate = Blue + new Vec2(Math.Cos(15 * Math.PI / 180) * 50, Math.Sin(15 * Math.PI / 180) * 50);
        ScenarioRun Run(bool withMate)
        {
            var scenario = Blues();
            if (withMate)
            {
                scenario.WithFighter("blue-2", mate, Side.Blue, RulesOfEngagement.HoldFire);
            }

            return scenario.WithFighter("red", Blue + new Vec2(100, 0), Side.Red, RulesOfEngagement.HoldFire).Build()
                .RunFor(TimeSpan.FromSeconds(20));
        }

        var alone = Run(withMate: false);
        var withMate = Run(withMate: true);

        AssertSees(withMate, "red");
        Assert.NotEmpty(alone.ShotsBy("blue"));
        Assert.Equal(alone.ShotsBy("blue").Select(s => s.Time), withMate.ShotsBy("blue").Select(s => s.Time));
    }
}
