using Twin.Sim.Combat;
using Twin.Sim.Command;

namespace Twin.Testing;

/// <summary>
/// The values of backlog 0029 (fire and ammunition in a defence). Values marked [PROPOSAL] in the ticket live only here.
/// </summary>
public static class SpecDefenceFire
{
    /// <summary>At a standing enemy 50 m off a soldier fires at this share of its weapon's rate or more (FD2, [PROPOSAL]).</summary>
    public const double NearRateShare = 0.8;

    /// <summary>Deterrent fire at an enemy 300 m off: at least this many rounds in ten minutes (FD3, [PROPOSAL]).</summary>
    public const int DeterrentRoundsMin = 3;

    /// <summary>...and at most this many, 7 % of a rifleman's 150 rounds (FD3, [PROPOSAL]).</summary>
    public const int DeterrentRoundsMax = 10;

    /// <summary>A dug-in pit holds this many extra full loads for the soldier in it (AM1, [PROPOSAL]).</summary>
    public const int PitStockLoads = 2;

    /// <summary>An attacking squad asks to break off with this share of its members out of action (BO1, [PROPOSAL]).</summary>
    public const double BreakOffShare = 1.0 / 3;

    /// <summary>
    /// <see cref="SpecShooting.Rules"/> with the simulation's default targeting rules, so the rate of fire follows them.
    /// <see cref="SpecShooting.Rules"/> itself keeps the weapon's full rate, for tests that are not about fire density.
    /// </summary>
    public static CombatRules Rules { get; } = SpecShooting.Rules with
    {
        Doctrine = SpecShooting.Rules.Doctrine with { Targeting = TargetScoringRules.Default },
    };

    /// <summary>
    /// A weapon whose rounds always hit, out to its maximum range: for putting a chosen fighter out of action quickly.
    /// </summary>
    public static WeaponProfile AlwaysHits(WeaponProfile weapon)
    {
        ArgumentNullException.ThrowIfNull(weapon);
        return weapon with { HitProbabilityAtZero = 1, HitFalloffMeters = 1e9 };
    }
}
