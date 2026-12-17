using Twin.Sim.Geometry;

namespace Twin.Sim.Belief;

/// <summary>
/// What an agent believes about one enemy (docs/adr/0019-agents-decide-on-belief.md, "Belief in v1"). Only perception
/// creates contacts; decision code reads them through <see cref="Decisions.IAgentView"/>.
/// </summary>
/// <param name="EnemyId">The enemy. Identity is exact in v1.</param>
/// <param name="Position">The believed position, local meters.</param>
/// <param name="TimeSeconds">Simulation time when the belief was last refreshed.</param>
/// <param name="Source">Where the belief came from.</param>
/// <param name="Radius">How uncertain the position is, in meters; grows while the contact ages.</param>
public sealed record Contact(string EnemyId, Vec2 Position, double TimeSeconds, ContactSource Source, double Radius)
{
    /// <summary>
    /// The posture the agent believes the enemy in: the one it sees while it observes the enemy; null (unknown) otherwise,
    /// as an enemy out of sight may change it unseen (backlog 0015 B3). Decisions take an unknown posture at its worst.
    /// </summary>
    public Combat.Posture? Posture { get; init; }
}
