using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// A message queued while another waits out a collision is behind it (backlog 0027 task 1, criterion 3), also when both
/// carry the same time: messages a system queues inside a tick and one queued right after that tick do. No system sends
/// yet (0024 and 0025 will), so the test queues on the net directly with the tick's own time.
/// </summary>
public class RadioQueueOrderTests
{
    [Fact]
    public void A_message_queued_right_after_a_tick_does_not_pass_one_that_waits_out_a_collision_from_that_tick()
    {
        var payload = new MoveTo(new Vec2(50, 90));
        var sim = Scenario.Create().WithTerrain(TestTerrain.Flat(100))
            .WithFighter("a", new Vec2(20, 50), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("b", new Vec2(50, 50), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("c", new Vec2(80, 50), Side.Blue, RulesOfEngagement.HoldFire)
            .Build();
        foreach (var carrier in new[] { "a", "b", "c" })
        {
            sim.Simulation.AddRadio(carrier, SpecRadio.PlatoonNet);
        }

        var insideTheTick = sim.Simulation.Config.TickSeconds;
        var first = sim.Simulation.Radio.Queue("b", MessageKind.AdvanceReport, payload, insideTheTick);
        var second = sim.Simulation.Radio.Queue("c", MessageKind.AdvanceReport, payload, insideTheTick);
        sim.Step();
        Assert.Equal(insideTheTick, sim.Simulation.TimeSeconds, precision: 9);

        var late = sim.Simulation.TryTransmit("a", MessageKind.AdvanceReport, payload).Message!;
        sim.RunUntilOffTheAir(second.Id, TimeSpan.FromMinutes(2));

        var waitEnds = insideTheTick + SpecRadio.CollisionWait.TotalSeconds;
        Assert.Equal(waitEnds, sim.StartOf(first.Id), precision: 9);
        Assert.Equal(waitEnds + SpecRadio.AdvanceReport.TotalSeconds, sim.StartOf(late.Id), precision: 9);
        Assert.Equal(waitEnds + (2 * SpecRadio.AdvanceReport.TotalSeconds), sim.StartOf(second.Id), precision: 9);
    }
}
