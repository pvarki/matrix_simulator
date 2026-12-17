using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// The best distance to neighbours that a squad leader sets on a member's <see cref="DefendPosition"/> (backlog 0009,
/// stage D3b) must be a positive, finite number of metres; an order with any other is rejected. Found in the review of
/// D3b.
/// </summary>
public class DefendPositionSpacingOrderTests
{
    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);
    private static readonly DefenceArea Area = DefenceArea.Rectangle(new Vec2(150, 30), new Vec2(190, 70));

    private static ScenarioRun Fighter() => Scenario.ForCombat()
        .WithTerrain(TestMap.Create(widthMeters: 300, heightMeters: 100).Build())
        .WithFighter("blue", new Vec2(100, 50), Side.Blue, RulesOfEngagement.HoldFire)
        .Build();

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void SO1_a_spacing_that_is_not_a_positive_finite_distance_is_rejected(double spacing) =>
        Assert.Throws<OrderRejectedException>(() => Fighter().Order("blue", new DefendPosition(Area, East, spacing)));

    [Fact]
    public void SO2_a_positive_spacing_is_accepted()
    {
        var sim = Fighter();

        sim.Order("blue", new DefendPosition(Area, East, 12));
        sim.Step();

        Assert.Single(sim.Events.OfType<PositionChosen>());
    }
}
