using Twin.Sim.Geometry;

namespace Twin.Sim.Tests.Geometry;

public class SegmentsTests
{
    // An L bending north at (100, 0); within 10 m of it, the inner corner of the bend is at (90, 10).
    private static readonly IReadOnlyList<Vec2> Bend = [new(0, 0), new(100, 0), new(100, 100)];

    [Fact]
    public void A_segment_inside_the_limit_stays_within_it()
    {
        Assert.True(Segments.StaysWithin(new Vec2(85, 5), new Vec2(95, 5), Bend, 10));
    }

    [Fact]
    public void A_segment_along_the_limit_stays_within_it()
    {
        Assert.True(Segments.StaysWithin(new Vec2(50, 10), new Vec2(90, 10), Bend, 10));
    }

    [Fact]
    public void A_short_segment_cutting_the_inner_corner_of_a_bend_leaves_the_limit_although_both_ends_are_on_it()
    {
        // Both ends are exactly 10 m from the bend; the middle, (89.95, 10.05), is 10.05 m from it.
        Assert.False(Segments.StaysWithin(new Vec2(89.9, 10), new Vec2(90, 10.1), Bend, 10));
    }

    [Fact]
    public void A_segment_ending_beyond_the_limit_leaves_it()
    {
        Assert.False(Segments.StaysWithin(new Vec2(95, -5), new Vec2(115, -5), Bend, 10));
    }
}
