using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees the radio net of backlog 0027 (criterion 9): which fighters carry radios on which
/// net, the messages waiting and their order, and the message on the air. Follows <see cref="DiggingStateHashTests"/>.
/// </summary>
public class RadioStateHashTests
{
    private static readonly MoveTo Payload = new(new Vec2(50, 90));

    /// <summary>Each case: an arrangement applied before the first hash, then the mutation applied before the second.</summary>
    private static readonly SortedDictionary<string, (Action<ScenarioRun> Arrange, Action<ScenarioRun> Mutate)> Cases =
        new(StringComparer.Ordinal)
        {
            ["Simulation a radio"] = (_ => { }, s => s.Simulation.AddRadio("a", SpecRadio.PlatoonNet)),
            ["a queued message"] = (
                s => s.Simulation.AddRadio("a", SpecRadio.PlatoonNet),
                s => s.Simulation.TryTransmit("a", MessageKind.AdvanceReport, Payload)),
            ["a second queued message"] = (
                s =>
                {
                    s.Simulation.AddRadio("a", SpecRadio.PlatoonNet);
                    s.Simulation.AddRadio("b", SpecRadio.PlatoonNet);
                    s.Simulation.TryTransmit("a", MessageKind.Order, Payload);
                    s.Step();
                },
                s => s.Simulation.TryTransmit("b", MessageKind.AdvanceReport, Payload)),
        };

    /// <summary>Names of the mutation cases, for the theory.</summary>
    public static TheoryData<string> CaseNames => [.. Cases.Keys];

    private static ScenarioRun TwoFighters() =>
        Scenario.Create().WithTerrain(TestTerrain.Flat(100))
            .WithFighter("a", new Vec2(20, 50), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("b", new Vec2(80, 50), Side.Blue, RulesOfEngagement.HoldFire)
            .Build();

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Changing_any_piece_of_radio_state_changes_the_hash(string name)
    {
        var (arrange, mutate) = Cases[name];
        var sim = TwoFighters();
        arrange(sim);
        var before = sim.Simulation.ComputeStateHash();

        mutate(sim);

        Assert.NotEqual(before, sim.Simulation.ComputeStateHash());
    }

    [Fact]
    public void Radios_on_different_nets_hash_differently()
    {
        var a = TwoFighters();
        a.Simulation.AddRadio("a", SpecRadio.PlatoonNet);
        var b = TwoFighters();
        b.Simulation.AddRadio("a", "p2");

        Assert.NotEqual(a.Simulation.ComputeStateHash(), b.Simulation.ComputeStateHash());
    }

    [Fact]
    public void Who_is_on_the_air_changes_the_hash()
    {
        static ScenarioRun OnTheAir(string speaker)
        {
            var sim = TwoFighters();
            sim.Simulation.AddRadio("a", SpecRadio.PlatoonNet);
            sim.Simulation.AddRadio("b", SpecRadio.PlatoonNet);
            sim.Simulation.TryTransmit(speaker, MessageKind.Order, Payload);
            return sim.Step();
        }

        Assert.NotEqual(OnTheAir("a").Simulation.ComputeStateHash(), OnTheAir("b").Simulation.ComputeStateHash());
    }

    [Fact]
    public void The_kind_of_a_waiting_message_changes_the_hash()
    {
        static ScenarioRun Waiting(MessageKind kind)
        {
            var sim = TwoFighters();
            sim.Simulation.AddRadio("a", SpecRadio.PlatoonNet);
            sim.Simulation.TryTransmit("a", kind, Payload);
            return sim;
        }

        Assert.NotEqual(
            Waiting(MessageKind.AdvanceReport).Simulation.ComputeStateHash(),
            Waiting(MessageKind.SituationReport).Simulation.ComputeStateHash());
    }
}
