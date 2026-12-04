using Twin.Sim.Orders;
using Twin.Sim.Units;

namespace Twin.Sim.Systems;

/// <summary>
/// Applies the orders issued since the last tick, in issue order (ADR 0005), before every other system runs (ADR 0013).
/// <see cref="Simulation.Issue"/> validates an order and queues it here. A new order ends the drill under fire, takes a
/// member out of its squad's movement and replaces the unit's current order; posture, squad posture, squad formation,
/// squad fire (S5b) and cease-fire orders keep it.
/// </summary>
internal sealed class OrderSystem : ISimSystem
{
    private readonly List<(string UnitId, Order Order)> _pendingOrders = [];

    /// <summary>Queues a validated order for the next tick.</summary>
    internal void Enqueue(string unitId, Order order) => _pendingOrders.Add((unitId, order));

    /// <summary>
    /// True if <paramref name="unitId"/> has a <see cref="DefendPosition"/> order queued that has not taken effect yet: it is
    /// about to choose its position (backlog 0008: its teammates do not count it where it stands).
    /// </summary>
    internal bool IsAboutToDefend(string unitId) =>
        _pendingOrders.Skip(_applying + 1).Any(p => p.Order is DefendPosition && string.Equals(p.UnitId, unitId, StringComparison.Ordinal));

    /// <summary>The index of the queued order being applied now; -1 between ticks. Orders after it are still to come.</summary>
    private int _applying = -1;

    /// <inheritdoc />
    public void Update(Simulation simulation, double dtSeconds)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        for (_applying = 0; _applying < _pendingOrders.Count; _applying++)
        {
            var (unitId, order) = _pendingOrders[_applying];
            var unit = simulation.GetUnit(unitId);
            if (order is not (SetPosture or SetSquadPosture or DirectSquadFire or SquadCeaseFire) &&
                !(order is Rejoin && simulation.SquadOf(unitId)?.IsFollowing(unitId) == true))
            {
                ContactDrillSystem.End(simulation, unit); // any new order ends the drill under fire
                ContactDrillSystem.Answer(unit); // and the leader's order stands against the fire it answers
            }

            if (order is not Rejoin && simulation.SquadOf(unitId) is { } detachedFrom && detachedFrom.LeaderId != unitId)
            {
                detachedFrom.Detach(unitId); // any order straight to a member takes it out of the squad's movement
            }

            if (order is not (SetPosture or SetSquadPosture or SetSquadFormation or DirectSquadFire or SquadCeaseFire) &&
                simulation.SquadOf(unitId) is { } waiting &&
                waiting.LeaderId == unitId)
            {
                waiting.OrderRequestedAt = null; // an order of its own replaces asking for the old one
            }

            switch (order)
            {
                case SetPosture posture:
                    CombatQueries.WantPosture(unit, posture.Posture); // keeps the current order
                    break;
                case CeaseFire:
                    if (unit.CurrentOrder is FireAt)
                    {
                        CombatQueries.EndOrder(unit);
                    }

                    break;
                case SetSquadPosture or SetSquadFormation when simulation.SquadOf(unitId) is { } squad && squad.LeaderId == unitId:
                    SquadSystem.Command(simulation, squad, unit, order); // keeps the current order
                    break;
                case SetSquadPosture or SetSquadFormation:
                    break; // the unit lost command of its squad after the order was issued
                case DirectSquadFire when simulation.SquadOf(unitId) is { } squad && squad.LeaderId == unitId:
                    SquadSystem.DistributeFire(simulation, squad, unit); // keeps the current order (S5b)
                    break;
                case SquadCeaseFire when simulation.SquadOf(unitId) is { } squad && squad.LeaderId == unitId:
                    SquadSystem.Command(simulation, squad, unit, order); // keeps the current order (S5b)
                    break;
                case DirectSquadFire or SquadCeaseFire:
                    break; // the unit lost command of its squad after the order was issued
                case ResumeMovement when simulation.SquadOf(unitId) is { } squad && squad.LeaderId == unitId:
                    SquadAlerts.Resume(simulation, squad, unit);
                    break;
                case ResumeMovement:
                    break; // the unit lost command of its squad after the order was issued
                case Rejoin when simulation.SquadOf(unitId) is { } squad && !squad.IsFollowing(unitId):
                    CombatQueries.EndOrder(unit);
                    StandDown(unit);
                    squad.Rejoin(unitId);
                    break;
                case Rejoin:
                    break; // already following
                case DefendPosition defend:
                    CombatQueries.EndOrder(unit);
                    StandDown(unit);
                    unit.CurrentOrder = order;
                    DefendPositionMovement.Begin(simulation, unit, defend); // chooses the position (backlog 0007)
                    break;
                case Watch watch:
                    CombatQueries.EndOrder(unit); // stops, as with Stop
                    StandDown(unit);
                    unit.WatchDirection = watch.Direction.Normalized();
                    unit.HoldsWatch = true;
                    break;
                case Stop:
                    CombatQueries.EndOrder(unit);
                    StandDown(unit);
                    unit.CurrentOrder = null;
                    break;
                case MoveTo or MoveThroughCorridor or FireAt:
                    CombatQueries.EndOrder(unit);
                    StandDown(unit);
                    unit.CurrentOrder = order;
                    if (order is MoveTo or MoveThroughCorridor && simulation.SquadOf(unitId) is { } led && led.LeaderId == unitId)
                    {
                        SquadAlerts.Resume(simulation, led, unit, newOrder: order); // a new movement order ends a halt (S5a1)
                        led.StartAfresh();
                        led.NewMovementOrder(order, unitId);
                        SquadSystem.Command(simulation, led, unit, order); // the leader briefs its squad (backlog 0004, S2b)
                    }

                    break;
                default:
                    throw new InvalidOperationException($"Unhandled order type {order.GetType().Name}.");
            }
        }

        _pendingOrders.Clear();
        _applying = -1;
    }

    /// <summary>
    /// A new order for the unit itself ends what it did on knowing of an enemy (backlog 0004 S5a1): it no longer stands
    /// still for it nor watches it.
    /// </summary>
    private static void StandDown(Unit unit)
    {
        unit.IsAlerted = false;
        unit.WatchTarget = null;
        unit.HoldsWatch = false;
        unit.Defence = null; // and from holding a defensive position it chose (backlog 0007)
    }
}
