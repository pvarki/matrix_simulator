using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Radio;

/// <summary>
/// A message of a kind that does not exist is a fault in the caller (backlog 0027 task 1; Hugo's review on PR #128): it
/// is thrown at the call, not in the tick where the message would go on the air.
/// </summary>
public class RadioUndefinedKindTests
{
    [Fact]
    public void A_message_of_an_undefined_kind_is_rejected_at_the_call_and_not_queued()
    {
        var sim = Scenario.ForCombat()
            .WithFighter("rj1", new Vec2(400, 500), Side.Blue, RulesOfEngagement.HoldFire)
            .WithRadio("rj1")
            .Build();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => sim.Simulation.TryTransmit("rj1", (MessageKind)99, new MoveTo(new Vec2(500, 900))));

        Assert.Empty(sim.Events.OfType<TransmissionQueued>());
        sim.Step();
    }
}
