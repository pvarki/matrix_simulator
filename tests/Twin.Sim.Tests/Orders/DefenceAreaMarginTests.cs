using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Systems;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Sim.Tests.Orders;

/// <summary>
/// The free margin around the ordered area (backlog 0008, changed 2026-12-03): a position in the open may lie up to
/// 30 m outside the area with no penalty, one in forest only up to 20 m, because keeping in touch is harder in forest.
/// Beyond the margin the penalty is ((d - margin) / 30)², at most 1. Read from the score of the spot a fighter stands on.
/// </summary>
public class DefenceAreaMarginTests
{
    private const double OpenMarginMeters = 30;
    private const double ForestMarginMeters = 20;
    private const double ScaleMeters = 30;

    // The area: a 10 m circle at (100, 100). A spot at (100, 110 + d) lies d metres outside it.
    private static readonly DefenceArea Area = DefenceArea.Circle(new Vec2(100, 100), radiusMeters: 10);
    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);

    private static double OutsideAreaAt(double metresOutside, bool forest)
    {
        var map = TestMap.Create(widthMeters: 300, heightMeters: 300);
        if (forest)
        {
            map.Fill(TerrainClass.Forest, fromX: 90, fromY: 110, toX: 110, toY: 190);
        }

        var sim = Scenario.ForCombat().WithTerrain(map.Build())
            .WithFighter("blue", new Vec2(100, 110 + metresOutside), Side.Blue, RulesOfEngagement.HoldFire)
            .Build();
        var score = DefendPositionSearch.ScoreHere(sim.Simulation, sim.Unit("blue"), Area, East);
        Assert.NotNull(score);
        return score.OutsideArea;
    }

    private static double Penalty(double metresOutside, double margin) =>
        Math.Min(1, Math.Pow(Math.Max(0, metresOutside - margin) / ScaleMeters, 2));

    [Theory]
    [InlineData(15)]
    [InlineData(25)]
    [InlineData(40)]
    public void In_the_open_the_first_30_m_outside_the_area_are_free(double metresOutside)
    {
        Assert.Equal(Penalty(metresOutside, OpenMarginMeters), OutsideAreaAt(metresOutside, forest: false), precision: 9);
    }

    [Theory]
    [InlineData(15)]
    [InlineData(25)]
    [InlineData(40)]
    public void In_forest_only_the_first_20_m_outside_the_area_are_free(double metresOutside)
    {
        Assert.Equal(Penalty(metresOutside, ForestMarginMeters), OutsideAreaAt(metresOutside, forest: true), precision: 9);
    }

    [Fact]
    public void Twenty_five_metres_out_costs_something_in_forest_and_nothing_in_the_open()
    {
        Assert.Equal(0, OutsideAreaAt(25, forest: false));
        Assert.True(OutsideAreaAt(25, forest: true) > 0);
    }
}
