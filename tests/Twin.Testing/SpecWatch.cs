using Twin.Sim.Geometry;

namespace Twin.Testing;

/// <summary>
/// Vocabulary of backlog 0006 A2d (watching by direction, RC3, WD1, WD2) as the tests use it. A fighter "watches toward"
/// a direction when its watch direction (the centre of its first observation sector, 0004 S2c) is within half a sector's
/// width of it, so the direction lies inside the sector it watches.
/// </summary>
public static class SpecWatch
{
    /// <summary>Half an observation sector's width, in degrees: how far a watch may be off a direction and still watch it.</summary>
    public const double ToleranceDegrees = SpecSquad.SectorWidthDegrees / 2;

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

    /// <summary>True if <paramref name="agentId"/> watches toward <paramref name="direction"/> (within <see cref="ToleranceDegrees"/>).</summary>
    public static bool WatchesToward(ScenarioRun sim, string agentId, Vec2 direction) =>
        OffDegrees(sim, agentId, direction) <= ToleranceDegrees + 1e-6;

    /// <summary>True if <paramref name="agentId"/> watches toward <paramref name="point"/> as seen from where it stands.</summary>
    public static bool WatchesPoint(ScenarioRun sim, string agentId, Vec2 point)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return WatchesToward(sim, agentId, point - sim.Unit(agentId).Position.Xy);
    }

    /// <summary>A diagnostic: each fighter's watch direction and how far it is off <paramref name="point"/>.</summary>
    public static string Describe(ScenarioRun sim, IEnumerable<string> agentIds, Vec2 point)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return string.Join("; ", agentIds.Select(id =>
            $"{id} at {sim.Unit(id).Position.Xy} watches {sim.Unit(id).WatchDirection} ({OffDegrees(sim, id, point - sim.Unit(id).Position.Xy):0}° off {point})"));
    }
}
