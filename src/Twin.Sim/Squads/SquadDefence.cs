using Twin.Sim.Events;
using Twin.Sim.Geometry;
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

    /// <summary>The candidate places in the area (stage D3); null until the leader, standing in the area, looks at it.</summary>
    public IReadOnlyList<DefencePlace>? Places { get; set; }

    /// <summary>The places the leader has estimated so far, in the order of <see cref="Places"/>.</summary>
    public List<ScoredPlace> Candidates { get; } = [];

    /// <summary>
    /// The leader's looks at the place it is estimating now (stage D3b): the best spot it found for each member. Every
    /// member's share is looked at in the same tick, so this is empty between ticks.
    /// </summary>
    public List<SpotLook> Looks { get; } = [];

    /// <summary>The place the squad stands in; null until the leader has placed the squad.</summary>
    public DefencePlace? Place { get; set; }

    /// <summary>The places the leader has put the squad in so far, the present one last.</summary>
    public List<DefencePlace> Tried { get; } = [];

    /// <summary>
    /// The members that have acted on the assignment to the present place, in the order they did: the leader reconsiders
    /// the place when all in action have.
    /// </summary>
    public List<string> Taken { get; } = [];

    /// <summary>True once the leader has reconsidered the present place (it does so once for each placement).</summary>
    public bool Reconsidered { get; set; }

    /// <summary>Adds every field to the state hash.</summary>
    public void AddTo(StateHasher hash)
    {
        hash.Add(Order);
        hash.Add(Slices is not null);
        if (Slices is { } slices)
        {
            SquadDefenceAssignment.AddTo(hash, slices);
        }

        hash.Add(Places is not null);
        if (Places is { } places)
        {
            hash.AddAll(places, candidate => SquadDefenceAssignment.AddTo(hash, candidate));
        }

        hash.AddAll(Looks, look =>
        {
            hash.Add(look.Unit);
            hash.Add(look.Spot);
            hash.Add(look.Weight);
            hash.Add(look.Score);
            hash.Add(look.FieldOfFire);
            hash.AddAll(look.Seen, seen => hash.Add(seen is null ? -1L : seen.Value ? 1L : 0L));
        });
        hash.AddAll(Candidates, candidate =>
        {
            SquadDefenceAssignment.AddTo(hash, candidate.Place);
            hash.Add(candidate.Score.Combined);
            hash.Add(candidate.Score.Sight);
            hash.Add(candidate.Score.Total);
        });

        hash.Add(Place is not null);
        if (Place is { } place)
        {
            SquadDefenceAssignment.AddTo(hash, place);
        }

        hash.AddAll(Tried, tried => SquadDefenceAssignment.AddTo(hash, tried));
        hash.AddAll(Taken, hash.Add);
        hash.Add(Reconsidered);
    }
}

/// <summary>
/// The squad leader's command to take positions in a defence area (backlog 0009): each member takes
/// <see cref="DefendPosition"/> for its team's slice and its team's share of the threat sector.
/// </summary>
/// <param name="Order">The order the squad defends on.</param>
/// <param name="Slices">The slices, from left to right as seen facing the threat.</param>
/// <param name="Place">The place in the area the slices are cut from (stage D3).</param>
/// <param name="SpacingMeters">The best distance between neighbours: the place's width over the members (stage D3b).</param>
internal sealed record SquadDefenceAssignment(DefendArea Order, IReadOnlyList<DefenceSlice> Slices, DefencePlace Place, double SpacingMeters) : Order
{
    /// <inheritdoc />
    public override string ToString() => nameof(DefendArea);

    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(SquadDefenceAssignment));
        hash.Add(Order);
        AddTo(hash, Slices);
        AddTo(hash, Place);
        hash.Add(SpacingMeters);
    }

    internal static void AddTo(StateHasher hash, DefencePlace place)
    {
        hash.Add(place.FromMeters);
        hash.Add(place.ToMeters);
        hash.Add(place.BackMeters);
        hash.Add(place.FrontMeters);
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

/// <summary>
/// What one member brings to a place, as the squad leader judges it (backlog 0009, stage D3b): from the best spot the
/// leader found for it, or from where it stands.
/// </summary>
/// <param name="Weight">How many times it counts: 3 for the machine gunner, otherwise 1.</param>
/// <param name="Score">The spot's calm score for the whole threat sector; 0 if it is not in the place.</param>
/// <param name="FieldOfFire">The share of the threat sector's sample points it sees; 0 if it is not in the place.</param>
/// <param name="Unit">The member.</param>
/// <param name="Spot">The spot; null if it brings nothing (no spot in the place).</param>
/// <param name="Seen">Which sample points in front of the spot it sees; null for a point off the map.</param>
internal sealed record SpotLook(string Unit, double Weight, double Score, double FieldOfFire, Vec2? Spot, IReadOnlyList<bool?> Seen);
