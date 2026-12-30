using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Radio;

/// <summary>
/// Backlog 0027 task 2, relaying (criterion 4). A listener the sender does not reach gets the message through a radio
/// on the same net that got it and reaches the listener: the relay queues it <see cref="SpecRadio.RelayDelay"/> after
/// receiving it, so on a free net it arrives <c>x + 5 + x</c> seconds after it started (within a tick: a queued message
/// goes on the air on the next tick). The relay is the radio whose weaker link is strongest, at equal margins the
/// lowest id; a relayed message is not relayed again.
/// <para>
/// pl sends from x = 100 along y = 50; rj2 is two of rj1's 2000 m legs away, out of pl's reach (about 2.4 km) but
/// within rj1's. All handhelds on open ground, all blue, holding fire.
/// </para>
/// </summary>
public class RadioRelayTests
{
    private const double Y = 50;
    private const double SenderX = 100;
    private const double Leg = 2000;
    private static readonly TimeSpan Plenty = TimeSpan.FromMinutes(3);
    private static readonly double Tick = SpecV01.DtSeconds;
    private static readonly MoveTo Payload = new(new Vec2(150, 50));

    private static Scenario Chain(double mapLength, params (string Id, Vec2 At)[] radios)
    {
        Assert.True(Leg < SpecRadio.FlatReachMeters() && 2 * Leg > SpecRadio.FlatReachMeters(),
            "precondition: one leg is within a handheld's reach and two legs are not.");
        var scenario = Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: mapLength, heightMeters: 100).Build())
            .WithFighter("pl", new Vec2(SenderX, Y), Side.Blue, RulesOfEngagement.HoldFire)
            .WithRadio("pl");
        foreach (var (id, at) in radios)
        {
            scenario = scenario.WithFighter(id, at, Side.Blue, RulesOfEngagement.HoldFire).WithRadio(id);
        }

        return scenario;
    }

    private static Vec2 OnTheLine(double fromSender) => new(SenderX + fromSender, Y);

    private static ScenarioRun SendOrderAndSettle(ScenarioRun sim, out RadioMessage message)
    {
        message = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.RunFor(TimeSpan.FromSeconds((3 * SpecRadio.Order.TotalSeconds) + (2 * SpecRadio.RelayDelay.TotalSeconds)));
        return sim;
    }

    [Fact]
    public void A_listener_out_of_the_senders_reach_gets_the_message_through_a_relay()
    {
        var sim = Chain(4200, ("rj1", OnTheLine(Leg)), ("rj2", OnTheLine(2 * Leg))).Build();

        SendOrderAndSettle(sim, out var message);

        Assert.Equal(["rj2"], sim.MissesOf(message.Id).Select(m => m.AgentId));
        var relay = Assert.Single(sim.RelaysOf(message.Id));
        Assert.Equal("rj1", relay.AgentId);
        Assert.Equal(["rj2"], sim.ReceiptsOf(relay.MessageId).Select(r => r.AgentId));
    }

    [Fact]
    public void A_relayed_message_arrives_one_time_on_the_air_plus_the_relay_delay_plus_one_time_on_the_air_after_it_started()
    {
        var sim = Chain(4200, ("rj1", OnTheLine(Leg)), ("rj2", OnTheLine(2 * Leg))).Build();

        SendOrderAndSettle(sim, out var message);

        var x = SpecRadio.Order.TotalSeconds;
        var expected = sim.StartOf(message.Id) + x + SpecRadio.RelayDelay.TotalSeconds + x;
        Assert.InRange(sim.ArrivalAt("rj2", message.Id), expected - 1e-9, expected + Tick + 1e-9);
    }

    [Fact]
    public void A_relayed_message_carries_the_same_payload_and_kind_and_names_the_original()
    {
        var sim = Chain(4200, ("rj1", OnTheLine(Leg)), ("rj2", OnTheLine(2 * Leg))).Build();

        SendOrderAndSettle(sim, out var message);

        var received = Assert.Single(sim.Simulation.MessagesReceivedBy("rj2"));
        Assert.Equal((Payload, MessageKind.Order, "rj1"), (received.Payload, received.Kind, received.SenderId));
        Assert.Equal(message, received.RelayOf);
    }

    [Fact]
    public void The_relay_is_the_radio_whose_weaker_link_is_strongest()
    {
        // rj3, 1700 m from pl, also reaches both ends, but its leg to rj2 is 2300 m: weaker than rj1's 2000 m legs.
        var sim = Chain(4200, ("rj3", OnTheLine(1700)), ("rj1", OnTheLine(Leg)), ("rj2", OnTheLine(2 * Leg))).Build();

        SendOrderAndSettle(sim, out var message);

        Assert.Equal(["rj1"], sim.RelaysOf(message.Id).Select(r => r.AgentId));
    }

    [Fact]
    public void At_equal_margins_the_lowest_id_relays()
    {
        // rj1 and rj3 sit mirror-wise 20 m either side of the line, so their links are equally strong.
        var sim = Chain(
                4200,
                ("rj3", new Vec2(SenderX + Leg, Y - 20)),
                ("rj1", new Vec2(SenderX + Leg, Y + 20)),
                ("rj2", OnTheLine(2 * Leg)))
            .Build();

        SendOrderAndSettle(sim, out var message);

        Assert.Equal(["rj1"], sim.RelaysOf(message.Id).Select(r => r.AgentId));
    }

    [Fact]
    public void A_relayed_message_is_not_relayed_again()
    {
        // rj3 is a further leg past rj2: only rj2, which got the message through rj1, reaches it.
        var sim = Chain(6200, ("rj1", OnTheLine(Leg)), ("rj2", OnTheLine(2 * Leg)), ("rj3", OnTheLine(3 * Leg))).Build();

        SendOrderAndSettle(sim, out var message);
        sim.RunFor(Plenty);

        Assert.Equal(["rj1"], sim.RelaysOf(message.Id).Select(r => r.AgentId));
        Assert.Empty(sim.Simulation.MessagesReceivedBy("rj3"));
    }

    [Fact]
    public void No_relay_is_sent_when_every_listener_got_the_message()
    {
        var sim = Chain(4200, ("rj1", OnTheLine(Leg)), ("rj2", OnTheLine(Leg + 100))).Build();

        SendOrderAndSettle(sim, out var message);

        Assert.Empty(sim.RelaysOf(message.Id));
    }
}
