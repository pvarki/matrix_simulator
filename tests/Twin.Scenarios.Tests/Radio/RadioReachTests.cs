using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Radio;

/// <summary>
/// Backlog 0027 task 2, reach (criteria 1, 2, 3, 6 and 7): whether a listener gets a message follows the link budget
/// between the sender's and the listener's radio sets, the log-distance path loss and the worst ridge between them.
/// Distances come from <see cref="SpecRadio.FlatReachMeters"/>: about 2.4 km for two handhelds over open ground.
/// <para>Every layout runs west to east along y = 50 on a narrow open map; all blue, holding fire.</para>
/// </summary>
public class RadioReachTests
{
    private const double Y = 50;
    private const double SenderX = 100;
    private static readonly TimeSpan Plenty = TimeSpan.FromMinutes(2);
    private static readonly MoveTo Payload = new(new Vec2(150, 50));
    private static readonly double Reach = SpecRadio.FlatReachMeters();

    // A map long enough for the sender at x = 100 and listeners up to lengthPastSender beyond it.
    private static TestMap LongMap(double lengthPastSender) =>
        TestMap.Create(widthMeters: Math.Ceiling((lengthPastSender + (2 * SenderX)) / 2) * 2, heightMeters: 100);

    private static Scenario SenderAnd(TestMap map, params (string Id, double FromSender)[] listeners)
    {
        var scenario = Scenario.ForCombat()
            .WithTerrain(map.Build())
            .WithFighter("pl", new Vec2(SenderX, Y), Side.Blue, RulesOfEngagement.HoldFire)
            .WithRadio("pl");
        foreach (var (id, fromSender) in listeners)
        {
            scenario = scenario.WithFighter(id, new Vec2(SenderX + fromSender, Y), Side.Blue, RulesOfEngagement.HoldFire)
                .WithRadio(id);
        }

        return scenario;
    }

    // --- Criterion 1: within reach the message arrives; out of reach it is missed, for a weak signal ---

    [Fact]
    public void A_listener_within_reach_gets_the_message()
    {
        var sim = SenderAnd(LongMap(Reach), ("rj1", 0.95 * Reach)).Build();

        var message = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.RunUntilOffTheAir(message.Id, Plenty);

        Assert.Equal(["rj1"], sim.ReceiptsOf(message.Id).Select(r => r.AgentId));
        Assert.Empty(sim.MissesOf(message.Id));
    }

    [Fact]
    public void A_listener_out_of_reach_misses_the_message_for_a_weak_signal()
    {
        var sim = SenderAnd(LongMap(1.1 * Reach), ("rj1", 1.05 * Reach)).Build();

        var message = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.RunUntilOffTheAir(message.Id, Plenty);

        Assert.Empty(sim.ReceiptsOf(message.Id));
        var missed = Assert.Single(sim.MissesOf(message.Id));
        Assert.Equal(("rj1", "pl", MissReason.WeakSignal), (missed.AgentId, missed.SenderId, missed.Reason));
        Assert.Equal(sim.StartOf(message.Id) + SpecRadio.Order.TotalSeconds, missed.Time, precision: 9);
    }

    [Fact]
    public void A_listener_out_of_reach_has_not_got_the_message()
    {
        var sim = SenderAnd(LongMap(1.1 * Reach), ("rj1", 1.05 * Reach)).Build();

        var message = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.RunUntilOffTheAir(message.Id, Plenty);

        Assert.Empty(sim.Simulation.MessagesReceivedBy("rj1"));
    }

    // --- Criterion 2: a ridge can cut a link that flat ground keeps ---

    // pl and rj1 1000 m apart with a 30 m ridge, 20 m wide, halfway between.
    private const double RidgeDistance = 1000;
    private const double RidgeHeight = 30;

    private static TestMap RidgeMap(bool withRidge)
    {
        var map = LongMap(RidgeDistance);
        var middle = SenderX + (RidgeDistance / 2);
        return withRidge ? map.WithRidge(middle - 10, middle + 10, RidgeHeight) : map;
    }

    [Fact]
    public void The_same_distance_over_flat_ground_keeps_the_link()
    {
        var sim = SenderAnd(RidgeMap(withRidge: false), ("rj1", RidgeDistance)).Build();

        var message = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.RunUntilOffTheAir(message.Id, Plenty);

        Assert.Equal(["rj1"], sim.ReceiptsOf(message.Id).Select(r => r.AgentId));
    }

    [Fact]
    public void A_ridge_between_sender_and_listener_cuts_the_link()
    {
        var flatMargin = SpecRadio.HandheldPowerDbm - SpecRadio.FlatPathLossDb(RidgeDistance) - SpecRadio.HandheldSensitivityDbm;
        static double LossAt(double heightAboveLine) =>
            SpecRadio.KnifeEdgeLossDb(SpecRadio.FresnelParameter(heightAboveLine, RidgeDistance / 2, RidgeDistance / 2));
        var ridgeLoss = LossAt(RidgeHeight - SpecRadio.HandheldAntennaHeightMeters) - LossAt(-SpecRadio.HandheldAntennaHeightMeters);
        Assert.True(flatMargin > 0 && ridgeLoss > flatMargin + 3,
            $"precondition: flat ground keeps the link ({flatMargin:0.0} dB to spare) and the ridge takes more ({ridgeLoss:0.0} dB).");
        var sim = SenderAnd(RidgeMap(withRidge: true), ("rj1", RidgeDistance)).Build();

        var message = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.RunUntilOffTheAir(message.Id, Plenty);

        Assert.Empty(sim.ReceiptsOf(message.Id));
        Assert.Equal(MissReason.WeakSignal, Assert.Single(sim.MissesOf(message.Id)).Reason);
    }

    // --- Criterion 3: reach is worked out for each listener ---

    [Fact]
    public void One_listener_gets_a_message_that_another_further_away_misses()
    {
        var sim = SenderAnd(LongMap(1.1 * Reach), ("rj1", 0.5 * Reach), ("rj2", 1.05 * Reach)).Build();

        var message = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.RunUntilOffTheAir(message.Id, Plenty);

        Assert.Equal(["rj1"], sim.ReceiptsOf(message.Id).Select(r => r.AgentId));
        Assert.Equal(["rj2"], sim.MissesOf(message.Id).Select(m => m.AgentId));
    }

    // --- Criterion 6: a radio set with more power reaches further ---

    [Fact]
    public void A_radio_set_with_more_power_reaches_a_listener_a_handheld_does_not()
    {
        const double strongPowerDbm = 40; // 10 W
        var listenerAt = 1.2 * Reach;
        Assert.True(SpecRadio.FlatReachMeters(strongPowerDbm) > listenerAt + 100,
            "precondition: the stronger set reaches the listener with room to spare.");
        var sim = Scenario.ForCombat()
            .WithTerrain(LongMap(listenerAt).Build())
            .WithFighter("strong", new Vec2(SenderX, Y), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("weak", new Vec2(SenderX, Y + 10), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj1", new Vec2(SenderX + listenerAt, Y), Side.Blue, RulesOfEngagement.HoldFire)
            .WithRadio("strong", set: SpecRadio.Handheld with { Name = "10 W set", TransmitPowerDbm = strongPowerDbm })
            .WithRadio("weak")
            .WithRadio("rj1")
            .Build();

        var strong = sim.Transmit("strong", MessageKind.AdvanceReport, Payload);
        sim.RunUntilOffTheAir(strong.Id, Plenty);
        var weak = sim.Transmit("weak", MessageKind.AdvanceReport, Payload);
        sim.RunUntilOffTheAir(weak.Id, Plenty);

        Assert.Contains("rj1", sim.ReceiptsOf(strong.Id).Select(r => r.AgentId));
        Assert.Contains("rj1", sim.MissesOf(weak.Id).Select(m => m.AgentId));
    }

    // --- Criterion 7: decided when the time on the air ends, from the positions then ---

    [Fact]
    public void A_listener_who_walks_into_reach_while_the_message_is_on_the_air_gets_it()
    {
        // rj1 starts 10 m out of reach and walks 40 m towards pl during a 20 s situation report (open ground, 1.3 m/s).
        var startAt = Reach + 10;
        var sim = SenderAnd(LongMap(startAt + 10), ("rj1", startAt)).Build();

        var message = sim.Transmit("pl", MessageKind.SituationReport, Payload);
        sim.Order("rj1", new MoveTo(new Vec2(SenderX + startAt - 40, Y)));
        sim.RunUntilOffTheAir(message.Id, Plenty);

        var distanceAtEnd = sim.Unit("rj1").Position.Xy.X - SenderX;
        Assert.True(distanceAtEnd < Reach - 1,
            $"precondition: rj1 is within reach when the report ends; it is {distanceAtEnd:0.0} m off, reach {Reach:0.0} m.");
        Assert.Equal(["rj1"], sim.ReceiptsOf(message.Id).Select(r => r.AgentId));
    }

    [Fact]
    public void Radio_defaults_are_the_specified_handheld_and_jammer()
    {
        Assert.Equal(SpecRadio.Handheld, RadioSet.UhfHandheld);
        Assert.Equal(SpecRadio.Jammer, Jammer.Default);
        var rules = RadioRules.Default;
        Assert.Equal(
            (SpecRadio.PathLossExponent, SpecRadio.ReferenceDistanceMeters, SpecRadio.JammingMarginDb, SpecRadio.RelayDelay.TotalSeconds),
            (rules.PathLossExponent, rules.ReferenceDistanceMeters, rules.JammingMarginDb, rules.RelayDelaySeconds));
    }
}
