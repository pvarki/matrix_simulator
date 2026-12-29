using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees what a radio has received, not only which message ids (backlog 0027 criterion 9;
/// Hugo's review on PR #128). Companion of <see cref="RadioStateHashTests"/>.
/// </summary>
public class RadioReceivedStateHashTests
{
    [Fact]
    public void What_a_received_message_says_changes_the_hash()
    {
        // Both runs end with one message heard, nothing waiting and nothing on the air; only the order said differs.
        static ScenarioRun Heard(Vec2 destination)
        {
            var sim = Scenario.Create().WithTerrain(TestTerrain.Flat(100))
                .WithFighter("a", new Vec2(20, 50), Side.Blue, RulesOfEngagement.HoldFire)
                .WithFighter("b", new Vec2(80, 50), Side.Blue, RulesOfEngagement.HoldFire)
                .WithRadio("a")
                .WithRadio("b")
                .Build();
            var message = sim.Transmit("a", MessageKind.Order, new MoveTo(destination));
            sim.RunUntilOffTheAir(message.Id, TimeSpan.FromMinutes(1));
            Assert.Single(sim.Simulation.MessagesReceivedBy("b"));
            return sim;
        }

        Assert.NotEqual(
            Heard(new Vec2(50, 90)).Simulation.ComputeStateHash(),
            Heard(new Vec2(60, 90)).Simulation.ComputeStateHash());
    }
}
