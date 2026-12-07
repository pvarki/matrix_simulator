using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Systems;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Sim.Tests.Orders;

/// <summary>
/// Spacing between teammates in defensive positions (backlog 0008, decided 2026-12-04): a fighter should be neither
/// right next to its nearest teammate nor far from it. The best distance follows the squad doctrine's interval between
/// neighbours (0004, <see cref="SquadDoctrine.IntervalMeters"/>, 10 m by default): the interval in forest, twice it in
/// the open. For a nearest teammate d metres off the penalty is min(1, ((d − best) / best)²) when too close and
/// min(1, ((d − best) / 50 m)²) when too far (changed 2026-12-04: the far side is gentler, so a teammate 60 m off still
/// pulls), 0 without a teammate.
/// Teammates are fighters of the same side with the same unit id; others, and teammates out of action, do not count.
/// Read from the score of the spot a fighter stands on; the threat is east, the area a large circle around the spot.
/// </summary>
public class TeammateSpacingScoreTests
{
    private const string Team = "team";
    private static readonly Vec2 Spot = new(101, 151);
    private static readonly DefenceArea Area = DefenceArea.Circle(Spot, radiusMeters: 80);
    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);

    private static double SpacingAt(bool forest, params (string Id, Vec2 At, string? UnitId)[] others) =>
        Spacing(forest, others, _ => { });

    private static double Spacing(
        bool forest, (string Id, Vec2 At, string? UnitId)[] others, Action<ScenarioRun> arrange, SquadDoctrine? doctrine = null)
    {
        var map = TestMap.Create(widthMeters: 300, heightMeters: 300, fill: forest ? TerrainClass.Forest : TerrainClass.Open);
        var scenario = Scenario.ForCombat().WithTerrain(map.Build())
            .WithFighter("blue", Spot, Side.Blue, RulesOfEngagement.HoldFire, unitId: Team);
        if (doctrine is not null)
        {
            scenario.WithSquadDoctrine(doctrine);
        }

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
    [InlineData(20, 0)]
    [InlineData(10, 0.25)]
    [InlineData(1, 0.9025)]
    [InlineData(30, 0.04)]
    [InlineData(60, 0.64)]
    [InlineData(70, 1)]
    [InlineData(100, 1)]
    public void In_the_open_the_best_distance_to_the_nearest_teammate_is_twice_the_doctrine_interval(double metres, double penalty)
    {
        Assert.Equal(penalty, SpacingAt(forest: false, Mate(metres)), precision: 9);
    }

    [Theory]
    [InlineData(10, 0)]
    [InlineData(5, 0.25)]
    [InlineData(15, 0.01)]
    [InlineData(35, 0.25)]
    [InlineData(60, 1)]
    public void In_forest_the_best_distance_to_the_nearest_teammate_is_the_doctrine_interval(double metres, double penalty)
    {
        Assert.Equal(penalty, SpacingAt(forest: true, Mate(metres)), precision: 9);
    }

    [Theory]
    [InlineData(true, 15)]
    [InlineData(false, 30)]
    public void A_wider_doctrine_interval_moves_the_best_distance(bool forest, double best)
    {
        var doctrine = SquadDoctrine.Default with { IntervalMeters = 15 };

        Assert.Equal(0, Spacing(forest, [Mate(best)], _ => { }, doctrine), precision: 9);
    }

    [Fact]
    public void Only_the_nearest_teammate_counts()
    {
        Assert.Equal(0, SpacingAt(false, ("near", Spot + new Vec2(0, 20), Team), ("far", Spot + new Vec2(0, -100), Team)), precision: 9);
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
