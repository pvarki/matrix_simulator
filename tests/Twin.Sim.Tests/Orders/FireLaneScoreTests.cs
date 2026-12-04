using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Systems;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Sim.Tests.Orders;

/// <summary>
/// No teammate in a fighter's line of fire (backlog 0008, decided 2026-12-04): a spot with a teammate in front of it,
/// toward the threat, is penalized, so a group stands in a line or a shallow "(" across the threat rather than one behind
/// another. A teammate in line with the fighter along the threat's centre direction, within 30° of it, ahead or behind,
/// counts: 1 straight in line, falling linearly to 0 at 30°; the largest over the teammates counts. Both pay (changed
/// 2026-12-04): the one behind cannot fire past its teammate, and the one in front masks it, so a fighter does not step
/// into a teammate's line of fire either. Teammates are as for spacing (same side, same unit id). Read from the score of
/// the spot a fighter stands on; the threat is east.
/// </summary>
public class FireLaneScoreTests
{
    private static readonly Vec2 Spot = new(101, 151);
    private static readonly DefenceArea Area = DefenceArea.Circle(Spot, radiusMeters: 80);
    private static readonly ObservationSector East = new(new Vec2(1, 0), 60);

    private static double FireLaneWith(Vec2 offset, string unitId = "team")
    {
        var sim = Scenario.ForCombat().WithTerrain(TestMap.Create(widthMeters: 300, heightMeters: 300).Build())
            .WithFighter("blue", Spot, Side.Blue, RulesOfEngagement.HoldFire, unitId: "team")
            .WithFighter("mate", Spot + offset, Side.Blue, RulesOfEngagement.HoldFire, unitId: unitId)
            .Build();
        var score = DefendPositionSearch.ScoreHere(sim.Simulation, sim.Unit("blue"), Area, East);
        Assert.NotNull(score);
        return score.FireLane;
    }

    private static Vec2 At(double metres, double degreesLeftOfEast)
    {
        var (sin, cos) = Math.SinCos(degreesLeftOfEast * Math.PI / 180);
        return new Vec2(cos * metres, sin * metres);
    }

    [Theory]
    [InlineData(10, 0, 1)]
    [InlineData(40, 0, 1)]
    [InlineData(20, 15, 0.5)]
    [InlineData(20, -15, 0.5)]
    [InlineData(20, 30, 0)]
    [InlineData(20, 60, 0)]
    public void A_teammate_in_front_within_30_degrees_blocks_the_line_of_fire(double metres, double degrees, double penalty)
    {
        Assert.Equal(penalty, FireLaneWith(At(metres, degrees)), precision: 9);
    }

    [Theory]
    [InlineData(10, 180, 1)]
    [InlineData(20, 165, 0.5)]
    [InlineData(20, 150, 0)]
    public void A_teammate_behind_in_line_counts_too_as_this_fighter_masks_its_fire(double metres, double degrees, double penalty)
    {
        Assert.Equal(penalty, FireLaneWith(At(metres, degrees)), precision: 9);
    }

    [Fact]
    public void A_teammate_beside_does_not_block()
    {
        Assert.Equal(0, FireLaneWith(At(10, 90)), precision: 9);
    }

    [Fact]
    public void A_fighter_of_another_group_in_front_does_not_count()
    {
        Assert.Equal(0, FireLaneWith(At(10, 0), unitId: "other"), precision: 9);
    }
}
