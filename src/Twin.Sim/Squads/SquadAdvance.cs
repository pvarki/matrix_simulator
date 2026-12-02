using System.Globalization;
using Twin.Sim.Corridors;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;

namespace Twin.Sim.Squads;

/// <summary>
/// A squad's advance by bounds toward an objective (backlog 0006): the objective, the axis, whose turn it is, and the
/// bound under way.
/// </summary>
internal sealed class SquadAdvance(Vec2 objective, Vec2 axisStart, IReadOnlyList<string> turns, Corridor? corridor, bool strike = false)
{
    /// <summary>
    /// True for the squad leader's own strike at a weak enemy (backlog 0006 A2): no bound is kept outside assault
    /// distance, and it ends when every known enemy is out of action, or when the estimate turns strong.
    /// </summary>
    public bool Strike { get; } = strike;

    /// <summary>
    /// The squad's corridor when the order came, if the objective lies inside it: it still limits the bounds, even after a
    /// formation move has dropped it from the squad (AB2). Null when there was none, or the objective lies outside it and
    /// overrides it (backlog 0006, AB1). The forest edge on the way never limits the bounds (AB3).
    /// </summary>
    public Corridor? Corridor { get; } = corridor;

    /// <summary>The point to take.</summary>
    public Vec2 Objective { get; } = objective;

    /// <summary>Where the squad leader was when the order arrived: the start of the axis.</summary>
    public Vec2 AxisStart { get; } = axisStart;

    /// <summary>The axis's direction, from <see cref="AxisStart"/> toward <see cref="Objective"/>, a unit vector (north if they coincide).</summary>
    public Vec2 AxisDirection { get; } = (objective - axisStart).Length > 1e-9 ? (objective - axisStart).Normalized() : new Vec2(0, 1);

    /// <summary>The teams in the order they take turns: point, command, support (AD4).</summary>
    public IReadOnlyList<string> Turns { get; } = turns;

    /// <summary>Index into <see cref="Turns"/> of the team whose turn it is.</summary>
    public int NextTurn { get; set; }

    /// <summary>The bound under way, until its team is ready to fire; null between bounds.</summary>
    public BoundToPosition? Bound { get; set; }

    /// <summary>
    /// True once the front team is at assault distance: within <see cref="AdvanceRules.AssaultDistanceMeters"/> plus
    /// <see cref="AdvanceRules.BoundMinAheadMeters"/> of a known enemy, so no bound past it could stay outside assault
    /// distance (AB5). No team bounds beyond it; the others come level.
    /// </summary>
    public bool AtAssaultDistance { get; set; }

    /// <summary>
    /// True once the advance has ended at the objective or at assault distance (AD7): the squad holds where it is and keeps
    /// firing, and 0005's own moves still stand aside, until the leader's next order or until it learns of a new enemy
    /// (AB4).
    /// </summary>
    public bool Holding { get; set; }

    /// <summary>
    /// When the squad leader looks for an intermediate point again, having found none for any team; null if it looks now.
    /// </summary>
    public double? SearchAfter { get; set; }

    /// <summary>
    /// The squad leader's request to its platoon leader to bound across a drawn hard boundary of the kept corridor (AC2),
    /// while it waits for the answer; null otherwise.
    /// </summary>
    public CrossingRequest? Request { get; set; }

    /// <summary>How far along the axis a point lies: its progress toward the objective.</summary>
    public double Progress(Vec2 point) => (point - AxisStart).Dot(AxisDirection);

    /// <summary>Adds every field to the state hash.</summary>
    public void AddTo(StateHasher hash)
    {
        hash.Add(Objective);
        hash.Add(AxisStart);
        hash.Add(Strike);
        hash.Add(Corridor is not null);
        Corridor?.AddTo(hash);
        hash.AddAll(Turns, hash.Add);
        hash.Add(NextTurn);
        hash.Add(Bound);
        hash.Add(AtAssaultDistance);
        hash.Add(Holding);
        hash.Add(SearchAfter);
        hash.Add(Request is not null);
        if (Request is { } request)
        {
            hash.Add(request.BoundaryId);
            hash.Add(request.At);
            hash.Add(request.AskedAt);
            hash.Add(request.HalfWidth);
        }
    }
}

/// <summary>A request to cross <paramref name="BoundaryId"/> at <paramref name="At"/>, asked at <paramref name="AskedAt"/> (AC2).</summary>
/// <param name="BoundaryId">The boundary.</param>
/// <param name="At">Where the bound would cross it.</param>
/// <param name="AskedAt">When the squad leader asked.</param>
/// <param name="HalfWidth">Half the width of the team line, added to the permit's radius as for a squad (0004 S2b).</param>
internal sealed record CrossingRequest(string BoundaryId, Vec2 At, double AskedAt, double HalfWidth);

/// <summary>
/// The squad leader's bound command (backlog 0006, AD6): the members of <paramref name="Team"/> go to their spots in
/// <paramref name="Spots"/>, a line across the direction to the enemy whose middle is <paramref name="Point"/>, the
/// intermediate point. A squad command, delivered with the squad's delays; logged as <see cref="Events.CommandIssued"/>
/// with the text <c>Bound &lt;team&gt; (&lt;x&gt;, &lt;y&gt;)</c>.
/// </summary>
internal sealed record BoundToPosition(string Team, Vec2 Point, SortedDictionary<string, Vec2> Spots) : Order
{
    /// <inheritdoc />
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"Bound {Team} ({Point.X:0.###}, {Point.Y:0.###})");

    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(BoundToPosition));
        hash.Add(Team);
        hash.Add(Point);
        hash.AddAll(Spots, spot =>
        {
            hash.Add(spot.Key);
            hash.Add(spot.Value);
        });
    }
}
