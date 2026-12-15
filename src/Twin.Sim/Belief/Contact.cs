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
public sealed record Contact(string EnemyId, Vec2 Position, double TimeSeconds, ContactSource Source, double Radius);
