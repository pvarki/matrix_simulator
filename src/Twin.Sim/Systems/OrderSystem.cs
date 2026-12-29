using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Sim.Systems;

/// <summary>
/// Applies the orders issued since the last tick, in issue order (ADR 0005), before every other system runs (ADR 0013).
/// <see cref="Simulation.Issue"/> and <see cref="Simulation.TryIssue"/> validate an order and queue it here; an order whose unit has gone out of action since
/// is dropped and logged as <see cref="Events.OrderRejected"/>. A new order ends the drill under fire, takes a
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
            if (OrderValidator.OutOfAction(unit) is { } outOfAction)
            {
                // Out of action since the order was accepted: it is dropped, and logged as rejected (ADR 0020). A guard: units
                // go out of action only in FireSystem, after this system, and orders are issued between ticks. It becomes a
                // real case once orders take time to arrive.
                simulation.Log(OrderValidator.Rejected(simulation.TimeSeconds, unitId, order, outOfAction));
                continue;
            }

            if (!PlatoonMovement.Applies(simulation, unitId, order))
            {
                continue; // a platoon move withdrawn before it took effect (0025)
            }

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

            if (simulation.SquadOf(unitId) is { } ordered && ordered.LeaderId == unitId)
            {
                // The platoon leader's orders stand over the leader's own decisions (backlog 0006 A2, AW6, AW8): any order
                // calls off a strike decision due; an order to hold or defend stands until a mission on the move.
                ordered.StrikeDecisionAt = null;
                if (order is Stop or Watch or Defend or BreakContact or DefendArea)
                {
                    ordered.HoldsOnOrder = true; // hold, defend or break contact: no strike, no chase (AW8, AW10, BC3)
                }
                else if (order is MoveTo or MoveThroughCorridor or ResumeMovement or TakeObjective or Attack or Reconnoitre)
                {
                    ordered.HoldsOnOrder = false; // a mission on the move: the leader may strike on its own (AW9)
                }

                // Reconnoitring stands until the platoon leader's next order (A2d, RC1); a posture, formation or fire command,
                // or taking up the halted movement, keeps it. Moving on, or any other order, ends the watch given by direction (RC3).
                if (order is not (SetPosture or SetSquadPosture or SetSquadFormation or DirectSquadFire or SquadCeaseFire or CeaseFire or ResumeMovement))
                {
                    ordered.Quiet = order is Reconnoitre;
                    ordered.FiredOn = false; // the platoon leader's rules of engagement stand again (RC2b)
                    ordered.MovingBack = false;
                }

                if (order is not (SetPosture or SetSquadPosture or SetSquadFormation or DirectSquadFire or SquadCeaseFire or CeaseFire))
                {
                    ordered.WatchAssignmentDue = null;
                    SquadAlerts.TakeBackWatch(simulation, ordered);
                }

                if (order is MoveTo or MoveThroughCorridor or Stop or Watch or TakeObjective or Defend or Attack or Reconnoitre or BreakContact or DefendArea)
                {
                    // Another mission order or a stop ends a defence of an area (backlog 0009); a new DefendArea replaces it.
                    // An order for the leader alone (FireAt, its own DefendPosition) leaves the squad's defence standing.
                    SquadDefending.End(simulation, ordered);
                }

                // A move ordered in contact follows the same rules as one that meets the enemy (A2d, AW16b): the leader
                // decides its reaction time later whether to strike or to go on by bounds.
                if (order is MoveTo or MoveThroughCorridor && unit.Combatant is { } combatant &&
                    unit.Belief.EnemyIds.Any(id => simulation.GetUnit(id).Health != Combat.Health.OutOfAction))
                {
                    ordered.StrikeDecisionAt = simulation.TimeSeconds + simulation.Config.SquadDoctrine.ReactionSeconds(combatant.Experience);
                    var destination = order switch
                    {
                        MoveTo moveTo => moveTo.Destination,
                        MoveThroughCorridor through => through.Destination,
                        _ => unit.Position.Xy,
                    };
                    ordered.MovingBack = SquadAdvancing.GoesBack(simulation, unit, destination); // A2e, BC7
                }
            }

            if (order is MoveTo or MoveThroughCorridor or Stop or Watch or TakeObjective or ResumeMovement or Defend or Attack or Reconnoitre or BreakContact or DefendArea &&
                simulation.SquadOf(unitId) is { Advance: not null } advancing && advancing.LeaderId == unitId)
            {
                // Another movement order or a stop overrides the advance (backlog 0006, AD8); a new objective replaces it.
                SquadAdvancing.End(simulation, advancing, unit, AdvanceEndReason.Order);
            }

            if (order is not (SetPosture or CeaseFire) && simulation.PlatoonLedBy(unitId) is { } platoonLed)
            {
                PlatoonMovement.End(simulation, platoonLed); // a new order to the platoon leader ends the platoon's move (0025)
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
                case TakeObjective take when simulation.SquadOf(unitId) is { } squad && squad.LeaderId == unitId:
                    StandDown(unit);
                    SquadAdvancing.Start(simulation, squad, unit, take.Objective, take); // backlog 0006
                    break;
                case Defend or Attack when simulation.SquadOf(unitId) is { } squad && squad.LeaderId == unitId:
                    StandDown(unit);
                    SquadAdvancing.StartMission(simulation, squad, unit, order); // backlog 0006 A2
                    break;
                case BreakContact breakContact when simulation.SquadOf(unitId) is { } squad && squad.LeaderId == unitId:
                    StandDown(unit);
                    SquadAdvancing.Start(simulation, squad, unit, breakContact.RallyPoint, breakContact, AdvanceMode.BreakContact); // A2e
                    break;
                case DefendArea area when simulation.SquadOf(unitId) is { } squad && squad.LeaderId == unitId:
                    StandDown(unit);
                    SquadDefending.Start(simulation, squad, unit, area); // backlog 0009
                    break;
                case TakeObjective or Defend or Attack or BreakContact or DefendArea:
                    break; // the unit lost command of its squad after the order was issued
                case Reconnoitre recon when simulation.SquadOf(unitId) is { } squad && squad.LeaderId == unitId:
                    // The squad moves to the point as on MoveTo, and briefs it as one; only the contact policy differs (A2d).
                    CombatQueries.EndOrder(unit);
                    StandDown(unit);
                    var move = new MoveTo(recon.Point);
                    unit.CurrentOrder = move;
                    SquadAlerts.Resume(simulation, squad, unit, newOrder: move);
                    squad.StartAfresh();
                    squad.NewMovementOrder(move, unitId);
                    SquadSystem.Command(simulation, squad, unit, move);
                    break;
                case Reconnoitre:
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

                    if (order is MoveTo platoonMove && simulation.PlatoonLedBy(unitId) is { } platoon)
                    {
                        PlatoonMovement.Start(simulation, platoon, unit, platoonMove); // a move of the whole platoon (backlog 0025)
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
    internal static void StandDown(Unit unit)
    {
        unit.IsAlerted = false;
        unit.WatchTarget = null;
        unit.HoldsWatch = false;
        unit.AssignedWatch = null;
        unit.Defence = null; // and from holding a defensive position it chose (backlog 0007)
    }
}
