using Twin.Sim.Geometry;
using Twin.Sim.World;

namespace Twin.Sim.Combat;

/// <summary>A sight line between two points.</summary>
/// <param name="Clear">False if the ground or a building blocks it.</param>
/// <param name="Transmission">Forest transmission T = exp(−L_forest / λ); 1 without forest, 0 when blocked.</param>
public sealed record SightLine(bool Clear, double Transmission)
{
    /// <summary>True if a target at the end of the line is visible; a muzzle flash lowers the transmission needed.</summary>
    public bool IsVisible(CombatRules rules, bool muzzleFlash = false)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return Clear && Transmission >= (muzzleFlash ? rules.FlashTransmission : rules.VisibleTransmission);
    }
}

/// <summary>
/// Line of sight (backlog 0002): the line is sampled every <see cref="CombatRules.SightSampleMeters"/>. A sample below
/// the ground or in a building cell blocks it. Samples in forest cells below the canopy add to the forest length.
/// </summary>
public static class LineOfSight
{
    /// <summary>The sight line from <paramref name="from"/> (an eye) to <paramref name="to"/> (an aim point).</summary>
    public static SightLine Between(IWorldQuery world, Vec3 from, Vec3 to, CombatRules rules)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(rules);
        var horizontal = from.Xy.DistanceTo(to.Xy);
        var samples = Math.Max(1, (int)Math.Ceiling(horizontal / rules.SightSampleMeters));
        var step = from.DistanceTo(to) / samples;
        var forest = 0.0;
        for (var i = 1; i < samples; i++)
        {
            var t = (double)i / samples;
            var p = from + ((to - from) * t);
            if (!world.IsInside(p.X, p.Y))
            {
                return new SightLine(false, 0);
            }

            var ground = world.GroundHeight(p.X, p.Y);
            var terrain = world.ClassAt(p.X, p.Y);
            if (p.Z < ground || terrain == TerrainClass.Building)
            {
                return new SightLine(false, 0);
            }

            if (terrain == TerrainClass.Forest && p.Z < ground + rules.CanopyHeightMeters)
            {
                forest += step;
            }
        }

        return new SightLine(true, Math.Exp(-forest / rules.ForestAttenuationMeters));
    }
}

/// <summary>Hit probability and the hit draw (backlog 0002, with experience and fire modes from backlog 0003).</summary>
public static class HitModel
{
    /// <summary>
    /// P(hit) per round = P0 · exp(−d / falloff) · T · Size(target posture) · S(shooter suppressed) · W(shooter wounded)
    /// · A(shooter experience) · K(fire mode), zero beyond the weapon's maximum range. A regular soldier's aimed shot
    /// has the 0002 probability. A target in a pit protecting by <paramref name="targetPitProtection"/> (backlog 0014) has
    /// min(Size(posture), 1 − protection) in place of its size factor: a deep pit counts instead of the posture, a shallow
    /// one never makes it easier to hit.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="targetPitProtection"/> is not a share from 0 to 1 (review of PR #73): above 1 the chance would be
    /// negative.
    /// </exception>
    public static double Probability(
        WeaponProfile weapon, CombatRules rules, double distance, double transmission, Posture targetPosture,
        bool shooterSuppressed, bool shooterWounded, Experience shooterExperience = Experience.Regular,
        FireMode mode = FireMode.Aimed, double targetPitProtection = 0)
    {
        ArgumentNullException.ThrowIfNull(weapon);
        ArgumentNullException.ThrowIfNull(rules);
        if (targetPitProtection is not (>= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(targetPitProtection), targetPitProtection, "A pit's protection must be a share from 0 to 1.");
        }

        if (distance > weapon.MaxRangeMeters)
        {
            return 0;
        }

        return weapon.HitProbabilityAtZero * Math.Exp(-distance / weapon.HitFalloffMeters) * transmission
            * Math.Min(rules.For(targetPosture).SizeFactor, 1 - targetPitProtection)
            * (shooterSuppressed ? rules.SuppressedHitFactor : 1)
            * (shooterWounded ? rules.WoundedHitFactor : 1)
            * rules.Suppression.For(shooterExperience).Accuracy
            * rules.Suppression.For(mode).HitFactor;
    }

    /// <summary>
    /// <see cref="Probability"/> of a shot in clear air relative to a point-blank shot of the weapon: without P0 and T, so a
    /// weapon that never hits still has a chance here (backlog 0024: how a fighter weighs a target when it scores it).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="targetPitProtection"/> is not a share from 0 to 1.</exception>
    public static double RelativeProbability(
        WeaponProfile weapon, CombatRules rules, double distance, Posture targetPosture, bool shooterSuppressed,
        bool shooterWounded, Experience shooterExperience, FireMode mode, double targetPitProtection)
    {
        ArgumentNullException.ThrowIfNull(weapon);
        ArgumentNullException.ThrowIfNull(rules);
        if (targetPitProtection is not (>= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(targetPitProtection), targetPitProtection, "A pit's protection must be a share from 0 to 1.");
        }

        if (distance > weapon.MaxRangeMeters)
        {
            return 0;
        }

        return Math.Exp(-distance / weapon.HitFalloffMeters)
            * Math.Min(rules.For(targetPosture).SizeFactor, 1 - targetPitProtection)
            * (shooterSuppressed ? rules.SuppressedHitFactor : 1)
            * (shooterWounded ? rules.WoundedHitFactor : 1)
            * rules.Suppression.For(shooterExperience).Accuracy
            * rules.Suppression.For(mode).HitFactor;
    }

    /// <summary>P(a burst of <paramref name="rounds"/> hits) = 1 − (1 − p)^n: it hits when any of its rounds would.</summary>
    public static double BurstProbability(double perRound, int rounds) => 1 - Math.Pow(1 - perRound, rounds);

    /// <summary>Draws one hit or miss with probability <paramref name="probability"/>. Always draws exactly one number.</summary>
    public static bool Roll(DeterministicRandom random, double probability)
    {
        ArgumentNullException.ThrowIfNull(random);
        return random.NextDouble() < probability;
    }
}
