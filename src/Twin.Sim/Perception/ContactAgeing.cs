using Twin.Sim.Belief;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Systems;
using Twin.Sim.Units;

namespace Twin.Sim.Perception;

/// <summary>
/// Belief from fire received, and its ageing (backlog 0015 B3, ADR 0019 Q1 and Q2; values in
/// <see cref="Combat.ObservationRules"/>).
/// </summary>
internal static class ContactAgeing
{
    /// <summary>
    /// <paramref name="agent"/> is fired upon by <paramref name="shooter"/>. Unless it observes the shooter, it believes
    /// it at the shooter's true position turned by a bearing error and stretched by a range error, both uniform and drawn
    /// for this shot from the agent's <see cref="RandomPurpose.FiredUponError"/> stream, and smaller over an open line (it
    /// would see the muzzle flash); the radius starts at the error size (<see cref="Combat.ObservationRules.FiredUponRadius"/>). Logs <see cref="FiredUpon"/>.
    /// The open line is judged now, from the agent's posture now, unless the caller judged it earlier with
    /// <paramref name="openLine"/> (a shot that forces the agent prone judges it before the pressure does).
    /// </summary>
    public static void FiredUpon(Simulation simulation, Unit agent, Unit shooter, bool? openLine = null)
    {
        if (agent.Belief.ByEnemy.GetValueOrDefault(shooter.Id)?.Source == ContactSource.Observed)
        {
            return;
        }

        var rules = simulation.Config.Combat.Observation;
        var here = agent.Position.Xy;
        var truth = shooter.Position.Xy;
        var believed = truth;
        // Over an open line the flash and dust give a better guess than sound alone (decision 2026-12-10).
        var factor = (openLine ?? OpenLine(simulation, agent, shooter))
            ? rules.OpenLineErrorFactor
            : 1;
        if (rules.FiredUponBearingErrorDegrees > 0 || rules.FiredUponRangeErrorFraction > 0)
        {
            var random = simulation.RandomFor(agent.Id, RandomPurpose.FiredUponError);
            var turn = ((2 * random.NextDouble()) - 1) * factor * rules.FiredUponBearingErrorDegrees * Math.PI / 180;
            var stretch = 1 + (((2 * random.NextDouble()) - 1) * factor * rules.FiredUponRangeErrorFraction);
            var offset = truth - here;
            var (sin, cos) = Math.SinCos(turn);
            believed = here + (new Vec2((offset.X * cos) - (offset.Y * sin), (offset.X * sin) + (offset.Y * cos)) * stretch);
        }

        var radius = rules.FiredUponRadius(truth.DistanceTo(here), factor);
        var now = simulation.TimeSeconds;
        Perceive.FiredUpon(agent, shooter.Id, believed, radius, now);
        simulation.Log(new FiredUpon(now, agent.Id, shooter.Id, believed, radius));
    }

    /// <summary>Whether <paramref name="agent"/>, in its posture now, has an open line to <paramref name="shooter"/>: it would see the muzzle flash.</summary>
    public static bool OpenLine(Simulation simulation, Unit agent, Unit shooter) =>
        CombatQueries.Sight(simulation, agent, shooter).IsVisible(simulation.Config.Combat, muzzleFlash: true);

    /// <summary>
    /// Every fired-upon contact has grown since the last shot (<see cref="Combat.ObservationRules.RadiusAt"/>); one grown past
    /// the forget radius, and at least the memory time old, is forgotten (<see cref="Combat.ObservationRules.Forgets"/>), and
    /// <see cref="ContactForgotten"/> logged. Last-seen and reported contacts do not
    /// age yet: they keep their exact position, as before backlog 0015 B3.
    /// </summary>
    public static void Age(Simulation simulation)
    {
        var rules = simulation.Config.Combat.Observation;
        var now = simulation.TimeSeconds;
        foreach (var unit in simulation.Units)
        {
            foreach (var contact in unit.Belief.Contacts.Where(c => rules.Forgets(c, now)).ToList())
            {
                Drop(simulation, unit, contact.EnemyId);
            }
        }
    }

    /// <summary><paramref name="unit"/> forgets its contact of <paramref name="enemyId"/>, and <see cref="ContactForgotten"/> is logged.</summary>
    public static void Drop(Simulation simulation, Unit unit, string enemyId)
    {
        Perceive.Dropped(unit, enemyId);
        simulation.Log(new ContactForgotten(simulation.TimeSeconds, unit.Id, enemyId));
    }
}
