using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Radio;

/// <summary>
/// The platoon's radio net, backlog 0027 task 1 (criteria 1 to 7 and 9). The net carries any payload and does not know
/// what is said; here the payload is an order, which arriving does not carry out (0025 decides that). One speaker at a
/// time per net, first queued first, then by the sender's id; a message arrives at every other working radio on its
/// net when its time on the air (<see cref="SpecRadio"/>) ends; a message cut short by its sender's fall is lost. In
/// task 1 the radio always works within the net: no range, terrain or jamming (task 2).
/// <para>
/// The platoon: the platoon leader pl behind, squad leaders rj1 and rj2 ahead, all with radios on the platoon net;
/// rj3 has a radio on another net, and k is a fighter without one. All blue, holding fire.
/// </para>
/// </summary>
public class RadioNetTests
{
    private const string OtherNet = "p2";
    private static readonly Vec2 Pl = new(500, 300);
    private static readonly Vec2 Rj1 = new(400, 500);
    private static readonly Vec2 Rj2 = new(600, 500);
    private static readonly Vec2 Rj3 = new(500, 700);
    private static readonly Vec2 K = new(500, 520);
    private static readonly TimeSpan Plenty = TimeSpan.FromMinutes(2);
    private static readonly double Tick = SpecV01.DtSeconds;

    // Any order will do as a payload: the net does not look inside.
    private static readonly MoveTo Payload = new(new Vec2(500, 900));

    private static Scenario Platoon() =>
        Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 1000, heightMeters: 1000).Build())
            .WithFighter("pl", Pl, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj1", Rj1, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj2", Rj2, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj3", Rj3, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("k", K, Side.Blue, RulesOfEngagement.HoldFire)
            .WithRadio("pl")
            .WithRadio("rj1")
            .WithRadio("rj2")
            .WithRadio("rj3", OtherNet);

    // A red machine gunner 20 m from rj1, holding fire until ordered: close enough to put rj1 out of action in seconds.
    private static Scenario PlatoonWithRedBesideRj1() =>
        Platoon().WithFighter("red", Rj1 + new Vec2(0, 20), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.MachineGun);

    private static IEnumerable<string> Listeners(ScenarioRun sim, RadioMessage message) =>
        sim.ReceiptsOf(message.Id).Select(r => r.AgentId);

    // --- Criterion 1: a message reaches every other radio on the net when its time on the air ends ---

    [Fact]
    public void A_message_goes_on_the_air_on_the_next_tick_when_the_net_is_free()
    {
        var sim = Platoon().Build();

        var message = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.Step();

        Assert.Equal(Tick, sim.StartOf(message.Id), precision: 9);
    }

    [Fact]
    public void A_message_reaches_every_other_radio_on_the_net_when_its_time_on_the_air_ends()
    {
        var sim = Platoon().Build();

        var message = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.RunUntilOffTheAir(message.Id, Plenty);

        var arrival = sim.StartOf(message.Id) + SpecRadio.Order.TotalSeconds;
        Assert.Equal(["rj1", "rj2"], Listeners(sim, message).Order(StringComparer.Ordinal));
        Assert.All(sim.ReceiptsOf(message.Id), r => Assert.Equal(arrival, r.Time, precision: 9));
        Assert.All(sim.ReceiptsOf(message.Id), r => Assert.Equal("pl", r.SenderId));
    }

    [Fact]
    public void A_message_has_not_arrived_one_tick_before_its_time_on_the_air_ends()
    {
        var sim = Platoon().Build();
        var message = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.Step();
        var arrival = sim.StartOf(message.Id) + SpecRadio.Order.TotalSeconds;

        sim.RunUntil(s => s.TimeSeconds >= arrival - Tick - 1e-9, Plenty, "one tick before the message's arrival");

        Assert.Empty(sim.ReceiptsOf(message.Id));
    }

    [Fact]
    public void The_sender_does_not_receive_its_own_message()
    {
        var sim = Platoon().Build();

        var message = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.RunUntilOffTheAir(message.Id, Plenty);

        Assert.DoesNotContain("pl", Listeners(sim, message));
        Assert.Empty(sim.Simulation.MessagesReceivedBy("pl"));
    }

    [Fact]
    public void A_listener_gets_the_payload_that_was_sent()
    {
        var sim = Platoon().Build();

        var message = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.RunUntilOffTheAir(message.Id, Plenty);

        var received = Assert.Single(sim.Simulation.MessagesReceivedBy("rj1"));
        Assert.Equal(message.Id, received.Id);
        Assert.Equal("pl", received.SenderId);
        Assert.Equal(MessageKind.Order, received.Kind);
        Assert.Equal(Payload, received.Payload);
    }

    [Fact]
    public void A_received_order_does_not_take_effect()
    {
        var sim = Platoon().Build();

        var message = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.RunUntilOffTheAir(message.Id, Plenty).Step(2);

        sim.Unit("rj1").Should().BeIdle().BeAt(Rj1);
    }

    // --- Criterion 2: no radio, or a carrier out of action, cannot send ---

    [Fact]
    public void A_fighter_without_a_radio_cannot_send()
    {
        var sim = Platoon().Build();

        var result = sim.Simulation.TryTransmit("k", MessageKind.AdvanceReport, Payload);

        Assert.Null(result.Message);
        Assert.Equal(TransmitRefusalReason.NoRadio, result.Refusal?.Reason);
    }

    [Fact]
    public void A_refused_message_is_logged_and_never_goes_on_the_air()
    {
        var sim = Platoon().Build();

        sim.Simulation.TryTransmit("k", MessageKind.AdvanceReport, Payload);
        sim.RunFor(TimeSpan.FromSeconds(30));

        var refused = Assert.Single(sim.Events.OfType<TransmissionRefused>());
        Assert.Equal(("k", MessageKind.AdvanceReport, TransmitRefusalReason.NoRadio), (refused.AgentId, refused.Kind, refused.Reason));
        Assert.Empty(sim.Events.OfType<TransmissionQueued>());
        Assert.Empty(sim.Events.OfType<TransmissionStarted>());
    }

    [Fact]
    public void An_unknown_sender_is_refused()
    {
        var sim = Platoon().Build();

        var result = sim.Simulation.TryTransmit("nobody", MessageKind.AdvanceReport, Payload);

        Assert.Equal(TransmitRefusalReason.UnknownSender, result.Refusal?.Reason);
    }

    [Fact]
    public void A_radio_whose_carrier_is_out_of_action_cannot_send()
    {
        var sim = PlatoonWithRedBesideRj1().Build();
        sim.RunUntilOutOfAction("rj1", "red", Plenty);

        var result = sim.Simulation.TryTransmit("rj1", MessageKind.AdvanceReport, Payload);

        Assert.Equal(TransmitRefusalReason.CarrierOutOfAction, result.Refusal?.Reason);
    }

    [Fact]
    public void A_radio_whose_carrier_is_out_of_action_receives_nothing()
    {
        var sim = PlatoonWithRedBesideRj1().Build();
        sim.RunUntilOutOfAction("rj1", "red", Plenty);

        var message = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.RunUntilOffTheAir(message.Id, Plenty);

        Assert.Equal(["rj2"], Listeners(sim, message));
    }

    [Fact]
    public void A_radio_for_a_unit_that_does_not_exist_is_rejected()
    {
        var scenario = Platoon().WithRadio("nobody");

        Assert.Throws<ArgumentException>(() => scenario.Build());
    }

    [Fact]
    public void A_fighter_cannot_carry_two_radios()
    {
        var scenario = Platoon().WithRadio("pl", OtherNet);

        Assert.Throws<ArgumentException>(() => scenario.Build());
    }

    // --- Criterion 3: one speaker at a time, first queued first, then by the sender's id ---

    [Fact]
    public void Two_messages_sent_at_once_go_one_after_the_other_by_the_senders_id()
    {
        var sim = Platoon().Build();

        var second = sim.Transmit("rj2", MessageKind.AdvanceReport, Payload); // sent first, but rj1 < rj2
        var first = sim.Transmit("rj1", MessageKind.AdvanceReport, Payload);
        sim.RunUntilOffTheAir(second.Id, Plenty);

        var airtime = SpecRadio.AdvanceReport.TotalSeconds;
        Assert.Equal(sim.StartOf(first.Id) + airtime, sim.StartOf(second.Id), precision: 9);
        Assert.Equal(sim.ReceiptsOf(first.Id)[0].Time + airtime, sim.ReceiptsOf(second.Id)[0].Time, precision: 9);
    }

    [Fact]
    public void A_message_queued_earlier_goes_first_whatever_the_senders_id()
    {
        var sim = Platoon().Build();
        var busy = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.Step();

        var earlier = sim.Transmit("rj2", MessageKind.AdvanceReport, Payload);
        sim.Step();
        var later = sim.Transmit("rj1", MessageKind.AdvanceReport, Payload);
        sim.RunUntilOffTheAir(later.Id, Plenty);

        Assert.Equal(sim.StartOf(busy.Id) + SpecRadio.Order.TotalSeconds, sim.StartOf(earlier.Id), precision: 9);
        Assert.True(sim.StartOf(earlier.Id) < sim.StartOf(later.Id),
            $"rj2's message, queued a tick earlier, should go first; it started at {sim.StartOf(earlier.Id)} s, rj1's at {sim.StartOf(later.Id)} s.");
    }

    [Fact]
    public void A_message_waits_while_the_net_is_busy_and_the_log_shows_the_wait()
    {
        var sim = Platoon().Build();
        var busy = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.Step();

        var waiting = sim.Transmit("rj1", MessageKind.AdvanceReport, Payload);
        sim.RunUntilOffTheAir(waiting.Id, Plenty);

        var queued = Assert.Single(sim.Events.OfType<TransmissionQueued>(), e => e.MessageId == waiting.Id);
        Assert.Equal("rj1", queued.AgentId);
        Assert.Equal(sim.StartOf(busy.Id) + SpecRadio.Order.TotalSeconds, sim.StartOf(waiting.Id), precision: 9);
        Assert.True(queued.Time < sim.StartOf(waiting.Id), "the log should show rj1 waiting for the net");
    }

    // --- Criterion 4: the time on the air follows the kind of message ---

    [Theory]
    [InlineData(MessageKind.AdvanceReport)]
    [InlineData(MessageKind.Order)]
    [InlineData(MessageKind.SituationReport)]
    public void The_time_on_the_air_follows_the_kind_of_message(MessageKind kind)
    {
        var sim = Platoon().Build();

        var message = sim.Transmit("rj1", kind, Payload);
        sim.RunUntilOffTheAir(message.Id, Plenty);

        var ended = Assert.Single(sim.Events.OfType<TransmissionEnded>(), e => e.MessageId == message.Id);
        Assert.Equal(SpecRadio.Airtime(kind).TotalSeconds, ended.Time - sim.StartOf(message.Id), precision: 9);
    }

    [Fact]
    public void The_simulations_default_times_on_the_air_are_the_doctrine_values()
    {
        Assert.Equal(SpecRadio.Rules, RadioRules.Default);
    }

    // --- Criterion 5: a message on the air when its sender falls is lost, and the net is free at once ---

    // rj1 starts a situation report as red, 20 m away, opens fire on it with a machine gun; rj2 queues a report
    // meanwhile. (With seed 1 and no radio, this fire puts rj1 out of action about 2.5 s after it opens.)
    private static (ScenarioRun Sim, RadioMessage Cut, RadioMessage Next, double Fell) Rj1FallsWhileOnTheAir()
    {
        var sim = PlatoonWithRedBesideRj1().Build();
        var cut = sim.Transmit("rj1", MessageKind.SituationReport, Payload);
        sim.Step();
        var next = sim.Transmit("rj2", MessageKind.AdvanceReport, Payload);

        var fell = sim.RunUntilOutOfAction("rj1", "red", Plenty);

        Assert.True(fell < sim.StartOf(cut.Id) + SpecRadio.SituationReport.TotalSeconds,
            $"precondition: rj1 falls while its report is on the air; it fell at {fell} s, the report started at {sim.StartOf(cut.Id)} s.");
        return (sim, cut, next, fell);
    }

    [Fact]
    public void A_message_on_the_air_when_its_sender_falls_is_lost()
    {
        var (sim, cut, _, fell) = Rj1FallsWhileOnTheAir();

        sim.RunFor(SpecRadio.SituationReport + SpecRadio.SituationReport);

        var logged = Assert.Single(sim.Events.OfType<TransmissionCut>());
        Assert.Equal(("rj1", cut.Id), (logged.AgentId, logged.MessageId));
        Assert.InRange(logged.Time, fell, fell + Tick);
        Assert.Empty(sim.ReceiptsOf(cut.Id));
        Assert.DoesNotContain(sim.Events.OfType<TransmissionEnded>(), e => e.MessageId == cut.Id);
    }

    [Fact]
    public void The_net_is_free_at_once_after_a_message_is_cut()
    {
        var (sim, _, next, _) = Rj1FallsWhileOnTheAir();

        sim.RunUntilOffTheAir(next.Id, Plenty);

        var cutAt = sim.Events.OfType<TransmissionCut>().Single().Time;
        Assert.Equal(cutAt, sim.StartOf(next.Id), precision: 9);
    }

    // --- Criterion 6: fire does not hold a message back ---

    [Fact]
    public void A_suppressed_carrier_still_sends()
    {
        var sim = Platoon()
            .WithFighter(
                "red", Rj1 + new Vec2(0, 100), Side.Red, RulesOfEngagement.HoldFire,
                SpecSuppression.NeverHits(SpecSuppression.MachineGun))
            .Build()
            .Order("red", new FireAt("rj1"));
        sim.RunUntil(s => s.Unit("rj1").IsSuppressed, Plenty, "rj1 suppressed");

        var queuedAt = sim.TimeSeconds;
        var message = sim.Transmit("rj1", MessageKind.AdvanceReport, Payload);
        sim.Step();

        Assert.Equal(queuedAt + Tick, sim.StartOf(message.Id), precision: 9);
        Assert.True(sim.Unit("rj1").IsSuppressed, "rj1 is still suppressed when its message goes on the air");

        sim.RunUntilOffTheAir(message.Id, Plenty);
        Assert.Equal(sim.StartOf(message.Id) + SpecRadio.AdvanceReport.TotalSeconds, sim.ReceiptsOf(message.Id)[0].Time, precision: 9);
        Assert.Equal(["pl", "rj2"], Listeners(sim, message).Order(StringComparer.Ordinal));
    }

    // --- Criterion 7: every radio on the net hears; others do not ---

    [Fact]
    public void A_radio_on_another_net_does_not_hear_the_message()
    {
        var sim = Platoon().Build();

        var message = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.RunUntilOffTheAir(message.Id, Plenty);

        Assert.DoesNotContain("rj3", Listeners(sim, message));
        Assert.Empty(sim.Simulation.MessagesReceivedBy("rj3"));
    }

    [Fact]
    public void A_fighter_without_a_radio_hears_nothing()
    {
        var sim = Platoon().Build();

        var message = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.RunUntilOffTheAir(message.Id, Plenty);

        Assert.DoesNotContain("k", Listeners(sim, message));
        Assert.Empty(sim.Simulation.MessagesReceivedBy("k"));
    }

    [Fact]
    public void Two_nets_carry_a_message_each_at_the_same_time()
    {
        var sim = Platoon().Build();

        var onPlatoonNet = sim.Transmit("pl", MessageKind.Order, Payload);
        var onOtherNet = sim.Transmit("rj3", MessageKind.Order, Payload);
        sim.RunUntilOffTheAir(onOtherNet.Id, Plenty);

        Assert.Equal(sim.StartOf(onPlatoonNet.Id), sim.StartOf(onOtherNet.Id), precision: 9);
    }

    // --- Criterion 9: the same scenario gives the same traffic ---

    [Fact]
    public void The_same_scenario_gives_the_same_traffic_and_state()
    {
        static (List<string> Traffic, ulong Hash) Run()
        {
            var sim = Platoon().Build();
            sim.Transmit("rj2", MessageKind.AdvanceReport, Payload);
            sim.Transmit("rj1", MessageKind.SituationReport, Payload);
            sim.Transmit("pl", MessageKind.Order, Payload);
            sim.RunFor(TimeSpan.FromSeconds(40));
            var traffic = sim.Events
                .Where(e => e is TransmissionQueued or TransmissionStarted or TransmissionEnded or TransmissionReceived)
                .Select(e => e.ToString())
                .ToList();
            return (traffic, sim.Simulation.ComputeStateHash());
        }

        var first = Run();
        var second = Run();

        Assert.NotEmpty(first.Traffic);
        Assert.Equal(first.Traffic, second.Traffic);
        Assert.Equal(first.Hash, second.Hash);
    }
}
