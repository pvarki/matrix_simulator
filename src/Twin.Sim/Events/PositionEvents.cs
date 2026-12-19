using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Sim.Units;

namespace Twin.Sim.Events;

/// <summary>
/// How a candidate defensive position scored (backlogs 0007, 0008, 0014). Each term is between 0 and 1;
/// <paramref name="Total"/> is their weighted sum, with the cost and outside-area terms subtracted.
/// </summary>
/// <param name="Cover">Share of the sampled threat points from which a standing attacker cannot see the fighter lying prone.</param>
/// <param name="FieldOfFire">Share of the sampled threat points the fighter sees from the firing posture, in weapon range.</param>
/// <param name="Elevation">How far the position lies above the ground where the threat is expected (capped).</param>
/// <param name="Cost">The way there, as a share of the cap on the way that counts.</param>
/// <param name="Total">The weighted sum the choice is made by.</param>
/// <param name="Concealment">1 if the position is in forest (backlog 0008); 0 in logs written before it was scored.</param>
/// <param name="ForestEdge">1 if the position is in forest with open ground just ahead toward the threat (backlog 0008).</param>
/// <param name="OutsideArea">How far the position lies outside the ordered area beyond the free margin, squared and capped (backlog 0008).</param>
/// <param name="Spacing">How far the distance to the nearest teammate is from the best one, squared and capped (backlog 0008).</param>
/// <param name="FireLane">How squarely a teammate stands in front of the position, toward the threat (backlog 0008).</param>
/// <param name="Pit">The protection of the pit at the position as a share of the most a pit gives (backlog 0014,
/// <see cref="Combat.DiggingRules.MaxProtection"/>); 0 without a pit, for a pit set aside (a squad's primary pits while it
/// looks for its exchange and backup positions, review of PR #73), and in logs written before it was scored.</param>
public sealed record PositionScore(
    double Cover,
    double FieldOfFire,
    double Elevation,
    double Cost,
    double Total,
    double Concealment = 0,
    double ForestEdge = 0,
    double OutsideArea = 0,
    double Spacing = 0,
    double FireLane = 0,
    double Pit = 0);

/// <summary>A candidate position and its score.</summary>
/// <param name="Position">Where it is.</param>
/// <param name="Score">How it scored.</param>
public sealed record ScoredPosition(Vec2 Position, PositionScore Score);

/// <summary>
/// A fighter chose a defensive position for a <see cref="Orders.DefendPosition"/> order (backlog 0007), on the tick the
/// order took effect, or its place on coming level with its squad (backlog 0006 A2g, CL2), when the order reached it. It
/// says why: the chosen point's score terms and the best of the other candidates.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The fighter.</param>
/// <param name="Position">The chosen point.</param>
/// <param name="Score">Its score.</param>
/// <param name="Alternatives">The best other candidates, highest score first (at most five).</param>
/// <param name="NoCoverAvailable">True if no candidate the fighter scored with a field of fire had any cover: it took the best there was.</param>
/// <param name="SpotsLooked">How many spots the fighter looked at; null in logs written before it was recorded.</param>
/// <param name="SightLines">How many sight lines the choice cast (the search's effort, capped); null in logs written before it was recorded.</param>
/// <remarks>Record equality compares <paramref name="Alternatives"/> by reference; compare them with <c>SequenceEqual</c>.</remarks>
public sealed record PositionChosen(
    double Time,
    string AgentId,
    Vec2 Position,
    PositionScore Score,
    IReadOnlyList<ScoredPosition> Alternatives,
    bool NoCoverAvailable,
    int? SpotsLooked = null,
    int? SightLines = null)
    : SimEvent(Time, AgentId);

/// <summary>Why a <see cref="Orders.DefendPosition"/> order found no position (backlog 0007).</summary>
public enum PositionNotFoundReason
{
    /// <summary>No point of the area can be reached and stood on (for example, the way crosses a hard boundary).</summary>
    NoReachablePoint,

    /// <summary>Points of the area can be reached, but from none of them can the fighter see into the threat sector.</summary>
    NoFieldOfFire,
}

/// <summary>
/// A fighter found no defensive position for a <see cref="Orders.DefendPosition"/> order (backlog 0007), on the tick the
/// order took effect. The fighter stays where it is and the order ends.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The fighter.</param>
/// <param name="Reason">Why there was none.</param>
public sealed record PositionNotFound(double Time, string AgentId, PositionNotFoundReason Reason) : SimEvent(Time, AgentId);

/// <summary>
/// A fighter holding a defensive position moved to a better one while there was no contact (backlog 0008).
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The fighter.</param>
/// <param name="From">Where it was.</param>
/// <param name="To">The better position it walks to.</param>
/// <param name="Before">How the position it left scored (calm weights).</param>
/// <param name="After">How the new position scored (calm weights).</param>
/// <param name="Threshold">The good-enough threshold in force when it decided to move; it drops after each move.</param>
public sealed record PositionImproved(
    double Time, string AgentId, Vec2 From, Vec2 To, PositionScore Before, PositionScore After, double Threshold)
    : SimEvent(Time, AgentId);

/// <summary>
/// A team's part of a squad's defence area (backlog 0009): the part of the area between <paramref name="FromMeters"/> and
/// <paramref name="ToMeters"/> across the threat direction, measured from the area's centre, positive to the left as seen
/// facing the threat; and the team's share of the threat sector.
/// </summary>
/// <param name="Team">The team.</param>
/// <param name="FromMeters">The slice's right edge.</param>
/// <param name="ToMeters">The slice's left edge.</param>
/// <param name="Sector">The share of the threat sector the team's members observe.</param>
public sealed record DefenceSlice(string Team, double FromMeters, double ToMeters, ObservationSector Sector);

/// <summary>
/// A squad leader divided a defence area between its teams for a <see cref="Orders.DefendArea"/> order (backlog 0009) and
/// commanded the squad to take positions in it.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The squad leader.</param>
/// <param name="SquadId">The squad.</param>
/// <param name="Centre">The area's centre, from which the slices are measured.</param>
/// <param name="Threat">The threat sector the leader was given.</param>
/// <param name="Slices">One slice per team with a member in action, from left to right as seen facing the threat.</param>
/// <param name="Place">The place in the area the leader chose (stage D3); null in logs written before it was recorded.</param>
/// <param name="Estimate">The leader's estimate of <paramref name="Place"/>; null in older logs.</param>
/// <param name="Alternatives">The other places the leader estimated, in the order it looked at them; null in older logs.</param>
/// <param name="Kind">Which of the squad's positions the placement is for (backlog 0013): the primary positions on the order
/// itself, exchange or backup positions while the squad prepares its defence. Primary in older logs.</param>
/// <remarks>
/// Record equality compares <paramref name="Slices"/> and <paramref name="Alternatives"/> by reference; compare them with
/// <c>SequenceEqual</c>.
/// </remarks>
public sealed record SquadDefenceAssigned(
    double Time,
    string AgentId,
    string SquadId,
    Vec2 Centre,
    ObservationSector Threat,
    IReadOnlyList<DefenceSlice> Slices,
    DefencePlace? Place = null,
    SquadPlaceScore? Estimate = null,
    IReadOnlyList<ScoredPlace>? Alternatives = null,
    PositionKind Kind = PositionKind.Primary)
    : SimEvent(Time, AgentId);

/// <summary>
/// The part of a defence area a squad leader places its squad in (backlog 0009, stage D3): a band across the threat
/// direction, measured from the area's centre.
/// </summary>
/// <param name="FromMeters">The right edge across the threat direction (positive to the left, facing the threat).</param>
/// <param name="ToMeters">The left edge.</param>
/// <param name="BackMeters">The rear edge along the threat direction (positive toward the threat).</param>
/// <param name="FrontMeters">The front edge.</param>
public sealed record DefencePlace(double FromMeters, double ToMeters, double BackMeters, double FrontMeters);

/// <summary>
/// A squad leader's score of a place (backlog 0009, stage D3): estimated from the map, or achieved where the members stand.
/// The machine gunner counts three times in both means.
/// </summary>
/// <param name="Combined">The weighted mean of the members' position scores.</param>
/// <param name="Sight">
/// How well the ground in front of the members is covered (stage D3b): for each member, the sample points of the threat
/// sector in front of its spot, each counting <c>min(1, weight of those who see it / 2)</c> among the member and its
/// neighbours on either side along the line; the weighted mean over the members. A member not in the place covers nothing.
/// </param>
/// <param name="Total">Half of <paramref name="Combined"/> plus <paramref name="Sight"/> (stage D3b).</param>
public sealed record SquadPlaceScore(double Combined, double Sight, double Total);

/// <summary>A candidate place and the leader's estimate of it.</summary>
/// <param name="Place">The place.</param>
/// <param name="Score">Its estimate.</param>
public sealed record ScoredPlace(DefencePlace Place, SquadPlaceScore Score);

/// <summary>One member's part in a squad's achieved score (backlog 0009, stage D3).</summary>
/// <param name="AgentId">The member.</param>
/// <param name="Score">The score of the spot where it stands, for the whole threat sector.</param>
/// <param name="Sight">The share of the threat sector's sample points it sees from there.</param>
/// <param name="Weight">How many times it counts in the squad's means: 3 for the machine gunner, otherwise 1.</param>
public sealed record MemberPlaceScore(string AgentId, double Score, double Sight, double Weight);

/// <summary>
/// A squad leader reconsidered the place its squad stands in (backlog 0009, stage D3), once every member in action held
/// its position. If the place is not good enough and another place promises more, the leader places the squad again: a
/// new <see cref="SquadDefenceAssigned"/> follows.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The squad leader.</param>
/// <param name="SquadId">The squad.</param>
/// <param name="Place">The place the squad stands in.</param>
/// <param name="Score">What the squad achieved there.</param>
/// <param name="Members">Each member in action, in squad order.</param>
/// <param name="GoodEnough">True if the leader is content with the place.</param>
/// <param name="Kind">Which of the squad's positions the place is for (backlog 0013); primary in older logs.</param>
/// <remarks>Record equality compares <paramref name="Members"/> by reference; compare them with <c>SequenceEqual</c>.</remarks>
public sealed record SquadDefenceReady(
    double Time, string AgentId, string SquadId, DefencePlace Place, SquadPlaceScore Score, IReadOnlyList<MemberPlaceScore> Members,
    bool GoodEnough,
    PositionKind Kind = PositionKind.Primary)
    : SimEvent(Time, AgentId);

/// <summary>One member's position in <see cref="SquadPositionsRemembered"/> (backlog 0013).</summary>
/// <param name="AgentId">The member.</param>
/// <param name="Spot">Where it stands.</param>
/// <param name="Sector">The sector it observes there: its team's share of the threat sector.</param>
public sealed record RememberedSpot(string AgentId, Vec2 Spot, ObservationSector Sector);

/// <summary>
/// A squad leader, happy with the positions its squad holds, told the members to remember them (backlog 0013). Each member
/// stores its own when the command reaches it.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The squad leader.</param>
/// <param name="SquadId">The squad.</param>
/// <param name="Kind">Which positions they are.</param>
/// <param name="Members">Each member in action, in squad order, where it stands.</param>
/// <remarks>Record equality compares <paramref name="Members"/> by reference; compare them with <c>SequenceEqual</c>.</remarks>
public sealed record SquadPositionsRemembered(double Time, string AgentId, string SquadId, PositionKind Kind, IReadOnlyList<RememberedSpot> Members)
    : SimEvent(Time, AgentId);

/// <summary>
/// A squad leader preparing its defence skipped the exchange positions on one flank because friendly troops already hold
/// it (backlog 0013).
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The squad leader.</param>
/// <param name="SquadId">The squad.</param>
/// <param name="Kind">The exchange positions skipped: <see cref="PositionKind.LeftExchange"/> or
/// <see cref="PositionKind.RightExchange"/>.</param>
/// <param name="HeldBy">The friendly unit nearest the area's centre on that flank.</param>
public sealed record SquadExchangeSkipped(double Time, string AgentId, string SquadId, PositionKind Kind, string HeldBy)
    : SimEvent(Time, AgentId);

/// <summary>
/// A squad leader's squad is ready to defend (backlog 0013): it has prepared its defence and is back in its primary
/// positions after the last step, the backup positions. Logged once per order.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The leader.</param>
/// <param name="SquadId">The squad.</param>
/// <param name="Kinds">The kinds of positions the squad remembered, in the order it remembered them: the primary positions
/// first, the backup positions last, an exchange position between them unless its flank was held.</param>
/// <remarks>Record equality compares <paramref name="Kinds"/> by reference; compare it with <c>SequenceEqual</c>.</remarks>
public sealed record SquadDefencePrepared(double Time, string AgentId, string SquadId, IReadOnlyList<PositionKind> Kinds)
    : SimEvent(Time, AgentId);

/// <summary>A team and the sector its squad leader gave it (backlog 0023).</summary>
/// <param name="Team">The team.</param>
/// <param name="Sector">The sector it covers.</param>
public sealed record TeamSector(string Team, DefenceSector Sector);

/// <summary>
/// A defending squad leader gave its teams their sectors (backlog 0023): which team covers the left flank, the front or the
/// right flank, by where the enemies it knows of are. A team on a flank goes to its exchange positions; a team on the
/// front to its primary positions. Logged whenever the assignment changes.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The squad leader.</param>
/// <param name="SquadId">The squad.</param>
/// <param name="Teams">Each team with a member in action and its sector, in squad order.</param>
/// <remarks>Record equality compares <paramref name="Teams"/> by reference; compare it with <c>SequenceEqual</c>.</remarks>
public sealed record SquadSectorsAssigned(double Time, string AgentId, string SquadId, IReadOnlyList<TeamSector> Teams)
    : SimEvent(Time, AgentId);

/// <summary>Why a defending squad withdrew to its backup positions (backlog 0023).</summary>
public enum WithdrawalReason
{
    /// <summary>A platoon leader's <see cref="Orders.Withdraw"/>.</summary>
    Ordered,

    /// <summary>The enemies' attack points passed the retreat limit (<see cref="DefenceFightPoints.Withdraws"/>).</summary>
    Outnumbered,

    /// <summary>The squad is out of ammunition and knows of an enemy (<see cref="DefenceFightPoints.OutOfAmmunition"/>).</summary>
    LowAmmunition,
}

/// <summary>
/// A defending squad leader decided to withdraw its squad to the backup positions (backlog 0023), with the points behind the
/// decision. Logged once per withdrawal.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The squad leader.</param>
/// <param name="SquadId">The squad.</param>
/// <param name="Reason">Ordered or outnumbered.</param>
/// <param name="AttackPoints">The enemies' attack points within <paramref name="DistanceMeters"/>.</param>
/// <param name="DefencePoints">The squad's defence points.</param>
/// <param name="DistanceMeters">The distance whose sum decided; for an ordered withdrawal, that of the nearest enemy in
/// action, 0 with none.</param>
/// <param name="Limit">The retreat limit at that distance; 0 for an ordered withdrawal with no enemy.</param>
/// <param name="Ammunition">The squad's share of its rounds left: the rounds its members in action have left over the
/// rounds their weapons carry full.</param>
public sealed record SquadWithdrawalDecided(
    double Time,
    string AgentId,
    string SquadId,
    WithdrawalReason Reason,
    double AttackPoints,
    double DefencePoints,
    double DistanceMeters,
    double Limit,
    double Ammunition = 1)
    : SimEvent(Time, AgentId);

/// <summary>
/// A pit reached half protection (backlog 0014): it is dug in, and the replay marks it from now on. Logged once per pit,
/// when its protection first reaches <see cref="Combat.DiggingRules.MarkerProtection"/>.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The soldier whose digging got it there.</param>
/// <param name="PitId">The pit.</param>
/// <param name="Position">The pit's centre.</param>
public sealed record PitDug(double Time, string AgentId, string PitId, Vec2 Position) : SimEvent(Time, AgentId);
