using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Decisions;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.PlatoonOrders;

/// <summary>
/// A squad leader reports on a platoon leader's order over the net (backlog 0024, R1 and of R5 when it is sent): that it
/// starts, when the order takes effect, and how a mission ended. A report names the order's id, so the platoon leader can
/// tell which order it is about. Reports from a fight are in <see cref="PlatoonOrderReportInContactTests"/>.
/// <para>
/// The layout of <see cref="PlatoonOrderTripTests"/>: jj stands south of two squads of three on open ground, 200 m apart,
/// with no enemy. jj and both squad leaders carry radios unless a test says otherwise.
/// </para>
/// </summary>
public class PlatoonOrderReportTests
{
    private const double OneTick = SpecV01.DtSeconds + 1e-9;
    private static readonly Vec2 FirstSquadAt = new(101, 101);
    private static readonly Vec2 Destination = new(101, 201);
    private static readonly MoveTo Move = new(Destination);
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);

    private static readonly SortedDictionary<string, Order> Orders = new(StringComparer.Ordinal)
    {
        [nameof(MoveTo)] = Move,
        [nameof(MoveThroughCorridor)] = new MoveThroughCorridor(
            new Corridor([FirstSquadAt, Destination], 20, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: [])),
        [nameof(Reconnoitre)] = new Reconnoitre(Destination),
        [nameof(TakeObjective)] = new TakeObjective(Destination),
        [nameof(Attack)] = new Attack(Destination),
        [nameof(Defend)] = new Defend(Destination),
        [nameof(BreakContact)] = new BreakContact(Destination),
        [nameof(Stop)] = new Stop(),
        [nameof(ResumeMovement)] = new ResumeMovement(),
        [nameof(SetSquadPosture)] = new SetSquadPosture(Posture.Crouching),
        [nameof(SetSquadFormation)] = new SetSquadFormation(SquadFormation.File),
    };

    private static SquadSpec SmallSquad(string id) => new(id, ["command", "support"],
    [
        SpecSquad.Member($"{id}-rj", SquadRole.SquadLeader, "command", SpecSquad.Experienced),
        SpecSquad.Member($"{id}-j1", SquadRole.Rifleman, "command", SpecSquad.Experienced),
        SpecSquad.Member($"{id}-vj", SquadRole.SecondInCommand, "support", SpecSquad.Experienced),
    ]);

    private static ScenarioRun TwoSquads(params string[] radios)
    {
        var scenario = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 300).Build())
            .WithFighter("jj", new Vec2(201, 21), Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquad(SmallSquad("s1"), FirstSquadAt)
            .WithSquad(SmallSquad("s2"), new Vec2(301, 101));
        foreach (var carrier in radios)
        {
            scenario.WithRadio(carrier);
        }

        return scenario.Build();
    }

    private static ScenarioRun TwoSquads() => TwoSquads("jj", "s1-rj", "s2-rj");

    /// <summary>Sends s1 <paramref name="order"/> and runs until the tick on which it takes effect is over.</summary>
    private static int TakesEffect(ScenarioRun sim, Order order)
    {
        var id = sim.SendOrder("jj", "s1", order);
        sim.RunUntilOrderArrives(id, TwoMinutes);
        sim.Step();
        return id;
    }

    /// <summary>What was said about every order: its id, the stage and how it ended.</summary>
    private static List<(int OrderId, SquadStage Stage, OrderEnd? End)> Said(ScenarioRun sim) =>
        [.. sim.Events.OfType<OrderReported>().Select(e => (e.OrderId, e.Stage, e.End))];

    private static OrderReported Ended(ScenarioRun sim, int orderId) =>
        Assert.Single(sim.Events.OfType<OrderReported>(), e => e.OrderId == orderId && e.Stage != SquadStage.Starting);

    // ---- R1: the squad starts ----

    [Fact]
    public void The_squad_leader_reports_that_it_starts_when_the_order_takes_effect()
    {
        var sim = TwoSquads();

        var id = TakesEffect(sim, Move);

        var effect = Assert.Single(sim.Events.OfType<CommandIssued>());
        Assert.Equal(new OrderReported(effect.Time, "s1-rj", id, "s1", SquadStage.Starting, null),
            Assert.Single(sim.Events.OfType<OrderReported>()));
    }

    [Fact]
    public void The_starting_report_reaches_the_platoon_leader_as_an_advance_report_when_its_time_on_the_net_ends()
    {
        var sim = TwoSquads();
        var id = TakesEffect(sim, Move);
        var saidAt = sim.TimeSeconds;

        sim.RunUntil(s => s.OrderReportsTo("jj").Count > 0, TwoMinutes, "the report reaches jj");

        var message = Assert.Single(sim.Simulation.MessagesReceivedBy("jj"));
        Assert.Equal(("s1-rj", MessageKind.AdvanceReport), (message.SenderId, message.Kind));
        Assert.Equal(sim.StartOf(message.Id) + SpecRadio.AdvanceReport.TotalSeconds, sim.ArrivalAt("jj", message.Id), precision: 9);
        var report = Assert.Single(sim.OrderReportsTo("jj"));
        Assert.Equal((id, "s1", "s1-rj", nameof(MoveTo)), (report.OrderId, report.SquadId, report.LeaderId, report.Task));
        Assert.Equal((SquadStage.Starting, (OrderEnd?)null, saidAt), (report.Stage, report.End, report.SaidAt));
    }

    /// <summary>The report tells where the leader was when it spoke, not where it is when the report arrives.</summary>
    [Fact]
    public void A_report_carries_the_squad_leaders_position_when_it_was_said()
    {
        var sim = TwoSquads();
        var move = TakesEffect(sim, Move);
        sim.RunFor(TimeSpan.FromSeconds(30)); // on its way
        var posture = TakesEffect(sim, Orders[nameof(SetSquadPosture)]);

        sim.RunUntil(s => s.OrderReportsTo("jj").Count == 2, TwoMinutes, "both reports reach jj");

        Assert.Equal([move, posture], sim.OrderReportsTo("jj").Select(r => r.OrderId));
        foreach (var report in sim.OrderReportsTo("jj"))
        {
            Assert.InRange(report.Position.DistanceTo(sim.PositionAt("s1-rj", report.SaidAt)), 0, 1);
        }

        Assert.True(sim.OrderReportsTo("jj")[1].Position.Y > FirstSquadAt.Y + 10, "s1 should have been on its way");
    }

    [Theory]
    [InlineData(nameof(Stop))]
    [InlineData(nameof(ResumeMovement))]
    [InlineData(nameof(SetSquadPosture))]
    [InlineData(nameof(SetSquadFormation))]
    public void An_order_that_is_no_task_to_finish_is_reported_as_started_and_never_as_ended(string order)
    {
        var sim = TwoSquads();

        var id = TakesEffect(sim, Orders[order]);
        sim.RunFor(TwoMinutes);

        Assert.Equal([(id, SquadStage.Starting, null)], Said(sim));
    }

    [Fact]
    public void A_member_with_a_radio_sends_the_leaders_report_when_the_leader_has_none()
    {
        var sim = TwoSquads("jj", "s1-vj");

        TakesEffect(sim, Move);
        sim.RunUntil(s => s.OrderReportsTo("jj").Count > 0, TwoMinutes, "the report reaches jj");

        Assert.Equal("s1-vj", Assert.Single(sim.Simulation.MessagesReceivedBy("jj")).SenderId);
        Assert.Equal("s1-rj", Assert.Single(sim.OrderReportsTo("jj")).LeaderId);
        Assert.Equal("s1-rj", Assert.Single(sim.Events.OfType<OrderReported>()).AgentId); // the leader said it
    }

    [Fact]
    public void An_order_given_directly_is_not_reported()
    {
        var sim = TwoSquads();
        var id = TakesEffect(sim, Move);

        sim.Order("s2-rj", new MoveTo(new Vec2(301, 121)));
        sim.RunUntil(s => s.Events.OfType<Arrived>().Any(e => e.AgentId == "s2-rj"), TwoMinutes, "s2 arrives");
        sim.RunFor(TimeSpan.FromSeconds(10));

        Assert.Equal([(id, SquadStage.Starting, null)], Said(sim)); // of s1's order alone
    }

    // ---- R5, when it is sent: a mission ends ----

    [Theory]
    [InlineData(nameof(MoveTo))]
    [InlineData(nameof(MoveThroughCorridor))]
    [InlineData(nameof(Reconnoitre))]
    public void A_movement_order_is_reported_done_when_the_whole_squad_has_arrived(string order)
    {
        var sim = TwoSquads();
        var id = TakesEffect(sim, Orders[order]);

        sim.RunUntilSquadSettled("s1", TenMinutes);
        var settledAt = sim.TimeSeconds;
        Assert.InRange(sim.Unit("s1-rj").Position.Xy.DistanceTo(Destination), 0, 1);
        sim.RunFor(TimeSpan.FromSeconds(10));

        var done = Ended(sim, id);
        Assert.Equal(("s1-rj", "s1", SquadStage.Done, OrderEnd.Arrived), (done.AgentId, done.SquadId, done.Stage, done.End));
        Assert.InRange(done.Time, settledAt - 1e-9, settledAt + OneTick);
    }

    [Theory]
    [InlineData(nameof(TakeObjective))]
    [InlineData(nameof(Attack))]
    [InlineData(nameof(Defend))]
    [InlineData(nameof(BreakContact))] // with no enemy to break from, it ends at the rally point
    public void A_mission_with_an_objective_is_reported_done_when_the_squad_holds_it(string order)
    {
        var sim = TwoSquads();
        var id = TakesEffect(sim, Orders[order]);

        var held = sim.RunUntilLogged<AdvanceEnded>(TenMinutes);
        Assert.Equal(AdvanceEndReason.ObjectiveHeld, held.Reason);
        sim.RunFor(TimeSpan.FromSeconds(10));

        var done = Ended(sim, id);
        Assert.Equal((SquadStage.Done, OrderEnd.ObjectiveHeld), (done.Stage, done.End));
        Assert.InRange(done.Time, held.Time - 1e-9, held.Time + OneTick);
    }

    [Fact]
    public void A_defence_of_an_area_is_reported_done_when_the_squad_is_ready_in_its_positions()
    {
        var sim = TwoSquads();
        var area = DefenceArea.Circle(new Vec2(107, 101), 40);
        var id = TakesEffect(sim, new DefendArea(area, new ObservationSector(new Vec2(0, 1), 60)));

        var ready = sim.RunUntilLogged<SquadDefenceReady>(TenMinutes);
        Assert.True(ready.GoodEnough, "precondition: the leader keeps the squad in this place");
        sim.RunFor(TimeSpan.FromSeconds(10));

        var done = Ended(sim, id);
        Assert.Equal((SquadStage.Done, OrderEnd.ObjectiveHeld), (done.Stage, done.End));
        Assert.InRange(done.Time, ready.Time - 1e-9, ready.Time + OneTick);
    }

    /// <summary>The squad is where it is to defend already, so there is nothing to wait for between the two reports.</summary>
    [Fact]
    public void An_order_to_defend_where_the_squad_stands_is_reported_started_and_then_done()
    {
        var sim = TwoSquads();

        var id = TakesEffect(sim, new Defend(FirstSquadAt));
        sim.RunFor(TimeSpan.FromSeconds(10));

        Assert.Equal([(id, SquadStage.Starting, null), (id, SquadStage.Done, OrderEnd.ObjectiveHeld)], Said(sim));
    }

    [Fact]
    public void The_end_of_an_order_reaches_the_platoon_leader_as_a_situation_report()
    {
        var sim = TwoSquads();
        var id = TakesEffect(sim, Move);

        sim.RunUntil(s => s.OrderReportsTo("jj").Count == 2, TenMinutes, "both reports reach jj");

        var message = sim.Simulation.MessagesReceivedBy("jj")[^1];
        Assert.Equal(("s1-rj", MessageKind.SituationReport), (message.SenderId, message.Kind));
        var report = sim.OrderReportsTo("jj")[^1];
        Assert.Equal((id, "s1", "s1-rj", nameof(MoveTo)), (report.OrderId, report.SquadId, report.LeaderId, report.Task));
        Assert.Equal((SquadStage.Done, (OrderEnd?)OrderEnd.Arrived), (report.Stage, report.End));
        Assert.InRange(report.Position.DistanceTo(Destination), 0, 1);
        Assert.Equal(Ended(sim, id).Time, report.SaidAt, precision: 9);
    }

    [Fact]
    public void An_order_that_has_ended_is_not_reported_again_when_the_squad_gets_an_order_directly()
    {
        var sim = TwoSquads();
        var id = TakesEffect(sim, Move);
        sim.RunUntilSquadSettled("s1", TenMinutes).RunFor(TimeSpan.FromSeconds(10));

        sim.Order("s1-rj", new MoveTo(FirstSquadAt)).RunFor(TwoMinutes);

        Assert.Equal([(id, SquadStage.Starting, null), (id, SquadStage.Done, OrderEnd.Arrived)], Said(sim));
    }

    // ---- An order that another one replaces ----

    /// <summary>The platoon leader gave the newer order itself, so the start of that one says enough.</summary>
    [Fact]
    public void An_order_the_platoon_leader_replaces_is_not_reported_as_ended()
    {
        var sim = TwoSquads();
        var first = TakesEffect(sim, Move);

        var second = TakesEffect(sim, new MoveTo(new Vec2(151, 101)));
        sim.RunUntilSquadSettled("s1", TenMinutes).RunFor(TimeSpan.FromSeconds(10));

        Assert.Equal(
            [(first, SquadStage.Starting, null), (second, SquadStage.Starting, null), (second, SquadStage.Done, OrderEnd.Arrived)],
            Said(sim));
    }

    [Theory]
    [InlineData(nameof(Stop))]
    [InlineData(nameof(Reconnoitre))]
    [InlineData(nameof(TakeObjective))]
    public void An_order_that_a_person_replaces_is_reported_as_interrupted_by_a_new_order(string given)
    {
        var sim = TwoSquads();
        var id = TakesEffect(sim, Move);
        sim.RunFor(TimeSpan.FromSeconds(20));

        sim.Order("s1-rj", Orders[given]).Step();
        var replacedAt = sim.TimeSeconds;
        sim.RunFor(TwoMinutes);

        var end = Ended(sim, id);
        Assert.Equal(("s1-rj", SquadStage.Interrupted, OrderEnd.NewOrder), (end.AgentId, end.Stage, end.End));
        Assert.Equal(replacedAt, end.Time, precision: 9);
    }

    [Fact]
    public void A_squad_posture_on_the_way_does_not_end_the_movement_order()
    {
        var sim = TwoSquads();
        var move = TakesEffect(sim, Move);

        var posture = TakesEffect(sim, Orders[nameof(SetSquadPosture)]);
        sim.RunUntilSquadSettled("s1", TenMinutes).RunFor(TimeSpan.FromSeconds(10));

        Assert.Equal(
            [(move, SquadStage.Starting, null), (posture, SquadStage.Starting, null), (move, SquadStage.Done, OrderEnd.Arrived)],
            Said(sim));
    }

    // ---- Determinism and the log ----

    [Fact]
    public void Reports_said_in_the_same_tick_go_out_in_the_order_of_the_squads_ids()
    {
        var sim = TwoSquads();
        TakesEffect(sim, Move);
        sim.RunUntilOrderArrives(sim.SendOrder("jj", "s2", new MoveTo(new Vec2(301, 201))), TwoMinutes);
        sim.Step();

        sim.Order("s2-rj", new Stop()).Order("s1-rj", new Stop()).Step(); // given to s2 first

        Assert.Equal(["s1", "s2"], sim.Events.OfType<OrderReported>().Where(e => e.Stage == SquadStage.Interrupted).Select(e => e.SquadId));
    }

    [Fact]
    public void Reports_survive_a_round_trip_through_the_log()
    {
        var sim = TwoSquads();
        TakesEffect(sim, Move);
        sim.RunUntilSquadSettled("s1", TenMinutes).RunFor(TimeSpan.FromSeconds(10));
        Assert.Equal(2, sim.Events.OfType<OrderReported>().Count()); // one with an end, one without

        var text = EventLog.ToJsonLines(sim.Events);

        Assert.Equal(sim.Events.OfType<OrderReported>(), EventLog.FromJsonLines(text).OfType<OrderReported>());
    }
}
