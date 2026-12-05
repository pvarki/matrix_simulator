using Twin.Sim.Geometry;
using Twin.Sim.Units;

namespace Twin.Sim.Events;

/// <summary>
/// How a candidate defensive position scored (backlogs 0007, 0008). Each term is between 0 and 1; <paramref name="Total"/>
/// is their weighted sum, with the cost and outside-area terms subtracted.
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
    double FireLane = 0);

/// <summary>A candidate position and its score.</summary>
/// <param name="Position">Where it is.</param>
/// <param name="Score">How it scored.</param>
public sealed record ScoredPosition(Vec2 Position, PositionScore Score);

/// <summary>
/// A fighter chose a defensive position for a <see cref="Orders.DefendPosition"/> order (backlog 0007), on the tick the
/// order took effect. It says why: the chosen point's score terms and the best of the other candidates.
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
/// <remarks>Record equality compares <paramref name="Slices"/> by reference; compare them with <c>SequenceEqual</c>.</remarks>
public sealed record SquadDefenceAssigned(
    double Time, string AgentId, string SquadId, Vec2 Centre, ObservationSector Threat, IReadOnlyList<DefenceSlice> Slices)
    : SimEvent(Time, AgentId);
