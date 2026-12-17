using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Backlog 0015 B2.2, from the review of #91: an observed contact becomes last seen, with a logged
/// <see cref="ContactLost"/>, when the enemy or the observer goes out of action, as when the enemy goes out of sight. A
/// unit out of action sees nothing, and an enemy out of action is no longer watched.
/// <para>
/// Open flat ground 240 m × 320 m. The reference squad stands in a row from rj at (100, 41) facing north, holding fire,
/// with no order. One red fighter, holding fire, stands at (100, 181).
/// </para>
/// </summary>
public class OutOfActionContactTests
{
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);

    private static (ScenarioRun Sim, string Spotter) Spotted()
    {
        var sim = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 320).Build())
            .WithSquad(SpecSquad.Reference(), new Vec2(100, 41))
            .WithFighter("red", new Vec2(100, 181), Side.Red, RulesOfEngagement.HoldFire)
            .Build();
        sim.RunUntil(s => s.Simulation.KnowsOf("rj", "red"), FiveMinutes, "rj knows of red");
        return (sim, sim.Events.OfType<EnemySpotted>().First(e => e.EnemyId == "red").AgentId);
    }

    private static void AssertLastSeenSince(ScenarioRun sim, string agentId, double outAt)
    {
        sim.RunFor(TimeSpan.FromSeconds(10));
        var contact = SpecTracking.Contact(sim, agentId, "red")!;
        Assert.Equal(ContactSource.LastSeen, contact.Source);
        var lost = sim.Events.OfType<ContactLost>().Single(e => e.AgentId == agentId && e.EnemyId == "red");
        Assert.Equal(lost.Time, contact.TimeSeconds);
        Assert.InRange(lost.Time, outAt, outAt + 1);

        var replayed = EventReplay.SnapshotAt(EventLog.FromJsonLines(EventLog.ToJsonLines(sim.Events)), sim.TimeSeconds);
        Assert.Contains(contact, replayed.KnownEnemies);
    }

    [Fact]
    public void An_observed_enemy_that_goes_out_of_action_is_last_seen()
    {
        var (sim, spotter) = Spotted();
        var outAt = sim.RunUntilOutOfAction("red", spotter, FiveMinutes);

        AssertLastSeenSince(sim, spotter, outAt);
    }

    [Fact]
    public void An_observer_that_goes_out_of_action_has_its_enemy_last_seen()
    {
        var (sim, spotter) = Spotted();
        sim.Order("red", new Watch(new Vec2(0, -1))); // south, toward the squad, so red can fire at the spotter
        sim.RunUntil(s => s.Simulation.KnowsOf("red", spotter), FiveMinutes, $"red knows of {spotter}");
        var outAt = sim.RunUntilOutOfAction(spotter, "red", FiveMinutes);

        AssertLastSeenSince(sim, spotter, outAt);
    }
}
