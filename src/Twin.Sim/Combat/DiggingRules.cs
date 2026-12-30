namespace Twin.Sim.Combat;

/// <summary>
/// How soldiers dig in (backlog 0014). A soldier with nothing else to do digs a pit where it stands, and the pit's
/// protection grows with the time dug into it, halving the gap to <see cref="MaxProtection"/> every
/// <see cref="HalfGapSeconds"/>. In a pit, the target's size factor for its posture becomes min(size factor, 1 −
/// protection) (<see cref="HitModel.Probability"/>).
/// </summary>
/// <param name="Enabled">True if soldiers dig (decided 2026-12-07: any idle soldier does, unasked). Switched off, nobody
/// digs, but pits already on the map still protect.</param>
/// <param name="MaxProtection">A fully dug pit cuts the hit chance by this share (decided 2026-12-07).</param>
/// <param name="HalfGapSeconds">Every this many seconds of digging the gap to <see cref="MaxProtection"/> halves (decided
/// 2026-12-07).</param>
/// <param name="PitRadiusMeters">A soldier within this distance of a pit's centre is in the pit. **[PROPOSAL]**</param>
/// <param name="QuietAfterShotSeconds">A soldier that fired within this many seconds is still fighting and does not dig.
/// **[PROPOSAL]**</param>
/// <param name="MarkerProtection">From this protection on, a pit is dug in: logged once (<see cref="Events.PitDug"/>) and
/// marked in the replay (decided 2026-12-07). Above 0 and below <see cref="MaxProtection"/>, so that a pit can cross it.</param>
/// <param name="ScoreWeight">The weight of a pit in the score of a spot, as cover's (stage P2). **[PROPOSAL]**</param>
/// <param name="StockLoads">A dug-in pit (<paramref name="MarkerProtection"/>) holds this many full loads of ammunition for
/// the soldier in it, besides what it carries (backlog 0029, AM1). **[PROPOSAL]**</param>
public sealed record DiggingRules(
    bool Enabled = true,
    double MaxProtection = 0.9,
    double HalfGapSeconds = 1800,
    double PitRadiusMeters = 1.0,
    double QuietAfterShotSeconds = 30,
    double MarkerProtection = 0.5,
    double ScoreWeight = 0.4,
    int StockLoads = 2)
{
    /// <summary>The values of backlog 0014, switched on.</summary>
    public static DiggingRules Default { get; } = new();

    /// <summary>The protection of a pit dug for <paramref name="dugSeconds"/>: MaxProtection · (1 − 2^(−t / HalfGapSeconds)).</summary>
    public double Protection(double dugSeconds) => MaxProtection * (1 - Math.Pow(2, -dugSeconds / HalfGapSeconds));
}
