using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Radio;

/// <summary>
/// Two starting at once when the second of them falls during the 5 s wait (backlog 0027 task 1, criterion 3; Hugo's
/// review on PR #128): the first still waits the full 5 s. Companion of <see cref="RadioSettleTests"/>.
/// </summary>
public class RadioSettleSecondFallsTests
{
    [Fact]
    public void When_the_second_of_two_colliding_senders_falls_during_the_wait_the_first_still_waits_the_full_time()
    {
        var rj2 = new Vec2(600, 500);
        var plenty = TimeSpan.FromMinutes(2);
        var payload = new MoveTo(new Vec2(500, 900));
        var sim = Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 1000, heightMeters: 1000).Build())
            .WithFighter("rj1", new Vec2(400, 500), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("rj2", rj2, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", rj2 + new Vec2(0, 20), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.MachineGun)
            .WithRadio("rj1")
            .WithRadio("rj2")
            .Build();
        var first = sim.Transmit("rj1", MessageKind.AdvanceReport, payload);
        sim.Transmit("rj2", MessageKind.AdvanceReport, payload);

        var fell = sim.RunUntilOutOfAction("rj2", "red", plenty);
        sim.RunUntilOffTheAir(first.Id, plenty);

        var waitEnds = SpecV01.DtSeconds + SpecRadio.CollisionWait.TotalSeconds;
        Assert.True(fell < waitEnds, $"precondition: rj2 falls during the wait; it fell at {fell} s, the wait ends at {waitEnds} s.");
        Assert.Equal(waitEnds, sim.StartOf(first.Id), precision: 9);
    }
}
