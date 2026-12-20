using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Target scoring, the user's follow-up decisions of 2026-12-17 (backlog 0024, D1–D3), on top of
/// <see cref="TargetScoringTests"/>.
/// <list type="bullet">
/// <item>D1: the ammunition factor is the cube of the share of rounds left, (rounds left / rounds carried)³. An enemy
/// within 25 m ignores it (factor 1): it is shot down to the last round. No hard reserve anywhere.</item>
/// <item>D2: return fire at attackers (the drill's snap shots and return fire included) and machine-gun cover fire are
/// scored the same way, against a bar about a tenth of the firing threshold: with rounds to spare a far attacker still gets
/// snap shots, but the last rounds are kept for close enemies. An attacker that clears that bar comes before any other
/// enemy.</item>
/// <item>D3: for every shot, ordered or not, a living own fighter in front less than 1 m to the side of the line of fire
/// blocks it; from 1 m to 2 m the friendly factor rises from 0 to 1. Fallen fighters never count. An enemy closer than
/// 10 m is shot whatever the friends. A <c>FireAt</c> order is not scored: it fires whenever the factor is above 0.</item>
/// </list>
/// The machine-gun cover fire of D2 is <see cref="Squad.CoverFireTests.Cover_fire_at_a_far_zone_stops_before_the_last_rounds"/>,
/// which needs a squad's bound.
/// <para>
/// Blue stands at (50, 100) on open flat ground, alone (no squad), with the rifle (150 rounds, P(hit) = 0.6 · exp(−d / 150 m));
/// every red holds fire unless a test orders it to fire. Observation is off (<see cref="SpecShooting.Rules"/>), so blue
/// knows every enemy it sees at once. The thresholds are tunable: each distance below sits well inside the window the
/// decisions leave, not on its edge.
/// </para>
/// </summary>
public class TargetScoringFollowUpTests
{
    private static readonly Vec2 Blue = new(50, 100);
    private static readonly TimeSpan TenSeconds = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ThirtySeconds = TimeSpan.FromSeconds(30);

    // 75 of 150 rounds: half, so the ammunition factor is 1/8 (it was 1/2 before the follow-up).
    private const int HalfRounds = 75;

    // 15 of 150 rounds: a tenth, so the ammunition factor is 1/1000.
    private const int FewRounds = 15;

    // 3 of 150 rounds: no enemy beyond 25 m is worth a shot with these, at any threshold the decisions allow.
    private const int LastRounds = 3;

    /// <summary>How blue may come to fire in the friendly-factor tests.</summary>
    public enum Reason
    {
        /// <summary>Blue fires on free fire.</summary>
        FreeFire,

        /// <summary>Blue holds fire and is ordered to fire at red.</summary>
        FireAt,

        /// <summary>Blue is on return fire and red fires one harmless round at it.</summary>
        ReturnFire,
    }

    private static Scenario Blues(RulesOfEngagement rules = RulesOfEngagement.FreeFire, WeaponProfile? weapon = null) =>
        Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 600, heightMeters: 200).Build())
            .WithFighter("blue", Blue, Side.Blue, rules, weapon ?? SpecShooting.Rifle);

    /// <summary>A red attacker: one round that neither hits nor suppresses, fired at blue as soon as the run starts.</summary>
    private static WeaponProfile OneHarmlessRound => SpecCoverFire.Harmless(SpecShooting.Rifle) with { Rounds = 1 };

    private static void AssertSees(ScenarioRun sim, string target) =>
        Assert.True(sim.Simulation.CanSee("blue", target), $"precondition: blue sees {target}");

    // ---- D1: the ammunition factor is a cube; within 25 m it does not count ----

    [Fact]
    public void A_soldier_with_all_its_rounds_fires_at_an_enemy_three_hundred_meters_away()
    {
        var sim = Blues()
            .WithFighter("red", Blue + new Vec2(300, 0), Side.Red, RulesOfEngagement.HoldFire)
            .Build();

        sim.RunFor(ThirtySeconds);

        AssertSees(sim, "red");
        Assert.Contains(sim.ShotsBy("blue"), s => s.TargetId == "red");
    }

    [Fact]
    public void A_soldier_with_half_its_rounds_does_not_fire_at_an_enemy_three_hundred_meters_away()
    {
        // The counterpart of the test above: only the rounds left differ. Half the rounds cost seven eighths of the score.
        var sim = Blues()
            .WithRoundsLeft("blue", HalfRounds)
            .WithFighter("red", Blue + new Vec2(300, 0), Side.Red, RulesOfEngagement.HoldFire)
            .Build();

        sim.RunFor(ThirtySeconds);

        AssertSees(sim, "red");
        Assert.Empty(sim.ShotsBy("blue"));
    }

    [Fact]
    public void An_enemy_within_twenty_five_meters_is_shot_down_to_the_last_round()
    {
        // Blue's rounds never hit, so red stays in action and blue's last rounds are what is tested.
        var sim = Blues(weapon: SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithRoundsLeft("blue", LastRounds)
            .WithFighter("red", Blue + new Vec2(20, 0), Side.Red, RulesOfEngagement.HoldFire)
            .Build();

        sim.RunFor(ThirtySeconds);

        AssertSees(sim, "red");
        Assert.Equal(LastRounds, sim.ShotsBy("blue").Count(s => s.TargetId == "red"));
        Assert.Equal(0, sim.Unit("blue").RoundsLeft);
    }

    [Fact]
    public void Beyond_twenty_five_meters_a_soldier_keeps_its_last_rounds()
    {
        // The same as above, red 30 m off: the ammunition factor counts again, and with 3 of 150 rounds it is 1/125000.
        var sim = Blues(weapon: SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithRoundsLeft("blue", LastRounds)
            .WithFighter("red", Blue + new Vec2(30, 0), Side.Red, RulesOfEngagement.HoldFire)
            .Build();

        sim.RunFor(ThirtySeconds);

        AssertSees(sim, "red");
        Assert.Empty(sim.ShotsBy("blue"));
        Assert.Equal(LastRounds, sim.Unit("blue").RoundsLeft);
    }

    // ---- D2: return fire is scored, against a much lower bar ----

    [Fact]
    public void With_its_rounds_to_spare_a_soldier_answers_an_attacker_five_hundred_meters_away()
    {
        // At 500 m the attacker would score too low for free fire, but it clears the return-fire bar: blue answers it (the
        // drill's snap shots first).
        var sim = Blues(RulesOfEngagement.ReturnFire)
            .WithFighter("red", Blue + new Vec2(500, 0), Side.Red, RulesOfEngagement.HoldFire, OneHarmlessRound)
            .Build()
            .Order("red", new FireAt("blue"));

        sim.RunFor(ThirtySeconds);

        Assert.Single(sim.ShotsBy("red"));
        Assert.Contains(sim.ShotsBy("blue"), s => s.TargetId == "red");
    }

    [Fact]
    public void Low_on_rounds_a_soldier_does_not_answer_an_attacker_three_hundred_meters_away()
    {
        var sim = Blues(RulesOfEngagement.ReturnFire)
            .WithRoundsLeft("blue", FewRounds)
            .WithFighter("red", Blue + new Vec2(300, 0), Side.Red, RulesOfEngagement.HoldFire, OneHarmlessRound)
            .Build()
            .Order("red", new FireAt("blue"));

        sim.RunFor(ThirtySeconds);

        Assert.Single(sim.ShotsBy("red"));
        AssertSees(sim, "red");
        Assert.Empty(sim.ShotsBy("blue"));
    }

    [Fact]
    public void Low_on_rounds_a_soldier_answers_an_attacker_twenty_meters_away()
    {
        var sim = Blues(RulesOfEngagement.ReturnFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithRoundsLeft("blue", FewRounds)
            .WithFighter("red", Blue + new Vec2(20, 0), Side.Red, RulesOfEngagement.HoldFire, OneHarmlessRound)
            .Build()
            .Order("red", new FireAt("blue"));

        sim.RunFor(ThirtySeconds);

        Assert.Single(sim.ShotsBy("red"));
        Assert.Contains(sim.ShotsBy("blue"), s => s.TargetId == "red");
    }

    [Fact]
    public void Low_on_rounds_a_soldier_fires_at_a_close_enemy_rather_than_at_a_far_attacker_it_does_not_answer()
    {
        // The far attacker does not clear the return-fire bar, so it does not come first: blue, on free fire, shoots the
        // enemy 20 m off instead.
        var sim = Blues(weapon: SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithRoundsLeft("blue", FewRounds)
            .WithFighter("red-attacker", Blue + new Vec2(300, 0), Side.Red, RulesOfEngagement.HoldFire, OneHarmlessRound)
            .WithFighter("red-near", Blue + new Vec2(0, 20), Side.Red, RulesOfEngagement.HoldFire)
            .Build()
            .Order("red-attacker", new FireAt("blue"));

        sim.RunFor(ThirtySeconds);

        Assert.Single(sim.ShotsBy("red-attacker"));
        AssertSees(sim, "red-attacker");
        Assert.Contains(sim.ShotsBy("blue"), s => s.TargetId == "red-near");
        Assert.DoesNotContain(sim.ShotsBy("blue"), s => s.TargetId == "red-attacker");
    }

    // ---- D3: the friendly factor, the same for every shot ----

    /// <summary>
    /// Blue, red 50 m east, and living team-mate blue-2 20 m in front, <paramref name="sideways"/> meters to the side of
    /// the line of fire. Blue fires for <paramref name="reason"/>.
    /// </summary>
    private static ScenarioRun FriendInFront(double sideways, Reason reason, double redMeters = 50, double friendMeters = 20)
    {
        var rules = reason switch
        {
            Reason.FreeFire => RulesOfEngagement.FreeFire,
            Reason.FireAt => RulesOfEngagement.HoldFire,
            Reason.ReturnFire => RulesOfEngagement.ReturnFire,
            _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
        };
        var sim = Blues(rules, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithFighter("blue-2", Blue + new Vec2(friendMeters, sideways), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", Blue + new Vec2(redMeters, 0), Side.Red, RulesOfEngagement.HoldFire,
                reason == Reason.ReturnFire ? OneHarmlessRound : SpecShooting.Rifle)
            .Build();
        return reason switch
        {
            Reason.FireAt => sim.Order("blue", new FireAt("red")),
            Reason.ReturnFire => sim.Order("red", new FireAt("blue")),
            Reason.FreeFire => sim,
            _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
        };
    }

    private static void AssertFriendStayed(ScenarioRun sim, Vec2 at) =>
        Assert.True(sim.Unit("blue-2").Position.Xy.DistanceTo(at) < 0.01, "precondition: blue-2 stays where it stands");

    [Theory]
    [InlineData(Reason.FreeFire)]
    [InlineData(Reason.FireAt)]
    [InlineData(Reason.ReturnFire)]
    public void A_living_friend_half_a_meter_off_the_line_twenty_meters_in_front_blocks_the_shot(Reason reason)
    {
        // Fired on, blue's contact drill may take it to a firing position off the friend's line, from where it may fire:
        // the shot is blocked only while the friend is less than 1 m off blue's line of fire. So every shot blue fires
        // is fired from where the friend is at least 1 m off the line.
        var sim = FriendInFront(sideways: 0.5, reason);
        var ticks = (int)(ThirtySeconds.TotalSeconds * SpecV01.TickRateHz);
        for (var i = 0; i < ticks; i++)
        {
            var before = sim.ShotsBy("blue").Count;
            var from = sim.Unit("blue").Position.Xy;
            sim.Step();
            if (sim.ShotsBy("blue").Count > before)
            {
                var line = (sim.Unit("red").Position.Xy - from).Normalized();
                var friend = sim.Unit("blue-2").Position.Xy - from;
                var sideways = Math.Abs((line.X * friend.Y) - (line.Y * friend.X));
                Assert.True(sideways >= 1, $"blue fired at {sim.Simulation.TimeSeconds} s with the friend {sideways:0.00} m off its line");
            }
        }

        AssertSees(sim, "red");
        AssertFriendStayed(sim, Blue + new Vec2(20, 0.5));
        if (reason != Reason.ReturnFire)
        {
            Assert.Empty(sim.ShotsBy("blue")); // nothing moves blue: it never fires
        }
    }

    [Theory]
    [InlineData(Reason.FreeFire)]
    [InlineData(Reason.FireAt)]
    [InlineData(Reason.ReturnFire)]
    public void A_living_friend_one_and_a_half_meters_off_the_line_twenty_meters_in_front_lets_the_shot_go(Reason reason)
    {
        // Between 1 m and 2 m the friend only lowers the score (to half here), well above the bar at 50 m with all rounds;
        // an order fires past it.
        var sim = FriendInFront(sideways: 1.5, reason);

        sim.RunFor(ThirtySeconds);

        AssertSees(sim, "red");
        AssertFriendStayed(sim, Blue + new Vec2(20, 1.5));
        Assert.Contains(sim.ShotsBy("blue"), s => s.TargetId == "red");
    }

    [Theory]
    [InlineData(Reason.FreeFire)]
    [InlineData(Reason.FireAt)]
    public void An_enemy_eight_meters_away_is_shot_past_a_living_friend_on_the_line(Reason reason)
    {
        var sim = FriendInFront(sideways: 0, reason, redMeters: 8, friendMeters: 4);

        sim.RunFor(TenSeconds);

        AssertSees(sim, "red");
        Assert.Contains(sim.ShotsBy("blue"), s => s.TargetId == "red");
    }
}
