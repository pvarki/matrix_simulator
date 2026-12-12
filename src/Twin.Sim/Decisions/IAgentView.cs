using Twin.Sim.Belief;
using Twin.Sim.Geometry;
using Twin.Sim.World;

namespace Twin.Sim.Decisions;

/// <summary>
/// What decision code may read about the world (docs/adr/0019-agents-decide-on-belief.md, "Where the code goes"). Code
/// in <c>Twin.Sim.Decisions</c> reads the world only through this view, never through the truth types; the
/// architecture tests enforce it. For now it gives the agent's id and position, its contacts, the time and the issued
/// map; later steps of backlog 0015 add the rest of the agent's own state, its own side and the rules.
/// </summary>
public interface IAgentView
{
    /// <summary>The agent's id.</summary>
    string AgentId { get; }

    /// <summary>The agent's own position, local meters. Exact in v1.</summary>
    Vec3 OwnPosition { get; }

    /// <summary>The current simulation time in seconds.</summary>
    double TimeSeconds { get; }

    /// <summary>The agent's contacts, ordered by enemy id.</summary>
    IReadOnlyList<Contact> Contacts { get; }

    /// <summary>The issued map. The true terrain in v1; later it may differ from the truth (ADR 0019, Q6).</summary>
    IWorldQuery Map { get; }
}
