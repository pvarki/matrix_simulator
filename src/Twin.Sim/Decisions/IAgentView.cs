using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.World;

namespace Twin.Sim.Decisions;

/// <summary>
/// What decision code may read about the world (docs/adr/0019-agents-decide-on-belief.md, "Where the code goes"). Code
/// in <c>Twin.Sim.Decisions</c> reads the world only through this view, never through the truth types; the
/// architecture tests enforce it. It gives the agent's id, own state, contacts, the time, the rules, its own side and
/// the issued map; later steps of backlog 0015 add the rest of the agent's own state.
/// </summary>
public interface IAgentView
{
    /// <summary>The agent's id.</summary>
    string AgentId { get; }

    /// <summary>The agent's own position, local meters. Exact in v1.</summary>
    Vec3 OwnPosition { get; }

    /// <summary>The agent's posture. Exact in v1.</summary>
    Posture Posture { get; }

    /// <summary>The current simulation time in seconds.</summary>
    double TimeSeconds { get; }

    /// <summary>The agent's contacts, ordered by enemy id.</summary>
    IReadOnlyList<Contact> Contacts { get; }

    /// <summary>
    /// The enemies in action that have fired on the agent (its attackers), ordered by id. Who fired is exact in v1;
    /// where they are is only what the contacts say.
    /// </summary>
    IReadOnlyList<string> AttackerIds { get; }

    /// <summary>The issued map. The true terrain in v1; later it may differ from the truth (ADR 0019, Q6).</summary>
    IWorldQuery Map { get; }

    /// <summary>The combat rules: posture heights, the drill's doctrine, observation.</summary>
    CombatRules Rules { get; }

    /// <summary>How the agent moves; null for an agent that does not.</summary>
    MovementProfile? Profile { get; }

    /// <summary>The agent's weapon; null for an agent that is not a fighter.</summary>
    WeaponProfile? Weapon { get; }

    /// <summary>The hard boundaries the agent may not cross: those of its corridor order, if it has one.</summary>
    IReadOnlyList<IReadOnlyList<Vec2>> HardBoundaries { get; }

    /// <summary>Where the other agents of its own side are, out of action or not. Exact in v1.</summary>
    IReadOnlyList<Vec2> FriendPositions { get; }

    /// <summary>Those of <see cref="FriendPositions"/> that are in action. Exact in v1.</summary>
    IReadOnlyList<Vec2> LivingFriendPositions => FriendPositions;

    /// <summary>True if the agent is in a pit that is dug in (<see cref="DiggingRules.MarkerProtection"/>, backlog 0029).</summary>
    bool InDugInPit => false;
}
