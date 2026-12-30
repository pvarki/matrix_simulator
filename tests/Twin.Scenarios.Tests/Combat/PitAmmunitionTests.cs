using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Backlog 0029 part 2 (AM1–AM3): a dug-in pit holds extra ammunition for the soldier in it. The stock stays in the pit.
/// <para>
/// Blue stands in its pit at (50, 100) on flat open ground, alone, under free fire, with a rifle that carries only 10 rounds
/// and never hits. Red holds fire 20 m from where blue is to fire: within 25 m an enemy is shot at down to the last round
/// (0024 D1), so the shots fired are the rounds blue had.
/// </para>
/// </summary>
public class PitAmmunitionTests
{
    private const int Load = 10;

    private static readonly Vec2 Pit = new(50, 100);
    private static readonly TimeSpan DugIn = TimeSpan.FromHours(3);
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);
    private static readonly WeaponProfile SmallLoad = SpecCoverFire.Harmless(SpecShooting.Rifle) with { Rounds = Load };

    private static ScenarioRun InThePit(TimeSpan dug, Vec2 red, WeaponProfile weapon) =>
        Scenario.ForCombat()
            .WithDigging()
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 200).Build())
            .WithPit(Pit, dug)
            .WithFighter("blue", Pit, Side.Blue, RulesOfEngagement.FreeFire, weapon)
            .WithFighter("red", red, Side.Red, RulesOfEngagement.HoldFire)
            .Build();

    [Fact]
    public void AM1_a_soldier_in_a_dug_in_pit_has_two_extra_loads_to_fire()
    {
        var sim = InThePit(DugIn, red: Pit + new Vec2(20, 0), SmallLoad);

        sim.RunFor(FiveMinutes);

        Assert.Equal((1 + SpecDefenceFire.PitStockLoads) * Load, sim.ShotsBy("blue").Count);
    }

    [Fact]
    public void AM2_a_soldier_that_leaves_its_pit_takes_no_more_than_its_full_load()
    {
        // Red is 120 m from the pit, out of the weapon's range (40 m). Blue walks to 20 m from red and fires from there.
        var sim = InThePit(DugIn, red: Pit + new Vec2(120, 0), SmallLoad with { MaxRangeMeters = 40 })
            .Order("blue", new MoveTo(Pit + new Vec2(100, 0)));

        sim.RunFor(FiveMinutes);

        Assert.Equal(Load, sim.ShotsBy("blue").Count);
    }

    [Fact]
    public void AM3_a_shallow_pit_holds_no_extra_ammunition()
    {
        // Ten minutes of digging protect by 19 %, short of the 50 % at which a pit is dug in.
        var sim = InThePit(TimeSpan.FromMinutes(10), red: Pit + new Vec2(20, 0), SmallLoad);

        sim.RunFor(FiveMinutes);

        Assert.Equal(Load, sim.ShotsBy("blue").Count);
    }
}
