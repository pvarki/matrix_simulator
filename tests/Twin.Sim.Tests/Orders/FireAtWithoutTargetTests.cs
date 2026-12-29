using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Sim.Tests.Orders;

/// <summary>
/// A <see cref="FireAt"/> with no target id (an order read from a file with the target left out) is an invalid target,
/// not a programming error: <see cref="Simulation.TryIssue"/> rejects it and logs the rejection, and
/// <see cref="Simulation.Issue"/> throws <see cref="OrderRejectedException"/> with that reason (review of PR 109, 2026-12-17).
/// </summary>
public class FireAtWithoutTargetTests
{
    /// <summary>A red fighter "red" at (10, 10) on an open 100 m map.</summary>
    private static ScenarioRun World() => Scenario.ForCombat()
        .WithTerrain(TestMap.Create(widthMeters: 100, heightMeters: 100).Build())
        .WithFighter("red", new Vec2(10, 10), Side.Red, RulesOfEngagement.HoldFire)
        .Build();

    [Fact]
    public void TryIssue_rejects_a_fire_order_with_no_target_as_an_invalid_target_and_logs_it()
    {
        var sim = World();

        var rejection = sim.Simulation.TryIssue("red", new FireAt(null!));

        Assert.Equal(OrderRejectionReason.InvalidTarget, rejection?.Reason);
        var logged = Assert.Single(sim.Events.OfType<OrderRejected>());
        Assert.Equal(OrderRejectionReason.InvalidTarget, logged.Reason);
    }

    [Fact]
    public void Issue_throws_an_order_rejection_for_a_fire_order_with_no_target()
    {
        var sim = World();

        var thrown = Assert.Throws<OrderRejectedException>(() => sim.Simulation.Issue("red", new FireAt(null!)));

        Assert.Equal(OrderRejectionReason.InvalidTarget, thrown.Reason);
    }
}
