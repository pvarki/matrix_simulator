using Twin.Sim.Events;
using Twin.Sim.Geometry;

namespace Twin.Testing;

/// <summary>
/// Values and vocabulary of backlog 0006 A2c (following a known enemy, ET1–ET4) as the tests use them. The values are the
/// simulation's defaults, **[PROPOSAL]** starting values.
/// </summary>
public static class SpecTracking
{
    /// <summary>A fighter's known position of an enemy in sight is updated once the enemy is this far from it, in metres (ET1).</summary>
    public const double TrackStepMeters = 2;

    /// <summary>
    /// A squad member reports a known enemy it sees this far from where it last reported or learned it, in metres (ET2);
    /// the report is relayed on until the leader knows a position within this distance.
    /// </summary>
    public const double TrackReportMeters = 10;

    /// <summary>Where <paramref name="agentId"/> knows <paramref name="enemyId"/> to be; null if it does not know of it.</summary>
    public static Vec2? KnownPosition(ScenarioRun sim, string agentId, string enemyId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Simulation.Snapshot().KnownEnemies
            .Where(k => k.AgentId == agentId && k.EnemyId == enemyId)
            .Select(k => (Vec2?)k.Position)
            .FirstOrDefault();
    }

    /// <summary>
    /// <paramref name="agentId"/>'s contact of <paramref name="enemyId"/> in the live snapshot, with its source, time and
    /// radius (backlog 0015 B2); null if it has none.
    /// </summary>
    public static KnownEnemySnapshot? Contact(ScenarioRun sim, string agentId, string enemyId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Simulation.Snapshot().KnownEnemies.FirstOrDefault(k => k.AgentId == agentId && k.EnemyId == enemyId);
    }
}
