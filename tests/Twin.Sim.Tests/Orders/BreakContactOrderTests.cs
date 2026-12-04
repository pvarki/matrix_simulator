using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Sim.Tests.Orders;

/// <summary>
/// The break-contact order checked where it enters the simulation (<see cref="Simulation.Issue"/>; backlog 0006 A2e2,
/// BC8): the platoon leader's intent must be one of <see cref="BreakContactIntent"/>'s values. Added in the implement phase,
/// from the review of A2e2: the check came with the implementation.
/// </summary>
public class BreakContactOrderTests
{
    private static ScenarioRun SquadWithEnemy() => Scenario.ForSquad()
        .WithTerrain(TestMap.Create(widthMeters: 100, heightMeters: 60).Build())
        .WithSquad(SpecSquad.Reference(), new Vec2(21, 21))
        .WithFighter("red", new Vec2(21, 41), Side.Red, RulesOfEngagement.HoldFire)
        .Build();

    [Fact]
    public void A_break_contact_order_with_an_unknown_intent_is_rejected()
    {
        var sim = SquadWithEnemy();

        var error = Assert.Throws<OrderRejectedException>(
            () => sim.Simulation.Issue("rj", new BreakContact(new Vec2(21, 5), (BreakContactIntent)7)));

        Assert.Contains("Unknown break-contact intent", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(BreakContactIntent.ToPoint)]
    [InlineData(BreakContactIntent.Entirely)]
    public void A_break_contact_order_with_either_intent_is_accepted(BreakContactIntent intent)
    {
        var sim = SquadWithEnemy();

        sim.Simulation.Issue("rj", new BreakContact(new Vec2(21, 5), intent));
    }
}
