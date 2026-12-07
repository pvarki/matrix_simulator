using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// Teammates do not stand in each other's line of fire (backlog 0008, decided 2026-12-04): no member ends with a teammate
/// in front of it within 30° of the threat's direction. The ground: open, with a finger of forest 8 m wide pointing at the
/// threat (east), its tip at x = 225. The shared area is a strip along the finger. Before this rule the first member took
/// the tip and the second stood 11 m straight behind it in the finger (measured 2026-12-04: (216, 150) and (205, 150)).
/// </summary>
public class DefendPositionFireLaneTests
{
    private static readonly Vec2 Ahead = new(1, 0);
    private static readonly ObservationSector East = new(Ahead, 60);
    private static readonly DefenceArea Strip = DefenceArea.Rectangle(new Vec2(155, 145), new Vec2(224, 155));

    private static bool InFront(Vec2 of, Vec2 other)
    {
        var v = other - of;
        var forward = (v.X * Ahead.X) + (v.Y * Ahead.Y);
        if (forward <= 0)
        {
            return false;
        }

        var degrees = Math.Atan2(Math.Abs((v.X * Ahead.Y) - (v.Y * Ahead.X)), forward) * 180 / Math.PI;
        return degrees < 30;
    }

    [Fact]
    public void DF1_two_teammates_in_a_narrow_strip_toward_the_threat_end_side_by_side_not_one_behind_the_other()
    {
        var world = TestMap.Create(widthMeters: 500, heightMeters: 300)
            .Fill(TerrainClass.Forest, fromX: 100, fromY: 146, toX: 225, toY: 154).Build();
        var sim = Scenario.ForCombat().WithTerrain(world)
            .WithFighter("m1", new Vec2(170, 150), Side.Blue, RulesOfEngagement.HoldFire, unitId: "team")
            .WithFighter("m2", new Vec2(165, 150), Side.Blue, RulesOfEngagement.HoldFire, unitId: "team")
            .Build();
        sim.Order("m1", new DefendPosition(Strip, East));
        sim.Order("m2", new DefendPosition(Strip, East));

        sim.RunFor(TimeSpan.FromMinutes(4));

        var a = sim.Unit("m1").Position.Xy;
        var b = sim.Unit("m2").Position.Xy;
        Assert.False(InFront(a, b), $"m2 at {b} stands in m1's line of fire from {a}");
        Assert.False(InFront(b, a), $"m1 at {a} stands in m2's line of fire from {b}");
    }
}
