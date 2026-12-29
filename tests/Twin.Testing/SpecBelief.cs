using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;

namespace Twin.Testing;

/// <summary>
/// The values of backlog 0015 B3 and B4 (fired-upon contacts and reports with error, ageing and forgetting; ADR 0019 Q1, Q2) as the tests
/// use them. All are **[PROPOSAL]** placeholders (2026-12-10): tests read them from here, so calibrating them later does
/// not change what a test checks. <see cref="SpecSpotting.Observation"/> states them, and the simulation's defaults must
/// equal them (<c>SpecDefaultsTests</c>).
/// <para>
/// A fighter shot at by an enemy it does not observe believes the shooter at a bearing and range from itself, each with
/// a uniform error within the bounds below, drawn once per shot received. The contact's radius starts at the farthest
/// the two errors together can put the believed point from the shooter (<see cref="ErrorBound"/>; Hugo, 2026-12-19: the
/// radius is an upper bound everywhere), grows while nothing new arrives, and the contact is forgotten once the radius
/// passes the forget radius, but never sooner than the memory time after the last shot: fire is never ignored, however
/// far it comes from. Over an open line to the shooter (it would see the muzzle flash) both errors are smaller, by the
/// open-line factor. A reported contact's radius does not grow for now (Hugo, 2026-12-19): growth comes with forgetting.
/// </para>
/// </summary>
public static class SpecBelief
{
    /// <summary>A fired-upon contact's bearing is within this many degrees of the shooter's true bearing. [PROPOSAL]</summary>
    public const double FiredUponBearingErrorDegrees = 15;

    /// <summary>A fired-upon contact's range is within this fraction of the shooter's true range. [PROPOSAL]</summary>
    public const double FiredUponRangeErrorFraction = 0.4;

    /// <summary>A contact's radius grows this fast while nothing new arrives, in meters per second. [PROPOSAL]</summary>
    public const double RadiusGrowthMetersPerSecond = 1.5;

    /// <summary>A contact whose radius passes this is forgotten, in meters. [PROPOSAL]</summary>
    public const double ForgetRadiusMeters = 250;

    /// <summary>A fired-upon contact is remembered at least this long after the last shot, in seconds. [PROPOSAL]</summary>
    public const double FiredUponMemorySeconds = 60;

    /// <summary>
    /// Over an open line to the shooter, both errors are this fraction of the bounds above (a better guess from the
    /// muzzle flash and dust than from sound alone). [PROPOSAL]
    /// </summary>
    public const double OpenLineErrorFactor = 0.5;

    /// <summary>
    /// A first-hand report's bearing is within this many degrees of where the reporter believes the enemy (backlog 0015
    /// B4). [PROPOSAL]
    /// </summary>
    public const double ReportBearingErrorDegrees = 10;

    /// <summary>
    /// A first-hand report's range is within this fraction of the range from the reporter to where it believes the enemy
    /// (backlog 0015 B4). [PROPOSAL]
    /// </summary>
    public const double ReportRangeErrorFraction = 0.2;

    /// <summary>Tests on believed positions hold for each of these seeds (backlog 0015 B3.8). [PROPOSAL]</summary>
    public static IReadOnlyList<ulong> Seeds { get; } = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

    /// <summary>The spotting rules of <see cref="SpecSpotting.Rules"/>, with the belief values above (observation on).</summary>
    public static CombatRules Rules => SpecSpotting.Rules;

    /// <summary><see cref="Rules"/> with exact belief: no position error. Ageing and forgetting stay as above.</summary>
    public static CombatRules Exact => Rules with
    {
        Observation = Rules.Observation with
        {
            FiredUponBearingErrorDegrees = 0,
            FiredUponRangeErrorFraction = 0,
            ReportBearingErrorDegrees = 0,
            ReportRangeErrorFraction = 0,
        },
    };

    /// <summary>
    /// <see cref="Rules"/> with exact reports: a report carries no report error (backlog 0015 B4). Fired-upon error, ageing
    /// and forgetting stay as above. For tests of behaviour that is specified for exact reports so far: cover fire
    /// (backlog 0016), and one test each of coming level (backlog 0006 A2g, CL4) and the reconnaissance contact (A2d, RC2b);
    /// see the open question under B4 in backlog 0015.
    /// </summary>
    public static CombatRules ExactReports => Rules with
    {
        Observation = Rules.Observation with { ReportBearingErrorDegrees = 0, ReportRangeErrorFraction = 0 },
    };

    /// <summary>
    /// The farthest a bearing error of up to <paramref name="bearingErrorDegrees"/> and a range error of up to
    /// <paramref name="rangeErrorFraction"/> can together put a point from the true one, <paramref name="rangeMeters"/>
    /// away: both at their largest, <c>r · √(s² + 1 − 2s · cos θ)</c> with <c>s = 1 + range error</c> (ADR 0019 Q1).
    /// </summary>
    public static double ErrorBound(double rangeMeters, double bearingErrorDegrees, double rangeErrorFraction)
    {
        var stretch = 1 + rangeErrorFraction;
        var turn = bearingErrorDegrees * Math.PI / 180;
        return rangeMeters * Math.Sqrt((stretch * stretch) + 1 - (2 * stretch * Math.Cos(turn)));
    }

    /// <summary>
    /// The radius a first-hand report starts with, <paramref name="rangeMeters"/> from the reporter to where it believes the
    /// enemy: the farthest the report can put the enemy from there (<see cref="ErrorBound"/>; backlog 0015 B4).
    /// </summary>
    public static double ReportRadius(double rangeMeters) => ErrorBound(rangeMeters, ReportBearingErrorDegrees, ReportRangeErrorFraction);

    /// <summary>
    /// The farthest a first-hand report can put an enemy from where the reporter believed it, <paramref name="rangeMeters"/>
    /// away (backlog 0015 B4): the report's radius. A test that measures from what a squad believes checks the belief
    /// against the truth with this.
    /// </summary>
    public static double ReportErrorBound(double rangeMeters) => ReportRadius(rangeMeters);

    /// <summary>
    /// The starting radius of a fired-upon contact set from <paramref name="rangeMeters"/> away: the farthest the guess can
    /// lie from the shooter (<see cref="ErrorBound"/>); smaller over an <paramref name="openLine"/>.
    /// </summary>
    public static double FiredUponRadius(double rangeMeters, bool openLine = false)
    {
        var factor = openLine ? OpenLineErrorFactor : 1;
        return ErrorBound(rangeMeters, factor * FiredUponBearingErrorDegrees, factor * FiredUponRangeErrorFraction);
    }

    /// <summary>
    /// The radius of <paramref name="contact"/> at <paramref name="timeSeconds"/>: grown since it was last set, except a
    /// reported contact's, which does not grow for now (Hugo, 2026-12-19).
    /// </summary>
    public static double RadiusAt(KnownEnemySnapshot contact, double timeSeconds)
    {
        ArgumentNullException.ThrowIfNull(contact);
        return contact.Source == Twin.Sim.Belief.ContactSource.Reported
            ? contact.Radius!.Value
            : contact.Radius!.Value + (RadiusGrowthMetersPerSecond * (timeSeconds - contact.TimeSeconds!.Value));
    }

    /// <summary>
    /// The radius of a fired-upon contact after a new shot from the same shooter is fused into it (backlog 0015 FC2): the
    /// old belief and the new guess are each weighted by <c>1/radius²</c>, so the fused radius is
    /// <c>1/√(1/before² + 1/shot²)</c>, smaller than both. <paramref name="beforeMeters"/> is the old radius grown to the
    /// time of the shot (<see cref="RadiusAt"/>), <paramref name="shotMeters"/> the radius the shot alone would give
    /// (<see cref="FiredUponRadius"/>). A radius of 0 is exact and wins: if either is 0 the result is 0.
    /// </summary>
    public static double FusedRadius(double beforeMeters, double shotMeters) =>
        beforeMeters <= 0 || shotMeters <= 0
            ? 0
            : 1 / Math.Sqrt((1 / (beforeMeters * beforeMeters)) + (1 / (shotMeters * shotMeters)));

    /// <summary>The angle in degrees between the bearings from <paramref name="from"/> to <paramref name="a"/> and to <paramref name="b"/>.</summary>
    public static double BearingErrorDegrees(Vec2 from, Vec2 a, Vec2 b) =>
        Math.Acos(Math.Clamp((a - from).Normalized().Dot((b - from).Normalized()), -1, 1)) * 180 / Math.PI;
}
