using Twin.Sim.Combat;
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

    // How long a lookup may take before it counts as never ending. Each lookup runs on a thread of its own and the test
    // joins it, so neither the lookup nor the wait needs the thread pool, which other tests keep busy on a small CI
    // runner (xUnit's Timeout and Task.Run both wait in that pool, which made these tests time out on Windows CI, #113).
    private static readonly TimeSpan AtOnce = TimeSpan.FromSeconds(10);

    [Theory]
    [MemberData(nameof(FarOff))]
    public void A_point_far_off_the_map_is_in_no_pit(double x, double y)
    {
        var sim = WithAPit();

        Pit? pit = null;
        var lookup = new Thread(() => pit = sim.PitAt(new Vec2(x, y))) { IsBackground = true };
        lookup.Start();

        Assert.True(lookup.Join(AtOnce), $"The lookup did not end within {AtOnce.TotalSeconds} s.");
        Assert.Null(pit);
    }

    [Theory]
    [MemberData(nameof(FarOff))]
    public void No_pit_lies_around_a_point_far_off_the_map(double x, double y)
    {
        var sim = WithAPit();

        List<Pit>? pits = null;
        var lookup = new Thread(() => pits = sim.PitsAt(new Vec2(x, y))) { IsBackground = true };
        lookup.Start();

        Assert.True(lookup.Join(AtOnce), $"The lookup did not end within {AtOnce.TotalSeconds} s.");
        Assert.Empty(pits!);
    }
}
