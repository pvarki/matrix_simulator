using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Squads;

/// <summary>
/// The machine gunner's cover zone during another team's bound (backlog 0016, CF3; decided by the developer, 2026-12-14).
/// <para>
/// The anchor is the known enemy with the least sum of its distance to the nearest member of the bounding team and its
/// distance to the gunner: the part of the enemy nearest both, so a hook that sets off on the gunner's right is covered at
/// the enemy's right edge. The zone takes in the known enemies within 25 m of the anchor and reaches 5 m beyond the
/// outermost of them on each side, as a strip across the line from the gunner to the anchor, at the anchor's distance: a
/// lone enemy gets 10 m. The strip is cut into equal parts no longer than 5 m; the aim points are their middles, starting
/// at the end nearer the bounding team.
/// </para>
/// <para>
/// The rest of the group (CF3b), where fire shifts when own troops block the zone: the known enemies beyond the zone's far
/// end, linked to its enemies by steps of at most 25 m. Their strip lies along the zone's, from 5 m short of the nearest
/// of them to 5 m beyond the farthest, cut the same way, starting at the end nearer the zone.
/// </para>
/// </summary>
public class CoverZoneTests
{
    private const double Tolerance = 1e-6;

    /// <summary>A gunner, and its line of fire to an enemy line 250 m due north of it.</summary>
    private static readonly Vec2 Gunner = new(40, 0);

    private static readonly Vec2[] TeamOnTheRight = [new(80, 60), new(83, 60), new(86, 60)];
    private static readonly Vec2[] TeamOnTheLeft = [new(0, 60), new(-3, 60), new(-6, 60)];

    private static CoverZone? Zone(Vec2 gunner, IReadOnlyList<Vec2> movers, params Vec2[] enemies) =>
        CoverZone.Choose(gunner, movers, enemies, SpecCoverFire.Rules);

    private static void Near(Vec2 expected, Vec2 actual) =>
        Assert.True(expected.DistanceTo(actual) < Tolerance, $"expected {expected}, got {actual}");

    [Fact]
    public void A_hook_on_the_gunners_right_is_covered_at_the_enemys_right_edge()
    {
        // The gunner stands in the middle of the enemy's front; the hooking team sets off 50 m to its right.
        Vec2[] enemies = [new(-20, 250), new(0, 250), new(20, 250), new(40, 250)];

        var zone = Zone(new Vec2(10, 0), [new Vec2(60, 60), new Vec2(63, 60), new Vec2(66, 60)], enemies);

        Assert.NotNull(zone);
        Near(new Vec2(40, 250), zone.Anchor);
    }

    [Fact]
    public void A_hook_on_the_gunners_left_is_covered_at_the_enemys_left_edge()
    {
        Vec2[] enemies = [new(-20, 250), new(0, 250), new(20, 250), new(40, 250)];

        var zone = Zone(new Vec2(10, 0), [new Vec2(-40, 60), new Vec2(-43, 60), new Vec2(-46, 60)], enemies);

        Assert.NotNull(zone);
        Near(new Vec2(-20, 250), zone.Anchor);
    }

    [Fact]
    public void The_zone_takes_in_the_known_enemies_within_25_m_of_the_anchor_and_5_m_beyond()
    {
        // The anchor is (40, 250); (20, 250) lies within 25 m of it, (0, 250) and (-20, 250) do not.
        var zone = Zone(Gunner, TeamOnTheRight, new Vec2(-20, 250), new Vec2(0, 250), new Vec2(20, 250), new Vec2(40, 250));

        Assert.NotNull(zone);
        Near(new Vec2(40, 250), zone.Anchor);
        Near(new Vec2(45, 250), zone.From); // the end nearer the bounding team
        Near(new Vec2(15, 250), zone.To);
    }

    [Fact]
    public void A_lone_enemy_gets_a_zone_10_m_wide()
    {
        var zone = Zone(Gunner, TeamOnTheRight, new Vec2(40, 250));

        Assert.NotNull(zone);
        Near(new Vec2(45, 250), zone.From);
        Near(new Vec2(35, 250), zone.To);
    }

    [Fact]
    public void The_aim_points_are_5_m_apart_starting_at_the_end_nearer_the_bounding_team()
    {
        var zone = Zone(Gunner, TeamOnTheRight, new Vec2(20, 250), new Vec2(40, 250));

        Assert.NotNull(zone);
        Assert.Equal(6, zone.AimPoints.Count); // 30 m in six parts of 5 m
        double[] xs = [42.5, 37.5, 32.5, 27.5, 22.5, 17.5];
        for (var i = 0; i < xs.Length; i++)
        {
            Near(new Vec2(xs[i], 250), zone.AimPoints[i]);
        }
    }

    [Fact]
    public void With_the_team_on_the_left_the_aim_points_start_at_the_left_end()
    {
        var zone = Zone(Gunner, TeamOnTheLeft, new Vec2(40, 250));

        Assert.NotNull(zone);
        Near(new Vec2(35, 250), zone.From);
        Assert.Equal(2, zone.AimPoints.Count);
        Near(new Vec2(37.5, 250), zone.AimPoints[0]);
        Near(new Vec2(42.5, 250), zone.AimPoints[1]);
    }

    [Fact]
    public void The_zone_lies_across_the_line_of_fire()
    {
        // The line of fire runs north-east; a lone enemy's zone lies across it, 5 m to either side of the enemy.
        var anchor = new Vec2(100, 100);

        var zone = Zone(new Vec2(0, 0), [new Vec2(60, 0)], anchor);

        Assert.NotNull(zone);
        var across = zone.To - zone.From;
        Assert.Equal(10, across.Length, precision: 6);
        Assert.Equal(0, across.Dot(anchor.Normalized()), precision: 6);
        Near(anchor, zone.From + (across * 0.5));
        Near(new Vec2(100 + (5 / Math.Sqrt(2)), 100 - (5 / Math.Sqrt(2))), zone.From); // the end nearer (60, 0)
    }

    [Fact]
    public void No_known_enemy_gives_no_zone() =>
        Assert.Null(Zone(Gunner, TeamOnTheRight));

    [Fact]
    public void The_rest_of_the_group_lies_beyond_the_zones_far_end()
    {
        // The zone holds (40, 250) and (20, 250). (0, 250) is 20 m on from (20, 250) and (-20, 250) 20 m further, so they
        // are the rest of the group; (-100, 250) is 80 m off and is not.
        var zone = Zone(Gunner, TeamOnTheRight, new Vec2(40, 250), new Vec2(20, 250), new Vec2(0, 250), new Vec2(-20, 250),
            new Vec2(-100, 250));

        Assert.NotNull(zone);
        Near(new Vec2(15, 250), zone.To);
        Assert.Equal(6, zone.RestAimPoints.Count); // 5 to -25: 30 m in six parts of 5 m
        double[] xs = [2.5, -2.5, -7.5, -12.5, -17.5, -22.5];
        for (var i = 0; i < xs.Length; i++)
        {
            Near(new Vec2(xs[i], 250), zone.RestAimPoints[i]);
        }
    }

    [Fact]
    public void A_group_that_fits_in_the_zone_has_no_rest()
    {
        var zone = Zone(Gunner, TeamOnTheRight, new Vec2(40, 250), new Vec2(20, 250));

        Assert.NotNull(zone);
        Assert.Empty(zone.RestAimPoints);
    }
}
