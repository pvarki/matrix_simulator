using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Systems;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Sim.Tests.Orders;

/// <summary>
/// Forest scores by its depth (backlog 0008, changed 2026-12-03), so a small patch is not taken for a forest:
/// <list type="bullet">
/// <item>Concealment: the gap from the spot's map cell to the nearest open cell, over 5 m, at most 1. A lone forest cell
/// scores 0, one forest cell (2 m) between the spot and open ground 0.4, 5 m or more 1.</item>
/// <item>Forest edge (open ground within 10 m toward the threat): scored the same way, but counting only open ground
/// behind or beside the spot, not in front of it. A real edge with deep forest behind scores 1; a lone cell or a thin
/// strip scores little or nothing.</item>
/// </list>
/// Read from the score of the spot a fighter stands on. Cells are 2 m; the spot (101, 101) is the centre of cell (50, 50).
/// The threat is east.
/// </summary>
public class ForestDepthScoreTests
{
    private static readonly Vec2 Spot = new(101, 101);
    private static readonly DefenceArea Area = DefenceArea.Circle(Spot, radiusMeters: 50);
    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);

    private static Events.PositionScore ScoreAt(TestMap map)
    {
        var sim = Scenario.ForCombat().WithTerrain(map.Build())
            .WithFighter("blue", Spot, Side.Blue, RulesOfEngagement.HoldFire)
            .Build();
        var score = DefendPositionSearch.ScoreHere(sim.Simulation, sim.Unit("blue"), Area, East);
        Assert.NotNull(score);
        return score;
    }

    private static TestMap Forest() => TestMap.Create(widthMeters: 300, heightMeters: 300, fill: TerrainClass.Forest);

    private static TestMap Open() => TestMap.Create(widthMeters: 300, heightMeters: 300);

    [Fact]
    public void Deep_in_a_forest_the_spot_gets_the_full_concealment_and_is_no_edge()
    {
        var score = ScoreAt(Forest());

        Assert.Equal(1, score.Concealment, precision: 9);
        Assert.Equal(0, score.ForestEdge, precision: 9);
    }

    [Fact]
    public void A_lone_forest_cell_counts_as_no_forest_even_with_open_ground_ahead()
    {
        var score = ScoreAt(Open().Fill(TerrainClass.Forest, fromX: 100, fromY: 100, toX: 102, toY: 102));

        Assert.Equal(0, score.Concealment, precision: 9);
        Assert.Equal(0, score.ForestEdge, precision: 9);
    }

    [Theory]
    [InlineData(1, 0.4)]
    [InlineData(2, 0.8)]
    [InlineData(3, 1.0)]
    public void Concealment_grows_with_the_forest_between_the_spot_and_open_ground(int forestCells, double concealment)
    {
        // Open ground west of the spot, beyond forestCells forest cells; forest everywhere else, so no edge ahead.
        var lastOpenCentre = 101 - (2 * (forestCells + 1));
        var score = ScoreAt(Forest().Fill(TerrainClass.Open, fromX: 0, fromY: 0, toX: lastOpenCentre, toY: 300));

        Assert.Equal(concealment, score.Concealment, precision: 9);
        Assert.Equal(0, score.ForestEdge, precision: 9);
    }

    [Fact]
    public void An_edge_facing_the_threat_with_deep_forest_behind_gets_the_full_edge_score()
    {
        // Forest west of x = 104, open east of it: one forest cell (2 m) lies between the spot and the open ground ahead.
        var score = ScoreAt(Forest().Fill(TerrainClass.Open, fromX: 105, fromY: 0, toX: 300, toY: 300));

        Assert.Equal(1, score.ForestEdge, precision: 9);
        Assert.Equal(0.4, score.Concealment, precision: 9);
    }

    [Fact]
    public void A_strip_two_cells_wide_is_a_weak_edge()
    {
        // Forest only in the two columns x 98 to 102; open ground on both sides. The spot is in the eastern column: open
        // ground right ahead, and one forest cell (2 m) between it and the open ground behind.
        var score = ScoreAt(Open().Fill(TerrainClass.Forest, fromX: 99, fromY: 0, toX: 101, toY: 300));

        Assert.Equal(0.4, score.ForestEdge, precision: 9);
        Assert.Equal(0, score.Concealment, precision: 9);
    }
}
