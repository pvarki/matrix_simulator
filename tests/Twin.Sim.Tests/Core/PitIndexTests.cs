using Twin.Sim.Geometry;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// Backlog 0014, review of PR #73: the pit at a point is found through a grid index that looks only at the cells around
/// the point. On the map the tests of which pit a soldier is in cover it (<c>DiggingSystemTests</c>); these look far off
/// the map, where the cells run out, and expect an answer at once, as the scan of every pit gave.
/// </summary>
public class PitIndexTests
{
    /// <summary>Points no map reaches: far out, infinite or not a number.</summary>
    public static TheoryData<double, double> FarOff => new()
    {
        { 1e12, 50 },
        { 50, 1e12 },
        { double.PositiveInfinity, 50 },
        { -1e12, double.NegativeInfinity },
        { double.NaN, double.NaN },
    };

    /// <summary>A flat map 100 m across with one pit in its middle, so that the index is not empty.</summary>
    private static Simulation WithAPit()
    {
        var sim = Scenario.Create().WithTerrain(TestTerrain.Flat(100)).Build().Simulation;
        sim.AddPit(new Vec2(50, 50), 60);
        return sim;
    }

    [Theory(Timeout = 10_000)]
    [MemberData(nameof(FarOff))]
    public async Task A_point_far_off_the_map_is_in_no_pit(double x, double y)
    {
        var sim = WithAPit();

        var pit = await Task.Run(() => sim.PitAt(new Vec2(x, y)));

        Assert.Null(pit);
    }

    [Theory(Timeout = 10_000)]
    [MemberData(nameof(FarOff))]
    public async Task No_pit_lies_around_a_point_far_off_the_map(double x, double y)
    {
        var sim = WithAPit();

        var pits = await Task.Run(() => sim.PitsAt(new Vec2(x, y)));

        Assert.Empty(pits);
    }
}
