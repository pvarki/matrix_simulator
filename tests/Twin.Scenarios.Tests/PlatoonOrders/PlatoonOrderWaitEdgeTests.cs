using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.PlatoonOrders;

/// <summary>
/// Edge cases of a waiting platoon order (backlog 0025), found while implementing; the main cases are in
/// <see cref="PlatoonOrderWaitTests"/>. The leader of squad s1 is pinned on its way to cover by a gun that never hits, its
/// second-in-command stands 40 m aside, and squad s2 is out of the fight 150 m away.
/// </summary>
public class PlatoonOrderWaitEdgeTests
{
    private static readonly Vec2 LeaderAt = new(101, 101);
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly MoveTo Move = new(new Vec2(101, 201));

    private static SquadSpec Pair(string id) => new(id, ["command", "support"],
    [
        SpecSquad.Member($"{id}-rj", SquadRole.SquadLeader, "command", SpecSquad.Experienced),
        SpecSquad.Member($"{id}-vj", SquadRole.SecondInCommand, "support", SpecSquad.Experienced),
    ]);

    private static ScenarioRun BeforeTheFight(TimeSpan? waitLimit = null, double takeoverSeconds = SpecSquad.TakeoverSeconds)
    {
        var map = TestMap.Create(widthMeters: 400, heightMeters: 300)
            .Fill(TerrainClass.Building, fromX: LeaderAt.X - 9, fromY: LeaderAt.Y - 6, toX: LeaderAt.X - 5, toY: LeaderAt.Y - 4);
        var rifle = SpecSuppression.NeverHits(SpecShooting.Rifle);
        return Scenario.ForSquad()
            .WithSquadDoctrine(SpecPlatoonOrders.WithWaitLimit(waitLimit ?? SpecPlatoonOrders.WaitLimit) with { TakeoverSeconds = takeoverSeconds })
            .WithTerrain(map.Build())
            .WithFighter("jj", new Vec2(301, 21), Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquadPlaced(Pair("s1"), m => m.UnitId == "s1-rj" ? LeaderAt : LeaderAt + new Vec2(40, 0), rules: RulesOfEngagement.ReturnFire, weapon: rifle)
            .WithSquad(Pair("s2"), new Vec2(301, 101), weapon: rifle)
            .WithFighter("gun", new Vec2(71, 21), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecSuppression.MachineGun))
            .WithFighter("rifle", new Vec2(51, 131), Side.Red, RulesOfEngagement.HoldFire,
                SpecShooting.Rifle with { HitProbabilityAtZero = 1, HitFalloffMeters = 10_000 })
            .WithRadio("jj").WithRadio("s1-rj").WithRadio("s1-vj").WithRadio("s2-rj")
            .Build()
            .Order("s1-rj", new Stop()).Step();
    }

    private static ScenarioRun LeaderPinned(TimeSpan? waitLimit = null, double takeoverSeconds = SpecSquad.TakeoverSeconds) =>
        BeforeTheFight(waitLimit, takeoverSeconds)
            .Order("gun", new FireAt("s1-rj"))
            .RunUntil(s => s.Unit("s1-rj").DrillStage == ContactDrillStage.MovingToCover, TwoMinutes, "s1-rj on its way to cover");

    private static bool TookEffect(ScenarioRun sim, string leaderId) =>
        sim.Events.OfType<CommandIssued>().Any(e => e.AgentId == leaderId && e.Command == Move.ToString());

    /// <summary>
    /// The leader falls, after <paramref name="waiting"/> has arrived if there is one. The takeover is slowed to a minute, so
    /// that an order sent now arrives while nobody leads the squad.
    /// </summary>
    private static ScenarioRun NobodyLeads(Order? waiting = null, TimeSpan? waitLimit = null)
    {
        var sim = LeaderPinned(waitLimit, takeoverSeconds: 60);
        if (waiting is not null)
        {
            sim.RunUntilOrderArrives(sim.SendOrder("jj", "s1", waiting), TwoMinutes);
        }

        sim.RunUntilOutOfAction("s1-rj", "rifle", TwoMinutes);
        return sim;
    }

    private static PlatoonOrderArrived ArrivesWithNobodyLeading(ScenarioRun sim, Order order)
    {
        var arrived = sim.RunUntilOrderArrives(sim.SendOrder("jj", "s1", order), TimeSpan.FromSeconds(30));
        Assert.Null(sim.Squad("s1").LeaderId);
        return arrived;
    }

    [Fact]
    public void An_order_that_arrives_during_the_first_snap_shots_waits_too()
    {
        var sim = BeforeTheFight();
        var id = sim.SendOrder("jj", "s1", Move);
        sim.RunFor(SpecRadio.Order - TimeSpan.FromSeconds(1));
        sim.Order("gun", new FireAt("s1-rj")); // the drill starts just before the order arrives

        sim.RunUntilOrderArrives(id, TwoMinutes);
        sim.Step();

        Assert.Equal(ContactDrillStage.SnapShots, sim.Unit("s1-rj").DrillStage);
        Assert.False(TookEffect(sim, "s1-rj"));
    }

    [Fact]
    public void An_order_to_another_squad_does_not_wait_for_this_squads_drill()
    {
        var sim = LeaderPinned();

        sim.RunUntilOrderArrives(sim.SendOrder("jj", "s2", Move), TwoMinutes);
        sim.Step();

        Assert.True(TookEffect(sim, "s2-rj"));
    }

    [Fact]
    public void An_order_to_another_squad_neither_replaces_nor_cancels_a_waiting_order()
    {
        var sim = LeaderPinned();
        sim.RunUntilOrderArrives(sim.SendOrder("jj", "s1", Move), TwoMinutes);

        sim.RunUntilOrderArrives(sim.SendOrder("jj", "s2", new Stop()), TwoMinutes); // from the platoon leader
        sim.Order("s2-rj", new Stop()).Step(); // from a person
        sim.Order("gun", new CeaseFire());
        sim.RunUntil(s => TookEffect(s, "s1-rj"), TwoMinutes, "s1's order takes effect");

        Assert.Empty(sim.Events.OfType<PlatoonOrderLapsed>());
    }

    /// <summary>An order to one member is no mission for the squad.</summary>
    [Fact]
    public void A_persons_order_to_one_member_leaves_the_squads_order_waiting()
    {
        var sim = LeaderPinned();
        sim.RunUntilOrderArrives(sim.SendOrder("jj", "s1", Move), TwoMinutes);

        sim.Order("s1-vj", new MoveTo(new Vec2(161, 121))).Step(2);

        Assert.Empty(sim.Events.OfType<PlatoonOrderLapsed>());
        Assert.False(TookEffect(sim, "s1-rj"));
        sim.Order("gun", new CeaseFire());
        sim.RunUntil(s => TookEffect(s, "s1-rj"), TwoMinutes, "the order takes effect after the drill");
    }

    [Fact]
    public void An_order_lapses_only_once()
    {
        var sim = LeaderPinned();
        sim.RunUntilOrderArrives(sim.SendOrder("jj", "s1", Move), TwoMinutes);

        sim.Order("s1-rj", new Stop()).Order("s1-rj", new Stop()).RunFor(SpecPlatoonOrders.WaitLimit + TwoMinutes);

        Assert.Single(sim.Events.OfType<PlatoonOrderLapsed>());
        Assert.Single(sim.Simulation.MessagesReceivedBy("jj"));
    }

    [Fact]
    public void An_order_at_its_time_limit_while_nobody_leads_the_squad_lapses_with_the_member_who_heard_it()
    {
        // The same fight twice: the first run tells when the leader falls, the second puts the time limit 2 s after that.
        (double Arrived, double Fell, ScenarioRun Sim) LeaderFalls(TimeSpan limit)
        {
            var sim = LeaderPinned(limit);
            var arrived = sim.RunUntilOrderArrives(sim.SendOrder("jj", "s1", Move), TwoMinutes).Time;
            return (arrived, sim.RunUntilOutOfAction("s1-rj", "rifle", TwoMinutes), sim);
        }

        var first = LeaderFalls(SpecPlatoonOrders.WaitLimit);
        var limit = first.Fell + 2 - first.Arrived;
        var (arrivedAt, _, second) = LeaderFalls(TimeSpan.FromSeconds(limit));

        var lapsed = second.RunUntilLogged<PlatoonOrderLapsed>(TwoMinutes);

        Assert.Null(second.Squad("s1").LeaderId);
        Assert.Equal(arrivedAt + limit, lapsed.Time, precision: 9);
        Assert.Equal("s1-rj", lapsed.AgentId); // both radios heard the order; the first in id order counts
    }

    /// <summary>The corridor starts at the leader; the successor, 40 m to the side, stands outside it.</summary>
    [Fact]
    public void A_refusal_after_the_wait_reaches_the_platoon_leader_from_the_successor()
    {
        var sim = LeaderPinned();
        var corridor = new Corridor([LeaderAt, new Vec2(101, 201)], 20, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: []);
        var id = sim.SendOrder("jj", "s1", new MoveThroughCorridor(corridor));
        sim.RunUntilOrderArrives(id, TwoMinutes);
        sim.RunUntilOutOfAction("s1-rj", "rifle", TwoMinutes);

        sim.RunUntil(s => s.Simulation.MessagesReceivedBy("jj").Count > 0, TwoMinutes, "the refusal reaches jj");

        var answer = Assert.Single(sim.Simulation.MessagesReceivedBy("jj"));
        Assert.Equal("s1-vj", answer.SenderId);
        Assert.Equal((id, OrderRejectionReason.OutsideCorridor), (Assert.IsType<OrderRefusal>(answer.Payload).OrderId, ((OrderRefusal)answer.Payload).Reason));
    }

    // ---- An order that arrives while nobody leads the squad waits for the successor (developer, 2026-12-30) ----

    [Fact]
    public void An_order_that_arrives_while_nobody_leads_the_squad_is_carried_out_by_the_successor()
    {
        var sim = NobodyLeads();
        ArrivesWithNobodyLeading(sim, Move);

        var tookCommand = sim.RunUntilLogged<LeaderChanged>(TwoMinutes);
        Assert.False(TookEffect(sim, "s1-vj"));
        sim.Step();

        Assert.Equal("s1-vj", tookCommand.AgentId);
        Assert.True(TookEffect(sim, "s1-vj"));
        Assert.Equal(Move, sim.Unit("s1-vj").CurrentOrder);
    }

    /// <summary>Nobody leads the squad, so the log names the member whose radio received the order.</summary>
    [Fact]
    public void The_log_shows_who_heard_an_order_that_arrived_while_nobody_leads_the_squad()
    {
        var sim = NobodyLeads();

        var arrived = ArrivesWithNobodyLeading(sim, Move);

        Assert.Equal(("s1-vj", "s1", "jj", nameof(MoveTo)), (arrived.AgentId, arrived.SquadId, arrived.SenderId, arrived.Order));
    }

    [Fact]
    public void A_stop_that_arrives_while_nobody_leads_the_squad_replaces_a_waiting_order()
    {
        var sim = NobodyLeads(waiting: Move);
        ArrivesWithNobodyLeading(sim, new Stop());

        sim.RunUntilLogged<LeaderChanged>(TwoMinutes);
        sim.RunFor(TimeSpan.FromSeconds(30));

        Assert.False(TookEffect(sim, "s1-vj"), "the successor must not carry out the order the stop replaced");
        Assert.Empty(sim.Events.OfType<PlatoonOrderLapsed>());
    }

    [Fact]
    public void The_successor_refuses_an_order_it_cannot_take_and_the_older_order_stands()
    {
        var sim = NobodyLeads(waiting: Move);
        var offTheMap = ArrivesWithNobodyLeading(sim, new MoveTo(new Vec2(101, 9000)));
        Assert.Empty(sim.Events.OfType<PlatoonOrderRefused>()); // nobody is there to refuse it yet

        sim.RunUntilLogged<LeaderChanged>(TwoMinutes);
        sim.Step();

        var refused = Assert.Single(sim.Events.OfType<PlatoonOrderRefused>());
        Assert.Equal(("s1-vj", offTheMap.OrderId, OrderRejectionReason.OffTheMap), (refused.AgentId, refused.OrderId, refused.Reason));
        Assert.True(TookEffect(sim, "s1-vj"));
    }

    [Fact]
    public void An_order_that_arrived_while_nobody_leads_the_squad_lapses_at_its_time_limit()
    {
        var limit = TimeSpan.FromSeconds(20);
        var sim = NobodyLeads(waitLimit: limit);
        var arrived = ArrivesWithNobodyLeading(sim, Move);

        var lapsed = sim.RunUntilLogged<PlatoonOrderLapsed>(TwoMinutes);
        sim.RunUntilLogged<LeaderChanged>(TwoMinutes);
        sim.RunFor(TimeSpan.FromSeconds(10));

        Assert.Equal(arrived.Time + limit.TotalSeconds, lapsed.Time, precision: 9);
        Assert.Equal((arrived.OrderId, OrderLapseReason.WaitTimedOut), (lapsed.OrderId, lapsed.Reason));
        Assert.False(TookEffect(sim, "s1-vj"));
    }
}
