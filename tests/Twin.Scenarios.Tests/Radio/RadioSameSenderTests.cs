using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Radio;

/// <summary>
/// Only different senders collide (backlog 0027 task 1, criterion 3; Hugo's review on PR #128): the 5 s wait is the
/// senders settling who speaks, and one sender with two messages has no one to settle with. It says them one after the
/// other. Companion of <see cref="RadioCollisionTests"/>.
/// </summary>
public class RadioSameSenderTests
{
    private static readonly TimeSpan Plenty = TimeSpan.FromMinutes(2);
    private static readonly double Tick = SpecV01.DtSeconds;
    private static readonly MoveTo Payload = new(new Vec2(500, 900));

    private static ScenarioRun TwoSquadLeaders() =>
        Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 1000, heightMeters: 1000).Build())
            .WithFighter("rj1", new Vec2(400, 500), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj2", new Vec2(600, 500), Side.Blue, RulesOfEngagement.HoldFire)
            .WithRadio("rj1")
            .WithRadio("rj2")
            .Build();

    [Fact]
    public void Two_messages_queued_at_once_by_one_sender_go_out_one_after_the_other_without_the_wait()
    {
        var sim = TwoSquadLeaders();

        var contact = sim.Transmit("rj1", MessageKind.AdvanceReport, Payload);
        var casualty = sim.Transmit("rj1", MessageKind.AdvanceReport, Payload);
        sim.RunUntilOffTheAir(casualty.Id, Plenty);

        Assert.Equal(Tick, sim.StartOf(contact.Id), precision: 9);
        Assert.Equal(Tick + SpecRadio.AdvanceReport.TotalSeconds, sim.StartOf(casualty.Id), precision: 9);
    }

    [Fact]
    public void Two_messages_from_one_sender_and_one_from_another_queued_at_once_still_wait()
    {
        var sim = TwoSquadLeaders();

        var first = sim.Transmit("rj1", MessageKind.AdvanceReport, Payload);
        sim.Transmit("rj1", MessageKind.AdvanceReport, Payload);
        sim.Transmit("rj2", MessageKind.AdvanceReport, Payload);
        sim.RunUntilOffTheAir(first.Id, Plenty);

        Assert.Equal(Tick + SpecRadio.CollisionWait.TotalSeconds, sim.StartOf(first.Id), precision: 9);
    }
}
