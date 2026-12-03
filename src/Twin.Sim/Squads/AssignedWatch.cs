using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;

namespace Twin.Sim.Squads;

/// <summary>
/// A watch the squad leader gives a member by direction (backlog 0006 A2d, RC3): observation sectors, the first
/// one's centre where it looks, and whether it also watches the air.
/// </summary>
/// <param name="Sectors">The sectors it observes, at least one.</param>
/// <param name="Air">True if it also watches the air.</param>
internal sealed record AssignedWatch(IReadOnlyList<ObservationSector> Sectors, bool Air);

/// <summary>
/// The squad leader's watch assignment as a squad command (backlog 0006 A2d, RC3): each member's watch, and for a team
/// that comes up alongside another, each of its members' spots. Logged as <see cref="Events.CommandIssued"/> with the
/// text <c>AssignWatch</c>. Sorted by member id, so the state hash adds it in a fixed order (ADR 0005).
/// </summary>
internal sealed record SquadWatchAssignment(SortedDictionary<string, AssignedWatch> Watches, SortedDictionary<string, Vec2> Moves) : Order
{
    /// <inheritdoc />
    public override string ToString() => "AssignWatch";

    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(SquadWatchAssignment));
        hash.AddAll(Watches, watch =>
        {
            hash.Add(watch.Key);
            hash.AddAll(watch.Value.Sectors, sector =>
            {
                hash.Add(sector.Centre);
                hash.Add(sector.WidthDegrees);
            });
            hash.Add(watch.Value.Air);
        });
        hash.AddAll(Moves, move =>
        {
            hash.Add(move.Key);
            hash.Add(move.Value);
        });
    }
}
