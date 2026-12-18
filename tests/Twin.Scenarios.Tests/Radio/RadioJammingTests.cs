using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Radio;

/// <summary>
/// Backlog 0027 task 2, jamming (criterion 5). An enemy jammer on the net makes a listener miss a message where the
/// jamming there is stronger than the signal (<see cref="SpecRadio.JammingMarginDb"/>); a jammer on another net, or
/// whose carrier is out of action, does not.
/// <para>
/// Along y = 50 on open ground: pl sends from x = 100; rj1 is 300 m from pl, far from the jammer; rj2 is 1500 m from
/// pl, well within reach, but only 200 m from the red jammer at x = 1800. All handhelds; everyone holds fire.
/// </para>
/// </summary>
public class RadioJammingTests
{
    private const double Y = 50;
    private static readonly Vec2 Pl = new(100, Y);
    private static readonly Vec2 Rj1 = new(400, Y);
    private static readonly Vec2 Rj2 = new(1600, Y);
    private static readonly Vec2 Jam = new(1800, Y);
    private static readonly TimeSpan Plenty = TimeSpan.FromMinutes(2);
    private static readonly MoveTo Payload = new(new Vec2(150, 50));

    private static Scenario Jammed(string jammedNet = SpecRadio.PlatoonNet)
    {
        Assert.True(SpecRadio.FlatSignalToJammingDb(Rj1.X - Pl.X, Jam.X - Rj1.X) > SpecRadio.JammingMarginDb + 3,
            "precondition: at rj1 the signal is clearly stronger than the jamming.");
        Assert.True(SpecRadio.FlatSignalToJammingDb(Rj2.X - Pl.X, Jam.X - Rj2.X) < SpecRadio.JammingMarginDb - 3,
            "precondition: at rj2 the jamming is clearly stronger than the signal.");
        Assert.True(Rj2.X - Pl.X < SpecRadio.FlatReachMeters() - 100, "precondition: without jamming, pl reaches rj2.");
        return Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 2000, heightMeters: 100).Build())
            .WithFighter("pl", Pl, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj1", Rj1, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj2", Rj2, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("jam", Jam, Side.Red, RulesOfEngagement.HoldFire)
            .WithRadio("pl")
            .WithRadio("rj1")
            .WithRadio("rj2")
            .WithJammer("jam", jammedNet);
    }

    private static RadioMessage SendOrder(ScenarioRun sim)
    {
        var message = sim.Transmit("pl", MessageKind.Order, Payload);
        sim.RunUntilOffTheAir(message.Id, Plenty);
        return message;
    }

    [Fact]
    public void A_listener_where_the_jamming_is_stronger_than_the_signal_misses_the_message_as_jammed()
    {
        var sim = Jammed().Build();

        var message = SendOrder(sim);

        var missed = Assert.Single(sim.MissesOf(message.Id));
        Assert.Equal(("rj2", MissReason.Jammed), (missed.AgentId, missed.Reason));
        Assert.DoesNotContain("rj2", sim.ReceiptsOf(message.Id).Select(r => r.AgentId));
    }

    [Fact]
    public void A_listener_nearer_the_sender_still_gets_a_jammed_nets_message()
    {
        var sim = Jammed().Build();

        var message = SendOrder(sim);

        Assert.Equal(["rj1"], sim.ReceiptsOf(message.Id).Select(r => r.AgentId));
    }

    [Fact]
    public void A_jammer_on_another_net_does_not_jam()
    {
        var sim = Jammed(jammedNet: "p2").Build();

        var message = SendOrder(sim);

        Assert.Equal(["rj1", "rj2"], sim.ReceiptsOf(message.Id).Select(r => r.AgentId).Order(StringComparer.Ordinal));
        Assert.Empty(sim.MissesOf(message.Id));
    }

    [Fact]
    public void A_jammer_whose_carrier_is_out_of_action_is_silent()
    {
        // A blue machine gunner 20 m from the jammer puts its carrier out of action first.
        var sim = Jammed()
            .WithFighter("mg", Jam + new Vec2(0, 20), Side.Blue, RulesOfEngagement.HoldFire, SpecSuppression.MachineGun)
            .Build();
        sim.RunUntilOutOfAction("jam", "mg", Plenty);

        var message = SendOrder(sim);

        Assert.Contains("rj2", sim.ReceiptsOf(message.Id).Select(r => r.AgentId));
        Assert.Empty(sim.MissesOf(message.Id));
    }

    [Fact]
    public void Adding_a_jammer_for_an_unknown_unit_is_refused()
    {
        var sim = Jammed().Build();

        Assert.Throws<ArgumentException>(() => sim.Simulation.AddJammer("nobody", SpecRadio.PlatoonNet, SpecRadio.Jammer));
    }

    [Fact]
    public void A_unit_carries_at_most_one_jammer()
    {
        var sim = Jammed().Build();

        Assert.Throws<ArgumentException>(() => sim.Simulation.AddJammer("jam", "p2", SpecRadio.Jammer));
    }
}
