using Twin.Sim.Combat;
using Twin.Sim.Events;

namespace Twin.Testing;

/// <summary>
/// Values and vocabulary of backlog 0006 part A2e (breaking contact, *irti*) as the tests use them. Values are
/// **[PROPOSAL]** starting values, gathered here so that calibrating them later does not change what a test checks.
/// </summary>
public static class SpecBreakContact
{
    /// <summary>
    /// A squad is out of contact once, for this long, no member in action has been in sight of an enemy in action and none
    /// has been shot at (BC3; 0004 S6b's 60 s), in seconds.
    /// </summary>
    public const double OutOfContactSeconds = 60;

    /// <summary>
    /// With the intent *entirely*, the squad leader's next point lies at most this far past a rally point still in the
    /// enemy's sight, along the axis (BC3b; 2 × <see cref="SpecAdvance.BoundMaxMeters"/>), in meters.
    /// </summary>
    public const double NextPointMaxMeters = 2 * SpecAdvance.BoundMaxMeters;

    /// <summary>
    /// After the contact was broken, the squad leader judges a new enemy to be the enemy it broke contact with when it is
    /// seen within this angle of the bearing from the leader to that enemy's last known positions (BC4b; product owner,
    /// 2026-12-04: the leader judges whether it is the same enemy, and if so uses what it knew of it), in degrees. The
    /// simulation's default, <c>AdvanceRules.SameEnemyDegrees</c>.
    /// </summary>
    public const double SameEnemyDegrees = 45;

    /// <summary>
    /// True if a member of squad <paramref name="squadId"/> in action has a line of sight to an enemy in action this tick
    /// (<see cref="Twin.Sim.Simulation.CanSee"/>: terrain and forest, wherever the member looks). Out of sight of every
    /// enemy, a squad can break contact (BC3).
    /// </summary>
    public static bool InSightOfAnEnemy(ScenarioRun sim, string squadId = "r1")
    {
        ArgumentNullException.ThrowIfNull(sim);
        var members = sim.Squad(squadId).Members
            .Select(m => sim.Unit(m.UnitId))
            .Where(u => u.Health != Health.OutOfAction)
            .ToList();
        var side = members.Select(u => u.Combatant?.Side).FirstOrDefault(s => s is not null);
        var enemies = sim.Simulation.Units
            .Where(u => u.Combatant is { } c && c.Side != side && u.Health != Health.OutOfAction)
            .ToList();
        return members.Any(m => enemies.Any(e => sim.Simulation.CanSee(m.Id, e.Id)));
    }

    /// <summary>True if an enemy shot at a member of squad <paramref name="squadId"/> this tick or earlier, after <paramref name="sinceSeconds"/>.</summary>
    public static bool ShotAtSince(ScenarioRun sim, double sinceSeconds, string squadId = "r1")
    {
        ArgumentNullException.ThrowIfNull(sim);
        var squad = sim.Squad(squadId);
        return sim.Events.OfType<ShotFired>().Any(e => e.Time > sinceSeconds && squad.Contains(e.TargetId));
    }
}
