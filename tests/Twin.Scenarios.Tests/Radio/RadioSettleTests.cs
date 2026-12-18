using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Radio;

/// <summary>
/// Two starting at once when one of them falls during the 5 s wait (backlog 0027 task 1, criterion 3; Hugo's review on
/// PR #128, developer 2026-12-19). The wait is settled once: if a sender falls during it, the others do not wait again,
/// and the next goes on the air at once without keeping the rest of the wait. Only messages queued on a free net can
/// collide: a message queued while another waits for the net (settling or not) is behind it, never on a free net.
/// Companion of <see cref="RadioCollisionTests"/>.
/// <para>
/// The platoon: pl behind, squad leaders rj1, rj2 and rj3 ahead, all on the platoon net, holding fire. A red machine
/// gunner 20 m from the squad leader who is to fall puts it out of action in about 2.5 s (seed 1), inside the 5 s wait.
/// </para>
/// </summary>
public class RadioSettleTests
{
    private static readonly Vec2 Rj1 = new(400, 500);
    private static readonly Vec2 Rj2 = new(600, 500);
    private static readonly TimeSpan Plenty = TimeSpan.FromMinutes(2);
    private static readonly double Tick = SpecV01.DtSeconds;
    private static readonly MoveTo Payload = new(new Vec2(500, 900));

    private static ScenarioRun PlatoonWithRedBeside(Vec2 victim) =>
        Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 1000, heightMeters: 1000).Build())
            .WithFighter("pl", new Vec2(500, 300), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj1", Rj1, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj2", Rj2, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj3", new Vec2(500, 600), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", victim + new Vec2(0, 20), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.MachineGun)
            .WithRadio("pl")
            .WithRadio("rj1")
            .WithRadio("rj2")
            .WithRadio("rj3")
            .Build();

    [Fact]
    public void When_the_first_of_two_colliding_senders_falls_during_the_wait_the_other_goes_on_the_air_at_once()
    {
        var sim = PlatoonWithRedBeside(Rj1);
        var lost = sim.Transmit("rj1", MessageKind.AdvanceReport, Payload);
        var other = sim.Transmit("rj2", MessageKind.AdvanceReport, Payload);

        var fell = sim.RunUntilOutOfAction("rj1", "red", Plenty);
        sim.RunUntilOffTheAir(other.Id, Plenty);

        var waitEnds = Tick + SpecRadio.CollisionWait.TotalSeconds;
        Assert.True(fell < waitEnds, $"precondition: rj1 falls during the wait; it fell at {fell} s, the wait ends at {waitEnds} s.");
        var cut = Assert.Single(sim.Events.OfType<TransmissionCut>());
        Assert.Equal(lost.Id, cut.MessageId);
        Assert.Equal(cut.Time, sim.StartOf(other.Id), precision: 9);
    }

    [Fact]
    public void Messages_queued_while_another_waits_out_a_collision_do_not_collide_again()
    {
        // rj1 and rj2 collide; rj1 is first and waits 5 s. rj2 falls during the wait. pl and rj3 queue together behind
        // rj1 while it still waits: they are behind a waiting message, not on a free net, so when rj1 is done, pl goes on
        // the air at once and rj3 after it.
        var sim = PlatoonWithRedBeside(Rj2);
        var first = sim.Transmit("rj1", MessageKind.AdvanceReport, Payload);
        sim.Transmit("rj2", MessageKind.AdvanceReport, Payload);

        var fell = sim.RunUntilOutOfAction("rj2", "red", Plenty);
        var waitEnds = Tick + SpecRadio.CollisionWait.TotalSeconds;
        Assert.True(fell < waitEnds, $"precondition: rj2 falls during the wait; it fell at {fell} s, the wait ends at {waitEnds} s.");
        Assert.DoesNotContain(sim.Events.OfType<TransmissionStarted>(), e => e.MessageId == first.Id);

        var pl = sim.Transmit("pl", MessageKind.AdvanceReport, Payload);
        var rj3 = sim.Transmit("rj3", MessageKind.AdvanceReport, Payload);
        sim.RunUntilOffTheAir(rj3.Id, Plenty);

        var firstEnds = sim.StartOf(first.Id) + SpecRadio.AdvanceReport.TotalSeconds;
        Assert.Equal(firstEnds, sim.StartOf(pl.Id), precision: 9);
        Assert.Equal(firstEnds + SpecRadio.AdvanceReport.TotalSeconds, sim.StartOf(rj3.Id), precision: 9);
    }
}
