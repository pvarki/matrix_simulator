using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Units;

namespace Twin.Sim.Perception;

/// <summary>
/// The only writer of <see cref="AgentBelief"/> (docs/adr/0019-agents-decide-on-belief.md, "Three sides"): spotting,
/// tracking, spot reports, the briefing at resume, fire received, ageing and dropping a contact all set or remove contacts
/// here. A contact is exact when it is set (radius 0), except one from fire received (backlog 0015 B3). Observation
/// outranks hearsay: a report about an enemy the unit observes moves the contact's position, as before contacts had a
/// source, but it stays observed; fire from an enemy the unit observes changes nothing. A contact has a posture only
/// while the unit observes the enemy: the one it sees (backlog 0015 B3).
/// </summary>
internal static class Perceive
{
    /// <summary>The unit observes <paramref name="enemyId"/> at <paramref name="position"/>, in <paramref name="posture"/>, now.</summary>
    public static void Observed(Unit unit, string enemyId, Vec2 position, Posture posture, double now) =>
        unit.Belief.SetContact(new Contact(enemyId, position, now, ContactSource.Observed, 0) { Posture = posture });

    /// <summary>
    /// The unit still observes its contact of <paramref name="enemyId"/>, where it believes it, and sees it in
    /// <paramref name="posture"/>: refreshed now. Every tick, so the state hash and the snapshot see the time. The replay
    /// gives an observed contact the snapshot's time, which this matches.
    /// </summary>
    public static void StillObserved(Unit unit, string enemyId, Posture posture, double now)
    {
        if (unit.Belief.ByEnemy.GetValueOrDefault(enemyId) is { } contact && (contact.TimeSeconds != now || contact.Posture != posture))
        {
            unit.Belief.SetContact(contact with { Source = ContactSource.Observed, TimeSeconds = now, Posture = posture });
        }
    }

    /// <summary>
    /// The unit has lost sight of <paramref name="enemyId"/>: its position stays where it was last seen; its posture is
    /// unknown, as the enemy may change it unseen.
    /// </summary>
    public static void LostSight(Unit unit, string enemyId, double now)
    {
        if (unit.Belief.ByEnemy.GetValueOrDefault(enemyId) is { } contact)
        {
            unit.Belief.SetContact(contact with { Source = ContactSource.LastSeen, TimeSeconds = now, Posture = null });
        }
    }

    /// <summary>
    /// The unit was told of <paramref name="enemyId"/> at <paramref name="position"/>. A report tells no posture; one about an
    /// enemy the unit observes keeps the posture it sees.
    /// </summary>
    public static void Reported(Unit unit, string enemyId, Vec2 position, double now)
    {
        var source = KeepObserved(unit, enemyId, ContactSource.Reported);
        var posture = source == ContactSource.Observed ? unit.Belief.ByEnemy[enemyId].Posture : null;
        unit.Belief.SetContact(new Contact(enemyId, position, now, source, 0) { Posture = posture });
    }

    /// <summary>
    /// The unit is fired on by <paramref name="enemyId"/>, which it does not observe, and believes it at
    /// <paramref name="believed"/>, <paramref name="radius"/> uncertain (backlog 0015 B3). A contact it had not before is
    /// one it knows only from fire until <see cref="Noticed"/>.
    /// </summary>
    public static void FiredUpon(Unit unit, string enemyId, Vec2 believed, double radius, double now)
    {
        if (!unit.Belief.ByEnemy.ContainsKey(enemyId))
        {
            unit.KnownOnlyFromFire.Add(enemyId);
        }

        unit.Belief.SetContact(new Contact(enemyId, believed, now, ContactSource.FiredUpon, radius));
    }

    /// <summary>
    /// The unit's squad alert has taken in its contact of <paramref name="enemyId"/> (<c>SquadAlerts.Learn</c>). True if
    /// the unit knew of the enemy only from fire received until now, so the contact is new to it as a squad member.
    /// </summary>
    public static bool Noticed(Unit unit, string enemyId) => unit.KnownOnlyFromFire.Remove(enemyId);

    /// <summary>
    /// The unit forgets its contact of <paramref name="enemyId"/>, and its spotting of it: seeing the enemy again is
    /// spotting it anew.
    /// </summary>
    public static void Dropped(Unit unit, string enemyId)
    {
        unit.Belief.ForgetContact(enemyId);
        unit.KnownOnlyFromFire.Remove(enemyId);
        unit.Spotted.Remove(enemyId);
        unit.SpotProgress.Remove(enemyId);
    }

    /// <summary><see cref="ContactSource.Observed"/> if the unit observes the enemy now, else <paramref name="source"/>.</summary>
    private static ContactSource KeepObserved(Unit unit, string enemyId, ContactSource source) =>
        unit.Belief.ByEnemy.GetValueOrDefault(enemyId)?.Source == ContactSource.Observed ? ContactSource.Observed : source;
}
