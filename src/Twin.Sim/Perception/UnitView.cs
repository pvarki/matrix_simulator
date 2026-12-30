using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Decisions;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.Orders;
using Twin.Sim.Systems;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Sim.Perception;

/// <summary>
/// The <see cref="IAgentView"/> of one unit at this moment (ADR 0019): the engine builds it from the truth and hands it
/// to decision code, which sees no truth type. Enemies appear only as the unit's contacts.
/// </summary>
internal sealed class UnitView : IAgentView
{
    private readonly Simulation _simulation;
    private readonly Unit _unit;

    /// <summary>The view of <paramref name="unit"/>.</summary>
    /// <exception cref="InvalidOperationException">The simulation's terrain gives no <see cref="IWorldQuery"/>.</exception>
    public UnitView(Simulation simulation, Unit unit)
    {
        _simulation = simulation;
        _unit = unit;
        Map = simulation.Terrain as IWorldQuery ?? throw new InvalidOperationException("The terrain is not a world.");
        AttackerIds = [.. CombatQueries.Attackers(simulation, unit).Select(a => a.Id).Order(StringComparer.Ordinal)];
        HardBoundaries = (unit.CurrentOrder ?? unit.Drill?.SuspendedOrder) is MoveThroughCorridor corridor
            ? [.. corridor.Corridor.HardBoundaries.Select(b => b.Line)]
            : [];
        var side = unit.Combatant?.Side;
        FriendPositions = side is null
            ? []
            : [.. simulation.Units.Where(u => u != unit && u.Combatant?.Side == side).Select(u => u.Position.Xy)];
        LivingFriendPositions = side is null
            ? []
            : [.. simulation.Units.Where(u => u != unit && u.Combatant?.Side == side && u.Health != Health.OutOfAction).Select(u => u.Position.Xy)];
        InDugInPit = simulation.PitAt(unit.Position.Xy) is { } pit && pit.IsDugIn(simulation.Config.Digging);
    }

    /// <inheritdoc />
    public string AgentId => _unit.Id;

    /// <inheritdoc />
    public Vec3 OwnPosition => _unit.Position;

    /// <inheritdoc />
    public Posture Posture => _unit.Posture;

    /// <inheritdoc />
    public double TimeSeconds => _simulation.TimeSeconds;

    /// <inheritdoc />
    public IReadOnlyList<Contact> Contacts => _unit.Belief.Contacts;

    /// <inheritdoc />
    public IReadOnlyList<string> AttackerIds { get; }

    /// <inheritdoc />
    public IWorldQuery Map { get; }

    /// <inheritdoc />
    public CombatRules Rules => _simulation.Config.Combat;

    /// <inheritdoc />
    public MovementProfile? Profile => _unit.Profile;

    /// <inheritdoc />
    public WeaponProfile? Weapon => _unit.Combatant?.Weapon;

    /// <inheritdoc />
    public IReadOnlyList<IReadOnlyList<Vec2>> HardBoundaries { get; }

    /// <inheritdoc />
    public IReadOnlyList<Vec2> FriendPositions { get; }

    /// <inheritdoc />
    public IReadOnlyList<Vec2> LivingFriendPositions { get; }

    /// <inheritdoc />
    public bool InDugInPit { get; }
}
