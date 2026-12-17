using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Systems;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Sim.Tests.Orders;

/// <summary>
/// The group holds together as a numbered chain (backlog 0008, decided 2026-12-04). A member's number is its place among
/// its teammates (same side, same unit id) in the order they were added; member k keeps the best distance to members
/// k − 1 and k + 1, its chain neighbours (one for the first and the last). The spacing penalty is the larger of:
/// <list type="bullet">
/// <item>the mean over the chain neighbours of the spacing curve: ((d − best) / best)² too close, ((d − best) / 50 m)²
/// too far, at most 1;</item>
/// <item>the too-close part alone against the nearest of all teammates, so members that are not neighbours do not
/// stack.</item>
/// </list>
/// A neighbour out of action is skipped: the chain closes over it. The ground is all forest, so the best distance is the
/// doctrine interval, 10 m. Members m1, m2, m3, m4 are added in that order.
/// </summary>
public class TeammateChainScoreTests
{
    private static readonly Vec2 Spot = new(101, 151);
    private static readonly DefenceArea Area = DefenceArea.Circle(Spot, radiusMeters: 80);
    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);

    private static double SpacingOf(string scored, (string Id, Vec2 Offset)[] members, string? outOfAction = null)
    {
        var scenario = Scenario.ForCombat().WithTerrain(TestMap.Create(widthMeters: 300, heightMeters: 300, fill: TerrainClass.Forest).Build());
        foreach (var (id, offset) in members)
        {
            scenario.WithFighter(id, Spot + offset, Side.Blue, RulesOfEngagement.HoldFire, unitId: "team");
        }

        var sim = scenario.Build();
        if (outOfAction is not null)
        {
            sim.Unit(outOfAction).Health = Health.OutOfAction;
        }

        var score = DefendPositionSearch.ScoreHere(sim.Simulation, sim.Unit(scored), Area, East);
        Assert.NotNull(score);
        return score.Spacing;
    }

    private static Vec2 North(double metres) => new(0, metres);

    private static Vec2 Eastward(double metres) => new(metres, 0);

    [Fact]
    public void A_member_at_the_best_distance_from_both_chain_neighbours_has_no_penalty()
    {
        var spacing = SpacingOf("m2", [("m1", North(-10)), ("m2", North(0)), ("m3", North(10)), ("m4", North(60))]);

        Assert.Equal(0, spacing, precision: 9);
    }

    [Fact]
    public void A_teammate_nearby_that_is_not_a_chain_neighbour_does_not_hold_the_chain_together()
    {
        // m3, the next in the chain, is 60 m off; m4 stands at the best distance, but it is not m2's neighbour.
        var spacing = SpacingOf("m2", [("m1", North(-10)), ("m2", North(0)), ("m3", North(60)), ("m4", Eastward(10))]);

        Assert.Equal(0.5, spacing, precision: 9); // mean(0, ((60 - 10) / 50)² capped at 1)
    }

    [Fact]
    public void The_penalty_is_the_mean_over_the_chain_neighbours()
    {
        var spacing = SpacingOf("m2", [("m1", North(-10)), ("m2", North(0)), ("m3", North(35)), ("m4", North(100))]);

        Assert.Equal(0.125, spacing, precision: 9); // mean(0, ((35 - 10) / 50)²)
    }

    [Fact]
    public void A_teammate_too_close_is_penalized_even_when_it_is_not_a_chain_neighbour()
    {
        // m1 is an end: its only chain neighbour is m2, at the best distance. m3 stands 2 m off.
        var spacing = SpacingOf("m1", [("m1", North(0)), ("m2", North(10)), ("m3", Eastward(2)), ("m4", North(20))]);

        Assert.Equal(0.64, spacing, precision: 9); // ((2 - 10) / 10)²
    }

    [Fact]
    public void A_neighbour_out_of_action_is_skipped_and_the_chain_closes_over_it()
    {
        // m3 is out of action at the best distance; m2's neighbours become m1 and m4, 60 m off.
        var spacing = SpacingOf("m2", [("m1", North(-10)), ("m2", North(0)), ("m3", North(10)), ("m4", North(60))], outOfAction: "m3");

        Assert.Equal(0.5, spacing, precision: 9);
    }
}
