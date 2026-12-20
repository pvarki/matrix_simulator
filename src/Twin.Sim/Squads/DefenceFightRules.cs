namespace Twin.Sim.Squads;

/// <summary>One point of the retreat limit (backlog 0023): at <paramref name="DistanceMeters"/>, the squad withdraws when the
/// attack points within that distance pass <paramref name="Ratio"/> times its defence points.</summary>
/// <param name="DistanceMeters">The distance from the defenders.</param>
/// <param name="Ratio">Attack to defence points at that distance.</param>
public sealed record RetreatLimit(double DistanceMeters, double Ratio);

/// <summary>
/// How a defending squad fights from its prepared positions (backlog 0023): the leader gives each team a sector (left
/// flank, front or right flank) by where the enemies are, moves teams to the exchange positions of a threatened flank, and
/// withdraws the squad to its backup positions when it is ordered to or the enemies outnumber it too close.
/// </summary>
/// <param name="Enabled">True if a squad on <see cref="Orders.DefendArea"/> fights its defence this way (decided
/// 2026-12-17: it does, unasked).</param>
/// <param name="FrontHalfWidthDegrees">The front sector reaches this far to each side of the threat's centre.</param>
/// <param name="SwitchPenaltyPerMember">The leader's penalty, in attack points, for moving a team to another sector, per
/// member of the team's full strength (decided 2026-12-17: per team, so a team that lost a member is no cheaper to move).
/// **[PROPOSAL]**</param>
/// <param name="HurrySpeedFactor">In contact, moves to exchange or backup positions run at this times walking speed.
/// **[PROPOSAL]**</param>
/// <param name="RetreatLimits">The points of the retreat limit, by distance: linear between them, the first ratio below the
/// first distance, and no limit beyond the last (decided 2026-12-17).</param>
/// <param name="ForestFactor">Points in forest are multiplied by this. **[PROPOSAL]**</param>
/// <param name="OpenFactor">Points in the open are multiplied by this. **[PROPOSAL]**</param>
/// <param name="HeightBonusPer10Meters">Each 10 m of height above the other side adds this share of points. **[PROPOSAL]**</param>
/// <param name="HeightFactorMin">The height factor is clamped to at least this. **[PROPOSAL]**</param>
/// <param name="HeightFactorMax">... and at most this. **[PROPOSAL]**</param>
/// <param name="CloseFactorAtZero">An enemy at 0 m scores this times the points of one at
/// <paramref name="CloseRangeMeters"/> or beyond. **[PROPOSAL]**</param>
/// <param name="CloseRangeMeters">The closeness factor falls linearly to 1 at this distance. **[PROPOSAL]**</param>
/// <param name="RememberedPositionFactor">A defender holding a remembered position scores this times its points.
/// **[PROPOSAL]**</param>
/// <param name="AmmunitionCountsBelow">Below this share of its rounds the squad's defence points shrink: they are
/// multiplied by <see cref="DefenceFightPoints.AmmunitionFactor"/> (decided 2026-12-19).</param>
/// <param name="AmmunitionWithdrawAt">At or below this share of its rounds a squad that knows of an enemy withdraws, at any
/// distance (decided 2026-12-19). Keep it at or above <see cref="Command.ContactDrillRules.ReserveFraction"/>: a squad that
/// fires down to its reserve on its own stops there, and must still count as out of ammunition.</param>
/// <remarks>Equality compares <paramref name="RetreatLimits"/> item by item.</remarks>
public sealed record DefenceFightRules(
    bool Enabled,
    double FrontHalfWidthDegrees,
    double SwitchPenaltyPerMember,
    double HurrySpeedFactor,
    IReadOnlyList<RetreatLimit> RetreatLimits,
    double ForestFactor,
    double OpenFactor,
    double HeightBonusPer10Meters,
    double HeightFactorMin,
    double HeightFactorMax,
    double CloseFactorAtZero,
    double CloseRangeMeters,
    double RememberedPositionFactor,
    double AmmunitionCountsBelow = 0.5,
    double AmmunitionWithdrawAt = 0.2)
{
    /// <summary>The starting values of backlog 0023, switched on.</summary>
    public static DefenceFightRules Default { get; } = new(
        Enabled: true,
        FrontHalfWidthDegrees: 30,
        SwitchPenaltyPerMember: 1,
        HurrySpeedFactor: 1.5,
        RetreatLimits: [new(50, 1.5), new(100, 3), new(200, 5), new(300, 10)],
        ForestFactor: 1.5,
        OpenFactor: 1.0,
        HeightBonusPer10Meters: 0.2,
        HeightFactorMin: 0.5,
        HeightFactorMax: 2.0,
        CloseFactorAtZero: 2.0,
        CloseRangeMeters: 300,
        RememberedPositionFactor: 1.5,
        AmmunitionCountsBelow: 0.5,
        AmmunitionWithdrawAt: 0.2);

    /// <summary>Compares every value, <see cref="RetreatLimits"/> item by item.</summary>
    /// <param name="other">The rules to compare with.</param>
    /// <returns>True if both hold the same values.</returns>
    public bool Equals(DefenceFightRules? other) =>
        other is not null &&
        Enabled == other.Enabled &&
        FrontHalfWidthDegrees.Equals(other.FrontHalfWidthDegrees) &&
        SwitchPenaltyPerMember.Equals(other.SwitchPenaltyPerMember) &&
        HurrySpeedFactor.Equals(other.HurrySpeedFactor) &&
        RetreatLimits.SequenceEqual(other.RetreatLimits) &&
        ForestFactor.Equals(other.ForestFactor) &&
        OpenFactor.Equals(other.OpenFactor) &&
        HeightBonusPer10Meters.Equals(other.HeightBonusPer10Meters) &&
        HeightFactorMin.Equals(other.HeightFactorMin) &&
        HeightFactorMax.Equals(other.HeightFactorMax) &&
        CloseFactorAtZero.Equals(other.CloseFactorAtZero) &&
        CloseRangeMeters.Equals(other.CloseRangeMeters) &&
        RememberedPositionFactor.Equals(other.RememberedPositionFactor) &&
        AmmunitionCountsBelow.Equals(other.AmmunitionCountsBelow) &&
        AmmunitionWithdrawAt.Equals(other.AmmunitionWithdrawAt);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Enabled);
        hash.Add(FrontHalfWidthDegrees);
        hash.Add(SwitchPenaltyPerMember);
        hash.Add(HurrySpeedFactor);
        foreach (var limit in RetreatLimits)
        {
            hash.Add(limit);
        }

        hash.Add(ForestFactor);
        hash.Add(OpenFactor);
        hash.Add(HeightBonusPer10Meters);
        hash.Add(HeightFactorMin);
        hash.Add(HeightFactorMax);
        hash.Add(CloseFactorAtZero);
        hash.Add(CloseRangeMeters);
        hash.Add(RememberedPositionFactor);
        hash.Add(AmmunitionCountsBelow);
        hash.Add(AmmunitionWithdrawAt);
        return hash.ToHashCode();
    }
}

/// <summary>The sector a team of a defending squad covers (backlog 0023), as seen facing the threat.</summary>
public enum DefenceSector
{
    /// <summary>The left flank: the exchange positions toward the left.</summary>
    Left,

    /// <summary>The front: the primary positions.</summary>
    Front,

    /// <summary>The right flank: the exchange positions toward the right.</summary>
    Right,
}

/// <summary>One enemy in a squad leader's withdrawal check (backlog 0023).</summary>
/// <param name="DistanceMeters">Its distance from the nearest defender.</param>
/// <param name="AttackPoints">Its attack points (<see cref="DefenceFightPoints.AttackPoints"/>).</param>
public sealed record EnemyPoints(double DistanceMeters, double AttackPoints);

/// <summary>What made a squad leader withdraw (backlog 0023): the attack points within a distance passed the defence
/// points times that distance's limit.</summary>
/// <param name="AttackPoints">The attack points of the enemies within <paramref name="DistanceMeters"/>.</param>
/// <param name="DefencePoints">The squad's defence points.</param>
/// <param name="DistanceMeters">The distance.</param>
/// <param name="Limit">The retreat limit at that distance.</param>
public sealed record WithdrawalCheck(double AttackPoints, double DefencePoints, double DistanceMeters, double Limit);

/// <summary>The point arithmetic of a defending squad's fight (backlog 0023).</summary>
public static class DefenceFightPoints
{
    /// <summary>
    /// The retreat limit at a distance: linear between the points of <see cref="DefenceFightRules.RetreatLimits"/>, the
    /// first ratio closer than the first point, and infinite (never withdraw) beyond the last.
    /// </summary>
    /// <param name="rules">The rules.</param>
    /// <param name="distanceMeters">The distance.</param>
    /// <returns>Attack to defence points at which the squad withdraws.</returns>
    public static double RetreatLimit(DefenceFightRules rules, double distanceMeters)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var limits = rules.RetreatLimits;
        if (limits.Count == 0 || distanceMeters > limits[^1].DistanceMeters)
        {
            return double.PositiveInfinity;
        }

        if (distanceMeters <= limits[0].DistanceMeters)
        {
            return limits[0].Ratio;
        }

        for (var i = 1; i < limits.Count; i++)
        {
            var (near, far) = (limits[i - 1], limits[i]);
            if (distanceMeters <= far.DistanceMeters)
            {
                var t = (distanceMeters - near.DistanceMeters) / (far.DistanceMeters - near.DistanceMeters);
                return near.Ratio + (t * (far.Ratio - near.Ratio));
            }
        }

        return limits[^1].Ratio;
    }

    /// <summary>One enemy's attack points: closeness times terrain times height.</summary>
    /// <param name="rules">The rules.</param>
    /// <param name="distanceMeters">Its distance from the nearest defender.</param>
    /// <param name="inForest">True if it stands in forest.</param>
    /// <param name="heightAboveDefendersMeters">How much higher it stands than the defenders; negative if lower.</param>
    /// <returns>Its attack points.</returns>
    public static double AttackPoints(DefenceFightRules rules, double distanceMeters, bool inForest, double heightAboveDefendersMeters)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var near = Math.Clamp(1 - (distanceMeters / rules.CloseRangeMeters), 0, 1);
        var closeness = 1 + (near * (rules.CloseFactorAtZero - 1));
        return closeness * Terrain(rules, inForest) * Height(rules, heightAboveDefendersMeters);
    }

    /// <summary>One defender's defence points: terrain times height, times the remembered-position factor in one.</summary>
    /// <param name="rules">The rules.</param>
    /// <param name="inForest">True if it stands in forest.</param>
    /// <param name="heightAboveEnemiesMeters">How much higher it stands than the enemies; negative if lower.</param>
    /// <param name="inRememberedPosition">True if it holds one of its remembered positions.</param>
    /// <returns>Its defence points.</returns>
    public static double DefencePoints(DefenceFightRules rules, bool inForest, double heightAboveEnemiesMeters, bool inRememberedPosition)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return Terrain(rules, inForest) * Height(rules, heightAboveEnemiesMeters) *
               (inRememberedPosition ? rules.RememberedPositionFactor : 1);
    }

    /// <summary>
    /// Whether the squad withdraws: for each enemy's distance, nearest first, the attack points of every enemy within it
    /// against the defence points times the limit there. The first distance whose sum passes its limit decides.
    /// </summary>
    /// <param name="rules">The rules.</param>
    /// <param name="enemies">The enemies in action the leader knows of, in any order.</param>
    /// <param name="defencePoints">The squad's defence points.</param>
    /// <returns>The check that made the squad withdraw, or null if it holds.</returns>
    public static WithdrawalCheck? Withdraws(DefenceFightRules rules, IReadOnlyList<EnemyPoints> enemies, double defencePoints)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(enemies);
        var sorted = enemies.OrderBy(e => e.DistanceMeters).ToList();
        var sum = 0.0;
        for (var i = 0; i < sorted.Count; i++)
        {
            sum += sorted[i].AttackPoints;
            var distance = sorted[i].DistanceMeters;
            if (i + 1 < sorted.Count && sorted[i + 1].DistanceMeters <= distance)
            {
                continue; // count every enemy at this distance before checking it
            }

            var limit = RetreatLimit(rules, distance);
            if (double.IsFinite(limit) && sum > defencePoints * limit)
            {
                return new WithdrawalCheck(sum, defencePoints, distance, limit);
            }
        }

        return null;
    }

    /// <summary>
    /// A squad's share of its rounds left: the rounds its members have left over the rounds their weapons carry full, all
    /// added up (a full machine gun outweighs an empty rifle). 1 if they carry none.
    /// </summary>
    /// <param name="members">Each member's rounds left and its weapon's full load.</param>
    /// <returns>The share, 0 to 1.</returns>
    public static double SquadAmmunition(IEnumerable<(int RoundsLeft, int FullLoad)> members)
    {
        ArgumentNullException.ThrowIfNull(members);
        long left = 0, full = 0;
        foreach (var (roundsLeft, fullLoad) in members)
        {
            left += roundsLeft;
            full += fullLoad;
        }

        return full > 0 ? (double)left / full : 1;
    }

    /// <summary>
    /// The factor on a squad's defence points for its ammunition: 1 from <see cref="DefenceFightRules.AmmunitionCountsBelow"/>
    /// up, falling linearly to 0 at <see cref="DefenceFightRules.AmmunitionWithdrawAt"/>, and 0 below it.
    /// </summary>
    /// <param name="rules">The rules.</param>
    /// <param name="ammunition">The squad's share of its rounds left, 0 to 1.</param>
    /// <returns>The factor, 0 to 1.</returns>
    public static double AmmunitionFactor(DefenceFightRules rules, double ammunition)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var span = rules.AmmunitionCountsBelow - rules.AmmunitionWithdrawAt;
        return span <= 0
            ? (ammunition > rules.AmmunitionWithdrawAt ? 1 : 0)
            : Math.Clamp((ammunition - rules.AmmunitionWithdrawAt) / span, 0, 1);
    }

    /// <summary>True if a squad with this share of its rounds left is out of ammunition: at or below
    /// <see cref="DefenceFightRules.AmmunitionWithdrawAt"/>.</summary>
    /// <param name="rules">The rules.</param>
    /// <param name="ammunition">The squad's share of its rounds left, 0 to 1.</param>
    /// <returns>True if the squad withdraws from any enemy it knows of.</returns>
    public static bool OutOfAmmunition(DefenceFightRules rules, double ammunition)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return ammunition <= rules.AmmunitionWithdrawAt + Tolerance.Epsilon;
    }

    private static double Terrain(DefenceFightRules rules, bool inForest) => inForest ? rules.ForestFactor : rules.OpenFactor;

    private static double Height(DefenceFightRules rules, double heightAboveMeters) =>
        Math.Clamp(1 + (heightAboveMeters / 10 * rules.HeightBonusPer10Meters), rules.HeightFactorMin, rules.HeightFactorMax);
}
