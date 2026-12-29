using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Radio;

/// <summary>
/// Backlog 0027 task 1, an edge case found in implementation: a message still waiting for the net when its sender falls
/// is lost, since the radio is out of use. The log shows it as a <see cref="TransmissionCut"/> with no
/// <see cref="TransmissionStarted"/> before it, and the messages behind it move up.
/// <para>
/// pl starts a situation report; then rj1 and rj2 queue behind it on the busy net; red, 20 m from rj1, opens fire with a
/// machine gun and puts rj1 out of action (about 2.5 s with seed 1) while pl is still on the air.
/// </para>
/// </summary>
public class RadioQueuedSenderFallsTests
{
    private static readonly Vec2 Rj1 = new(400, 500);
    private static readonly TimeSpan Plenty = TimeSpan.FromMinutes(2);
    private static readonly double Tick = SpecV01.DtSeconds;
    private static readonly MoveTo Payload = new(new Vec2(500, 900));

    private static (ScenarioRun Sim, RadioMessage First, RadioMessage Lost, RadioMessage Behind, double Fell) Rj1FallsWhileWaiting()
    {
        var sim = Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 1000, heightMeters: 1000).Build())
            .WithFighter("pl", new Vec2(500, 300), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj1", Rj1, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj2", new Vec2(600, 500), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", Rj1 + new Vec2(0, 20), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.MachineGun)
            .WithRadio("pl")
            .WithRadio("rj1")
            .WithRadio("rj2")
            .Build();
        var first = sim.Transmit("pl", MessageKind.SituationReport, Payload);
        sim.Step();
        var lost = sim.Transmit("rj1", MessageKind.AdvanceReport, Payload);
        var behind = sim.Transmit("rj2", MessageKind.AdvanceReport, Payload);

        var fell = sim.RunUntilOutOfAction("rj1", "red", Plenty);

        Assert.True(fell < sim.StartOf(first.Id) + SpecRadio.SituationReport.TotalSeconds,
            $"precondition: rj1 falls while pl is still on the air; it fell at {fell} s, pl started at {sim.StartOf(first.Id)} s.");
        return (sim, first, lost, behind, fell);
    }

    [Fact]
    public void A_waiting_message_whose_sender_falls_is_lost_without_going_on_the_air()
    {
        var (sim, _, lost, behind, fell) = Rj1FallsWhileWaiting();

        sim.RunUntilOffTheAir(behind.Id, Plenty);

        var logged = Assert.Single(sim.Events.OfType<TransmissionCut>());
        Assert.Equal(("rj1", lost.Id), (logged.AgentId, logged.MessageId));
        Assert.InRange(logged.Time, fell, fell + Tick);
        Assert.DoesNotContain(sim.Events.OfType<TransmissionStarted>(), e => e.MessageId == lost.Id);
        Assert.Empty(sim.ReceiptsOf(lost.Id));
    }

    [Fact]
    public void The_message_behind_a_lost_one_goes_on_the_air_when_the_net_is_free()
    {
        var (sim, first, _, behind, _) = Rj1FallsWhileWaiting();

        sim.RunUntilOffTheAir(behind.Id, Plenty);

        var firstEnded = sim.StartOf(first.Id) + SpecRadio.SituationReport.TotalSeconds;
        Assert.Equal(firstEnded, sim.StartOf(behind.Id), precision: 9);
        Assert.Equal(["pl"], sim.ReceiptsOf(behind.Id).Select(r => r.AgentId));
    }
}
