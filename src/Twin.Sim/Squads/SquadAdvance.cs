using System.Globalization;
using Twin.Sim.Command;
using Twin.Sim.Corridors;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;

namespace Twin.Sim.Squads;

/// <summary>
/// A squad's advance by bounds toward an objective (backlog 0006): the objective, the axis, whose turn it is, and the
/// bound under way.
/// </summary>
internal sealed class SquadAdvance(
    Vec2 objective, Vec2 axisStart, IReadOnlyList<string> turns, Corridor? corridor, AdvanceMode mode = AdvanceMode.Take,
    Vec2? final = null)
{
    /// <summary>What the advance is for (backlog 0006 A2).</summary>
    public AdvanceMode Mode { get; } = mode;

    /// <summary>True for the squad leader's own strike at a weak enemy (A2, AW1).</summary>
    public bool Strike => Mode == AdvanceMode.Strike;

    /// <summary>
    /// True when the bounds go to the end, into the enemy's positions, with no bound kept outside assault distance: a
    /// strike, an attack, or an objective's leg against an enemy near its route (AW3, AW11, AW17).
    /// </summary>
    public bool ToTheEnd => Mode is AdvanceMode.Strike or AdvanceMode.Attack || Striking;

    /// <summary>
    /// The objective an attack or a taking of an objective goes on to, beyond any enemy it strikes on the way (AW11,
    /// AW17); otherwise <see cref="Objective"/>.
    /// </summary>
    public Vec2 Final { get; private set; } = final ?? objective;

    /// <summary>
    /// True on a leg against an enemy met on the way (AW11, AW17): the squad goes to the enemy's positions and stays in
    /// them until no enemy it strikes is in action (AW13), then goes on to <see cref="Final"/>.
    /// </summary>
    public bool Striking => Objective.DistanceTo(Final) > 1e-6;

    /// <summary>The enemies a strike leg goes for (AW2, AW13): the objective is the middle of their positions.</summary>
    public SortedSet<string> TargetIds { get; init; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The squad's corridor when the order came, if the objective lies inside it: it still limits the bounds, even after a
    /// formation move has dropped it from the squad (AB2). Null when there was none, or the objective lies outside it and
    /// overrides it (backlog 0006, AB1). The forest edge on the way never limits the bounds (AB3).
    /// </summary>
    public Corridor? Corridor { get; } = corridor;

    /// <summary>
    /// The point to take. Breaking contact entirely, the next point past a rally point still in contact replaces the rally
    /// point (A2e2, BC3b; see <see cref="RallyAt"/>).
    /// </summary>
    public Vec2 Objective { get; private set; } = objective;

    /// <summary>Where the squad leader was when the order arrived: the start of the axis.</summary>
    public Vec2 AxisStart { get; } = axisStart;

    /// <summary>
    /// Where the squad leader was when the order for the whole advance arrived, also on a later leg of an attack: a squad that
    /// breaks off its attack goes back there (backlog 0029, BO4).
    /// </summary>
    public Vec2 StartedAt { get; init; } = axisStart;

    /// <summary>
    /// The axis's direction, from <see cref="AxisStart"/> toward <see cref="Objective"/>, a unit vector. North if they
    /// coincide, unless set: a squad that breaks off its attack with nowhere to go faces away from the enemy (0029, BO4).
    /// </summary>
    public Vec2 AxisDirection { get; set; } = (objective - axisStart).Length > Tolerance.Epsilon ? (objective - axisStart).Normalized() : new Vec2(0, 1);

    /// <summary>The teams in the order they take turns: point, command, support (AD4).</summary>
    public IReadOnlyList<string> Turns { get; } = turns;

    /// <summary>Index into <see cref="Turns"/> of the team whose turn it is.</summary>
    public int NextTurn { get; set; }

    /// <summary>The bound under way, until its team is ready to fire; null between bounds.</summary>
    public BoundToPosition? Bound { get; set; }

    /// <summary>
    /// The teams the squad leader has ordered a bound in this advance (until contact is broken). Such a team gets no bound
    /// that would move none of its members (AD2).
    /// </summary>
    public SortedSet<string> BoundedTeams { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// True once the front team is at assault distance: within <see cref="AdvanceRules.AssaultDistanceMeters"/> plus
    /// <see cref="AdvanceRules.BoundMinAheadMeters"/> of a known enemy, so no bound past it could stay outside assault
    /// distance (AB5). No team bounds beyond it; the others come level.
    /// </summary>
    public bool AtAssaultDistance { get; set; }

    /// <summary>
    /// True once the advance has ended (AD7, AW4, AW7: at the objective, at assault distance, the enemy defeated or turned
    /// strong): the squad holds where it is and keeps firing, and 0005's own moves still stand aside, until the leader's next
    /// order or until it learns of a new enemy (AB4).
    /// </summary>
    public bool Holding { get; set; }

    /// <summary>
    /// True once the leader, at the objective with no enemy known, has had its teams close up on it (the formation it came
    /// in may be longer than the objective's radius).
    /// </summary>
    public bool ClosedUp { get; set; }

    /// <summary>
    /// When the squad leader looks for an intermediate point again, having found none for any team; null if it looks now.
    /// </summary>
    public double? SearchAfter { get; set; }

    /// <summary>
    /// The squad leader's request to its platoon leader to bound across a drawn hard boundary of the kept corridor (AC2),
    /// while it waits for the answer; null otherwise.
    /// </summary>
    public CrossingRequest? Request { get; set; }

    /// <summary>
    /// Breaking contact (A2e, BC3): the last time a member in action was in sight of an enemy in action or under fire, while
    /// the leader knew of an enemy; null before any contact. Once it lies <see cref="AdvanceRules.OutOfContactSeconds"/>
    /// back, the squad has broken contact.
    /// </summary>
    public double? LastContactAt { get; set; }

    /// <summary>
    /// Breaking contact without a rally point (a reconnoitring squad's own decision, BC5): out of contact the squad holds
    /// where it is instead of moving on to <see cref="Objective"/>.
    /// </summary>
    public bool HoldWhenOutOfContact { get; init; }

    /// <summary>
    /// A move back ordered in contact: its way lay 90° or more off the bearing to the middle of the enemies the leader knew
    /// of (A2e, BC7; see <see cref="Systems.SquadAdvancing.GoesBack"/>): no bound ends nearer the enemy than the bounding
    /// team's place.
    /// </summary>
    public bool Back { get; init; }

    /// <summary>
    /// True once the squad has broken contact (BC3) and its end has been logged (<c>ContactBroken</c>): it goes on to the
    /// rally point, or holds, and that end is not logged again. A new contact clears it.
    /// </summary>
    public bool ContactBroken { get; set; }

    /// <summary>
    /// Breaking contact: the platoon leader's intent (A2e2, BC8), which decides what the squad does at a rally point still
    /// in contact (BC3b) and on a new contact after the contact was broken (BC4b).
    /// </summary>
    public BreakContactIntent Intent { get; init; }

    /// <summary>
    /// Breaking contact entirely: true once the leader has picked the next point past a rally point still in contact (BC3b).
    /// Out of contact the teams then close up on it, as at an objective, instead of moving to it in formation: a formation
    /// laid along the trail back toward the enemy would bring members into its sight again.
    /// </summary>
    public bool BeyondRallyPoint { get; private set; }

    /// <summary>
    /// True when the squad breaks off its attack (backlog 0029, BO4). Out of contact its teams then go to the rally point each
    /// on its own, not in formation: a formation would not move, as an out-of-action member halts it (0004 SM9).
    /// </summary>
    public bool BrokenOff { get; init; }

    /// <summary>
    /// Breaking contact entirely, at a rally point still in contact (BC3b): <paramref name="next"/>, the next point past
    /// it, is the squad's objective and rally point from then on.
    /// </summary>
    public void RallyAt(Vec2 next)
    {
        Objective = next;
        Final = next; // not a strike leg (AW11): the squad holds once there
        BeyondRallyPoint = true;
    }

    /// <summary>How far along the axis a point lies: its progress toward the objective.</summary>
    public double Progress(Vec2 point) => (point - AxisStart).Dot(AxisDirection);

    /// <summary>
    /// When the squad leader asked its platoon leader for leave to bound into the enemy's sight, having no concealed bound
    /// (backlog 0006 A2g, EW5); null when it is not waiting for an answer.
    /// </summary>
    public double? ExposedAskedAt { get; set; }

    /// <summary>
    /// The platoon leader's answer to that request (EW5), for the rest of the advance; null until answered.
    /// <see cref="LeaderAnswer.NoAnswer"/> when the permission timeout ran out first.
    /// </summary>
    public LeaderAnswer? ExposedAnswer { get; set; }

    /// <summary>
    /// When the squad leader asked its platoon leader for leave to break off the attack (backlog 0029, BO1); null until it
    /// asks.
    /// </summary>
    public double? BreakOffAskedAt { get; set; }

    /// <summary>
    /// The platoon leader's answer to that request, for the rest of the attack; null until answered.
    /// <see cref="LeaderAnswer.NoAnswer"/> when the permission timeout ran out first.
    /// </summary>
    public LeaderAnswer? BreakOffAnswer { get; set; }

    /// <summary>When the squad leader commanded <see cref="Bound"/>; null between bounds.</summary>
    public double? BoundAt { get; set; }

    /// <summary>
    /// True once a member of the bounding team has come under fire on <see cref="Bound"/>: the team goes on by rushes, one
    /// member at a time (backlog 0006 A4, BF1).
    /// </summary>
    public bool BoundUnderFire { get; set; }

    /// <summary>The member of the bounding team rushing now (BF1); null between rushes.</summary>
    public string? Rusher { get; set; }

    /// <summary>
    /// The teams that reported they cannot bound (BF3), with when they did: none gets a bound until one of its members can
    /// rush again.
    /// </summary>
    public SortedDictionary<string, double> CannotBound { get; } = new(StringComparer.Ordinal);

    /// <summary>True once the squad leader has told its platoon leader that the squad cannot move (BF4), until a team can rush.</summary>
    public bool CannotMoveReported { get; set; }

    /// <summary>
    /// True once the squad leader has looked whether any team must come level before the next bound (backlog 0006 A2g,
    /// CL1, CL4): at the start of the bounds in contact, and again after every bound. A bound ordered clears it.
    /// </summary>
    public bool LevelChecked { get; set; }

    /// <summary>
    /// True once the squad leader has ordered a bound in this advance: from then on only a team that cannot see the enemy
    /// comes level (backlog 0006 A2g, CL4).
    /// </summary>
    public bool Bounded { get; set; }

    /// <summary>
    /// The coming-level orders under way (CL1, CL2): one to each team coming level and one to the front team, which holds.
    /// The turns begin once every member they move is ready to fire; empty otherwise.
    /// </summary>
    public List<ComeLevel> Levels { get; } = [];

    /// <summary>The members that have acted on their coming-level order (CL2): the others still choose their place.</summary>
    public SortedSet<string> LevelTaken { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// True while two or more teams come level at once (CL5): each goes by rushes, one member at a time, as a team under
    /// fire on its bound does (A4, BF1). Counts the teams ordered, so a team goes on by rushes if the other is put out of
    /// action on the way.
    /// </summary>
    public bool LevelByRushes => Levels.Count(l => !l.Front) >= 2;

    /// <summary>The member of each team coming level that rushes now (CL5), by team; a team between rushes has none.</summary>
    public SortedDictionary<string, string> LevelRushers { get; } = new(StringComparer.Ordinal);

    /// <summary>The coming-level stage is over: the orders, who took them and who rushes are forgotten.</summary>
    public void LevelDone()
    {
        Levels.Clear();
        LevelTaken.Clear();
        LevelRushers.Clear();
    }

    /// <summary>Adds every field to the state hash.</summary>
    public void AddTo(StateHasher hash)
    {
        hash.Add(Objective);
        hash.Add(AxisStart);
        hash.Add(AxisDirection);
        hash.Add(StartedAt);
        hash.Add((long)Mode);
        hash.Add(Final);
        hash.AddAll(TargetIds, hash.Add);
        hash.Add(Corridor is not null);
        Corridor?.AddTo(hash);
        hash.AddAll(Turns, hash.Add);
        hash.Add(NextTurn);
        hash.Add(Bound);
        hash.AddAll(BoundedTeams, hash.Add);
        hash.Add(AtAssaultDistance);
        hash.Add(Holding);
        hash.Add(ClosedUp);
        hash.Add(SearchAfter);
        hash.Add(LastContactAt);
        hash.Add(HoldWhenOutOfContact);
        hash.Add(Back);
        hash.Add(ContactBroken);
        hash.Add((long)Intent);
        hash.Add(BeyondRallyPoint);
        hash.Add(BrokenOff);
        hash.Add(Request is not null);
        if (Request is { } request)
        {
            hash.Add(request.BoundaryId);
            hash.Add(request.At);
            hash.Add(request.AskedAt);
            hash.Add(request.HalfWidth);
        }

        hash.Add(ExposedAskedAt);
        hash.Add(ExposedAnswer is { } answer ? (long)answer : null);
        hash.Add(BreakOffAskedAt);
        hash.Add(BreakOffAnswer is { } breakOff ? (long)breakOff : null);
        hash.Add(BoundAt);
        hash.Add(BoundUnderFire);
        hash.Add(Rusher);
        hash.AddAll(CannotBound, team =>
        {
            hash.Add(team.Key);
            hash.Add(team.Value);
        });
        hash.Add(CannotMoveReported);
        hash.Add(LevelChecked);
        hash.Add(Bounded);
        hash.AddAll(Levels, hash.Add);
        hash.AddAll(LevelTaken, hash.Add);
        hash.AddAll(LevelRushers, rusher =>
        {
            hash.Add(rusher.Key);
            hash.Add(rusher.Value);
        });
    }
}

/// <summary>What an advance is for (backlog 0006).</summary>
internal enum AdvanceMode
{
    /// <summary>Take an objective (<see cref="TakeObjective"/>).</summary>
    Take,

    /// <summary>The leader's own strike at a weak enemy (A2, AW1).</summary>
    Strike,

    /// <summary>Go to a point to defend it (<see cref="Defend"/>, AW10): once there, the squad holds and 0005 applies.</summary>
    Defend,

    /// <summary>Attack toward a point, striking every enemy met (<see cref="Attack"/>, AW11).</summary>
    Attack,

    /// <summary>
    /// A movement order goes on in contact, past an enemy off the route or a strong one, by bounds to its destination,
    /// firing at the enemy; at the destination the squad holds (backlog 0006 A2d, AW15b, AW16b).
    /// </summary>
    Pass,

    /// <summary>
    /// Break contact (<see cref="Orders.BreakContact"/>, A2e): by bounds back toward the rally point, the others firing,
    /// until out of contact; then on to the rally point in formation (each team on its own after breaking off an attack,
    /// 0029 BO4), and hold.
    /// </summary>
    BreakContact,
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
/// <remarks>
/// With a <paramref name="Route"/> the team goes round by a concealed route, in file behind its team leader (backlog 0006
/// A2g, EW2); without one each member goes straight to its spot.
/// </remarks>
internal sealed record BoundToPosition(
    string Team, Vec2 Point, SortedDictionary<string, Vec2> Spots, bool CloseUp = false, TeamRoute? Route = null) : Order
{
    /// <inheritdoc />
    public override string ToString() => CloseUp
        ? string.Create(CultureInfo.InvariantCulture, $"CloseUp {Team} ({Point.X:0.###}, {Point.Y:0.###})")
        : string.Create(CultureInfo.InvariantCulture, $"Bound {Team} ({Point.X:0.###}, {Point.Y:0.###})");

    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(BoundToPosition));
        hash.Add(CloseUp);
        hash.Add(Team);
        hash.Add(Point);
        hash.AddAll(Spots, spot =>
        {
            hash.Add(spot.Key);
            hash.Add(spot.Value);
        });
        hash.Add(Route is not null);
        if (Route is not null)
        {
            hash.AddAll(Route.Ways, way =>
            {
                hash.Add(way.Key);
                hash.AddAll(way.Value, hash.Add);
            });
            hash.AddAll(Route.File, hash.Add);
        }
    }
}

/// <summary>
/// The squad leader's coming-level order (backlog 0006 A2g, CL1 and CL2): the members of <paramref name="Team"/> each choose
/// their own place in the team's slice of the line, one from which they can fire. The slice is a band
/// <paramref name="WidthMeters"/> wide across the unit vector <paramref name="Facing"/>, centred on <paramref name="Point"/>,
/// and reaching <paramref name="DepthMeters"/> ahead of and behind it. A member with no such place looks in the band one slice
/// farther along <paramref name="Outward"/>, away from the front team. For the front team (<paramref name="Front"/>) the
/// members that can fire stay where they are, and <paramref name="Outward"/> is zero. A squad command, delivered with the
/// squad's delays; logged as <see cref="Events.CommandIssued"/> with the text <c>Level &lt;team&gt; (&lt;x&gt;, &lt;y&gt;)</c>,
/// or <c>Hold &lt;team&gt; (&lt;x&gt;, &lt;y&gt;)</c> for the front team.
/// </summary>
internal sealed record ComeLevel(
    string Team, Vec2 Point, Vec2 Facing, double WidthMeters, double DepthMeters, Vec2 Outward, bool Front) : Order
{
    /// <summary>The team's slice of the line.</summary>
    public DefenceArea Slice => DefenceArea.Band(Point, Facing, -WidthMeters / 2, WidthMeters / 2, -DepthMeters, DepthMeters);

    /// <summary>The band one slice farther out, where a member with no place in the slice looks; null for the front team.</summary>
    public DefenceArea? Farther => Front ? null :
        DefenceArea.Band(Point + (Outward * WidthMeters), Facing, -WidthMeters / 2, WidthMeters / 2, -DepthMeters, DepthMeters);

    /// <inheritdoc />
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{(Front ? "Hold" : "Level")} {Team} ({Point.X:0.###}, {Point.Y:0.###})");

    internal override void AddTo(StateHasher hash)
    {
        hash.Add(nameof(ComeLevel));
        hash.Add(Team);
        hash.Add(Point);
        hash.Add(Facing);
        hash.Add(WidthMeters);
        hash.Add(DepthMeters);
        hash.Add(Outward);
        hash.Add(Front);
    }
}

/// <summary>
/// A bounding team's concealed route (backlog 0006 A2g, EW2): each member's way to its spot after the point it sets out
/// from, and the file in which they follow their team leader, a squad interval apart.
/// </summary>
/// <param name="Ways">Each member's way: onto the route, along it, and off it to its spot.</param>
/// <param name="File">The order of the file: the team leader first, then the others in squad order.</param>
internal sealed record TeamRoute(SortedDictionary<string, IReadOnlyList<Vec2>> Ways, IReadOnlyList<string> File);
