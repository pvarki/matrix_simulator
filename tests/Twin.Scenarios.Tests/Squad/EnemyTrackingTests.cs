using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Following a known enemy (backlog 0006 A2c, ET1–ET3; changes 0004 S5a1): a fighter who has spotted an enemy knows where
/// it is while it sees it; a squad member who sees it move reports the new position; the move is not a new contact.
/// <para>
/// Open flat ground 240 m × 320 m with a wall 20 m high at x 170–174, y 81–201. The reference squad stands in a row from rj
/// at (100, 41) facing north, holding fire, with no order. One red fighter, holding fire, stands north of the squad.
/// </para>
/// </summary>
public class EnemyTrackingTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);

    private static ScenarioRun Squad(Vec2 red) =>
        Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 320)
                .WithMound(fromX: 170, fromY: 81, toX: 174, toY: 201, height: 20).Build())
            .WithSquad(SpecSquad.Reference(), new Vec2(100, 41))
            .WithFighter("red", red, Side.Red, RulesOfEngagement.HoldFire)
            .Build();

    /// <summary>Runs until the squad leader knows of red; returns the member who spotted red first.</summary>
    private static string UntilKnown(ScenarioRun sim)
    {
        sim.RunUntil(s => s.Simulation.KnowsOf("rj", "red"), TwoMinutes, "rj knows of red");
        return sim.Events.OfType<EnemySpotted>().First(e => e.EnemyId == "red").AgentId;
    }

    private static void WalkTo(ScenarioRun sim, Vec2 to)
    {
        sim.Order("red", new MoveTo(to));
        sim.RunUntil(s => s.Unit("red").Position.Xy.DistanceTo(to) <= 0.5, TwoMinutes, "red gets there");
    }

    [Fact]
    public void ET1_a_fighter_who_spotted_an_enemy_follows_its_position_while_it_sees_it()
    {
        var sim = Squad(new Vec2(100, 181));
        var spotter = UntilKnown(sim);

        var to = new Vec2(160, 181); // west of the wall, in view
        WalkTo(sim, to);
        sim.Step();

        var known = SpecTracking.KnownPosition(sim, spotter, "red");
        Assert.NotNull(known);
        Assert.True(known.Value.DistanceTo(to) <= SpecTracking.TrackStepMeters + 1e-6,
            $"{spotter} should know red within {SpecTracking.TrackStepMeters} m of {to}, but knows it at {known}");

        // Backlog 0015 B2.1: an observed contact, refreshed now, with no uncertainty.
        var contact = SpecTracking.Contact(sim, spotter, "red")!;
        Assert.Equal(ContactSource.Observed, contact.Source);
        Assert.Equal(sim.TimeSeconds, contact.TimeSeconds);
        Assert.Equal(0, contact.Radius);
    }

    [Fact]
    public void ET1_out_of_sight_the_last_position_seen_stays()
    {
        // Red walks from (150, 181) behind the wall to (190, 141), where nobody in the squad can see it (as in 0006 AW8).
        var start = new Vec2(150, 181);
        var hidden = new Vec2(190, 141);
        var sim = Squad(start);
        var spotter = UntilKnown(sim);

        WalkTo(sim, hidden);
        var hiddenAt = sim.TimeSeconds;
        sim.RunFor(TimeSpan.FromSeconds(10));

        var known = SpecTracking.KnownPosition(sim, spotter, "red")!.Value;
        Assert.True(known.DistanceTo(start) > SpecTracking.TrackReportMeters, $"{spotter} should have followed red away from {start}; knows {known}");
        Assert.True(known.DistanceTo(hidden) > SpecTracking.TrackReportMeters, $"{spotter} cannot see red at {hidden}; knows {known}");

        // Backlog 0015 B2.2: the contact is last seen, from before red got there, and the loss of sight is logged.
        var contact = SpecTracking.Contact(sim, spotter, "red")!;
        Assert.Equal(ContactSource.LastSeen, contact.Source);
        Assert.True(contact.TimeSeconds <= hiddenAt, $"{spotter} last saw red before {hiddenAt} s, not at {contact.TimeSeconds} s");
        var lost = sim.Events.OfType<ContactLost>().Last(e => e.AgentId == spotter && e.EnemyId == "red");
        Assert.Equal(lost.Time, contact.TimeSeconds); // the time it noticed red was gone
    }

    [Fact]
    public void Contacts_rebuilt_from_the_log_match_the_live_state_while_an_enemy_leaves_sight_and_comes_back()
    {
        // Backlog 0015 B2.2 and B2.6: red walks behind the wall, out of everyone's sight, and back into view. At every
        // tick the contacts replayed from the written log (source, time and radius too) equal the live ones.
        var sim = Squad(new Vec2(150, 181));
        var spotter = UntilKnown(sim);
        var live = new List<WorldSnapshot> { sim.Simulation.Snapshot() };
        foreach (var to in new[] { new Vec2(190, 141), new Vec2(150, 181) })
        {
            sim.Order("red", new MoveTo(to));
            sim.RunUntil(s =>
            {
                live.Add(s.Simulation.Snapshot());
                return s.Unit("red").Position.Xy.DistanceTo(to) <= 0.5;
            }, TwoMinutes, $"red gets to {to}");
        }

        sim.RunFor(TimeSpan.FromSeconds(5));
        live.Add(sim.Simulation.Snapshot());

        Assert.Contains(sim.Events.OfType<ContactLost>(), e => e.AgentId == spotter && e.EnemyId == "red");
        Assert.Equal(ContactSource.Observed, SpecTracking.Contact(sim, spotter, "red")!.Source);
        var log = EventLog.FromJsonLines(EventLog.ToJsonLines(sim.Events));
        foreach (var expected in live)
        {
            var replayed = EventReplay.SnapshotAt(log, expected.TimeSeconds);
            Assert.True(expected.KnownEnemies.SequenceEqual(replayed.KnownEnemies),
                $"At t={expected.TimeSeconds} s live {string.Join("; ", expected.KnownEnemies)} but replayed {string.Join("; ", replayed.KnownEnemies)}");
        }
    }

    [Fact]
    public void ET2_a_member_who_sees_a_known_enemy_move_reports_the_new_position_and_the_leader_learns_it()
    {
        var start = new Vec2(100, 181);
        var sim = Squad(start);
        UntilKnown(sim);
        var movedAt = sim.TimeSeconds;

        var to = new Vec2(160, 181);
        WalkTo(sim, to);
        sim.RunUntil(s => SpecTracking.KnownPosition(s, "rj", "red") is { } p && p.DistanceTo(to) <= SpecTracking.TrackReportMeters,
            TwoMinutes, "rj knows red's new position");

        Assert.Contains(sim.Events.OfType<SpotReported>(),
            e => e.EnemyId == "red" && e.Time > movedAt && e.EnemyPosition.DistanceTo(start) > SpecTracking.TrackReportMeters);
    }

    /// <summary>
    /// The squad of ET5: it returns fire (so its leader distributes fire, 0004 S5b), its weapons never hit, and it defends
    /// where it stands (so its leader does not strike, 0006 AW10). No wall.
    /// </summary>
    private static ScenarioRun Defending(Vec2 red)
    {
        var sim = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 320).Build())
            .WithSquad(SpecSquad.Reference(), new Vec2(100, 41), rules: RulesOfEngagement.ReturnFire,
                weapons: m => SpecSuppression.NeverHits(m.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle))
            .WithFighter("red", red, Side.Red, RulesOfEngagement.HoldFire)
            .Build();
        return sim.Order("rj", new Defend(new Vec2(100, 41)));
    }

    private static int FireDistributions(ScenarioRun sim) =>
        sim.Events.OfType<CommandIssued>().Count(e => e.AgentId == "rj" && e.Command == nameof(DirectSquadFire));

    [Fact]
    public void ET5_an_enemy_crawling_round_to_the_squads_rear_is_followed_and_the_squad_turns_its_fire_to_it()
    {
        // Red, 140 m north, goes round the squad's east end to (235, 11), south-east of every member: behind the front
        // the leader first gave.
        var sim = Defending(new Vec2(100, 181));
        sim.RunUntil(s => FireDistributions(s) > 0, TwoMinutes, "rj distributes fire");
        var rear = new Vec2(235, 11);
        Assert.False(sim.Squad("r1").Front!.Covers(rear - sim.Unit("rj").Position.Xy), "the layout: the rear should be outside the first front");

        sim.Order("red", new MoveTo(rear));
        sim.RunUntil(s => s.Unit("red").Position.Xy.DistanceTo(rear) <= 0.5, TimeSpan.FromMinutes(40), "red gets round to the rear");
        sim.RunUntil(s => SpecTracking.KnownPosition(s, "rj", "red") is { } p && p.DistanceTo(rear) <= SpecTracking.TrackReportMeters,
            TwoMinutes, "rj knows where red is");
        sim.RunUntil(s => s.Squad("r1").Front is { } front && front.Covers(rear - s.Unit("rj").Position.Xy), TwoMinutes,
            "the squad's front turned to red");

        Assert.True(FireDistributions(sim) > 1, "rj should have distributed fire again");
    }

    [Fact]
    public void ET5_a_move_within_the_squads_front_changes_no_fire_distribution()
    {
        // 10 m east, 140 m north of rj: about 4° off the bearing it had, within the front's 10° margin.
        var sim = Defending(new Vec2(100, 181));
        sim.RunUntil(s => FireDistributions(s) > 0, TwoMinutes, "rj distributes fire");

        var to = new Vec2(110, 181);
        Assert.True(sim.Squad("r1").Front!.Covers(to - sim.Unit("rj").Position.Xy), "the layout: the move should stay within the front");
        sim.Order("red", new MoveTo(to)); // under the squad's fire red is suppressed and crawls
        sim.RunUntil(s => s.Unit("red").Position.Xy.DistanceTo(to) <= 0.5, TimeSpan.FromMinutes(40), "red gets there");
        sim.RunFor(TwoMinutes);

        Assert.Equal(1, FireDistributions(sim));
    }

    [Fact]
    public void ET3_a_known_enemy_seen_to_move_does_not_halt_the_squad_again_or_stop_its_members()
    {
        // The moving wedge of 0004 SP10 halts on red, then moves on; red walks 95 m east along the squad's way. The squad
        // learns where red went, but goes on to its destination with no second halt, every member standing.
        var sim = SpottingLayouts.AheadOnTheMove().RedStandsUp().RunUntilKnows("rj", "red", TimeSpan.FromMinutes(1));
        var start = sim.Unit("red").Position.Xy;
        sim.RunFor(TimeSpan.FromSeconds(10));

        sim.Order("rj", new ResumeMovement()).Order("red", new MoveTo(new Vec2(380, 41)));
        sim.RunUntilSquadSettled("r1", SpottingLayouts.TenMinutes);

        Assert.Single(sim.Events.OfType<SquadHalted>());
        sim.Unit("rj").Should().BeAt(SpottingLayouts.Destination);
        foreach (var id in SpottingLayouts.Members)
        {
            sim.Unit(id).Should().BeIn(Posture.Standing);
        }

        Assert.True(SpecTracking.KnownPosition(sim, "rj", "red")!.Value.DistanceTo(start) > SpecTracking.TrackReportMeters,
            "rj should have learned that red moved");
    }
}
