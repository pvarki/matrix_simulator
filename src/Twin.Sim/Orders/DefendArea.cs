using Twin.Sim.Units;

namespace Twin.Sim.Orders;

/// <summary>
/// A squad order (backlog 0009): take a defensive position in <paramref name="Area"/> against a threat expected from
/// <paramref name="Threat"/>. A squad away from the area goes to its centre first, as on <see cref="Defend"/>. Then the
/// leader divides the area into one slice per team, side by side across the threat direction, and commands the squad;
/// each member, when the command reaches it, chooses its own position in its team's slice as on
/// <see cref="DefendPosition"/> and observes its team's share of the threat sector. The
/// <see cref="Events.SquadDefenceAssigned"/> event says how the leader divided the area. Accepted only by the leader of a
/// squad, with the limits of <see cref="DefendPosition"/> on the area and the threat sector.
/// </summary>
/// <param name="Area">Where the squad's positions may be.</param>
/// <param name="Threat">The direction the threat is expected from (centre and width).</param>
/// <param name="NoRetreat">True if the squad must never withdraw on its own (backlog 0023): the leader then never withdraws
/// because it is outnumbered, though a platoon leader's <see cref="Withdraw"/> still moves it.</param>
public sealed record DefendArea(DefenceArea Area, ObservationSector Threat, bool NoRetreat = false) : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(DefendArea));
        Area.AddTo(hash);
        hash.Add(Threat.Centre);
        hash.Add(Threat.WidthDegrees);
        hash.Add(NoRetreat);
    }
}
