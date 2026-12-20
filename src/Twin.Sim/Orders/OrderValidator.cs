using System.Globalization;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Sim.Orders;

/// <summary>
/// Checks an order when it is issued (<see cref="Simulation.Issue"/>, <see cref="Simulation.TryIssue"/>). The first
/// failing check decides the reason and the message, so the checks run in a fixed order.
/// </summary>
internal static class OrderValidator
{
    /// <summary>Why <paramref name="unitId"/> cannot take <paramref name="order"/>, or null if it can.</summary>
    public static OrderRejection? Check(Simulation simulation, string unitId, Order order)
    {
        // Only the public orders of this assembly may be issued: not the simulation's internal commands
        // (DeployAtForestEdge) and not a subclass from another assembly.
        var type = order.GetType();
        if (!type.IsPublic || type.Assembly != typeof(Order).Assembly)
        {
            return Reject(OrderRejectionReason.NotIssuable, $"Order type {type.Name} cannot be issued.");
        }

        if (!simulation.TryGetUnit(unitId, out var unit))
        {
            return Reject(OrderRejectionReason.UnknownUnit, $"No unit with id '{unitId}'.");
        }

        if (OutOfAction(unit) is { } outOfAction)
        {
            return outOfAction;
        }

        if (order is FireAt fireAt && CheckFireAt(simulation, unit, fireAt) is { } fire)
        {
            return fire;
        }

        if (order is SetPosture or CeaseFire && unit.Combatant is null)
        {
            return Reject(OrderRejectionReason.NotAFighter, $"Unit '{unitId}' is not a fighter.");
        }

        if (order is SetSquadPosture or SetSquadFormation or ResumeMovement or DirectSquadFire or SquadCeaseFire or TakeObjective or Defend or Attack or Reconnoitre or BreakContact or DefendArea or Withdraw &&
            simulation.SquadOf(unitId)?.LeaderId != unitId)
        {
            return Reject(OrderRejectionReason.NotASquadLeader, $"Unit '{unitId}' does not lead a squad.");
        }

        // A withdrawal goes to the backup positions the squad remembered in its preparation (backlog 0023, criterion 16).
        if (order is Withdraw && simulation.SquadOf(unitId) is { } withdrawing && !Systems.DefenceWithdrawal.CanWithdraw(simulation, withdrawing))
        {
            throw new OrderRejectedException($"Squad '{withdrawing.Id}' defends no area with backup positions to withdraw to.");
        }

        if (order is BreakContact { Intent: var intent } && !Enum.IsDefined(intent))
        {
            return Reject(OrderRejectionReason.InvalidValue, $"Unknown break-contact intent {intent}.");
        }

        if (order is SetSquadFormation { Formation: var formation } && !Enum.IsDefined(formation))
        {
            return Reject(OrderRejectionReason.InvalidValue, $"Unknown formation {formation}.");
        }

        var posture = order switch
        {
            SetPosture p => p.Posture,
            SetSquadPosture p => p.Posture,
            _ => (Posture?)null,
        };
        if (posture is { } wanted && !Enum.IsDefined(wanted))
        {
            return Reject(OrderRejectionReason.InvalidValue, $"Unknown posture {wanted}.");
        }

        if (order is Rejoin && (simulation.SquadOf(unitId) is not { } own || own.LeaderId == unitId))
        {
            return Reject(OrderRejectionReason.NotASquadMember, $"Unit '{unitId}' is not a squad member who could rejoin its squad.");
        }

        if (order is Watch { Direction: var direction } &&
            (!double.IsFinite(direction.X) || !double.IsFinite(direction.Y) || direction.Length <= Tolerance.Epsilon))
        {
            return Reject(OrderRejectionReason.InvalidValue, $"A watch order needs a finite direction, not {direction}.");
        }

        if (order is MoveTo move && !simulation.Terrain.Contains(move.Destination))
        {
            return Reject(OrderRejectionReason.OffTheMap, $"Destination {move.Destination} is outside the map.");
        }

        var point = order switch
        {
            TakeObjective take => take.Objective,
            Defend held => held.Position,
            Attack attack => attack.Objective,
            Reconnoitre recon => recon.Point,
            BreakContact breakContact => breakContact.RallyPoint,
            _ => (Vec2?)null,
        };
        if (point is { } objective && !simulation.Terrain.Contains(objective))
        {
            return Reject(OrderRejectionReason.OffTheMap, $"{order.GetType().Name}'s point {objective} is outside the map.");
        }

        return order switch
        {
            MoveThroughCorridor corridorOrder => CheckCorridorOrder(simulation, unit, corridorOrder),
            DefendPosition defend => CheckDefendPosition(simulation, unit, defend),

            // The same limits on the area and the threat sector as for one fighter (backlog 0009), from where the leader is.
            DefendArea squadDefence => CheckDefendPosition(simulation, unit, new DefendPosition(squadDefence.Area, squadDefence.Threat)),
            _ => null,
        };
    }

    /// <summary>The rejection of any order to <paramref name="unit"/> because it is out of action, or null.</summary>
    public static OrderRejection? OutOfAction(Unit unit) => unit.Health == Health.OutOfAction
        ? Reject(OrderRejectionReason.OutOfAction, $"Unit '{unit.Id}' is out of action.")
        : null;

    /// <summary>
    /// The event for <paramref name="rejection"/>. It names the order by its type only: a record's text depends on the
    /// culture and on property names (ADR 0014).
    /// </summary>
    public static OrderRejected Rejected(double time, string unitId, Order order, OrderRejection rejection) =>
        new(time, unitId, order.GetType().Name, rejection.Reason, rejection.Text);

    private static OrderRejection Reject(OrderRejectionReason reason, string text) => new(reason, text);

    private static OrderRejection? CheckDefendPosition(Simulation simulation, Unit unit, DefendPosition order)
    {
        if (order.SpacingMeters is { } spacing && (!double.IsFinite(spacing) || spacing <= 0))
        {
            return Reject(OrderRejectionReason.InvalidValue, string.Create(CultureInfo.InvariantCulture, $"The spacing must be a positive distance, not {spacing}."));
        }

        if (unit.Combatant is null || unit.Profile is null)
        {
            return Reject(OrderRejectionReason.NotAFighter, $"Unit '{unit.Id}' is not a fighter.");
        }

        if (order.Area is not { IsValid: true } area)
        {
            return Reject(OrderRejectionReason.InvalidValue, "A defence area needs finite values and a positive size.");
        }

        if (order.Threat is not { } threat || !double.IsFinite(threat.Centre.X) || !double.IsFinite(threat.Centre.Y) ||
            threat.Centre.Length <= Tolerance.Epsilon)
        {
            return Reject(OrderRejectionReason.InvalidValue, "The threat sector needs a finite direction.");
        }

        if (!double.IsFinite(threat.WidthDegrees) || threat.WidthDegrees <= 0 || threat.WidthDegrees > 360)
        {
            return Reject(
                OrderRejectionReason.InvalidValue,
                string.Create(CultureInfo.InvariantCulture, $"The threat sector's width must be in (0, 360] degrees, not {threat.WidthDegrees}."));
        }

        if (simulation.Terrain is not IWorldQuery world)
        {
            return Reject(OrderRejectionReason.NeedsRasterWorld, "A defence position needs a raster world with terrain classes.");
        }

        var (southWest, northEast) = area.Bounds;
        if (northEast.X < world.Bounds.MinX || southWest.X > world.Bounds.MaxX ||
            northEast.Y < world.Bounds.MinY || southWest.Y > world.Bounds.MaxY)
        {
            return Reject(OrderRejectionReason.OffTheMap, "The defence area is outside the map.");
        }

        // The search walks a grid over everything between the fighter and the area, and scores every point of the area.
        // Both limits guard its cost; they are not military reasons, so they count as invalid values (ADR 0020).
        if (Math.Max(northEast.X - southWest.X, northEast.Y - southWest.Y) > Systems.DefendPositionSearch.MaxAreaSideMeters)
        {
            return Reject(
                OrderRejectionReason.InvalidValue,
                string.Create(CultureInfo.InvariantCulture, $"The defence area is larger than {Systems.DefendPositionSearch.MaxAreaSideMeters} m across."));
        }

        var from = unit.Position.Xy;
        var farthest = new[] { southWest, northEast, new Vec2(southWest.X, northEast.Y), new Vec2(northEast.X, southWest.Y) }
            .Max(corner => corner.DistanceTo(from));
        if (farthest > Systems.DefendPositionSearch.MaxDistanceMeters)
        {
            return Reject(
                OrderRejectionReason.InvalidValue,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The defence area reaches {farthest:0} m from the unit, more than {Systems.DefendPositionSearch.MaxDistanceMeters} m."));
        }

        return null;
    }

    private static OrderRejection? CheckFireAt(Simulation simulation, Unit unit, FireAt order)
    {
        if (unit.Combatant is not { } shooter)
        {
            return Reject(OrderRejectionReason.NotAFighter, $"Unit '{unit.Id}' is not a fighter.");
        }

        // An order read from a file may leave the target out: that is a wrong target, not a programming error.
        if (order.TargetId is null)
        {
            return Reject(OrderRejectionReason.InvalidTarget, "The fire order names no target.");
        }

        if (!simulation.TryGetUnit(order.TargetId, out var target) || target.Combatant is not { } other)
        {
            return Reject(OrderRejectionReason.InvalidTarget, $"No fighter with id '{order.TargetId}'.");
        }

        if (target == unit || other.Side == shooter.Side)
        {
            return Reject(OrderRejectionReason.InvalidTarget, $"'{order.TargetId}' is on {unit.Id}'s own side.");
        }

        return null;
    }

    private static OrderRejection? CheckCorridorOrder(Simulation simulation, Unit unit, MoveThroughCorridor order)
    {
        if (order.Corridor is not { } corridor)
        {
            return Reject(OrderRejectionReason.InvalidValue, "The order has no corridor.");
        }

        if (simulation.Terrain is not IWorldQuery world)
        {
            return Reject(OrderRejectionReason.NeedsRasterWorld, "Corridor orders need a raster world with terrain classes.");
        }

        if (unit.Profile is null)
        {
            return Reject(OrderRejectionReason.NoMovementProfile, $"Unit '{unit.Id}' has no movement profile.");
        }

        if (corridor.Centerline is not { Count: >= 2 })
        {
            return Reject(OrderRejectionReason.InvalidValue, "A corridor's centerline needs at least two points.");
        }

        if (!simulation.Terrain.Contains(order.Destination))
        {
            return Reject(OrderRejectionReason.OffTheMap, $"The corridor ends at {order.Destination}, outside the map.");
        }

        if (corridor.Width <= 0 || corridor.SoftMargin < 0 || corridor.SoftPenalty < 0)
        {
            return Reject(
                OrderRejectionReason.InvalidValue,
                "A corridor needs a positive width and a non-negative soft margin and penalty.");
        }

        foreach (var (name, point) in new[] { ("starts", unit.Position.Xy), ("would end", order.Destination) })
        {
            if (Segments.DistanceToPolyline(point, corridor.Centerline) > corridor.OuterLimit)
            {
                return Reject(
                    OrderRejectionReason.OutsideCorridor,
                    $"Unit '{unit.Id}' {name} at {point}, outside the corridor's outer limit.");
            }

            var terrain = world.ClassAt(point.X, point.Y);
            if (unit.Profile.BaseSpeed(terrain) <= 0)
            {
                return Reject(
                    OrderRejectionReason.ImpassableTerrain,
                    $"Unit '{unit.Id}' {name} at {point}, in impassable terrain ({terrain}).");
            }
        }

        return null;
    }
}
