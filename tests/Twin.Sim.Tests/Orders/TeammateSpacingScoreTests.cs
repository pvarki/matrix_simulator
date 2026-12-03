using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Systems;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Sim.Tests.Orders;

/// <summary>
/// Spacing between teammates in defensive positions (backlog 0008, decided 2026-12-04): a fighter should be neither
/// right next to its nearest teammate nor far from it. The best distance is 20 m in forest and 30 m in the open; the
/// penalty is min(1, ((d − best) / best)²) for a nearest teammate d metres off, 0 without a teammate. Teammates are
/// fighters of the same side with the same unit id; others, and teammates out of action, do not count. Read from the
/// score of the spot a fighter stands on; the threat is east, the area a large circle around the spot.
/// </summary>
public class TeammateSpacingScoreTests
{
    private const string Team = "team";
    private static readonly Vec2 Spot = new(101, 151);
    private static readonly DefenceArea Area = DefenceArea.Circle(Spot, radiusMeters: 80);
    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);

    private static double SpacingAt(bool forest, params (string Id, Vec2 At, string? UnitId)[] others) =>
        Spacing(forest, others, _ => { });

    private static double Spacing(bool forest, (string Id, Vec2 At, string? UnitId)[] others, Action<ScenarioRun> arrange)
    {
        var map = TestMap.Create(widthMeters: 300, heightMeters: 300, fill: forest ? TerrainClass.Forest : TerrainClass.Open);
        var scenario = Scenario.ForCombat().WithTerrain(map.Build())
            .WithFighter("blue", Spot, Side.Blue, RulesOfEngagement.HoldFire, unitId: Team);
        foreach (var (id, at, unitId) in others)
        {
            scenario.WithFighter(id, at, Side.Blue, RulesOfEngagement.HoldFire, unitId: unitId);
        }

        var sim = scenario.Build();
        arrange(sim);
        var score = DefendPositionSearch.ScoreHere(sim.Simulation, sim.Unit("blue"), Area, East);
        Assert.NotNull(score);
        return score.Spacing;
    }

    private static (string, Vec2, string?) Mate(double metresNorth, string? unitId = Team) =>
        ("mate", Spot + new Vec2(0, metresNorth), unitId);

    [Theory]
    [InlineData(30, 0)]
    [InlineData(15, 0.25)]
    [InlineData(45, 0.25)]
    [InlineData(1, 0.9344444444444444)]
    [InlineData(90, 1)]
    public void In_the_open_the_best_distance_to_the_nearest_teammate_is_30_m(double metres, double penalty)
    {
        Assert.Equal(penalty, SpacingAt(forest: false, Mate(metres)), precision: 9);
    }

    [Theory]
    [InlineData(20, 0)]
    [InlineData(10, 0.25)]
    [InlineData(40, 1)]
    public void In_forest_the_best_distance_to_the_nearest_teammate_is_20_m(double metres, double penalty)
    {
        Assert.Equal(penalty, SpacingAt(forest: true, Mate(metres)), precision: 9);
    }

    [Fact]
    public void Only_the_nearest_teammate_counts()
    {
        Assert.Equal(0, SpacingAt(false, ("near", Spot + new Vec2(0, 30), Team), ("far", Spot + new Vec2(0, -100), Team)), precision: 9);
    }

    [Fact]
    public void Without_a_teammate_there_is_no_spacing_penalty()
    {
        Assert.Equal(0, SpacingAt(forest: false), precision: 9);
    }

    [Fact]
    public void A_fighter_of_another_group_does_not_count()
    {
        Assert.Equal(0, SpacingAt(forest: false, Mate(5, unitId: "other")), precision: 9);
    }

    [Fact]
    public void A_teammate_out_of_action_does_not_count()
    {
        Assert.Equal(0, Spacing(false, [Mate(5)], sim => sim.Unit("mate").Health = Health.OutOfAction), precision: 9);
    }
}
