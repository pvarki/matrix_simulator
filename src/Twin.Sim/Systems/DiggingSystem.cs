using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Units;

namespace Twin.Sim.Systems;

/// <summary>
/// Soldiers dig in (backlog 0014). Last in the tick, so it sees where everyone ended it and who fired in it. A soldier
/// with nothing else to do digs: it stands still and idle, is not pinned or suppressed, runs no contact drill and has not fired for
/// <see cref="DiggingRules.QuietAfterShotSeconds"/>. It deepens the pit it stands in, or starts one where it stands. A pit
/// deepens by one tick per tick however many dig in it, and logs <see cref="PitDug"/> when its protection first reaches
/// <see cref="DiggingRules.MarkerProtection"/>, naming the first digger in id order.
/// </summary>
internal sealed class DiggingSystem : ISimSystem
{
    /// <inheritdoc />
    public void Update(Simulation simulation, double dtSeconds)
    {
        var rules = simulation.Config.Digging;
        if (!rules.Enabled)
        {
            return;
        }

        var now = simulation.TimeSeconds;
        var dug = new List<Pit>();
        foreach (var unit in simulation.Units)
        {
            if (!Digs(unit, rules, now))
            {
                continue;
            }

            var pit = simulation.PitAt(unit.Position.Xy) ?? simulation.NewPit(unit.Position.Xy, 0);
            if (dug.Contains(pit))
            {
                continue; // someone dug in it this tick: two dig no faster than one
            }

            dug.Add(pit);
            var before = pit.Protection;
            pit.Dig(dtSeconds, rules);
            if (before < rules.MarkerProtection && pit.Protection >= rules.MarkerProtection)
            {
                simulation.Log(new PitDug(now, unit.Id, pit.Id, pit.Centre));
            }
        }
    }

    /// <summary>True if <paramref name="unit"/> has nothing else to do than dig.</summary>
    private static bool Digs(Unit unit, DiggingRules rules, double now) =>
        // Health, not only the activity: FireSystem pins a soldier it hits, and the activity shows it from the next tick.
        unit.Combatant is not null && unit.Health is not (Health.Pinned or Health.OutOfAction) && unit.IsIdle &&
        unit.Velocity == Vec3.Zero &&
        !unit.IsSuppressed && unit.Drill is null &&
        now - unit.LastShotAt >= rules.QuietAfterShotSeconds - CombatQueries.TimeEpsilon;
}
