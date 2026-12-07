using Twin.Sim.Combat;
using Twin.Testing;

namespace Twin.Sim.Tests.Combat;

/// <summary>
/// A pit's protection and its effect on the hit chance (backlog 0014, decided 2026-12-07). The protection halves the gap
/// to 90% every 30 minutes of digging: p(t) = 0.9 · (1 − 2^(−t / 30 min)). In a pit the target's size factor for its
/// posture becomes min(size factor, 1 − p): a deep pit counts instead of the posture, and a shallow one never makes a
/// fighter easier to hit. The forest transmission and the shooter's factors stay as they are.
/// </summary>
public class PitProtectionTests
{
    private static readonly WeaponProfile Rifle = SpecShooting.Rifle;
    private static readonly CombatRules Rules = SpecShooting.Rules;
    private static readonly DiggingRules Digging = SpecDigging.Rules;

    /// <summary>A pit that protects by the full 90%.</summary>
    private const double FullPit = 0.9;

    private static double P(double distance, Posture target = Posture.Standing, double pit = 0, double transmission = 1) =>
        HitModel.Probability(Rifle, Rules, distance, transmission, target, shooterSuppressed: false, shooterWounded: false,
            targetPitProtection: pit);

    // Criterion 1: the protection after a time dug.

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1800, 0.45)]
    [InlineData(3600, 0.675)]
    [InlineData(5400, 0.7875)]
    [InlineData(7200, 0.84375)]
    public void DG1_the_protection_halves_the_gap_to_90_percent_every_30_minutes_of_digging(double dugSeconds, double protection)
    {
        Assert.Equal(protection, Digging.Protection(dugSeconds), 12);
    }

    [Fact]
    public void DG1_the_protection_approaches_90_percent_and_never_reaches_it()
    {
        var day = Digging.Protection(24 * 3600);

        Assert.True(day < FullPit, $"a day's digging protects by {day}, not below 90%");
        Assert.True(day > FullPit - 1e-6, $"a day's digging protects by only {day}");
    }

    [Fact]
    public void DG1_a_pit_reaches_half_protection_after_about_35_minutes()
    {
        Assert.Equal(0.5, Digging.Protection(SpecDigging.DugInSeconds), 12);
        Assert.InRange(SpecDigging.DugInSeconds, 35 * 60, 35.2 * 60);
    }

    // Criterion 5: the hit chance in a pit.

    [Fact]
    public void DG5_with_no_pit_the_hit_chance_is_as_before()
    {
        Assert.Equal(
            HitModel.Probability(Rifle, Rules, 100, 1, Posture.Prone, shooterSuppressed: false, shooterWounded: false),
            P(100, Posture.Prone),
            12);
    }

    [Fact]
    public void DG5_standing_in_a_fully_dug_pit_cuts_the_hit_chance_to_a_tenth()
    {
        Assert.Equal(P(100) * 0.1, P(100, pit: FullPit), 12);
    }

    [Fact]
    public void DG5_prone_in_a_shallow_pit_keeps_the_prone_factor()
    {
        // 1 − 0.45 = 0.55 is worse than lying prone (0.4): the better of the two counts.
        Assert.Equal(P(100) * 0.4, P(100, Posture.Prone, pit: 0.45), 12);
    }

    [Fact]
    public void DG5_prone_in_a_deeper_pit_the_pit_counts_instead_of_the_posture()
    {
        Assert.Equal(P(100) * 0.325, P(100, Posture.Prone, pit: 0.675), 12);
    }

    [Fact]
    public void DG5_crouching_in_a_45_percent_pit_the_pit_counts_instead_of_the_posture()
    {
        Assert.Equal(P(100) * 0.55, P(100, Posture.Crouching, pit: 0.45), 12);
    }

    [Fact]
    public void DG5_the_forest_transmission_still_multiplies_the_hit_chance_in_a_pit()
    {
        var transmission = SpecShooting.Transmission(25);

        Assert.Equal(P(100) * transmission * 0.1, P(100, pit: FullPit, transmission: transmission), 12);
    }

    [Fact]
    public void DG5_the_shooters_factors_still_count_against_a_target_in_a_pit()
    {
        var calm = P(100, pit: FullPit);
        var suppressed = HitModel.Probability(
            Rifle, Rules, 100, 1, Posture.Standing, shooterSuppressed: true, shooterWounded: false, targetPitProtection: FullPit);

        Assert.Equal(calm * 0.3, suppressed, 12);
    }
}
