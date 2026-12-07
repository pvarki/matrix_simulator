using Twin.Sim.Combat;

namespace Twin.Testing;

/// <summary>
/// Digging in (backlog 0014) as the ticket states it. A soldier with nothing else to do digs a pit where it stands. The
/// pit's protection halves the gap to 90% every 30 minutes of digging, and in a pit the target's size factor for its
/// posture becomes min(size factor, 1 − protection).
/// </summary>
public static class SpecDigging
{
    /// <summary>A fully dug pit cuts the hit chance by this share (decided 2026-12-07).</summary>
    public const double MaxProtection = 0.9;

    /// <summary>Every this many seconds of digging the gap to <see cref="MaxProtection"/> halves (decided 2026-12-07).</summary>
    public const double HalfGapSeconds = 1800;

    /// <summary>A soldier within this distance of a pit's centre is in the pit (<b>[PROPOSAL]</b>).</summary>
    public const double PitRadiusMeters = 1.0;

    /// <summary>A soldier that fired within this many seconds is still fighting and does not dig (<b>[PROPOSAL]</b>).</summary>
    public const double QuietAfterShotSeconds = 30;

    /// <summary>The replay marks a pit, and the simulation logs <c>PitDug</c>, from this protection on (decided 2026-12-07).</summary>
    public const double MarkerProtection = 0.5;

    /// <summary>The weight of a pit in the score of a spot, as cover's (stage P2, <b>[PROPOSAL]</b>).</summary>
    public const double ScoreWeight = 0.4;

    /// <summary>Digging as backlog 0014 states it, switched on: the simulation's default.</summary>
    public static DiggingRules Rules { get; } = new(
        Enabled: true,
        MaxProtection: MaxProtection,
        HalfGapSeconds: HalfGapSeconds,
        PitRadiusMeters: PitRadiusMeters,
        QuietAfterShotSeconds: QuietAfterShotSeconds,
        MarkerProtection: MarkerProtection,
        ScoreWeight: ScoreWeight);

    /// <summary>
    /// <see cref="Rules"/> with digging switched off: the test kit's default (<see cref="Scenario.Create"/>), so that tests
    /// written before backlog 0014 keep their meaning. Pits a scenario places still protect.
    /// </summary>
    public static DiggingRules Off { get; } = Rules with { Enabled = false };

    /// <summary>The protection of a pit dug for <paramref name="dugSeconds"/>: 0.9 · (1 − 2^(−t / 30 min)).</summary>
    public static double Protection(double dugSeconds) => MaxProtection * (1 - Math.Pow(2, -dugSeconds / HalfGapSeconds));

    /// <summary>
    /// The pit term of a position score (stage P2): the protection of a pit dug for <paramref name="dugSeconds"/> as a
    /// share of <see cref="MaxProtection"/>, 0 to 1. The score gains <see cref="ScoreWeight"/> times it.
    /// </summary>
    public static double PitTerm(double dugSeconds) => Protection(dugSeconds) / MaxProtection;

    /// <summary>How long a pit takes to reach <paramref name="protection"/> (below <see cref="MaxProtection"/>).</summary>
    public static double SecondsToReach(double protection) =>
        HalfGapSeconds * Math.Log2(MaxProtection / (MaxProtection - protection));

    /// <summary>How long a pit takes to reach <see cref="MarkerProtection"/>: about 35 minutes (2106 s).</summary>
    public static double DugInSeconds => SecondsToReach(MarkerProtection);
}
