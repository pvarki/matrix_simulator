using Twin.Sim.Combat;
using Twin.Testing;

namespace Twin.Sim.Tests.Combat;

/// <summary>
/// Backlog 0014, found in the review of PR #73 (2026-12-08): the hit model takes a pit's protection as a share from 0
/// to 1. Any other value is an error, as a negative time dug is for a pit: a protection above 1 would give a negative
/// hit chance.
/// </summary>
public class PitProtectionRangeTests
{
    private static double P(double pit) =>
        HitModel.Probability(SpecShooting.Rifle, SpecShooting.Rules, 100, 1, Posture.Standing, shooterSuppressed: false,
            shooterWounded: false, targetPitProtection: pit);

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void A_pit_protection_outside_0_to_1_is_an_error(double protection) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => P(protection));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_pit_protection_of_0_or_1_gives_a_chance_from_0_to_1(double protection) =>
        Assert.InRange(P(protection), 0, 1);
}
