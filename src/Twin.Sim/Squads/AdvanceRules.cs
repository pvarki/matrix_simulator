namespace Twin.Sim.Squads;

/// <summary>
/// How a squad advances by bounds, caterpillar style (backlog 0006). All values are starting values to be calibrated.
/// </summary>
/// <param name="BoundMinAheadMeters">A bound's intermediate point lies at least this far ahead of the front, along the axis.</param>
/// <param name="BoundMaxMeters">A bound's intermediate point lies at most this far from the bounding team's place.</param>
/// <param name="InLineDepthMeters">Teams whose progress differs by at most this much are in line.</param>
/// <param name="ObjectiveRadiusMeters">The squad holds its objective when every member in action is this near it.</param>
/// <param name="AssaultDistanceMeters">No bound's intermediate point lies nearer than this to an enemy the squad leader
/// knows of; the front is at assault distance once within this plus <paramref name="BoundMinAheadMeters"/> of one.</param>
/// <param name="SearchGridMeters">Spacing of the points the squad leader looks at for an intermediate point.</param>
/// <param name="RetrySeconds">Having found no intermediate point for any team, the squad leader looks again after this.</param>
/// <param name="NearRouteFraction">
/// An enemy is on or near the squad's route within this fraction of the leader's remaining route (A2b, AW14).
/// </param>
/// <param name="NearRouteMaxMeters">...but never farther than this from the route (AW14).</param>
/// <param name="OutOfContactSeconds">
/// A squad breaking contact is out of contact once no member in action has been in sight of an enemy in action, nor under
/// fire, for this long (A2e, BC3; 0004 S6b).
/// </param>
/// <param name="SameEnemyDegrees">
/// After the contact was broken, the squad leader takes a new enemy for the enemy it broke contact with when it is seen
/// within this angle of the bearing to that enemy's last known positions (A2e2, BC4b), in degrees.
/// </param>
/// <param name="ExposedShare">
/// A member's way to its bound's spot may lie in a known enemy's sight for at most this share of the bound's progress
/// along the axis (A2g, EW1).
/// </param>
/// <param name="ExposedWayWeightPerMeter">
/// A bound's score loses this per metre of a member's way over open ground in a known enemy's sight (A2g, EW3).
/// </param>
/// <param name="OpenWayWeightPerMeter">...and this per metre of open ground out of the enemy's sight (A2g, EW3).</param>
/// <param name="DetourMaxMeters">
/// With the platoon leader's leave to bound into the enemy's sight, a concealed route may reach this far from the team's
/// place, and leave the corridor's limits (A2g, EW5).
/// </param>
/// <param name="RushMinSeconds">
/// A rush of a bound under fire lasts at least this long, from getting up to lying prone again, unless it ends at the
/// member's spot (A4, BF2).
/// </param>
/// <param name="RushMaxSeconds">...and at most this long (A4, BF2).</param>
/// <param name="RushSpeedFactor">A rush runs at this times the member's walking speed on the ground it crosses (A4, BF2).</param>
/// <param name="BreakOffShare">
/// An attacking squad with this share of its members out of action asks its platoon leader for leave to break off (backlog
/// 0029, BO1). **[PROPOSAL]**
/// </param>
public sealed record AdvanceRules(
    double BoundMinAheadMeters = 10,
    double BoundMaxMeters = 100,
    double InLineDepthMeters = 10,
    double ObjectiveRadiusMeters = 30,
    double AssaultDistanceMeters = 50,
    double SearchGridMeters = 4,
    double RetrySeconds = 5,
    double NearRouteFraction = 0.5,
    double NearRouteMaxMeters = 100,
    double OutOfContactSeconds = 60,
    double SameEnemyDegrees = 45,
    double ExposedShare = 0.2,
    double ExposedWayWeightPerMeter = 10,
    double OpenWayWeightPerMeter = 3,
    double DetourMaxMeters = 200,
    double RushMinSeconds = 3,
    double RushMaxSeconds = 5,
    double RushSpeedFactor = 2.5,
    double BreakOffShare = 1.0 / 3)
{
    /// <summary>How near a route this long an enemy must be to count as on or near it (AW14).</summary>
    public double NearRouteMeters(double routeLengthMeters) => Math.Min(NearRouteFraction * routeLengthMeters, NearRouteMaxMeters);

    /// <summary>The starting values of backlog 0006.</summary>
    public static AdvanceRules Default { get; } = new();
}

/// <summary>Why a squad's advance ended (backlog 0006, AD7 and AD8).</summary>
public enum AdvanceEndReason
{
    /// <summary>Every member in action is at the objective.</summary>
    ObjectiveHeld,

    /// <summary>The front team got within assault distance of an enemy and the other teams came level.</summary>
    AssaultDistance,

    /// <summary>The squad leader was given another order.</summary>
    Order,

    /// <summary>Every enemy the squad leader knew of is out of action (a strike, backlog 0006 A2).</summary>
    EnemyDefeated,

    /// <summary>The squad leader's estimate turned strong during a strike: it stops and holds (A2).</summary>
    EnemyStrong,

    /// <summary>
    /// A squad breaking contact is out of contact (A2e, BC3): it bounds no more, and goes on to its rally point in formation
    /// or, with none, holds where it is.
    /// </summary>
    ContactBroken,
}
