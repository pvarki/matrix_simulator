using Twin.Sim.Units;

namespace Twin.Sim.Orders;

/// <summary>
/// Find a firing / defensive position (backlog 0007): the fighter scores the reachable points of
/// <paramref name="Area"/> by cover from, and field of fire into, the <paramref name="Threat"/> sector (and by elevation
/// and the way there), walks to the best one and occupies it: crouching, observing the threat sector. The
/// <see cref="Events.PositionChosen"/> event says why it chose the point. Accepted only by a fighter; rejected for an area
/// with no size or wholly off the map, or a threat sector with no direction or a width outside (0, 360].
/// </summary>
/// <param name="Area">Where the position may be.</param>
/// <param name="Threat">The direction the threat is expected from (centre and width).</param>
/// <param name="SpacingMeters">
/// The best distance to the neighbours, set by a squad leader placing its squad (backlog 0009, stage D3b): the place's
/// width over the members. Null for a fighter's own order: 0008's doctrine interval (twice it in the open).
/// </param>
public sealed record DefendPosition(DefenceArea Area, ObservationSector Threat, double? SpacingMeters = null) : Order
{
    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(DefendPosition));
        Area.AddTo(hash);
        hash.Add(Threat.Centre);
        hash.Add(Threat.WidthDegrees);
        hash.Add(SpacingMeters);
    }
}
