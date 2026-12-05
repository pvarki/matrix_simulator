using Twin.Sim.Events;
using Twin.Sim.Orders;

namespace Twin.Sim.Squads;

/// <summary>
/// A squad's defence of an area (backlog 0009): the platoon leader's <see cref="DefendArea"/> order and, once the leader
/// has placed the squad, the slices it divided the area into. It stands until the leader's next order.
/// </summary>
internal sealed class SquadDefence(DefendArea order)
{
    /// <summary>The order the squad defends on.</summary>
    public DefendArea Order { get; } = order;

    /// <summary>The slices, from left to right as seen facing the threat; null until the leader has placed the squad.</summary>
    public IReadOnlyList<DefenceSlice>? Slices { get; set; }

    /// <summary>Adds every field to the state hash.</summary>
    public void AddTo(StateHasher hash)
    {
        hash.Add(Order);
        hash.Add(Slices is not null);
        if (Slices is { } slices)
        {
            SquadDefenceAssignment.AddTo(hash, slices);
        }
    }
}

/// <summary>
/// The squad leader's command to take positions in a defence area (backlog 0009): each member takes
/// <see cref="DefendPosition"/> for its team's slice and its team's share of the threat sector.
/// </summary>
/// <param name="Order">The order the squad defends on.</param>
/// <param name="Slices">The slices, from left to right as seen facing the threat.</param>
internal sealed record SquadDefenceAssignment(DefendArea Order, IReadOnlyList<DefenceSlice> Slices) : Order
{
    /// <inheritdoc />
    public override string ToString() => nameof(DefendArea);

    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(SquadDefenceAssignment));
        hash.Add(Order);
        AddTo(hash, Slices);
    }

    internal static void AddTo(StateHasher hash, IReadOnlyList<DefenceSlice> slices) =>
        hash.AddAll(slices, slice =>
        {
            hash.Add(slice.Team);
            hash.Add(slice.FromMeters);
            hash.Add(slice.ToMeters);
            hash.Add(slice.Sector.Centre);
            hash.Add(slice.Sector.WidthDegrees);
        });
}
