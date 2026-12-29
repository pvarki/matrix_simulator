using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// A contact carries the posture the agent believes the enemy in (backlog 0015 B3, review decisions 2026-12-12): the
/// posture it sees while it observes the enemy, even if the enemy does not move; none (unknown, null) once the enemy is
/// out of sight, as it may have changed it unseen, and none for fire received from an enemy it does not see. So a
/// contact has a posture only while observed. Fire from where the agent last saw the enemy leaves the contact last
/// seen, still with no posture (backlog 0015 B4.14). A report carries none either (B4 decides; see <c>SpotReportTests</c>).
/// The replay rebuilds it from the log, with no new fields: from the enemy's <see cref="PostureChanged"/> while observed.
/// <para>
/// Open flat ground 120 m × 120 m. Blue stands at (20, 20) holding fire; red stands at (80, 80), about 85 m north-east,
/// holding fire.
/// </para>
/// </summary>
public class BelievedPostureTests
{
    private static readonly Vec2 Blue = new(20, 20);
    private static readonly Vec2 Red = new(80, 80);
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);

    private static ScenarioRun Ground(Scenario scenario) =>
        scenario.WithTerrain(TestMap.Create(widthMeters: 120, heightMeters: 120).Build())
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", Red, Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .Build();

    private static void Takes(ScenarioRun sim, string id, Posture posture, List<WorldSnapshot> live)
    {
        sim.Order(id, new SetPosture(posture));
        sim.RunUntil(s =>
        {
            live.Add(s.Simulation.Snapshot());
            return s.Unit(id).Posture == posture;
        }, OneMinute, $"{id} is {posture}");
        sim.Step();
        live.Add(sim.Simulation.Snapshot());
    }

    [Fact]
    public void A_contact_carries_the_posture_only_while_the_enemy_is_seen_and_the_replay_agrees()
    {
        // Observation on, exact belief.
        var sim = Ground(Scenario.ForCombat().WithCombatRules(SpecBelief.Exact)).Order("blue", new Watch(Red - Blue));
        var live = new List<WorldSnapshot>();
        sim.RunUntil(s =>
        {
            live.Add(s.Simulation.Snapshot());
            return s.Simulation.KnowsOf("blue", "red");
        }, OneMinute, "blue spots red");
        var spotted = SpecTracking.Contact(sim, "blue", "red")!;
        Assert.Equal(ContactSource.Observed, spotted.Source);
        Assert.Equal(Posture.Standing, spotted.Posture);

        // Red crouches where it stands: blue sees it, though red does not move and no EnemyTracked is logged.
        var trackedBefore = sim.Events.OfType<EnemyTracked>().Count(e => e.AgentId == "blue");
        Takes(sim, "red", Posture.Crouching, live);
        var crouching = SpecTracking.Contact(sim, "blue", "red")!;
        Assert.Equal(ContactSource.Observed, crouching.Source);
        Assert.Equal(spotted.Position, crouching.Position);
        Assert.Equal(Posture.Crouching, crouching.Posture);
        Assert.Equal(trackedBefore, sim.Events.OfType<EnemyTracked>().Count(e => e.AgentId == "blue"));

        // Blue turns away and loses sight of red: the contact is last seen, with no posture. Red then lies down unseen.
        sim.Order("blue", new Watch(Blue - Red));
        sim.RunUntil(s =>
        {
            live.Add(s.Simulation.Snapshot());
            return s.Events.OfType<ContactLost>().Any(e => e.AgentId == "blue");
        }, OneMinute, "blue loses sight of red");
        Takes(sim, "red", Posture.Prone, live);
        var lastSeen = SpecTracking.Contact(sim, "blue", "red")!;
        Assert.Equal(ContactSource.LastSeen, lastSeen.Source);
        Assert.Null(lastSeen.Posture);

        // Red, lying, fires at blue, which does not see it. The shot can have come from where blue last saw red, so the
        // contact stays last seen (backlog 0015 B4.14), still with no posture.
        sim.Order("red", new Watch(Blue - Red));
        sim.RunUntil(s =>
        {
            live.Add(s.Simulation.Snapshot());
            return s.Simulation.KnowsOf("red", "blue");
        }, OneMinute, "red spots blue");
        sim.Order("red", new FireAt("blue"));
        sim.RunUntil(s =>
        {
            live.Add(s.Simulation.Snapshot());
            return s.Events.OfType<ShotFired>().Any(e => e.AgentId == "red");
        }, OneMinute, "red fires at blue");
        var fired = SpecTracking.Contact(sim, "blue", "red")!;
        Assert.Equal(ContactSource.LastSeen, fired.Source);
        Assert.Equal(lastSeen.Position, fired.Position);
        Assert.DoesNotContain(sim.Events.OfType<FiredUpon>(), e => e.AgentId == "blue");
        Assert.Null(fired.Posture);
        Assert.Equal(Posture.Prone, sim.Unit("red").Posture); // the truth, which blue cannot know

        var log = EventLog.FromJsonLines(EventLog.ToJsonLines(sim.Events));
        foreach (var expected in live)
        {
            var replayed = EventReplay.SnapshotAt(log, expected.TimeSeconds);
            Assert.True(expected.KnownEnemies.SequenceEqual(replayed.KnownEnemies),
                $"At t={expected.TimeSeconds} s live {string.Join("; ", expected.KnownEnemies)} but replayed {string.Join("; ", replayed.KnownEnemies)}");
        }
    }

    [Fact]
    public void With_observation_off_a_contact_carries_the_posture_seen()
    {
        var sim = Ground(Scenario.ForCombat());
        sim.Step();
        Assert.Equal(Posture.Standing, SpecTracking.Contact(sim, "blue", "red")!.Posture);

        Takes(sim, "red", Posture.Prone, []);

        Assert.Equal(Posture.Prone, SpecTracking.Contact(sim, "blue", "red")!.Posture);
    }
}
