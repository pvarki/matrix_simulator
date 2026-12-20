using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Sim.World;

namespace Twin.Sim.Systems;

/// <summary>
/// A fighter's <see cref="DefendPosition"/> order (backlog 0007): <see cref="Begin"/> chooses the position when the order
/// takes effect and logs <see cref="PositionChosen"/>; <see cref="Update"/> (called by <see cref="MovementSystem"/>) walks
/// the route to it, then makes the fighter crouch. <see cref="ObservationSystem"/> gives it the threat sector. The order
/// stays the unit's current order while it holds the position, so 0005's search does not move it. The contact drill (0003)
/// wins: it drops the order, so a fighter under fire ends the walk or the hold and is not sent back to it afterwards
/// (the ticket's proposal to keep the order for after the contact is not built). A new order ends the hold too. A fighter
/// its squad leader sends in a hurry (<see cref="DefenceState.Hurried"/>, backlog 0023) moves at
/// <see cref="RememberedPositionMoves.HurryFactor"/> in place of its walking speed.
/// </summary>
internal static class DefendPositionMovement
{
    /// <summary>
    /// Chooses the position for <paramref name="order"/> and logs why. If there is none (no point of the area can be
    /// reached, or none of the spots looked at has a field of fire), it logs <see cref="PositionNotFound"/>, the order
    /// ends and the fighter stays where it is. <paramref name="fromSquad"/>: its squad gave the order, so the search takes
    /// the crossing permits of the squad's defence (<see cref="DefencePreparation.Permits"/>) and sets aside the pits it
    /// does not count (<see cref="DefencePreparation.PitsSetAside"/>); an order of the operator's takes neither.
    /// </summary>
    public static void Begin(Simulation simulation, Unit unit, DefendPosition order, bool fromSquad = false)
    {
        var choice = DefendPositionSearch.Choose(
            simulation, unit, order.Area, order.Threat, fromSquad ? DefencePreparation.Permits(simulation, unit) : [],
            fromSquad ? DefencePreparation.PitsSetAside(simulation, unit) : []);
        if (choice is not { Route: { } route, Score: { } score })
        {
            if (choice?.NotFound is { } reason)
            {
                simulation.Log(new PositionNotFound(simulation.TimeSeconds, unit.Id, reason));
            }

            unit.CurrentOrder = null;
            return;
        }

        unit.Defence = new DefenceState(order.Threat, route, DefendPositionImprovement.StartThreshold) { FromSquad = fromSquad };
        simulation.Log(new PositionChosen(
            simulation.TimeSeconds, unit.Id, route[^1], score, choice.Alternatives, choice.NoCoverAvailable,
            choice.SpotsLooked, choice.SightLines));
    }

    /// <summary>Walks (or hurries) the fighter along its route for one tick; on arrival it goes idle and crouches.</summary>
    public static void Update(Simulation simulation, Unit unit, double dt)
    {
        if (unit.Defence is { Occupied: true } held)
        {
            DefendPositionImprovement.Update(simulation, unit, held); // backlog 0008
            return;
        }

        if (unit.Defence is not { Occupied: false } defence)
        {
            return;
        }

        if (unit.IsImmobilized || unit.HeldBySquad || unit.Profile is not { } profile || simulation.Terrain is not IWorldQuery world)
        {
            return; // paused: suppression, wounds or a posture change come first
        }

        var previous = unit.Position;
        var position = previous.Xy;
        var remaining = dt;
        var factor = defence.Hurried ? RememberedPositionMoves.HurryFactor(simulation, unit) : unit.SpeedFactor;
        while (remaining > 0 && defence.Next < defence.Route.Count)
        {
            var target = defence.Route[defence.Next];
            var speed = profile.SegmentSpeed(world, position, target) * factor;
            var needed = position.DistanceTo(target) / speed;
            if (needed <= remaining)
            {
                position = target;
                remaining -= needed;
                defence.Next++;
            }
            else
            {
                position += (target - position).Normalized() * (speed * remaining);
                remaining = 0;
            }
        }

        unit.Position = position.WithZ(world.GroundHeight(position.X, position.Y));
        if (defence.Next >= defence.Route.Count)
        {
            unit.Velocity = Vec3.Zero;
            CombatQueries.SetActivity(unit, UnitActivity.Idle);
            defence.Hurried = false;
            defence.Occupied = true;
            CombatQueries.WantPosture(unit, Posture.Crouching); // the firing posture of 0003
            return;
        }

        unit.Velocity = (unit.Position - previous) * (1 / dt);
        CombatQueries.SetActivity(unit, UnitActivity.Moving);
    }
}
