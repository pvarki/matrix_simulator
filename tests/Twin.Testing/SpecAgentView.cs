using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Decisions;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.World;

namespace Twin.Testing;

/// <summary>
/// A hand-built <see cref="IAgentView"/> for testing decision code without a simulation (ADR 0019, "Where the code goes"):
/// an infantry fighter with the spec rifle and <see cref="SpecShooting.Rules"/>, standing on the ground of
/// <paramref name="Map"/> at <paramref name="At"/>, with no friends and no boundaries. Every contact is of an attacker.
/// </summary>
/// <param name="Map">The issued map.</param>
/// <param name="At">Where the agent stands.</param>
/// <param name="Contacts">The agent's contacts; each is of an enemy that has fired on it.</param>
public sealed record SpecAgentView(IWorldQuery Map, Vec2 At, IReadOnlyList<Contact> Contacts) : IAgentView
{
    /// <inheritdoc />
    public string AgentId { get; init; } = "blue";

    /// <inheritdoc />
    public Vec3 OwnPosition => At.WithZ(Map.GroundHeight(At.X, At.Y));

    /// <inheritdoc />
    public Posture Posture { get; init; } = Posture.Standing;

    /// <inheritdoc />
    public double TimeSeconds { get; init; }

    /// <inheritdoc />
    public IReadOnlyList<string> AttackerIds => [.. Contacts.Select(c => c.EnemyId).Order(StringComparer.Ordinal)];

    /// <inheritdoc />
    public CombatRules Rules { get; init; } = SpecShooting.Rules;

    /// <inheritdoc />
    public MovementProfile? Profile { get; init; } = SpecV01.Infantry;

    /// <inheritdoc />
    public WeaponProfile? Weapon { get; init; } = SpecShooting.Rifle;

    /// <inheritdoc />
    public IReadOnlyList<IReadOnlyList<Vec2>> HardBoundaries { get; init; } = [];

    /// <inheritdoc />
    public IReadOnlyList<Vec2> FriendPositions { get; init; } = [];
}
