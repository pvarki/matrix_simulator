using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;

namespace Twin.Testing;

/// <summary>
/// The values of backlog 0015 B3 (fired-upon contacts with error, ageing and forgetting; ADR 0019 Q1, Q2) as the tests
/// use them. All are **[PROPOSAL]** placeholders (2026-12-10): tests read them from here, so calibrating them later does
/// not change what a test checks. <see cref="SpecSpotting.Observation"/> states them, and the simulation's defaults must
/// equal them (<c>SpecDefaultsTests</c>).
/// <para>
/// A fighter shot at by an enemy it does not observe believes the shooter at a bearing and range from itself, each with
/// a uniform error within the bounds below, drawn once per shot received. The contact's radius starts at the larger
/// error extent, <c>max(r · sin(bearing error), range error · r)</c>, grows while nothing new arrives, and the contact
/// is forgotten once the radius passes the forget radius.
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

    /// <summary>Tests on believed positions hold for each of these seeds (backlog 0015 B3.8). [PROPOSAL]</summary>
    public static IReadOnlyList<ulong> Seeds { get; } = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

    /// <summary>The spotting rules of <see cref="SpecSpotting.Rules"/>, with the belief values above (observation on).</summary>
    public static CombatRules Rules => SpecSpotting.Rules;

    /// <summary><see cref="Rules"/> with exact belief: no position error. Ageing and forgetting stay as above.</summary>
    public static CombatRules Exact => Rules with
    {
        Observation = Rules.Observation with { FiredUponBearingErrorDegrees = 0, FiredUponRangeErrorFraction = 0 },
    };

    /// <summary>The starting radius of a fired-upon contact set from <paramref name="rangeMeters"/> away.</summary>
    public static double FiredUponRadius(double rangeMeters) =>
        Math.Max(rangeMeters * Math.Sin(FiredUponBearingErrorDegrees * Math.PI / 180), FiredUponRangeErrorFraction * rangeMeters);

    /// <summary>The radius of <paramref name="contact"/> at <paramref name="timeSeconds"/>: grown since it was last set.</summary>
    public static double RadiusAt(KnownEnemySnapshot contact, double timeSeconds)
    {
        ArgumentNullException.ThrowIfNull(contact);
        return contact.Radius!.Value + (RadiusGrowthMetersPerSecond * (timeSeconds - contact.TimeSeconds!.Value));
    }

    /// <summary>The angle in degrees between the bearings from <paramref name="from"/> to <paramref name="a"/> and to <paramref name="b"/>.</summary>
    public static double BearingErrorDegrees(Vec2 from, Vec2 a, Vec2 b) =>
        Math.Acos(Math.Clamp((a - from).Normalized().Dot((b - from).Normalized()), -1, 1)) * 180 / Math.PI;
}
