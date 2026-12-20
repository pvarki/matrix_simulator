namespace Twin.Sim.Command;

/// <summary>
/// The values of the immediate action drill under fire (backlog 0003), kept in <see cref="Doctrine"/>. A simulation can
/// be given other values (<c>SimulationConfig.Combat</c>), but scenario files cannot set them yet. Reaction times are
/// per experience level (<c>SuppressionRules</c>).
/// </summary>
/// <param name="SnapShots">Snap shots fired while taking cover.</param>
/// <param name="CoverSearchMeters">Cover and firing positions are looked for within this distance.</param>
/// <param name="SearchGridMeters">Spacing of the points looked at (the raster cells).</param>
/// <param name="FireSectorHalfAngleDegrees">
/// The searches for cover, firing positions and a cover-fire place keep clear of an own fighter within this angle of the
/// direction to the enemy. Shots no longer use it (backlog 0024: <see cref="TargetScoringRules"/>).
/// </param>
/// <param name="ReserveFraction">
/// Not used since backlog 0024 (2026-12-17): the ammunition factor of <see cref="TargetScoringRules"/> replaced the fixed
/// reserve. Kept so existing configurations still build.
/// </param>
public sealed record ContactDrillRules(
    int SnapShots, double CoverSearchMeters, double SearchGridMeters, double FireSectorHalfAngleDegrees, double ReserveFraction)
{
    /// <summary>The decisions of 2026-11-17: 3 snap shots, 20 m on a 2 m grid, a 60° sector, 20 % in reserve.</summary>
    public static ContactDrillRules Default { get; } = new(
        SnapShots: 3, CoverSearchMeters: 20, SearchGridMeters: 2, FireSectorHalfAngleDegrees: 30, ReserveFraction: 0.2);
}
