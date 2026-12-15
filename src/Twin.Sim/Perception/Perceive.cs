using Twin.Sim.Belief;
using Twin.Sim.Geometry;
using Twin.Sim.Units;

namespace Twin.Sim.Perception;

/// <summary>
/// The only writer of <see cref="AgentBelief"/> (docs/adr/0019-agents-decide-on-belief.md, "Three sides"): spotting,
/// tracking, spot reports, the briefing at resume and dropping a contact all set or remove contacts here. In v1 every
/// contact is exact when it is set: radius 0. Observation outranks hearsay: a report or fire about an enemy the unit
/// observes moves the contact's position, as before contacts had a source, but it stays observed.
/// </summary>
internal static class Perceive
{
    /// <summary>The unit observes <paramref name="enemyId"/> at <paramref name="position"/> now.</summary>
    public static void Observed(Unit unit, string enemyId, Vec2 position, double now) =>
        unit.Belief.SetContact(new Contact(enemyId, position, now, ContactSource.Observed, 0));

    /// <summary>
    /// The unit still observes its contact of <paramref name="enemyId"/>, where it believes it: refreshed now. Every tick, so
    /// the state hash and the snapshot see the time. The replay gives an observed contact the snapshot's time, which this
    /// matches.
    /// </summary>
    public static void StillObserved(Unit unit, string enemyId, double now)
    {
        if (unit.Belief.ByEnemy.GetValueOrDefault(enemyId) is { } contact && contact.TimeSeconds != now)
        {
            unit.Belief.SetContact(contact with { Source = ContactSource.Observed, TimeSeconds = now });
        }
    }

    /// <summary>The unit has lost sight of <paramref name="enemyId"/>: its position stays where it was last seen.</summary>
    public static void LostSight(Unit unit, string enemyId, double now)
    {
        if (unit.Belief.ByEnemy.GetValueOrDefault(enemyId) is { } contact)
        {
            unit.Belief.SetContact(contact with { Source = ContactSource.LastSeen, TimeSeconds = now });
        }
    }

    /// <summary>The unit was told of <paramref name="enemyId"/> at <paramref name="position"/>.</summary>
    public static void Reported(Unit unit, string enemyId, Vec2 position, double now) =>
        unit.Belief.SetContact(new Contact(enemyId, position, now, KeepObserved(unit, enemyId, ContactSource.Reported), 0));

    /// <summary>The unit is fired on by <paramref name="enemyId"/>, which it places at <paramref name="position"/>.</summary>
    public static void FiredUpon(Unit unit, string enemyId, Vec2 position, double now) =>
        unit.Belief.SetContact(new Contact(enemyId, position, now, KeepObserved(unit, enemyId, ContactSource.FiredUpon), 0));

    /// <summary>The unit forgets its contact of <paramref name="enemyId"/>.</summary>
    public static void Dropped(Unit unit, string enemyId) => unit.Belief.ForgetContact(enemyId);

    /// <summary><see cref="ContactSource.Observed"/> if the unit observes the enemy now, else <paramref name="source"/>.</summary>
    private static ContactSource KeepObserved(Unit unit, string enemyId, ContactSource source) =>
        unit.Belief.ByEnemy.GetValueOrDefault(enemyId)?.Source == ContactSource.Observed ? ContactSource.Observed : source;
}
