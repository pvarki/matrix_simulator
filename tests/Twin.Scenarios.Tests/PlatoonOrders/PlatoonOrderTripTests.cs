using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.PlatoonOrders;

/// <summary>
/// A platoon leader's order on its way to a squad (backlog 0025, criteria 1, 2, 4 and 6, and of 3 what needs no platoon).
/// The order is sent to a squad, not to its leader: it goes over the sender's radio net (0027), arrives when any working
/// radio of the squad receives it, and is then given to whoever leads the squad. It is validated on arrival; a squad that
/// cannot take it answers over the net with the order's id and the reason.
/// <para>
/// The platoon leader jj stands south of two squads of three on open ground, 200 m apart. jj and both squad leaders carry
/// radios on the platoon net unless a test says otherwise. Not covered yet: that the squad is the sender's own (needs the
/// platoon). An order that arrives during a drill is in <see cref="PlatoonOrderWaitTests"/> (criteria 7 to 11), one that
/// arrives while the squad has no leader in <see cref="PlatoonOrderWaitEdgeTests"/>, and one that arrives after a newer
/// one in <see cref="PlatoonOrderAgeTests"/>.
/// </para>
/// </summary>
public class PlatoonOrderTripTests
{
    private static readonly Vec2 JjAt = new(201, 21);
    private static readonly Vec2 FirstSquadAt = new(101, 101);
    private static readonly Vec2 SecondSquadAt = new(301, 101);
    private static readonly MoveTo Move = new(new Vec2(101, 201));
    private static readonly MoveTo OffTheMap = new(new Vec2(101, 9000));
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);

    private static SquadSpec SmallSquad(string id) => new(id, ["command", "support"],
    [
        SpecSquad.Member($"{id}-rj", SquadRole.SquadLeader, "command", SpecSquad.Experienced),
        SpecSquad.Member($"{id}-j1", SquadRole.Rifleman, "command", SpecSquad.Experienced),
        SpecSquad.Member($"{id}-vj", SquadRole.SecondInCommand, "support", SpecSquad.Experienced),
    ]);

    private static Scenario TwoSquads(params string[] radios)
    {
        var scenario = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 300).Build())
            .WithFighter("jj", JjAt, Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquad(SmallSquad("s1"), FirstSquadAt)
            .WithSquad(SmallSquad("s2"), SecondSquadAt);
        foreach (var carrier in radios)
        {
            scenario.WithRadio(carrier);
        }

        return scenario;
    }

    private static Scenario TwoSquads() => TwoSquads("jj", "s1-rj", "s2-rj");

    // ---- Criterion 1: the order reaches the squad when its time on the net ends, and takes effect then ----

    [Fact]
    public void An_order_arrives_when_its_time_on_the_net_ends()
    {
        var sim = TwoSquads().Build();

        var id = sim.SendOrder("jj", "s1", Move);
        var arrived = sim.RunUntilOrderArrives(id, TwoMinutes);

        var started = Assert.Single(sim.Events.OfType<TransmissionStarted>());
        Assert.Equal(MessageKind.Order, started.Kind);
        Assert.Equal(started.Time + SpecRadio.Order.TotalSeconds, arrived.Time, precision: 9);
    }

    [Fact]
    public void An_order_does_nothing_before_it_arrives()
    {
        var sim = TwoSquads().Build();
        sim.SendOrder("jj", "s1", Move);

        sim.RunFor(SpecRadio.Order - TimeSpan.FromSeconds(1));

        Assert.Empty(sim.Events.OfType<PlatoonOrderArrived>());
        Assert.Null(sim.Unit("s1-rj").CurrentOrder);
        Assert.All(sim.Trail("s1-rj"), at => Assert.Equal(FirstSquadAt, at));
    }

    [Fact]
    public void An_order_that_has_arrived_moves_the_squad_as_the_same_order_given_directly_would()
    {
        var sent = TwoSquads().Build();
        var arrived = sent.RunUntilOrderArrives(sent.SendOrder("jj", "s1", Move), TwoMinutes);
        var given = TwoSquads().Build().RunFor(TimeSpan.FromSeconds(arrived.Time)).Order("s1-rj", Move);

        sent.RunFor(TwoMinutes);
        given.RunFor(TwoMinutes);

        Assert.True(sent.Unit("s1-rj").Position.Y > FirstSquadAt.Y + 50, "s1 should have moved");
        foreach (var member in SmallSquad("s1").Members)
        {
            Assert.Equal(given.Trail(member.UnitId), sent.Trail(member.UnitId));
        }
    }

    [Fact]
    public void Only_the_squad_the_order_is_for_carries_it_out()
    {
        var sim = TwoSquads().Build();

        var id = sim.SendOrder("jj", "s1", Move);
        sim.RunUntilOrderArrives(id, TwoMinutes);
        sim.RunFor(TwoMinutes);

        Assert.Contains(sim.Events.OfType<TransmissionReceived>(), e => e.AgentId == "s2-rj"); // s2 heard it too
        Assert.All(sim.Trail("s2-rj"), at => Assert.Equal(SecondSquadAt, at));
    }

    [Fact]
    public void Any_working_radio_in_the_squad_brings_the_order_to_its_leader()
    {
        var sim = TwoSquads("jj", "s1-vj").Build(); // the leader itself has no radio

        var arrived = sim.RunUntilOrderArrives(sim.SendOrder("jj", "s1", Move), TwoMinutes);
        sim.Step();

        Assert.Equal("s1-rj", arrived.AgentId);
        Assert.Equal(Move, sim.Unit("s1-rj").CurrentOrder);
    }

    [Fact]
    public void An_order_heard_on_two_radios_of_the_squad_arrives_once()
    {
        var sim = TwoSquads("jj", "s1-rj", "s1-vj").Build();

        sim.RunUntilOrderArrives(sim.SendOrder("jj", "s1", Move), TwoMinutes);
        sim.RunFor(TwoMinutes);

        Assert.Single(sim.Events.OfType<PlatoonOrderArrived>());
        Assert.Single(sim.Events.OfType<CommandIssued>()); // the leader briefs its squad once
    }

    [Fact]
    public void An_order_to_a_squad_without_a_radio_never_arrives()
    {
        var sim = TwoSquads("jj", "s2-rj").Build();

        sim.SendOrder("jj", "s1", Move);
        sim.RunFor(TwoMinutes);

        Assert.Empty(sim.Events.OfType<PlatoonOrderArrived>());
        Assert.Empty(sim.Events.OfType<PlatoonOrderRefused>()); // nobody heard it, so nobody answers
        Assert.Null(sim.Unit("s1-rj").CurrentOrder);
    }

    /// <summary>The sender need not know who leads the squad now (backlog 0024: its picture can name a fallen leader).</summary>
    [Fact]
    public void An_order_goes_to_the_successor_after_the_squad_leader_has_fallen()
    {
        var sim = TwoSquads("jj", "s1-rj", "s1-vj")
            .WithFighter("red", FirstSquadAt + new Vec2(0, 6), Side.Red, RulesOfEngagement.HoldFire)
            .Build();
        sim.RunUntilOutOfAction("s1-rj", "red", TimeSpan.FromMinutes(5));
        sim.RunUntil(s => s.Squad("s1").LeaderId == "s1-vj", TwoMinutes, "s1-vj in command");

        var arrived = sim.RunUntilOrderArrives(sim.SendOrder("jj", "s1", Move), TwoMinutes);
        sim.Step();

        Assert.Equal("s1-vj", arrived.AgentId);
        Assert.Equal(Move, sim.Unit("s1-vj").CurrentOrder);
    }

    // ---- Criterion 2: the id, and what the log shows ----

    [Fact]
    public void Every_order_sent_gets_the_next_id()
    {
        var sim = TwoSquads().Build();

        Assert.Equal(1, sim.SendOrder("jj", "s1", Move));
        Assert.Equal(2, sim.SendOrder("jj", "s2", new Stop()));
    }

    [Fact]
    public void An_order_that_was_not_sent_uses_no_id()
    {
        var sim = TwoSquads().Build();

        sim.Simulation.TrySendOrder("jj", new PlatoonOrder("ghosts", Move)); // rejected
        sim.Simulation.TrySendOrder("s1-j1", new PlatoonOrder("s1", Move)); // no radio

        Assert.Equal(1, sim.SendOrder("jj", "s1", Move));
    }

    [Fact]
    public void The_log_shows_who_sent_which_order_to_which_squad()
    {
        var sim = TwoSquads().Build().RunFor(TimeSpan.FromSeconds(10));

        var id = sim.SendOrder("jj", "s1", Move);

        Assert.Equal(new PlatoonOrderSent(10, "jj", id, "s1", nameof(MoveTo)), Assert.Single(sim.Events.OfType<PlatoonOrderSent>()));
    }

    [Fact]
    public void The_log_shows_which_order_arrived_from_whom_and_who_got_it()
    {
        var sim = TwoSquads().Build();

        var id = sim.SendOrder("jj", "s1", Move);
        var arrived = sim.RunUntilOrderArrives(id, TwoMinutes);

        Assert.Equal(new PlatoonOrderArrived(arrived.Time, "s1-rj", id, "s1", "jj", nameof(MoveTo)), arrived);
    }

    [Fact]
    public void Platoon_orders_survive_a_round_trip_through_the_log()
    {
        var sim = TwoSquads().Build();
        sim.SendOrder("jj", "s1", Move);
        sim.SendOrder("jj", "s2", OffTheMap);
        sim.RunFor(TwoMinutes);

        var text = EventLog.ToJsonLines(sim.Events);

        foreach (var type in new[] { nameof(PlatoonOrderSent), nameof(PlatoonOrderArrived), nameof(PlatoonOrderRefused) })
        {
            Assert.Contains(type, text, StringComparison.Ordinal);
        }

        Assert.Equal(text, EventLog.ToJsonLines(EventLog.FromJsonLines(text)));
    }

    // ---- Criterion 3, without the platoon: what cannot be sent at all ----

    [Fact]
    public void An_order_to_an_unknown_squad_is_rejected_and_nothing_goes_on_the_net()
    {
        var sim = TwoSquads().Build();

        var result = sim.Simulation.TrySendOrder("jj", new PlatoonOrder("ghosts", Move));

        Assert.Null(result.OrderId);
        Assert.Equal(SendOrderRejectionReason.UnknownSquad, result.Rejection?.Reason);
        Assert.Empty(sim.Events.OfType<PlatoonOrderSent>());
        Assert.Empty(sim.Events.OfType<TransmissionQueued>());
    }

    [Fact]
    public void A_squad_leaders_own_command_is_rejected_and_nothing_goes_on_the_net()
    {
        var sim = TwoSquads().Build();

        var result = sim.Simulation.TrySendOrder("jj", new PlatoonOrder("s1", new DirectSquadFire()));

        Assert.Null(result.OrderId);
        Assert.Equal(SendOrderRejectionReason.NotAPlatoonOrder, result.Rejection?.Reason);
        Assert.Empty(sim.Events.OfType<PlatoonOrderSent>());
        Assert.Empty(sim.Events.OfType<TransmissionQueued>());
    }

    [Fact]
    public void A_sender_without_a_radio_gets_the_nets_refusal()
    {
        var sim = TwoSquads("s1-rj").Build();

        var result = sim.Simulation.TrySendOrder("jj", new PlatoonOrder("s1", Move));

        Assert.Null(result.OrderId);
        Assert.Null(result.Rejection);
        Assert.Equal(TransmitRefusalReason.NoRadio, result.Refusal?.Reason);
        Assert.Empty(sim.Events.OfType<PlatoonOrderSent>());
    }

    // ---- Criterion 4: an order the squad cannot take ----

    [Fact]
    public void An_order_the_squad_cannot_take_is_refused_when_it_arrives_and_not_before()
    {
        var sim = TwoSquads().Build();

        var id = sim.SendOrder("jj", "s1", OffTheMap); // sending does not look at the destination
        var arrived = sim.RunUntilOrderArrives(id, TwoMinutes);

        var refused = Assert.Single(sim.Events.OfType<PlatoonOrderRefused>());
        Assert.Equal(arrived.Time, refused.Time, precision: 9);
        Assert.Equal(("s1-rj", id, "s1", OrderRejectionReason.OffTheMap), (refused.AgentId, refused.OrderId, refused.SquadId, refused.Reason));
    }

    [Fact]
    public void A_refused_order_never_takes_effect()
    {
        var sim = TwoSquads().Build();

        sim.SendOrder("jj", "s1", OffTheMap);
        sim.RunFor(TwoMinutes);

        Assert.Null(sim.Unit("s1-rj").CurrentOrder);
        Assert.All(sim.Trail("s1-rj"), at => Assert.Equal(FirstSquadAt, at));
    }

    [Fact]
    public void The_refusal_reaches_the_sender_over_the_net_with_the_orders_id_and_reason()
    {
        var sim = TwoSquads().Build();
        var id = sim.SendOrder("jj", "s1", OffTheMap);
        var refusedAt = sim.RunUntilLogged<PlatoonOrderRefused>(TwoMinutes).Time;

        sim.RunUntil(s => s.Simulation.MessagesReceivedBy("jj").Count > 0, TwoMinutes, "the answer reaches jj");

        var answer = Assert.Single(sim.Simulation.MessagesReceivedBy("jj"));
        Assert.Equal(("s1-rj", MessageKind.AdvanceReport), (answer.SenderId, answer.Kind));
        var refusal = Assert.IsType<OrderRefusal>(answer.Payload);
        Assert.Equal((id, "s1", OrderRejectionReason.OffTheMap), (refusal.OrderId, refusal.SquadId, refusal.Reason));
        Assert.True(sim.TimeSeconds >= refusedAt + SpecRadio.AdvanceReport.TotalSeconds - 1e-9, "the answer takes its time on the air");
    }

    [Fact]
    public void The_member_who_heard_the_order_sends_the_refusal_when_the_leader_has_no_radio()
    {
        var sim = TwoSquads("jj", "s1-vj").Build();

        sim.SendOrder("jj", "s1", OffTheMap);
        sim.RunUntil(s => s.Simulation.MessagesReceivedBy("jj").Count > 0, TwoMinutes, "the answer reaches jj");

        Assert.Equal("s1-vj", Assert.Single(sim.Simulation.MessagesReceivedBy("jj")).SenderId);
        Assert.Equal("s1-rj", Assert.Single(sim.Events.OfType<PlatoonOrderRefused>()).AgentId); // the leader refused it
    }

    // ---- Criterion 6: orders from a person, a scenario file or a test ----

    [Fact]
    public void An_order_given_directly_takes_effect_on_the_next_tick_without_the_net_or_an_id()
    {
        var sim = TwoSquads().Build();

        sim.Order("s1-rj", Move).Step();

        Assert.Equal(Move, sim.Unit("s1-rj").CurrentOrder);
        Assert.Empty(sim.Events.OfType<PlatoonOrderSent>());
        Assert.Empty(sim.Events.OfType<PlatoonOrderArrived>());
        Assert.Empty(sim.Events.OfType<TransmissionQueued>());
    }
}
