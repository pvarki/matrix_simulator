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

    /// <summary>
    /// What the present placement is for (backlog 0013): <see cref="Order"/> itself for the primary positions; the same
    /// area with the threat turned toward a flank for exchange positions; a band behind the primary line, against the
    /// order's threat, for the backup positions. The leader estimates, places and reconsiders against this.
    /// </summary>
    public DefendArea Current { get; set; } = order;

    /// <summary>Which of the squad's positions the present placement is for (backlog 0013).</summary>
    public PositionKind Kind { get; set; } = PositionKind.Primary;

    /// <summary>Where the squad is in preparing its defence (backlog 0013).</summary>
    public PreparationStage Stage { get; set; } = PreparationStage.Placing;

    /// <summary>
    /// When the leader last reported on the present placement and stayed (backlog 0013): from then it waits for the
    /// members to settle before telling them to remember their positions. Null while the placement may still move.
    /// </summary>
    public double? ReadyAt { get; set; }

    /// <summary>The members that have acted on the leader's last command to remember or to go back (backlog 0013).</summary>
    public List<string> Acted { get; } = [];

    /// <summary>The kinds of positions the members have been told to remember, in order (backlog 0013).</summary>
    public List<PositionKind> Remembered { get; } = [];

    /// <summary>
    /// The slices and the place of the primary positions, kept when the members remember them (backlog 0013), so that
    /// they stand again when the squad goes back to its primary positions. Null until then.
    /// </summary>
    public (IReadOnlyList<DefenceSlice> Slices, DefencePlace Place)? Primary { get; set; }

    /// <summary>
    /// The primary line (backlog 0013): the mean position along the order's threat, measured from the area's centre, of
    /// the primary spots the leader listed when the members remembered them. The backup band lies behind it. Null until
    /// then.
    /// </summary>
    public double? PrimaryLine { get; set; }

    /// <summary>What the leader decided in the fight of the defence (backlog 0023).</summary>
    public DefenceFightState Fight { get; } = new();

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
        hash.Add(Current);
        hash.Add((long)Kind);
        hash.Add((long)Stage);
        hash.Add(ReadyAt);
        hash.AddAll(Acted, hash.Add);
        hash.AddAll(Remembered, kind => hash.Add((long)kind));
        hash.Add(Primary is not null);
        if (Primary is { } primary)
        {
            SquadDefenceAssignment.AddTo(hash, primary.Slices);
            SquadDefenceAssignment.AddTo(hash, primary.Place);
        }

        hash.Add(PrimaryLine);
        Fight.AddTo(hash);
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

/// <summary>Where a defending squad is in preparing its defence (backlog 0013).</summary>
internal enum PreparationStage
{
    /// <summary>The leader places the squad (estimates, places, reconsiders) and waits for the members to settle.</summary>
    Placing,

    /// <summary>The command to remember the positions is on its way to the members.</summary>
    Remembering,

    /// <summary>The members go back to their primary positions.</summary>
    Returning,

    /// <summary>Every step is done: the squad holds its primary positions.</summary>
    Done,

    /// <summary>An enemy was seen: the preparation stopped for good, and the squad fights where it stands.</summary>
    Stopped,
}

/// <summary>
/// The squad leader's command to remember the positions the members hold (backlog 0013): each member listed stores its
/// spot and sector under <paramref name="Kind"/> when the command reaches it.
/// </summary>
/// <param name="Kind">Which positions they are.</param>
/// <param name="Spots">Each member's spot and sector, as the leader logged them.</param>
internal sealed record SquadRememberPositions(PositionKind Kind, IReadOnlyList<RememberedSpot> Spots) : Order
{
    /// <inheritdoc />
    public override string ToString() => "RememberPositions";

    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(SquadRememberPositions));
        hash.Add((long)Kind);
        hash.AddAll(Spots, spot =>
        {
            hash.Add(spot.AgentId);
            hash.Add(spot.Spot);
            hash.Add(spot.Sector.Centre);
            hash.Add(spot.Sector.WidthDegrees);
        });
    }
}

/// <summary>
/// The squad leader's command to go back to remembered positions (backlog 0013): each member walks to its spot of
/// <paramref name="Kind"/> and holds it, observing the sector it remembers.
/// </summary>
/// <param name="Kind">Which positions to go back to.</param>
internal sealed record SquadReturnToPositions(PositionKind Kind) : Order
{
    /// <inheritdoc />
    public override string ToString() => "ReturnToPositions";

    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(SquadReturnToPositions));
        hash.Add((long)Kind);
    }
}
