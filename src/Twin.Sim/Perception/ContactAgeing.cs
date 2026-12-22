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
    /// would see the muzzle flash); the guess's radius is the largest error (<see cref="Combat.ObservationRules.FiredUponRadius"/>).
    /// <para>
    /// If the agent already holds a fired-upon contact of the shooter, the guess does not replace it but is fused with it
    /// (backlog 0015 FC): each is weighted by <c>1/radius²</c>, the old radius first grown by its age, and the radius
    /// becomes <see cref="Combat.ObservationRules.FusedRadius"/>. A guess with radius 0 is exact and is taken as it is. A
    /// contact from another source, or one whose grown radius is 0, is replaced by the guess. Logs
    /// <see cref="FiredUpon"/> with the position and radius the contact now has.
    /// </para>
    /// <para>
    /// A position that comes from a sighting is kept while the shot can have come from there (backlog 0015 B4.14): the
    /// agent's own last-seen contact while it is within the guess's radius of the guess, a sighting it heard while it is
    /// within the guess's radius plus its own. The draw is made all the same; nothing changes and nothing is logged.
    /// </para>
    /// </summary>
    public static void FiredUpon(Simulation simulation, Unit agent, Unit shooter)
    {
        var held = agent.Belief.ByEnemy.GetValueOrDefault(shooter.Id);
        if (held?.Source == ContactSource.Observed)
        {
            return;
        }

        var rules = simulation.Config.Combat.Observation;
        var here = agent.Position.Xy;
        var truth = shooter.Position.Xy;
        var believed = truth;
        // Over an open line the flash and dust give a better guess than sound alone (decision 2026-12-10).
        var factor = CombatQueries.Sight(simulation, agent, shooter).IsVisible(simulation.Config.Combat, muzzleFlash: true)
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
        if (held is { Source: ContactSource.LastSeen or ContactSource.Reported } && Perceive.IsSighting(agent, held))
        {
            var reach = radius + (held.Source == ContactSource.Reported ? rules.RadiusAt(held, now) : 0);
            if (held.Position.DistanceTo(believed) <= reach + Tolerance.Epsilon)
            {
                return; // the shot can have come from where the enemy was seen: the sighting stays
            }
        }

        // Fuse with what it already believes from this shooter's fire; an exact guess or an exact old belief is not fused.
        if (radius > 0 && held is { Source: ContactSource.FiredUpon } && rules.RadiusAt(held, now) is > 0 and var before)
        {
            var weightBefore = 1 / (before * before);
            var weightShot = 1 / (radius * radius);
            believed = ((held.Position * weightBefore) + (believed * weightShot)) * (1 / (weightBefore + weightShot));
            radius = Combat.ObservationRules.FusedRadius(before, radius);
        }

        Perceive.FiredUpon(agent, shooter.Id, believed, radius, now);
        simulation.Log(new FiredUpon(now, agent.Id, shooter.Id, believed, radius));
    }

    /// <summary>
    /// Every fired-upon contact has grown since the last shot (<see cref="Combat.ObservationRules.RadiusAt"/>); one grown past
    /// the forget radius, and at least the memory time old, is forgotten (<see cref="Combat.ObservationRules.Forgets"/>), and
    /// <see cref="ContactForgotten"/> logged. A reported contact keeps its radius and is not forgotten (backlog 0015
    /// B4); a last-seen contact keeps its exact position, as before B3.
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
