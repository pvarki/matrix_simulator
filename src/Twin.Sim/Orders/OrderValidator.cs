using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Sim.Orders;

/// <summary>
/// Checks an order when it is issued (<see cref="Simulation.Issue"/>). The first failing check decides the message, so the
/// checks run in a fixed order.
/// </summary>
internal static class OrderValidator
{
    /// <summary>Throws <see cref="OrderRejectedException"/> if <paramref name="unitId"/> cannot take <paramref name="order"/>.</summary>
    public static void Validate(Simulation simulation, string unitId, Order order)
    {
        // Only the public orders of this assembly may be issued: not the simulation's internal commands
        // (DeployAtForestEdge) and not a subclass from another assembly.
        var type = order.GetType();
        if (!type.IsPublic || type.Assembly != typeof(Order).Assembly)
        {
            throw new OrderRejectedException($"Order type {type.Name} cannot be issued.");
        }

        if (!simulation.TryGetUnit(unitId, out var unit))
        {
            throw new OrderRejectedException($"No unit with id '{unitId}'.");
        }

        if (unit.Health == Health.OutOfAction)
        {
            throw new OrderRejectedException($"Unit '{unitId}' is out of action.");
        }

        if (order is FireAt fireAt)
        {
            ValidateFireAt(simulation, unit, fireAt);
        }

        if (order is SetPosture or CeaseFire && unit.Combatant is null)
        {
            throw new OrderRejectedException($"Unit '{unitId}' is not a fighter.");
        }

        if (order is SetSquadPosture or SetSquadFormation or ResumeMovement or DirectSquadFire or SquadCeaseFire or TakeObjective or Defend or Attack or Reconnoitre or BreakContact or DefendArea or Withdraw &&
            simulation.SquadOf(unitId)?.LeaderId != unitId)
        {
            throw new OrderRejectedException($"Unit '{unitId}' does not lead a squad.");
        }

        // A withdrawal goes to the backup positions the squad remembered in its preparation (backlog 0023, criterion 16).
        if (order is Withdraw && simulation.SquadOf(unitId) is { } withdrawing && !Systems.DefenceWithdrawal.CanWithdraw(simulation, withdrawing))
        {
            throw new OrderRejectedException($"Squad '{withdrawing.Id}' defends no area with backup positions to withdraw to.");
        }

        if (order is BreakContact { Intent: var intent } && !Enum.IsDefined(intent))
        {
            throw new OrderRejectedException($"Unknown break-contact intent {intent}.");
        }

        if (order is SetSquadFormation { Formation: var formation } && !Enum.IsDefined(formation))
        {
            throw new OrderRejectedException($"Unknown formation {formation}.");
        }

        var posture = order switch
        {
            SetPosture p => p.Posture,
            SetSquadPosture p => p.Posture,
            _ => (Posture?)null,
        };
        if (posture is { } wanted && !Enum.IsDefined(wanted))
        {
            throw new OrderRejectedException($"Unknown posture {wanted}.");
        }

        if (order is Rejoin && (simulation.SquadOf(unitId) is not { } own || own.LeaderId == unitId))
        {
            throw new OrderRejectedException($"Unit '{unitId}' is not a squad member who could rejoin its squad.");
        }

        if (order is Watch { Direction: var direction } &&
            (!double.IsFinite(direction.X) || !double.IsFinite(direction.Y) || direction.Length <= Tolerance.Epsilon))
        {
            throw new OrderRejectedException($"A watch order needs a finite direction, not {direction}.");
        }

        if (order is MoveTo move && !simulation.Terrain.Contains(move.Destination))
        {
            throw new OrderRejectedException($"Destination {move.Destination} is outside the map.");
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
            throw new OrderRejectedException($"{order.GetType().Name}'s point {objective} is outside the map.");
        }

        if (order is MoveThroughCorridor corridorOrder)
        {
            ValidateCorridorOrder(simulation, unit, corridorOrder);
        }

        if (order is DefendPosition defend)
        {
            ValidateDefendPosition(simulation, unit, defend);
        }

        if (order is DefendArea squadDefence)
        {
            // The same limits on the area and the threat sector as for one fighter (backlog 0009), from where the leader is.
            ValidateDefendPosition(simulation, unit, new DefendPosition(squadDefence.Area, squadDefence.Threat));
        }
    }

    private static void ValidateDefendPosition(Simulation simulation, Unit unit, DefendPosition order)
    {
        if (order.SpacingMeters is { } spacing && (!double.IsFinite(spacing) || spacing <= 0))
        {
            throw new OrderRejectedException($"The spacing must be a positive distance, not {spacing}.");
        }

        if (unit.Combatant is null || unit.Profile is null)
        {
            throw new OrderRejectedException($"Unit '{unit.Id}' is not a fighter.");
        }

        if (order.Area is not { IsValid: true } area)
        {
            throw new OrderRejectedException("A defence area needs finite values and a positive size.");
        }

        if (order.Threat is not { } threat || !double.IsFinite(threat.Centre.X) || !double.IsFinite(threat.Centre.Y) ||
            threat.Centre.Length <= Tolerance.Epsilon)
        {
            throw new OrderRejectedException("The threat sector needs a finite direction.");
        }

        if (!double.IsFinite(threat.WidthDegrees) || threat.WidthDegrees <= 0 || threat.WidthDegrees > 360)
        {
            throw new OrderRejectedException($"The threat sector's width must be in (0, 360] degrees, not {threat.WidthDegrees}.");
        }

        if (simulation.Terrain is not IWorldQuery world)
        {
            throw new OrderRejectedException("A defence position needs a raster world with terrain classes.");
        }

        var (southWest, northEast) = area.Bounds;
        if (northEast.X < world.Bounds.MinX || southWest.X > world.Bounds.MaxX ||
            northEast.Y < world.Bounds.MinY || southWest.Y > world.Bounds.MaxY)
        {
            throw new OrderRejectedException("The defence area is outside the map.");
        }

        // The search walks a grid over everything between the fighter and the area, and scores every point of the area.
        if (Math.Max(northEast.X - southWest.X, northEast.Y - southWest.Y) > Systems.DefendPositionSearch.MaxAreaSideMeters)
        {
            throw new OrderRejectedException(
                $"The defence area is larger than {Systems.DefendPositionSearch.MaxAreaSideMeters} m across.");
        }

        var from = unit.Position.Xy;
        var farthest = new[] { southWest, northEast, new Vec2(southWest.X, northEast.Y), new Vec2(northEast.X, southWest.Y) }
            .Max(corner => corner.DistanceTo(from));
        if (farthest > Systems.DefendPositionSearch.MaxDistanceMeters)
        {
            throw new OrderRejectedException(
                $"The defence area reaches {farthest:0} m from the unit, more than {Systems.DefendPositionSearch.MaxDistanceMeters} m.");
        }
    }

    private static void ValidateFireAt(Simulation simulation, Unit unit, FireAt order)
    {
        if (unit.Combatant is not { } shooter)
        {
            throw new OrderRejectedException($"Unit '{unit.Id}' is not a fighter.");
        }

        if (!simulation.TryGetUnit(order.TargetId, out var target) || target.Combatant is not { } other)
        {
            throw new OrderRejectedException($"No fighter with id '{order.TargetId}'.");
        }

        if (target == unit || other.Side == shooter.Side)
        {
            throw new OrderRejectedException($"'{order.TargetId}' is on {unit.Id}'s own side.");
        }
    }

    private static void ValidateCorridorOrder(Simulation simulation, Unit unit, MoveThroughCorridor order)
    {
        var corridor = order.Corridor ?? throw new OrderRejectedException("The order has no corridor.");
        if (simulation.Terrain is not IWorldQuery)
        {
            throw new OrderRejectedException("Corridor orders need a raster world with terrain classes.");
        }

        if (unit.Profile is null)
        {
            throw new OrderRejectedException($"Unit '{unit.Id}' has no movement profile.");
        }

        if (corridor.Centerline is not { Count: >= 2 })
        {
            throw new OrderRejectedException("A corridor's centerline needs at least two points.");
        }

        if (!simulation.Terrain.Contains(order.Destination))
        {
            throw new OrderRejectedException($"The corridor ends at {order.Destination}, outside the map.");
        }

        if (corridor.Width <= 0 || corridor.SoftMargin < 0 || corridor.SoftPenalty < 0)
        {
            throw new OrderRejectedException("A corridor needs a positive width and a non-negative soft margin and penalty.");
        }

        var world = (IWorldQuery)simulation.Terrain;
        foreach (var (name, point) in new[] { ("starts", unit.Position.Xy), ("would end", order.Destination) })
        {
            if (Segments.DistanceToPolyline(point, corridor.Centerline) > corridor.OuterLimit)
            {
                throw new OrderRejectedException($"Unit '{unit.Id}' {name} at {point}, outside the corridor's outer limit.");
            }

            var terrain = world.ClassAt(point.X, point.Y);
            if (unit.Profile.BaseSpeed(terrain) <= 0)
            {
                throw new OrderRejectedException($"Unit '{unit.Id}' {name} at {point}, in impassable terrain ({terrain}).");
            }
        }
    }
}
