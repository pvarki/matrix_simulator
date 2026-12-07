namespace Twin.Sim.Squads;

/// <summary>
/// How a defending squad prepares its defence once it holds its primary positions (backlog 0011): exchange positions on
/// each flank, then backup positions behind, each remembered by the members before they go back to the primary positions.
/// </summary>
/// <param name="Enabled">True if a squad on <see cref="Orders.DefendArea"/> prepares its defence (decided 2026-12-07: it
/// does, unasked).</param>
/// <param name="ExchangeTurnDegrees">The exchange positions face the threat turned this far toward their flank (decided
/// 2026-12-07).</param>
/// <param name="BackupNearMeters">The backup positions lie at least this far behind the primary line. **[PROPOSAL]**</param>
/// <param name="BackupFarMeters">... and at most this far. **[PROPOSAL]**</param>
/// <param name="FlankRadiusMeters">A friendly unit holds a flank if it stands within this distance of the area's centre
/// (decided 2026-12-07).</param>
/// <param name="FlankHalfAngleDegrees">... and within this many degrees of the flank's direction, the threat taken as
/// straight ahead (decided 2026-12-07).</param>
/// <param name="SettleWaitSeconds">After its last report on a placement the leader waits at most this long for the members
/// to settle in their positions before it tells them to remember them. **[PROPOSAL]**</param>
public sealed record DefencePreparationRules(
    bool Enabled = true,
    double ExchangeTurnDegrees = 60,
    double BackupNearMeters = 100,
    double BackupFarMeters = 200,
    double FlankRadiusMeters = 300,
    double FlankHalfAngleDegrees = 45,
    double SettleWaitSeconds = 120)
{
    /// <summary>The starting values of backlog 0011, switched on.</summary>
    public static DefencePreparationRules Default { get; } = new();
}

/// <summary>Which of its positions a defending squad takes or remembers (backlog 0011).</summary>
public enum PositionKind
{
    /// <summary>The positions the squad takes on <see cref="Orders.DefendArea"/> (backlog 0009).</summary>
    Primary,

    /// <summary>The same area, the threat turned toward the left flank.</summary>
    LeftExchange,

    /// <summary>The same area, the threat turned toward the right flank.</summary>
    RightExchange,

    /// <summary>Behind the primary positions, against the same threat (stage E2).</summary>
    Backup,
}
