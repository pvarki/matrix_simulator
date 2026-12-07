using Twin.Sim.Geometry;

namespace Twin.Testing;

/// <summary>
/// Vocabulary of backlog 0006 A2d (watching by direction, RC3, WD1, WD2) as the tests use it. A fighter watches a
/// direction when the centre of his watch (his watch direction) is within the focus, ±15°, of it (product owner
/// 2026-12-03: whoever watches the most important direction looks straight at it, not from the corner of his eye).
/// </summary>
public static class SpecWatch
{
    /// <summary>How far a fighter's watch direction may be off a direction he watches, in degrees (the focus half angle).</summary>
    public const double ToleranceDegrees = SpecSpotting.FocusHalfAngleDegrees;

    /// <summary>The angle in degrees between <paramref name="agentId"/>'s watch direction and <paramref name="direction"/>.</summary>
    public static double OffDegrees(ScenarioRun sim, string agentId, Vec2 direction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var watch = sim.Unit(agentId).WatchDirection;
        if (watch.Length <= 1e-9 || direction.Length <= 1e-9)
        {
            return 180;
        }

        return Math.Acos(Math.Clamp(watch.Normalized().Dot(direction.Normalized()), -1, 1)) * 180 / Math.PI;
    }

    /// <summary>True if <paramref name="agentId"/> watches <paramref name="direction"/> (within <see cref="ToleranceDegrees"/>).</summary>
    public static bool WatchesToward(ScenarioRun sim, string agentId, Vec2 direction) =>
        OffDegrees(sim, agentId, direction) <= ToleranceDegrees + 1e-6;

    /// <summary>
    /// True if <paramref name="agentId"/> watches toward one of <paramref name="points"/> as seen from where it stands:
    /// toward an enemy (a fighter firing at a group of enemies looks at the ones in his own fire area).
    /// </summary>
    public static bool WatchesAnyOf(ScenarioRun sim, string agentId, IEnumerable<Vec2> points)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(points);
        var at = sim.Unit(agentId).Position.Xy;
        return points.Any(p => WatchesToward(sim, agentId, p - at));
    }

    /// <summary>A diagnostic: each fighter's watch direction and how far it is off <paramref name="point"/>.</summary>
    public static string Describe(ScenarioRun sim, IEnumerable<string> agentIds, Vec2 point)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return string.Join("; ", agentIds.Select(id =>
            $"{id} at {sim.Unit(id).Position.Xy} watches {sim.Unit(id).WatchDirection} ({OffDegrees(sim, id, point - sim.Unit(id).Position.Xy):0}° off {point})"));
    }

    /// <summary>A diagnostic: each fighter's watch direction and how far it is off <paramref name="direction"/>.</summary>
    public static string DescribeToward(ScenarioRun sim, IEnumerable<string> agentIds, Vec2 direction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return string.Join("; ", agentIds.Select(id =>
            $"{id} watches {sim.Unit(id).WatchDirection} ({OffDegrees(sim, id, direction):0}° off {direction})"));
    }
}
