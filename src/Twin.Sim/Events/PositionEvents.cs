using Twin.Sim.Geometry;

namespace Twin.Sim.Events;

/// <summary>
/// How a candidate defensive position scored (backlog 0006). Each term is between 0 and 1; <paramref name="Total"/> is
/// their weighted sum, with the cost term subtracted.
/// </summary>
/// <param name="Cover">Share of the sampled threat points from which a standing attacker cannot see the fighter lying prone.</param>
/// <param name="FieldOfFire">Share of the sampled threat points the fighter sees from the firing posture, in weapon range.</param>
/// <param name="Elevation">How far the position lies above the ground where the threat is expected (capped).</param>
/// <param name="Cost">The way there, as a share of the cap on the way that counts.</param>
/// <param name="Total">The weighted sum the choice is made by.</param>
public sealed record PositionScore(double Cover, double FieldOfFire, double Elevation, double Cost, double Total);

/// <summary>A candidate position and its score.</summary>
/// <param name="Position">Where it is.</param>
/// <param name="Score">How it scored.</param>
public sealed record ScoredPosition(Vec2 Position, PositionScore Score);

/// <summary>
/// A fighter chose a defensive position for a <see cref="Orders.DefendPosition"/> order (backlog 0006), on the tick the
/// order took effect. It says why: the chosen point's score terms and the best of the other candidates.
/// </summary>
/// <param name="Time">Simulated time.</param>
/// <param name="AgentId">The fighter.</param>
/// <param name="Position">The chosen point.</param>
/// <param name="Score">Its score.</param>
/// <param name="Alternatives">The best other candidates, highest score first (at most five).</param>
/// <param name="NoCoverAvailable">True if no candidate with a field of fire had any cover: the fighter took the best there was.</param>
/// <remarks>Record equality compares <paramref name="Alternatives"/> by reference; compare them with <c>SequenceEqual</c>.</remarks>
public sealed record PositionChosen(
    double Time, string AgentId, Vec2 Position, PositionScore Score, IReadOnlyList<ScoredPosition> Alternatives, bool NoCoverAvailable)
    : SimEvent(Time, AgentId);
