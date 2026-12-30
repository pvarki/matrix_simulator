using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees a platoon leader's order that waits for a drill under fire (backlog 0025), and the
/// simulation's default time limit is the one the tests are written with.
/// </summary>
public class PlatoonOrderWaitStateHashTests
{
    private static readonly Vec2 LeaderAt = new(101, 101);
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);

    private static readonly SquadSpec Squad = new("s1", ["command", "support"],
    [
        SpecSquad.Member("rj", SquadRole.SquadLeader, "command", SpecSquad.Experienced),
        SpecSquad.Member("vj", SquadRole.SecondInCommand, "support", SpecSquad.Experienced),
    ]);

    // An order waits for the pinned leader. The squad's only radio has fallen with vj, so a lapse sends no message.
    private static ScenarioRun OrderWaiting()
    {
        var map = TestMap.Create(widthMeters: 400, heightMeters: 300)
            .Fill(TerrainClass.Building, fromX: LeaderAt.X - 9, fromY: LeaderAt.Y - 6, toX: LeaderAt.X - 5, toY: LeaderAt.Y - 4);
        var sim = Scenario.ForSquad().WithSquadDoctrine(SpecPlatoonOrders.Doctrine).WithTerrain(map.Build())
            .WithFighter("jj", new Vec2(301, 21), Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquadPlaced(Squad, m => m.UnitId == "rj" ? LeaderAt : LeaderAt + new Vec2(40, 0), rules: RulesOfEngagement.ReturnFire,
                weapon: SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithFighter("gun", new Vec2(71, 21), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecSuppression.MachineGun))
            .WithFighter("rifle", new Vec2(151, 81), Side.Red, RulesOfEngagement.HoldFire, SpecShooting.Rifle with { HitProbabilityAtZero = 1 })
            .WithRadio("jj").WithRadio("vj")
            .Build()
            .Order("rj", new Stop()).Step()
            .Order("gun", new FireAt("rj"))
            .RunUntil(s => s.Unit("rj").DrillStage == ContactDrillStage.MovingToCover, TwoMinutes, "rj on its way to cover");
        sim.RunUntilOrderArrives(sim.SendOrder("jj", "s1", new MoveTo(new Vec2(101, 201))), TwoMinutes);
        sim.RunUntilOutOfAction("vj", "rifle", TimeSpan.FromMinutes(1));
        return sim;
    }

    [Fact]
    public void The_same_run_with_a_waiting_order_gives_the_same_hash() =>
        Assert.Equal(OrderWaiting().Simulation.ComputeStateHash(), OrderWaiting().Simulation.ComputeStateHash());

    [Fact]
    public void An_order_that_waits_no_more_changes_the_hash()
    {
        var sim = OrderWaiting();
        var waiting = sim.Simulation.ComputeStateHash();
        sim.Order("rj", new SetSquadPosture(Posture.Prone));
        Assert.Equal(waiting, sim.Simulation.ComputeStateHash()); // an order queued for the next tick is not in the hash

        sim.Order("rj", new Stop()); // cancels the waiting order, and nobody can say so on the net

        Assert.NotEqual(waiting, sim.Simulation.ComputeStateHash());
    }

    [Fact]
    public void The_default_time_limit_is_the_specs() =>
        Assert.Equal(SpecPlatoonOrders.WaitLimit.TotalSeconds, SquadDoctrine.Default.PlatoonOrderWaitSeconds);
}
