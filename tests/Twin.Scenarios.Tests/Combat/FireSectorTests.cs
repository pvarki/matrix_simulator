using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Never fire past one's own (backlog 0003 LF, re-specified by backlog 0024 on 2026-12-17). Only living own fighters in
/// front of the shooter count, by how far they stand to the side of the line of fire: less than 1 m to the side they stop
/// the shot, 2 m or more to the side they do not matter at all (decided 2026-12-17, follow-up the same day). This holds
/// whatever the reason for the shot: an order, a rule of engagement or the drill. (From 1 m to 2 m a team-mate lowers a
/// target's score; an order fires past it. <see cref="TargetScoringFollowUpTests"/> covers that band.) Until 0024 the
/// rule was a 30° sector either side of the muzzle, so a friend well to the side blocked fire too.
/// Blue at (21, 101) and red 100 m east; blue-2 is the team-mate.
/// </summary>
public class FireSectorTests
{
    private static readonly Vec2 Blue = new(21, 101);
    private static readonly Vec2 Red = new(121, 101);

    private static Vec2 At(double degrees, double meters) =>
        Blue + new Vec2(Math.Cos(degrees * Math.PI / 180) * meters, Math.Sin(degrees * Math.PI / 180) * meters);

    // Blue engages red either under free fire or on a FireAt order; red holds fire.
    private static ScenarioRun BlueEngagesRed(Vec2 friend, bool fireAtOrder)
    {
        var sim = Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 300, heightMeters: 200).Build())
            .WithFighter("blue", Blue, Side.Blue, fireAtOrder ? RulesOfEngagement.HoldFire : RulesOfEngagement.FreeFire)
            .WithFighter("blue-2", friend, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", Red, Side.Red, RulesOfEngagement.HoldFire)
            .Build();
        return fireAtOrder ? sim.Order("blue", new FireAt("red")) : sim;
    }

    /// <summary>How far <paramref name="friend"/> stands to the side of the line from blue to red, in meters.</summary>
    private static double Sideways(Vec2 friend) => Math.Abs(friend.Y - Blue.Y);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LF1_no_shot_is_fired_past_a_living_own_fighter_on_the_line_of_fire(bool fireAtOrder)
    {
        var sim = BlueEngagesRed(friend: At(0, 50), fireAtOrder);

        sim.RunFor(TimeSpan.FromSeconds(30));

        Assert.True(sim.Simulation.CanSee("blue", "red"), "precondition: blue sees red");
        Assert.Empty(sim.ShotsBy("blue"));
    }

    // 3° at 50 m is 2.6 m to the side: just past 2 m, not exactly on it, which floating point could not tell apart. 25° is
    // the friend of the old LF1 and 29.5° the old sector's inner edge: both used to block fire.
    [Theory]
    [InlineData(3, 50, true)]
    [InlineData(-3, 50, true)]
    [InlineData(3, 50, false)]
    [InlineData(25, 50, true)]
    [InlineData(25, 50, false)]
    [InlineData(-29.5, 50, true)]
    public void LF1_a_friend_two_meters_or_more_to_the_side_of_the_line_of_fire_does_not_block_it(
        double degrees, double meters, bool fireAtOrder)
    {
        var friend = At(degrees, meters);
        var sim = BlueEngagesRed(friend, fireAtOrder);

        sim.RunFor(TimeSpan.FromSeconds(10));

        Assert.True(Sideways(friend) >= 2, $"precondition: blue-2 stands {Sideways(friend):0.##} m to the side");
        Assert.NotEmpty(sim.ShotsBy("blue"));
    }

    [Fact]
    public void LF2_a_living_friend_on_the_line_beyond_the_target_also_blocks_fire()
    {
        // Rounds that miss fly on: a friend behind the target, within the weapon's range, is in front of the shooter too.
        var sim = BlueEngagesRed(friend: At(0, 150), fireAtOrder: true);

        sim.RunFor(TimeSpan.FromSeconds(30));

        Assert.Empty(sim.ShotsBy("blue"));
    }

    [Theory]
    [InlineData(35, 50)]
    [InlineData(-35, 50)]
    [InlineData(180, 10)]
    public void LF3_a_friend_far_to_the_side_or_behind_the_shooter_does_not_block(double degrees, double meters)
    {
        var sim = BlueEngagesRed(friend: At(degrees, meters), fireAtOrder: true);

        sim.RunFor(TimeSpan.FromSeconds(10));

        Assert.NotEmpty(sim.ShotsBy("blue"));
    }

    [Fact]
    public void LF3_a_friend_beyond_the_weapons_range_does_not()
    {
        // Rounds do not reach past 600 m, so a friend there is safe.
        var sim = Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 700, heightMeters: 40).Build())
            .WithFighter("blue", new Vec2(11, 21), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", new Vec2(111, 21), Side.Red, RulesOfEngagement.HoldFire)
            .WithFighter("blue-2", new Vec2(631, 21), Side.Blue, RulesOfEngagement.HoldFire)
            .Build()
            .Order("blue", new FireAt("red"));

        sim.RunFor(TimeSpan.FromSeconds(10));

        Assert.NotEmpty(sim.ShotsBy("blue"));
    }

    [Fact]
    public void LF4_the_shooter_fires_once_the_friend_is_one_meter_off_the_line()
    {
        // Blue-2 lies on the line 40 m out and crawls north, off the line: slowly, so it is between 1 m and 2 m off the line
        // for several ticks. A FireAt order fires as soon as the friend no longer blocks the shot: more than 1 m to the side
        // (follow-up of 2026-12-17; until then 2 m).
        var sim = BlueEngagesRed(friend: Blue + new Vec2(40, 0), fireAtOrder: true)
            .Order("blue-2", new SetPosture(Posture.Prone))
            .RunFor(TimeSpan.FromSeconds(1.5))
            .Order("blue-2", new MoveTo(Blue + new Vec2(40, 90)));

        sim.RunUntil(s => s.ShotsBy("blue").Any(), TimeSpan.FromMinutes(2), "blue fires");

        // The first tick after which blue-2 is more than 1 m off the line. Blue fires on that tick or the next at the
        // latest, and never while blue-2 is still within 1 m of the line.
        var first = sim.ShotsBy("blue")[0];
        var cleared = Enumerable.Range(0, sim.Trail("blue-2").Count)
            .Select(i => (double?)(i * SpecV01.DtSeconds))
            .FirstOrDefault(t => Sideways(sim.PositionAt("blue-2", t!.Value)) > 1);
        Assert.True(cleared is not null, "blue-2 never got 1 m off the line");
        Assert.True(Sideways(sim.PositionAt("blue-2", first.Time)) > 1,
            $"blue fired at t={first.Time} with blue-2 {Sideways(sim.PositionAt("blue-2", first.Time)):0.##} m off the line");
        Assert.True(Sideways(sim.PositionAt("blue-2", first.Time)) < 2, "blue waited until blue-2 was 2 m off the line");
        Assert.True(first.Time <= cleared.Value + SpecV01.DtSeconds,
            $"blue first fired at t={first.Time}, though blue-2 was more than 1 m off the line at t={cleared.Value}");
    }
}
