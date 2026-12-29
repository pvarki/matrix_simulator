using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Radio;

/// <summary>
/// Two starting at once (backlog 0027 task 1, criterion 3, developer 2026-12-17): when two or more senders queue a
/// message on a free net at the same time, they first settle who speaks, so the first of them in the queue's order goes
/// on the air 5 s later than it otherwise would, and the rest follow it as usual. A message already on the air is not
/// part of a collision: the others hear the net busy and wait. Companion of <see cref="RadioNetTests"/>; one sender's
/// own messages: <see cref="RadioSameSenderTests"/>.
/// </summary>
public class RadioCollisionTests
{
    /// <summary>The wait when two senders start at once: 5 s [PROPOSAL].</summary>
    private static readonly TimeSpan CollisionWait = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan Plenty = TimeSpan.FromMinutes(2);
    private static readonly MoveTo Payload = new(new Vec2(500, 900));

    private static ScenarioRun Platoon(int tickRateHz = SpecV01.TickRateHz) =>
        Scenario.ForCombat()
            .WithTickRate(tickRateHz)
            .WithTerrain(TestMap.Create(widthMeters: 1000, heightMeters: 1000).Build())
            .WithFighter("pl", new Vec2(500, 300), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj1", new Vec2(400, 500), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj2", new Vec2(600, 500), Side.Blue, RulesOfEngagement.HoldFire)
            .WithRadio("pl")
            .WithRadio("rj1")
            .WithRadio("rj2")
            .Build();

    [Fact]
    public void Two_senders_queueing_at_once_on_a_free_net_wait_five_seconds_before_the_first_goes_on_the_air()
    {
        var sim = Platoon();

        var second = sim.Transmit("rj2", MessageKind.AdvanceReport, Payload);
        var first = sim.Transmit("rj1", MessageKind.AdvanceReport, Payload);
        sim.RunUntilOffTheAir(second.Id, Plenty);

        var tick = sim.Simulation.Config.TickSeconds;
        Assert.Equal(tick + CollisionWait.TotalSeconds, sim.StartOf(first.Id), precision: 9);
        Assert.Equal(sim.StartOf(first.Id) + SpecRadio.AdvanceReport.TotalSeconds, sim.StartOf(second.Id), precision: 9);
    }

    [Fact]
    public void A_message_queued_while_another_is_on_the_air_in_the_same_second_is_not_a_collision()
    {
        var sim = Platoon(tickRateHz: 20);
        var onTheAir = sim.Transmit("pl", MessageKind.AdvanceReport, Payload);
        sim.Step();

        var waiting = sim.Transmit("rj1", MessageKind.AdvanceReport, Payload);
        sim.RunUntilOffTheAir(waiting.Id, Plenty);

        Assert.True(Math.Floor(sim.StartOf(onTheAir.Id)) == 0, "precondition: pl's message went on the air in the first second");
        Assert.Equal(sim.Simulation.Config.TickSeconds, sim.StartOf(onTheAir.Id), precision: 9);
        Assert.Equal(sim.StartOf(onTheAir.Id) + SpecRadio.AdvanceReport.TotalSeconds, sim.StartOf(waiting.Id), precision: 9);
    }

    [Fact]
    public void Messages_on_two_nets_do_not_collide()
    {
        var sim = Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 1000, heightMeters: 1000).Build())
            .WithFighter("pl", new Vec2(500, 300), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj3", new Vec2(500, 700), Side.Blue, RulesOfEngagement.HoldFire)
            .WithRadio("pl")
            .WithRadio("rj3", "p2")
            .Build();

        var onPlatoonNet = sim.Transmit("pl", MessageKind.Order, Payload);
        var onOtherNet = sim.Transmit("rj3", MessageKind.Order, Payload);
        sim.Step();

        Assert.Equal(sim.Simulation.Config.TickSeconds, sim.StartOf(onPlatoonNet.Id), precision: 9);
        Assert.Equal(sim.Simulation.Config.TickSeconds, sim.StartOf(onOtherNet.Id), precision: 9);
    }
}
