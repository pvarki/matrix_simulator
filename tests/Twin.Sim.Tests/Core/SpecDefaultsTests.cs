using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Movement;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The simulation's defaults equal the spec values the tests use. Scenario tests pass the Spec holders explicitly, so a
/// default changed without a spec decision would pass every scenario test while the shipped simulation runs on
/// unreviewed numbers. Each Spec holder states every value itself, so each comparison has two independent sides.
/// <see cref="WeaponProfile.MachineGun"/> and <see cref="WeaponProfile.HeavyMachineGun"/> are guarded elsewhere.
/// </summary>
public class SpecDefaultsTests
{
    [Fact]
    public void CombatRules_defaults_equal_backlog_spec() =>
        Assert.Equal(SpecSpotting.Rules with { Doctrine = SlowingDoctrine }, CombatRules.Default);

    [Fact]
    public void SuppressionRules_defaults_equal_backlog_spec() =>
        Assert.Equal(SpecSuppression.Rules, SuppressionRules.Default);

    [Fact]
    public void ObservationRules_defaults_equal_backlog_spec() =>
        Assert.Equal(SpecSpotting.Observation, ObservationRules.Default);

    [Fact]
    public void Doctrine_defaults_equal_backlog_spec() =>
        Assert.Equal(SlowingDoctrine, Doctrine.Default);

    /// <summary>
    /// The simulation slows fire after the opening seconds of contact (backlog 0024, decided 2026-12-20); the spec rules
    /// keep the full rate, so they are compared with the slowing switched on.
    /// </summary>
    private static Doctrine SlowingDoctrine => SpecShooting.Rules.Doctrine with { Targeting = SpecShooting.SlowingTargeting };

    [Fact]
    public void ContactDrillRules_defaults_equal_backlog_spec() =>
        Assert.Equal(SpecSuppression.Drill, ContactDrillRules.Default);

    /// <summary>
    /// The simulation's squad doctrine prepares a defence (backlog 0013, decided 2026-12-07: automatic); the reference
    /// doctrine the tests use leaves that out, so it is compared with the preparation switched on.
    /// </summary>
    [Fact]
    public void SquadDoctrine_defaults_equal_backlog_spec() =>
        Assert.Equal(SpecDefence.PreparingDoctrine, SquadDoctrine.Default);

    [Fact]
    public void DefencePreparationRules_defaults_equal_backlog_spec() =>
        Assert.Equal(SpecDefence.Preparation, DefencePreparationRules.Default);

    [Fact]
    public void The_reference_squad_doctrine_does_not_prepare_a_defence() =>
        Assert.False(SpecSquad.Doctrine.DefencePreparation.Enabled);

    [Fact]
    public void DiggingRules_defaults_equal_backlog_spec() =>
        Assert.Equal(SpecDigging.Rules, DiggingRules.Default);

    /// <summary>Soldiers dig unasked (backlog 0014, decided 2026-12-07: any idle soldier).</summary>
    [Fact]
    public void The_simulation_digs_by_default() =>
        Assert.Equal(DiggingRules.Default, new SimulationConfig().Digging);

    /// <summary>The test kit switches digging off, so tests written before backlog 0014 keep their meaning.</summary>
    [Fact]
    public void The_test_kit_digs_only_when_a_test_asks()
    {
        Assert.False(Scenario.Create().Build().Simulation.Config.Digging.Enabled);
        Assert.True(Scenario.Create().WithDigging().Build().Simulation.Config.Digging.Enabled);
    }

    [Fact]
    public void Infantry_movement_defaults_equal_spec_v01() =>
        Assert.Equal(SpecV01.Infantry, MovementProfile.Infantry);

    [Fact]
    public void Rifle_defaults_equal_backlog_spec() =>
        Assert.Equal(SpecShooting.Rifle, WeaponProfile.Rifle);

    /// <summary>Only the threshold: spec v0.1 has no value for the permission timeout.</summary>
    [Fact]
    public void Permission_threshold_default_equals_spec_v01() =>
        Assert.Equal(SpecV01.PermissionThreshold, PermissionRules.Default.Threshold);
}
