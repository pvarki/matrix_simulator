using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Backlog 0029 part 4 (SP1–SP3): a soldier fired upon in a dug-in pit stays there and fires back, unless it cannot fire from
/// it. Today its contact drill takes it to a covered firing position nearby (0003).
/// <para>
/// The ground is that of <see cref="CoverPositionTests"/>' CP2: a strip 200 by 60 m, flat but for a 0.5 m rise north-east of
/// blue that makes a covered firing position about 12 m away. Blue stands at (41, 21) under return fire; red, 100 m east,
/// fires at it. Nobody's rounds hit or suppress.
/// </para>
/// </summary>
public class StayingInThePitTests
{
    private static readonly Vec2 Blue = new(41, 21);
    private static readonly Vec2 Red = new(141, 21);
    private static readonly TimeSpan DugIn = TimeSpan.FromHours(3);
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly WeaponProfile Rifle = SpecCoverFire.Harmless(SpecShooting.Rifle);

    private static Scenario Ground() =>
        Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 200, heightMeters: 60).WithMound(fromX: 53, fromY: 27, toX: 53, toY: 35, height: 0.5).Build())
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.ReturnFire, Rifle)
            .WithFighter("red", Red, Side.Red, RulesOfEngagement.HoldFire, Rifle);

    /// <summary>The farthest blue gets from its pit while red fires at it for two minutes.</summary>
    private static double FarthestFromThePit(ScenarioRun sim)
    {
        sim.Order("red", new FireAt("blue"));
        return sim.Sample(TwoMinutes, s => s.Unit("blue").Position.Xy.DistanceTo(Blue)).Max(x => x.Value);
    }

    [Fact]
    public void SP1_a_soldier_fired_upon_in_a_dug_in_pit_stays_in_it_and_fires_back()
    {
        var sim = Ground().WithPit(Blue, DugIn).Build();

        var farthest = FarthestFromThePit(sim);

        Assert.True(farthest <= SpecDigging.PitRadiusMeters, $"blue went {farthest:0.0} m from its pit");
        Assert.Contains(sim.ShotsBy("blue"), s => s.Mode == FireMode.Aimed);
    }

    [Fact]
    public void SP2_a_soldier_that_cannot_fire_from_its_pit_past_its_own_leaves_it()
    {
        // A team mate stands 3 m in front of the pit, on the line of fire to red.
        var sim = Ground().WithPit(Blue, DugIn)
            .WithFighter("friend", Blue + new Vec2(3, 0), Side.Blue, RulesOfEngagement.HoldFire, Rifle)
            .Build();

        var farthest = FarthestFromThePit(sim);

        Assert.True(farthest > SpecDigging.PitRadiusMeters, "blue stayed in a pit it cannot fire from");
        Assert.Contains(sim.ShotsBy("blue"), s => s.Mode == FireMode.Aimed);
    }

    [Fact]
    public void SP3_a_soldier_fired_upon_in_a_shallow_pit_moves_to_a_firing_position()
    {
        // Five minutes of digging protect by 10 %, short of the 50 % at which a pit is dug in.
        var sim = Ground().WithPit(Blue, TimeSpan.FromMinutes(5)).Build();

        var farthest = FarthestFromThePit(sim);

        Assert.True(farthest > SpecDigging.PitRadiusMeters, "blue stayed in its shallow pit");
    }
}
