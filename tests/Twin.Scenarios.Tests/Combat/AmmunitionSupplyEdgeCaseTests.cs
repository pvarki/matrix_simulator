using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>Backlog 0029 part 2, edge cases found while implementing: who may use a pit's stock, and how far mates share.</summary>
public class AmmunitionSupplyEdgeCaseTests
{
    private static readonly Vec2 Pit = new(50, 100);
    private static readonly TimeSpan DugIn = TimeSpan.FromHours(3);
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);

    private static Scenario Ground() =>
        Scenario.ForCombat().WithDigging().WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 200).Build()).WithPit(Pit, DugIn);

    [Fact]
    public void A_soldier_that_comes_to_a_dug_in_pit_short_of_rounds_fills_up_there()
    {
        var sim = Ground()
            .WithFighter("blue", Pit + new Vec2(0, 20), Side.Blue, RulesOfEngagement.HoldFire)
            .WithRoundsLeft("blue", 7)
            .Build()
            .Order("blue", new MoveTo(Pit));

        sim.RunFor(TwoMinutes);

        Assert.Equal(SpecShooting.Rifle.Rounds, sim.Unit("blue").RoundsLeft);
    }

    [Fact]
    public void An_enemy_in_a_pit_gets_none_of_the_stock_left_there()
    {
        // Blue holds the pit first, so the stock is its side's. It leaves, and red comes in without rounds.
        var sim = Ground()
            .WithFighter("blue", Pit, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", Pit + new Vec2(0, 60), Side.Red, RulesOfEngagement.HoldFire)
            .WithRoundsLeft("red", 0)
            .Build();
        sim.RunFor(TimeSpan.FromSeconds(1));
        sim.Order("blue", new MoveTo(Pit + new Vec2(60, 0)));
        sim.Order("red", new MoveTo(Pit));

        sim.RunFor(TwoMinutes);

        sim.Unit("red").Should().BeAt(Pit.WithZ(0));
        Assert.Equal(0, sim.Unit("red").RoundsLeft);
    }

    [Fact]
    public void A_member_under_fire_gets_no_rounds_until_the_lull()
    {
        // Red fires at k1 without a pause for a minute, then stops. Its rounds neither hit nor suppress.
        var sim = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 320).Build())
            .WithSquad(SpecSquad.Reference(), new Vec2(100, 41))
            .WithFighter("red", new Vec2(115, 141), Side.Red, RulesOfEngagement.HoldFire, SpecCoverFire.Harmless(SpecShooting.Rifle))
            .WithRoundsLeft("k1", 0)
            .Build()
            .Order("red", new FireAt("k1"));

        sim.RunFor(TimeSpan.FromMinutes(1));
        Assert.Equal(0, sim.Unit("k1").RoundsLeft);

        sim.Order("red", new Stop()).RunFor(TimeSpan.FromMinutes(1));
        Assert.True(sim.Unit("k1").RoundsLeft > 0, "k1 should get rounds in the lull");
    }

    [Fact]
    public void A_machine_gunner_gets_none_of_a_stock_of_rifle_rounds()
    {
        // A rifleman holds the pit first, so the stock is rifle rounds. It leaves, and a machine gunner comes in without rounds.
        var sim = Ground()
            .WithFighter("rifle", Pit, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("gunner", Pit + new Vec2(0, 60), Side.Blue, RulesOfEngagement.HoldFire, SpecSuppression.MachineGun)
            .WithRoundsLeft("gunner", 0)
            .Build();
        sim.RunFor(TimeSpan.FromSeconds(1));
        sim.Order("rifle", new MoveTo(Pit + new Vec2(60, 0)));
        sim.Order("gunner", new MoveTo(Pit));

        sim.RunFor(TwoMinutes);

        sim.Unit("gunner").Should().BeAt(Pit.WithZ(0));
        Assert.Equal(0, sim.Unit("gunner").RoundsLeft);
    }

    [Fact]
    public void A_member_far_from_its_team_mates_gets_no_rounds()
    {
        // k1 is 40 m from the row of the others.
        var members = SpecSquad.Reference().Members.Select(m => m.UnitId).ToList();
        var sim = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 320).Build())
            .WithSquadPlaced(SpecSquad.Reference(), m => new Vec2(100 + (3 * members.IndexOf(m.UnitId)), m.UnitId == "k1" ? 81 : 41))
            .WithRoundsLeft("k1", 0)
            .Build();

        sim.RunFor(TwoMinutes);

        Assert.Equal(0, sim.Unit("k1").RoundsLeft);
    }
}
