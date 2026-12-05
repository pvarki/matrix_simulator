using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;

namespace Twin.Sim.Systems;

/// <summary>
/// Moves units that have a <see cref="MoveTo"/> order in a straight line at their maximum ground speed times their
/// posture and wound factor, keeping them on the ground. Pinned, suppressed or posture-changing units do not move, nor
/// does a squad leader waiting for its squad (backlog 0004). A unit that reaches its destination logs
/// <see cref="Events.Arrived"/>, as a corridor move does (backlog 0006).
/// Slope effects, terrain cost and pathfinding are in <see cref="CorridorMovementSystem"/>.
/// </summary>
internal sealed class MovementSystem : ISimSystem
{
    /// <inheritdoc />
    public void Update(Simulation simulation, double dtSeconds)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        foreach (var unit in simulation.Units)
        {
            if (unit.Defence is not null && unit.CurrentOrder is not DefendPosition)
            {
                unit.Defence = null; // the order ended (the contact drill drops it, 0003): no walk, no hold (backlog 0007)
            }

            if (unit.CurrentOrder is DefendPosition)
            {
                DefendPositionMovement.Update(simulation, unit, dtSeconds); // walks the route to the chosen position
                continue;
            }

            if (unit.CurrentOrder is not MoveTo move || unit.IsImmobilized)
            {
                continue;
            }

            if (unit.HeldBySquad)
            {
                unit.Velocity = Vec3.Zero;
                CombatQueries.SetActivity(unit, UnitActivity.WaitingForSquad);
                continue;
            }

            var previous = unit.Position;
            var toTarget = move.Destination - previous.Xy;
            var stepLength = unit.MaxSpeedMps * unit.SpeedFactor * dtSeconds;
            var arrived = toTarget.Length <= stepLength;
            var next = arrived ? move.Destination : previous.Xy + (toTarget.Normalized() * stepLength);

            unit.Position = next.WithZ(simulation.Terrain.HeightAt(next));

            if (arrived)
            {
                unit.Velocity = Vec3.Zero;
                unit.CurrentOrder = null;
                unit.Activity = UnitActivity.Idle;
                simulation.Log(new Arrived(simulation.TimeSeconds, unit.Id, next)); // as a corridor move does (backlog 0006, AD1)
            }
            else
            {
                unit.Velocity = (unit.Position - previous) * (1 / dtSeconds);
                unit.Activity = UnitActivity.Moving;
            }
        }
    }
}
