using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Radio;

/// <summary>
/// Backlog 0027 task 2, rules found in review that the criteria do not test: several jammers on a net add up in power
/// at the listener, and one relay speaks for every radio that missed a message and that it reaches.
/// <para>Along y = 50 on open ground, handhelds only; everyone holds fire.</para>
/// </summary>
public class RadioJammingAndRelayEdgeTests
{
    private const double Y = 50;
    private static readonly TimeSpan Plenty = TimeSpan.FromMinutes(2);
    private static readonly MoveTo Payload = new(new Vec2(150, 50));

    // Signal to jamming at a listener 600 m from pl with one jammer 1680 m off it: a few dB to spare. Two such jammers,
    // the second as far off in another direction, double the jamming (+3 dB in power) and drown the signal.
    private const double FromSender = 600;
    private const double FromJammer = 1680;

    [Fact]
    public void Two_jammers_on_a_net_add_up_where_one_alone_does_not_jam()
    {
        var one = SpecRadio.FlatSignalToJammingDb(FromSender, FromJammer);
        Assert.True(one > SpecRadio.JammingMarginDb && one - (10 * Math.Log10(2)) < SpecRadio.JammingMarginDb,
            $"precondition: one jammer leaves {one:0.00} dB, which two jammers in power (3 dB more) take away.");

        static ScenarioRun Net(bool secondJammer)
        {
            var listener = new Vec2(100 + FromSender, Y);
            var scenario = Scenario.ForCombat()
                .WithTerrain(TestMap.Create(widthMeters: 1800, heightMeters: 1800).Build())
                .WithFighter("pl", new Vec2(100, Y), Side.Blue, RulesOfEngagement.HoldFire)
                .WithFighter("rj1", listener, Side.Blue, RulesOfEngagement.HoldFire)
                .WithFighter("jam1", listener + new Vec2(0, FromJammer), Side.Red, RulesOfEngagement.HoldFire)
                .WithFighter("jam2", listener + new Vec2(FromJammer * 0.6, FromJammer * 0.8), Side.Red, RulesOfEngagement.HoldFire)
                .WithRadio("pl")
                .WithRadio("rj1")
                .WithJammer("jam1");
            return (secondJammer ? scenario.WithJammer("jam2") : scenario).Build();
        }

        var alone = Net(secondJammer: false);
        var withTwo = Net(secondJammer: true);
        var heard = alone.Transmit("pl", MessageKind.AdvanceReport, Payload);
        var drowned = withTwo.Transmit("pl", MessageKind.AdvanceReport, Payload);
        alone.RunUntilOffTheAir(heard.Id, Plenty);
        withTwo.RunUntilOffTheAir(drowned.Id, Plenty);

        Assert.Equal(["rj1"], alone.ReceiptsOf(heard.Id).Select(r => r.AgentId));
        Assert.Equal(MissReason.Jammed, Assert.Single(withTwo.MissesOf(drowned.Id)).Reason);
    }

    [Fact]
    public void One_relay_speaks_for_every_radio_that_missed_the_message_and_that_it_reaches()
    {
        // rj2 and rj3 stand together two legs from pl: both miss it, and rj1 in the middle reaches both.
        var sim = Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 4200, heightMeters: 100).Build())
            .WithFighter("pl", new Vec2(100, Y), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj1", new Vec2(2100, Y), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj2", new Vec2(4100, Y), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj3", new Vec2(4050, Y), Side.Blue, RulesOfEngagement.HoldFire)
            .WithRadio("pl")
            .WithRadio("rj1")
            .WithRadio("rj2")
            .WithRadio("rj3")
            .Build();

        var message = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.RunFor(TimeSpan.FromSeconds((3 * SpecRadio.Order.TotalSeconds) + (2 * SpecRadio.RelayDelay.TotalSeconds)));

        var relay = Assert.Single(sim.RelaysOf(message.Id));
        Assert.Equal(["rj2", "rj3"], sim.ReceiptsOf(relay.MessageId).Select(r => r.AgentId));
    }
}
