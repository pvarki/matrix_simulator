using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees backlog 0027 task 2 (criterion 8): each radio's set and the jammers. Follows
/// <see cref="RadioStateHashTests"/>.
/// </summary>
public class RadioPropagationStateHashTests
{
    private static ScenarioRun TwoFighters() =>
        Scenario.Create().WithTerrain(TestTerrain.Flat(100))
            .WithFighter("a", new Vec2(20, 50), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("b", new Vec2(80, 50), Side.Red, RulesOfEngagement.HoldFire)
            .Build();

    [Fact]
    public void Adding_a_jammer_changes_the_hash()
    {
        var sim = TwoFighters();
        var before = sim.Simulation.ComputeStateHash();

        sim.Simulation.AddJammer("b", SpecRadio.PlatoonNet, SpecRadio.Jammer);

        Assert.NotEqual(before, sim.Simulation.ComputeStateHash());
    }

    [Fact]
    public void Jammers_on_different_nets_hash_differently()
    {
        var a = TwoFighters();
        a.Simulation.AddJammer("b", SpecRadio.PlatoonNet, SpecRadio.Jammer);
        var b = TwoFighters();
        b.Simulation.AddJammer("b", "p2", SpecRadio.Jammer);

        Assert.NotEqual(a.Simulation.ComputeStateHash(), b.Simulation.ComputeStateHash());
    }

    [Fact]
    public void Jammers_of_different_power_hash_differently()
    {
        var a = TwoFighters();
        a.Simulation.AddJammer("b", SpecRadio.PlatoonNet, SpecRadio.Jammer);
        var b = TwoFighters();
        b.Simulation.AddJammer("b", SpecRadio.PlatoonNet, SpecRadio.Jammer with { PowerDbm = SpecRadio.JammerPowerDbm + 3 });

        Assert.NotEqual(a.Simulation.ComputeStateHash(), b.Simulation.ComputeStateHash());
    }

    [Fact]
    public void Radios_of_different_sets_hash_differently()
    {
        var a = TwoFighters();
        a.Simulation.AddRadio("a", SpecRadio.PlatoonNet, SpecRadio.Handheld);
        var b = TwoFighters();
        b.Simulation.AddRadio("a", SpecRadio.PlatoonNet, SpecRadio.Handheld with { TransmitPowerDbm = 40 });

        Assert.NotEqual(a.Simulation.ComputeStateHash(), b.Simulation.ComputeStateHash());
    }
}
