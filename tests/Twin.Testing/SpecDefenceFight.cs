using Twin.Sim.Squads;

namespace Twin.Testing;

/// <summary>
/// Vocabulary of backlog 0023 (a defending squad fights from its prepared positions and withdraws to its backup positions
/// when outnumbered): the rules as the ticket states them. Values marked <b>[PROPOSAL]</b> are starting values to tune.
/// </summary>
public static class SpecDefenceFight
{
    /// <summary>The front sector reaches this far to each side of the threat's centre; beyond it lie the flanks (0023).</summary>
    public const double FrontHalfWidthDegrees = 30;

    /// <summary>The leader's penalty, in attack points, for each member that changes position (0023, <b>[PROPOSAL]</b>).</summary>
    public const double SwitchPenaltyPerMember = 1;

    /// <summary>In contact, moves to exchange or backup positions run at this times walking speed (0023, <b>[PROPOSAL]</b>).</summary>
    public const double HurrySpeedFactor = 1.5;

    /// <summary>Attack and defence points in forest are multiplied by this (0023, <b>[PROPOSAL]</b>).</summary>
    public const double ForestFactor = 1.5;

    /// <summary>Attack and defence points in the open are multiplied by this (0023, <b>[PROPOSAL]</b>).</summary>
    public const double OpenFactor = 1.0;

    /// <summary>Each 10 m of height above the other side adds this share of points (0023, <b>[PROPOSAL]</b>).</summary>
    public const double HeightBonusPer10Meters = 0.2;

    /// <summary>The height factor is clamped to at least this (0023, <b>[PROPOSAL]</b>).</summary>
    public const double HeightFactorMin = 0.5;

    /// <summary>... and at most this (0023, <b>[PROPOSAL]</b>).</summary>
    public const double HeightFactorMax = 2.0;

    /// <summary>An enemy at 0 m scores this times the points of one at <see cref="CloseRangeMeters"/> or beyond (0023, <b>[PROPOSAL]</b>).</summary>
    public const double CloseFactorAtZero = 2.0;

    /// <summary>The closeness factor falls linearly to 1 at this distance (0023, <b>[PROPOSAL]</b>).</summary>
    public const double CloseRangeMeters = 300;

    /// <summary>A defender holding a remembered position scores this times its points (0023, <b>[PROPOSAL]</b>).</summary>
    public const double RememberedPositionFactor = 1.5;

    /// <summary>
    /// Below this share of the squad's rounds, its ammunition counts in the retreat check: its defence points are multiplied
    /// by a factor falling linearly from 1 here to 0 at <see cref="AmmunitionWithdrawAt"/> (0023, decided 2026-12-19).
    /// </summary>
    public const double AmmunitionCountsBelow = 0.5;

    /// <summary>
    /// At or below this share of its rounds, a squad that knows of an enemy withdraws, however far the enemy is (0023,
    /// decided 2026-12-19). "At or below": the contact drill stops firing without an order at this same share (0006).
    /// </summary>
    public const double AmmunitionWithdrawAt = 0.2;

    /// <summary>
    /// The retreat limit's points, decided 2026-12-17: attack to defence points at a distance. Linear between them, the
    /// first value below the first distance, and no limit (never withdraw) beyond the last.
    /// </summary>
    public static IReadOnlyList<RetreatLimit> RetreatLimits { get; } =
    [
        new(50, 1.5),
        new(100, 3),
        new(200, 5),
        new(300, 10),
    ];

    /// <summary>The fight of a defence as backlog 0023 states it, switched on.</summary>
    public static DefenceFightRules Rules { get; } = new(
        Enabled: true,
        FrontHalfWidthDegrees: FrontHalfWidthDegrees,
        SwitchPenaltyPerMember: SwitchPenaltyPerMember,
        HurrySpeedFactor: HurrySpeedFactor,
        RetreatLimits: RetreatLimits,
        ForestFactor: ForestFactor,
        OpenFactor: OpenFactor,
        HeightBonusPer10Meters: HeightBonusPer10Meters,
        HeightFactorMin: HeightFactorMin,
        HeightFactorMax: HeightFactorMax,
        CloseFactorAtZero: CloseFactorAtZero,
        CloseRangeMeters: CloseRangeMeters,
        RememberedPositionFactor: RememberedPositionFactor,
        AmmunitionCountsBelow: AmmunitionCountsBelow,
        AmmunitionWithdrawAt: AmmunitionWithdrawAt);

    /// <summary>
    /// <see cref="SpecDefence.PreparingDoctrine"/> with the fight of backlog 0023 switched on. The reference doctrine keeps
    /// it off, so the tests of 0009 and 0013 keep their meaning.
    /// </summary>
    public static SquadDoctrine FightingDoctrine => SpecDefence.PreparingDoctrine with { DefenceFight = Rules };

    /// <summary>The text of a platoon leader's <c>Withdraw</c> order and the leader's command, as logged in <see cref="Twin.Sim.Events.CommandIssued.Command"/>.</summary>
    public const string WithdrawCommand = "Withdraw";
}
