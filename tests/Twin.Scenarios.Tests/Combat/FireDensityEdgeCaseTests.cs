using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Backlog 0029 part 1, what <see cref="FireDensityTests"/> leaves open: slow fire at one enemy does not hold a soldier back
/// from a better target, a dug-in enemy draws less fire, only distance keeps a soldier from opening fire, and when a fire
/// fight begins and is over.
/// <para>Blue stands at (50, 100) on open ground under free fire, alone, as there. Every red holds fire unless ordered.</para>
/// </summary>
public class FireDensityEdgeCaseTests
{
    private static readonly Vec2 Blue = new(50, 100);
    private static readonly WeaponProfile Rifle = SpecCoverFire.Harmless(SpecShooting.Rifle);

    private static Scenario Blues(TestMap map, WeaponProfile weapon) =>
        Scenario.ForCombat()
            .WithCombatRules(SpecDefenceFire.Rules)
            .WithTerrain(map.Build())
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.FreeFire, weapon);

    private static TestMap Open() => TestMap.Create(widthMeters: 600, heightMeters: 200);

    /// <summary>Open ground with 40 m of forest east of blue, from 10 m to 50 m off.</summary>
    private static TestMap ForestToTheEast() =>
        Open().Fill(TerrainClass.Forest, fromX: Blue.X + 10, fromY: 80, toX: Blue.X + 50, toY: 120);

    /// <summary>Open ground with a bank just in front of <paramref name="far"/> that hides it while it lies down.</summary>
    private static TestMap BankInFrontOf(Vec2 far) =>
        Open().WithMound(fromX: far.X - 6, fromY: far.Y - 5, toX: far.X - 5, toY: far.Y + 5, height: 0.5);

    [Fact]
    public void A_near_enemy_that_turns_up_does_not_wait_for_the_slow_fire_at_a_far_one()
    {
        // The near enemy lies behind a bank 30 m off and gets up right after blue has fired at the far one, at which it fires
        // about every 12 s.
        var sim = Blues(Open().WithMound(fromX: 80, fromY: 95, toX: 81, toY: 105, height: 0.9), Rifle)
            .WithFighter("red-far", Blue + new Vec2(150, 60), Side.Red, RulesOfEngagement.HoldFire, Rifle)
            .WithFighter("red-near", Blue + new Vec2(40, 0), Side.Red, RulesOfEngagement.HoldFire, Rifle)
            .Build()
            .Order("red-near", new SetPosture(Posture.Prone));
        sim.RunFor(TimeSpan.FromSeconds(20));
        Assert.False(sim.Simulation.CanSee("blue", "red-near"), "precondition: the near enemy is hidden");
        Assert.Equal("red-far", sim.RunUntilNextShot("blue", TimeSpan.FromMinutes(1)).TargetId);

        sim.Order("red-near", new SetPosture(Posture.Standing));
        sim.RunUntil(s => s.ShotsBy("blue").Any(x => x.TargetId == "red-near"), TimeSpan.FromSeconds(4), "blue fires at the near enemy");
    }

    [Fact]
    public void A_far_attacker_does_not_keep_a_soldier_from_firing_at_a_nearer_enemy()
    {
        var sim = Blues(Open(), Rifle)
            .WithFighter("red-attacker", Blue + new Vec2(300, 0), Side.Red, RulesOfEngagement.HoldFire, Rifle with { Rounds = 1 })
            .WithFighter("red-near", Blue + new Vec2(0, 80), Side.Red, RulesOfEngagement.HoldFire, Rifle)
            .Build()
            .Order("red-attacker", new FireAt("blue"));
        sim.RunUntil(s => s.ShotsBy("red-attacker").Count > 0, TimeSpan.FromSeconds(10), "the attacker fires its round");
        sim.RunFor(TimeSpan.FromSeconds(30)); // blue's drill

        // At 80 m a round every 3 to 4 s.
        AssertFiresAt("red-near", sim, atLeast: 10);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_enemy_behind_forest_does_not_draw_the_fire_from_one_in_the_open(bool theyAttacked)
    {
        // The one behind 40 m of forest is nearer, so it scores more, but blue would fire at it only every two minutes.
        var weapon = Rifle with { Rounds = 1 };
        var sim = Blues(ForestToTheEast(), Rifle)
            .WithFighter("red-forest", Blue + new Vec2(60, 0), Side.Red, RulesOfEngagement.HoldFire, weapon)
            .WithFighter("red-open", Blue + new Vec2(0, 90), Side.Red, RulesOfEngagement.HoldFire, weapon)
            .Build();
        if (theyAttacked)
        {
            sim.Order("red-forest", new FireAt("blue")).Order("red-open", new FireAt("blue"));
        }

        sim.RunFor(TimeSpan.FromSeconds(40));

        // At 90 m a round every 4 s.
        AssertFiresAt("red-open", sim, atLeast: 10);
    }

    [Fact]
    public void An_enemy_in_a_dug_in_pit_draws_less_fire_than_one_in_the_open()
    {
        static int Rounds(bool pit)
        {
            var red = Blue + new Vec2(80, 0);
            var scenario = Blues(Open(), Rifle).WithFighter("red", red, Side.Red, RulesOfEngagement.HoldFire, Rifle);
            var sim = (pit ? scenario.WithPit(red, TimeSpan.FromHours(3)) : scenario).Build();
            sim.RunFor(TimeSpan.FromMinutes(10));
            return sim.ShotsBy("blue").Count;
        }

        var (open, dugIn) = (Rounds(pit: false), Rounds(pit: true));

        Assert.True(dugIn > 0 && dugIn < open / 2.0, $"dug in {dugIn} rounds, in the open {open}");
    }

    [Fact]
    public void A_soldier_opens_fire_at_a_near_enemy_behind_forest()
    {
        // Only distance holds fire back before the fire fight (FD4), not the forest that makes the enemy hard to hit.
        var sim = Blues(ForestToTheEast(), Rifle)
            .WithFighter("red", Blue + new Vec2(60, 0), Side.Red, RulesOfEngagement.HoldFire, Rifle)
            .Build();

        sim.RunUntil(s => s.ShotsBy("blue").Count > 0, TimeSpan.FromSeconds(10), "blue opens fire on its own");
    }

    [Fact]
    public void A_shot_at_one_member_begins_the_fire_fight_for_its_squad()
    {
        // The members stand 20 m apart, every red 300 m off or more. Red-a fires one round at rj; none comes near t1.
        var squad = SpecSquad.Reference();
        var order = squad.Members.Select(m => m.UnitId).ToList();
        var sim = Scenario.ForCombat()
            .WithCombatRules(SpecDefenceFire.Rules)
            .WithTerrain(TestMap.Create(widthMeters: 300, heightMeters: 400).Build())
            .WithSquadPlaced(squad, m => new Vec2(50 + (20 * order.IndexOf(m.UnitId)), 50), Side.Blue, RulesOfEngagement.FreeFire, Rifle)
            .WithFighter("red-a", new Vec2(50, 350), Side.Red, RulesOfEngagement.HoldFire, Rifle with { Rounds = 1 })
            .WithFighter("red-b", new Vec2(210, 350), Side.Red, RulesOfEngagement.HoldFire, Rifle)
            .Build();
        sim.RunFor(TimeSpan.FromMinutes(1));
        Assert.All(order, id => Assert.Empty(sim.ShotsBy(id)));

        sim.Order("red-a", new FireAt("rj"));

        sim.RunUntil(s => s.ShotsBy("t1").Count > 0, TimeSpan.FromMinutes(4), "t1 fires at a red to deter it");
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(6, false)]
    public void A_fire_fight_is_over_after_five_minutes_without_fire(int minutesLater, bool fires)
    {
        // Blue puts the near red out of action. The far one, 300 m off, gets up from behind its bank some minutes later.
        var far = Blue + new Vec2(300, 0);
        var sim = Blues(BankInFrontOf(far), SpecShooting.Rifle with { HitProbabilityAtZero = 1 })
            .WithFighter("red-near", Blue + new Vec2(0, 60), Side.Red, RulesOfEngagement.HoldFire, Rifle)
            .WithFighter("red-far", far, Side.Red, RulesOfEngagement.HoldFire, Rifle)
            .Build()
            .Order("red-far", new SetPosture(Posture.Prone));
        sim.RunUntilOutOfAction("red-near", "blue", TimeSpan.FromSeconds(30));
        sim.RunFor(TimeSpan.FromMinutes(minutesLater));
        Assert.DoesNotContain(sim.ShotsBy("blue"), s => s.TargetId == "red-far");

        AssertFiresWhenItGetsUp(sim, "red-far", fires);
    }

    [Fact]
    public void A_far_attacker_of_a_fire_fight_long_over_is_not_fired_at_again()
    {
        var far = Blue + new Vec2(300, 0);
        var sim = Blues(BankInFrontOf(far), Rifle)
            .WithFighter("red-far", far, Side.Red, RulesOfEngagement.HoldFire, Rifle with { Rounds = 1 })
            .Build()
            .Order("red-far", new FireAt("blue"));
        sim.RunUntil(s => s.ShotsBy("red-far").Count > 0, TimeSpan.FromSeconds(10), "the far red fires its round");
        sim.Order("red-far", new CeaseFire()).Order("red-far", new SetPosture(Posture.Prone));
        sim.RunFor(TimeSpan.FromMinutes(7));

        AssertFiresWhenItGetsUp(sim, "red-far", fires: false);
    }

    /// <summary>Blue fires at least <paramref name="atLeast"/> rounds at <paramref name="target"/> in the next minute.</summary>
    private static void AssertFiresAt(string target, ScenarioRun sim, int atLeast)
    {
        var from = sim.TimeSeconds;
        sim.RunFor(TimeSpan.FromMinutes(1));
        var shots = sim.ShotsBy("blue").Where(s => s.Time >= from).ToList();
        var count = shots.Count(s => s.TargetId == target);
        Assert.True(count >= atLeast, $"{count} of blue's {shots.Count} rounds in a minute at {target}, not {atLeast}");
    }

    /// <summary>
    /// <paramref name="target"/>, 300 m off, gets up in blue's sight: blue fires at it in the next three minutes, or not. Fire
    /// at an enemy that far off is a round every two minutes or so.
    /// </summary>
    private static void AssertFiresWhenItGetsUp(ScenarioRun sim, string target, bool fires)
    {
        var from = sim.TimeSeconds;
        sim.Order(target, new SetPosture(Posture.Standing));

        sim.RunFor(TimeSpan.FromMinutes(3));

        Assert.True(fires || sim.Simulation.CanSee("blue", target), "precondition: blue sees the enemy it does not fire at");
        Assert.Equal(fires, sim.ShotsBy("blue").Any(s => s.TargetId == target && s.Time >= from));
    }
}
