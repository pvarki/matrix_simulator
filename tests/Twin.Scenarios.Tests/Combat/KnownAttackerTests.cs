using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Edge cases found in the code review of backlog 0003 (decisions of 2026-11-17):
/// <list type="bullet">
/// <item>An attacker counts as known, so its fire no longer starts the drill, only once a drill has answered it or the
/// leader gave an order while it was firing. Fire that came while a <see cref="FireAt"/> order kept the drill from
/// starting does not count.</item>
/// <item>A fallen team-mate still blocked the fire sector: no fire towards one's own, out of action or not. Backlog 0024
/// (2026-12-17) reversed this: only living team-mates count, for a <see cref="FireAt"/> order as for free fire
/// (<see cref="TargetScoringTests"/>).</item>
/// </list>
/// </summary>
public class KnownAttackerTests
{
    [Fact]
    public void An_attacker_whose_fire_met_only_a_fire_at_order_starts_the_drill_once_the_order_is_done()
    {
        // Blue (return fire) is ordered to fire at red-2, 30 m east. Red-1 fires at blue from 50 m north, never hitting;
        // red-2 is 31° off red-1's line to blue, outside its sector. While the order lasts there is no drill. When red-2
        // is out of action the order is done, and red-1's next round starts the drill.
        var sim = Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 100, heightMeters: 100).Build())
            .WithFighter("blue", new Vec2(21, 21), Side.Blue, RulesOfEngagement.ReturnFire)
            .WithFighter("red-1", new Vec2(21, 71), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithFighter("red-2", new Vec2(51, 21), Side.Red, RulesOfEngagement.HoldFire)
            .Build()
            .Order("blue", new FireAt("red-2"))
            .Order("red-1", new FireAt("blue"));

        sim.RunUntil(s => s.Unit("red-2").Health == Health.OutOfAction, TimeSpan.FromMinutes(5), "red-2 out of action");
        var orderDone = sim.TimeSeconds;
        Assert.DoesNotContain(sim.Events.OfType<ContactDrillStageChanged>(), e => e.AgentId == "blue");

        sim.RunUntil(s => s.Unit("blue").DrillStage != ContactDrillStage.None, TimeSpan.FromSeconds(10), "blue starts the drill");

        var start = sim.Events.OfType<ContactDrillStageChanged>().First(e => e.AgentId == "blue");
        Assert.Equal(ContactDrillStage.SnapShots, start.Stage);
        Assert.Contains(sim.ShotsBy("red-1"), s => s.Time >= orderDone && s.Time <= start.Time);
    }

    [Fact]
    public void A_fallen_team_mate_on_the_line_of_fire_does_not_stop_a_fire_at_order()
    {
        // Blue (holding fire) is ordered to fire at red, 50 m east. Blue-2 stands on the line, halfway. Red-2, 30 m north of
        // blue-2, puts it out of action: its first round hits and pins it; prone, it is a smaller target, so the second hit
        // may take a few rounds. A building between blue and red-2 hides red-2 from blue. Red is 40° off red-2's line to
        // blue-2, outside red-2's own fire sector.
        var blue = new Vec2(50, 100);
        var mate = blue + new Vec2(25, 0);
        var world = TestMap.Create(widthMeters: 400, heightMeters: 200)
            .Fill(TerrainClass.Building, fromX: 55, fromY: 108, toX: 69, toY: 128)
            .Build();
        var sim = Scenario.ForCombat()
            .WithTerrain(world)
            .WithFighter("blue", blue, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("blue-2", mate, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", blue + new Vec2(50, 0), Side.Red, RulesOfEngagement.HoldFire)
            .WithFighter("red-2", mate + new Vec2(0, 30), Side.Red, RulesOfEngagement.HoldFire,
                SpecShooting.Rifle with { HitProbabilityAtZero = 1, HitFalloffMeters = 1e9, Rounds = 10 })
            .Build()
            .Order("red-2", new FireAt("blue-2"));

        sim.RunUntil(s => s.Unit("blue-2").Health == Health.OutOfAction, TimeSpan.FromMinutes(1), "blue-2 out of action");
        var fallen = sim.TimeSeconds;
        sim.Order("blue", new FireAt("red")).RunFor(TimeSpan.FromSeconds(30));

        Assert.True(sim.Simulation.CanSee("blue", "red"), "precondition: blue sees red");
        Assert.False(sim.Simulation.CanSee("blue", "red-2"), "precondition: the building hides red-2 from blue");
        Assert.Contains(sim.ShotsBy("blue"), s => s.TargetId == "red" && s.Time > fallen);
    }
}
