using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Decisions;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Sim.Squads;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.PlatoonOrders;

/// <summary>
/// A platoon leader's order waits at the squad for a drill under fire (backlog 0025, criteria 7 to 11). It takes effect
/// when no member of the squad is in the drill before <see cref="ContactDrillStage.ReturningFire"/>, lapses at its time
/// limit, and is replaced, inherited or cancelled as the backlog says. The order's trip to the squad is in
/// <see cref="PlatoonOrderTripTests"/>.
/// <para>
/// Squad s1 stands in a row facing south: its leader rj, rifleman j1 and second-in-command vj, 20 m apart, each beside a
/// building it can take cover behind. A red machine gun that never hits fires at one of them. That fighter goes into the
/// drill and stays pinned on its way to cover (<see cref="ContactDrillStage.MovingToCover"/>) for as long as the gun fires;
/// the others are too far from the line of fire to be in the drill. A test ends the drill by ceasing the fire. Blue's
/// rifles never hit either. The squad starts with a <see cref="Stop"/>, so its leader does not strike on its own.
/// </para>
/// </summary>
public class PlatoonOrderWaitTests
{
    private const string Leader = "s1-rj";
    private const string Rifleman = "s1-j1";
    private const string Second = "s1-vj";

    private static readonly SortedDictionary<string, Vec2> Places = new(StringComparer.Ordinal)
    {
        [Leader] = new Vec2(101, 101),
        [Rifleman] = new Vec2(121, 101),
        [Second] = new Vec2(141, 101),
    };

    // Where the machine gun that pins a fighter stands. No own fighter may be within 30° of a shooter's line of fire.
    private static readonly SortedDictionary<string, Vec2> GunAgainst = new(StringComparer.Ordinal)
    {
        [Leader] = new Vec2(71, 21),
        [Rifleman] = new Vec2(121, 21),
    };

    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan HalfAMinute = TimeSpan.FromSeconds(30);

    private static readonly MoveTo Move = new(new Vec2(101, 201));
    private static readonly MoveTo OtherMove = new(new Vec2(61, 201));
    private static readonly MoveTo OffTheMap = new(new Vec2(101, 9000));
    private static readonly Attack Assault = new(new Vec2(101, 201));
    private static readonly SetSquadPosture Crouch = new(Posture.Crouching);

    private static readonly SortedDictionary<string, Order> Orders = new(StringComparer.Ordinal)
    {
        [nameof(MoveTo)] = OtherMove,
        [nameof(Stop)] = new Stop(),
        [nameof(ResumeMovement)] = new ResumeMovement(),
        [nameof(SetSquadPosture)] = Crouch,
        [nameof(SetSquadFormation)] = new SetSquadFormation(SquadFormation.Wedge),
    };

    private static readonly SquadSpec Squad = new("s1", ["command", "support"],
    [
        SpecSquad.Member(Leader, SquadRole.SquadLeader, "command", SpecSquad.Experienced),
        SpecSquad.Member(Rifleman, SquadRole.Rifleman, "command", SpecSquad.Experienced),
        SpecSquad.Member(Second, SquadRole.SecondInCommand, "support", SpecSquad.Experienced),
    ]);

    private static string Gun(string target) => $"gun-{target}";

    /// <summary>The squad under fire, <paramref name="pinned"/> on the way to cover. The radios are jj's and the leader's.</summary>
    private static ScenarioRun UnderFire(params string[] pinned) => UnderFire(pinned, [Leader]);

    private static ScenarioRun UnderFire(string[] pinned, string[] radios, TimeSpan? waitLimit = null, Vec2? rifleAt = null)
    {
        var map = TestMap.Create(widthMeters: 400, heightMeters: 300);
        foreach (var at in Places.Values)
        {
            map.Fill(TerrainClass.Building, fromX: at.X - 9, fromY: at.Y - 6, toX: at.X - 5, toY: at.Y - 4);
        }

        var scenario = Scenario.ForSquad()
            .WithSquadDoctrine(SpecPlatoonOrders.WithWaitLimit(waitLimit ?? SpecPlatoonOrders.WaitLimit))
            .WithTerrain(map.Build())
            .WithFighter("jj", new Vec2(301, 21), Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquadPlaced(Squad, m => Places[m.UnitId], rules: RulesOfEngagement.ReturnFire,
                weapon: SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithRadio("jj");
        foreach (var carrier in radios)
        {
            scenario.WithRadio(carrier);
        }

        foreach (var target in pinned)
        {
            scenario.WithFighter(Gun(target), GunAgainst[target], Side.Red, RulesOfEngagement.HoldFire,
                SpecSuppression.NeverHits(SpecSuppression.MachineGun));
        }

        if (rifleAt is { } rifle)
        {
            // This one hits nearly always, so its target falls before it can crawl out of sight.
            scenario.WithFighter("rifle", rifle, Side.Red, RulesOfEngagement.HoldFire,
                SpecShooting.Rifle with { HitProbabilityAtZero = 1, HitFalloffMeters = 10_000 });
        }

        var sim = scenario.Build().Order(Leader, new Stop()).Step();
        foreach (var target in pinned)
        {
            sim.Order(Gun(target), new FireAt(target));
        }

        return sim.RunUntil(
            s => pinned.All(id => s.Unit(id).DrillStage == ContactDrillStage.MovingToCover), TwoMinutes, "pinned on the way to cover");
    }

    private static bool DrillGoesOn(ScenarioRun sim) => Squad.Members.Any(m => sim.Unit(m.UnitId).DrillStage is
        ContactDrillStage.SnapShots or ContactDrillStage.MovingToCover or ContactDrillStage.MovingToFiringPosition);

    /// <summary>jj sends the order and it arrives while the drill goes on.</summary>
    private static PlatoonOrderArrived ArrivesInTheDrill(ScenarioRun sim, Order order)
    {
        var arrived = sim.RunUntilOrderArrives(sim.SendOrder("jj", "s1", order), TwoMinutes);
        Assert.True(DrillGoesOn(sim), "the order should arrive during the drill");
        return arrived;
    }

    /// <summary>The fire on <paramref name="id"/> ends; runs until it is at its firing position and returns when that was.</summary>
    private static double DrillEnds(ScenarioRun sim, string id)
    {
        var from = sim.TimeSeconds;
        sim.Order(Gun(id), new CeaseFire());
        return sim.RunUntilLogged<ContactDrillStageChanged>(
            e => e.Time >= from && e.AgentId == id && e.Stage == ContactDrillStage.ReturningFire, TwoMinutes, $"{id} returns fire").Time;
    }

    /// <summary>The squad commands with which <paramref name="order"/> took effect: its leader gives it to the squad.</summary>
    private static List<CommandIssued> TookEffect(ScenarioRun sim, Order order) =>
        sim.Events.OfType<CommandIssued>().Where(e => e.SquadId == "s1" && e.Command == order.ToString()).ToList();

    private static bool LeadersDrillEndedAt(ScenarioRun sim, double from, double to) =>
        sim.Events.OfType<ContactDrillStageChanged>().Any(
            e => e.AgentId == Leader && e.Stage == ContactDrillStage.None && e.Time >= from && e.Time <= to);

    private static OrderLapse LapseToldTo(ScenarioRun sim, string id)
    {
        sim.RunUntil(s => s.Simulation.MessagesReceivedBy(id).Count > 0, TwoMinutes, $"the lapse reaches {id}");
        var message = Assert.Single(sim.Simulation.MessagesReceivedBy(id));
        Assert.Equal(MessageKind.AdvanceReport, message.Kind);
        return Assert.IsType<OrderLapse>(message.Payload);
    }

    // ---- Criterion 7: the order waits until every unit it reaches returns fire or is out of the drill ----

    [Theory]
    [InlineData(Leader)]
    [InlineData(Rifleman)]
    public void An_order_does_nothing_while_a_member_of_the_squad_is_on_its_way_to_cover(string pinned)
    {
        var sim = UnderFire(pinned);
        ArrivesInTheDrill(sim, Move);

        sim.RunFor(HalfAMinute);

        Assert.Equal(ContactDrillStage.MovingToCover, sim.Unit(pinned).DrillStage); // the order did not end the drill
        Assert.Empty(TookEffect(sim, Move));
        Assert.Null(sim.Unit(Leader).CurrentOrder);
    }

    [Theory]
    [InlineData(Leader)]
    [InlineData(Rifleman)]
    public void A_waiting_order_takes_effect_on_the_tick_after_the_member_returns_fire(string pinned)
    {
        var sim = UnderFire(pinned);
        ArrivesInTheDrill(sim, Move);

        var drillOver = DrillEnds(sim, pinned);
        sim.Step();

        Assert.Equal(drillOver + SpecV01.DtSeconds, Assert.Single(TookEffect(sim, Move)).Time, precision: 9);
        Assert.Equal(Move, sim.Unit(Leader).CurrentOrder);
    }

    [Fact]
    public void A_waiting_order_takes_effect_when_the_member_is_out_of_the_drill()
    {
        var sim = UnderFire(Rifleman);
        ArrivesInTheDrill(sim, Move);

        sim.Order(Rifleman, new CeaseFire()).Step(2); // an order to the member itself ends its drill (P2), then the wait ends

        Assert.Equal(ContactDrillStage.None, sim.Unit(Rifleman).DrillStage);
        Assert.Single(TookEffect(sim, Move));
    }

    [Fact]
    public void An_order_waits_for_the_last_member_in_the_drill()
    {
        var sim = UnderFire(Leader, Rifleman);
        ArrivesInTheDrill(sim, Move);

        DrillEnds(sim, Leader);
        sim.RunFor(TimeSpan.FromSeconds(5));
        Assert.Empty(TookEffect(sim, Move));

        DrillEnds(sim, Rifleman);
        sim.Step();
        Assert.Single(TookEffect(sim, Move));
    }

    /// <summary>Given through Issue, a squad posture is taken during the drill (P2); from the platoon leader it waits too.</summary>
    [Fact]
    public void A_squad_posture_from_the_platoon_leader_waits_like_any_other_order()
    {
        var sim = UnderFire(Rifleman);
        ArrivesInTheDrill(sim, Crouch);
        sim.RunFor(TimeSpan.FromSeconds(5));
        Assert.Empty(TookEffect(sim, Crouch));

        DrillEnds(sim, Rifleman);
        sim.Step();

        Assert.Single(TookEffect(sim, Crouch));
    }

    [Fact]
    public void An_order_that_arrives_when_the_drill_has_come_to_returning_fire_does_not_wait()
    {
        var sim = UnderFire(Leader);
        DrillEnds(sim, Leader);

        var arrived = sim.RunUntilOrderArrives(sim.SendOrder("jj", "s1", Move), TwoMinutes);
        Assert.Equal(ContactDrillStage.ReturningFire, sim.Unit(Leader).DrillStage);
        sim.Step();

        Assert.Equal(arrived.Time + SpecV01.DtSeconds, Assert.Single(TookEffect(sim, Move)).Time, precision: 9);
    }

    [Fact]
    public void The_same_order_given_directly_ends_the_drill_at_once()
    {
        var sim = UnderFire(Leader);

        sim.Order(Leader, Move).Step();

        Assert.Equal(ContactDrillStage.None, sim.Unit(Leader).DrillStage);
        Assert.Equal(Move, sim.Unit(Leader).CurrentOrder);
    }

    [Fact]
    public void An_order_the_squad_cannot_take_is_refused_on_arrival_and_does_not_wait()
    {
        var sim = UnderFire(Leader);

        var arrived = ArrivesInTheDrill(sim, OffTheMap);

        var refused = Assert.Single(sim.Events.OfType<PlatoonOrderRefused>());
        Assert.Equal((arrived.OrderId, arrived.Time), (refused.OrderId, refused.Time));
    }

    // ---- Criterion 8: the time limit ----

    [Theory]
    [InlineData(30)]
    [InlineData(120)]
    public void An_order_still_waiting_at_its_time_limit_lapses(double limitSeconds)
    {
        var sim = UnderFire([Leader], [Leader], TimeSpan.FromSeconds(limitSeconds));
        var arrived = ArrivesInTheDrill(sim, Move);

        var lapsed = sim.RunUntilLogged<PlatoonOrderLapsed>(FiveMinutes);

        Assert.Equal(arrived.Time + limitSeconds, lapsed.Time, precision: 9);
        Assert.Equal((Leader, arrived.OrderId, "s1", OrderLapseReason.WaitTimedOut), (lapsed.AgentId, lapsed.OrderId, lapsed.SquadId, lapsed.Reason));
    }

    [Fact]
    public void A_lapsed_order_never_takes_effect()
    {
        var sim = UnderFire(Rifleman);
        ArrivesInTheDrill(sim, Move);
        sim.RunUntilLogged<PlatoonOrderLapsed>(FiveMinutes);

        DrillEnds(sim, Rifleman);
        sim.RunFor(HalfAMinute);

        Assert.Empty(TookEffect(sim, Move));
        Assert.Null(sim.Unit(Leader).CurrentOrder);
    }

    [Theory]
    [InlineData(Leader)]
    [InlineData(Second)] // the leader has no radio: a member who has one speaks for the squad
    public void The_platoon_leader_hears_over_the_net_which_order_lapsed_and_why(string carrier)
    {
        var sim = UnderFire([Leader], [carrier]);
        var arrived = ArrivesInTheDrill(sim, Move);
        var lapsed = sim.RunUntilLogged<PlatoonOrderLapsed>(FiveMinutes);

        var told = LapseToldTo(sim, "jj");

        Assert.Equal((arrived.OrderId, "s1", OrderLapseReason.WaitTimedOut), (told.OrderId, told.SquadId, told.Reason));
        Assert.Equal(carrier, Assert.Single(sim.Simulation.MessagesReceivedBy("jj")).SenderId);
        Assert.True(sim.TimeSeconds >= lapsed.Time + SpecRadio.AdvanceReport.TotalSeconds - 1e-9, "the message takes its time on the air");
    }

    [Fact]
    public void The_platoon_leader_is_not_told_when_no_one_in_the_squad_has_a_working_radio()
    {
        var sim = UnderFire([Leader], [Second], rifleAt: new Vec2(151, 81));
        ArrivesInTheDrill(sim, Move);
        sim.RunUntilOutOfAction(Second, "rifle", SpecPlatoonOrders.WaitLimit); // the only radio falls with its carrier

        sim.RunUntilLogged<PlatoonOrderLapsed>(FiveMinutes);
        sim.RunFor(HalfAMinute);

        Assert.Empty(sim.Simulation.MessagesReceivedBy("jj"));
    }

    // ---- Criterion 9: what replaces a waiting order (ResumeMovement: PlatoonOrderResumeTests) ----

    [Fact]
    public void A_newer_mission_order_replaces_a_waiting_mission_order()
    {
        var sim = UnderFire(Rifleman);
        ArrivesInTheDrill(sim, Move);
        ArrivesInTheDrill(sim, OtherMove);

        DrillEnds(sim, Rifleman);
        sim.Step();
        Assert.Single(TookEffect(sim, OtherMove));
        sim.RunFor(HalfAMinute);

        Assert.Empty(TookEffect(sim, Move));
    }

    [Fact]
    public void A_stop_replaces_a_waiting_attack()
    {
        var sim = UnderFire(Leader);
        ArrivesInTheDrill(sim, Assault);
        ArrivesInTheDrill(sim, new Stop());

        var drillOver = DrillEnds(sim, Leader);
        sim.RunFor(HalfAMinute);

        Assert.True(LeadersDrillEndedAt(sim, drillOver, drillOver + SpecV01.DtSeconds), "the stop took effect once the drill was over");
        Assert.Empty(TookEffect(sim, Assault));
    }

    [Theory]
    [InlineData(nameof(SetSquadPosture))]
    [InlineData(nameof(SetSquadFormation))]
    public void A_squad_posture_or_formation_does_not_replace_a_waiting_attack(string later)
    {
        var sim = UnderFire(Rifleman);
        ArrivesInTheDrill(sim, Assault);
        ArrivesInTheDrill(sim, Orders[later]);

        DrillEnds(sim, Rifleman);
        sim.Step();

        Assert.Single(TookEffect(sim, Assault));
        Assert.Empty(sim.Events.OfType<PlatoonOrderLapsed>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Orders_that_wait_together_take_effect_in_the_order_they_arrived(bool attackFirst)
    {
        Order[] orders = attackFirst ? [Assault, Crouch] : [Crouch, Assault];
        var sim = UnderFire(Rifleman);
        ArrivesInTheDrill(sim, orders[0]);
        ArrivesInTheDrill(sim, orders[1]);

        DrillEnds(sim, Rifleman);
        sim.Step();

        var (first, second) = (Assert.Single(TookEffect(sim, orders[0])), Assert.Single(TookEffect(sim, orders[1])));
        Assert.Equal(first.Time, second.Time);
        Assert.True(first.CommandId < second.CommandId, "the order that arrived first takes effect first");
    }

    [Fact]
    public void A_refused_mission_order_does_not_replace_a_waiting_one()
    {
        var sim = UnderFire(Rifleman);
        ArrivesInTheDrill(sim, Move);
        ArrivesInTheDrill(sim, OffTheMap);

        DrillEnds(sim, Rifleman);
        sim.Step();

        Assert.Single(TookEffect(sim, Move));
    }

    // ---- Criterion 10: the squad leader falls while an order waits ----

    private static readonly Vec2 RifleAgainstTheLeader = new(51, 131);
    private static readonly Vec2 RifleAgainstTheLeaderBesideTheOtherGun = new(41, 121);

    [Fact]
    public void The_successor_carries_out_a_waiting_order_once_it_has_taken_command()
    {
        // Only the leader is in the drill: when it falls the drill is over, but nobody leads the squad yet.
        var sim = UnderFire([Leader], [Leader, Second], rifleAt: RifleAgainstTheLeader);
        ArrivesInTheDrill(sim, Move);
        sim.RunUntilOutOfAction(Leader, "rifle", SpecPlatoonOrders.WaitLimit);

        var tookCommand = sim.RunUntilLogged<LeaderChanged>(HalfAMinute);
        Assert.Empty(TookEffect(sim, Move));
        sim.Step();

        var effect = Assert.Single(TookEffect(sim, Move));
        Assert.Equal((Second, Second), (tookCommand.AgentId, effect.AgentId));
        Assert.Equal(tookCommand.Time + SpecV01.DtSeconds, effect.Time, precision: 9);
        Assert.Single(sim.Events.OfType<PlatoonOrderSent>()); // nobody asked for it again
        Assert.Single(sim.Events.OfType<TransmissionQueued>(), e => e.AgentId == Second); // only its report that it starts (0024)
        Assert.Equal((Second, SquadStage.Starting), Assert.Single(sim.Events.OfType<OrderReported>().Select(e => (e.AgentId, e.Stage))));
    }

    [Fact]
    public void An_order_goes_on_waiting_under_the_successor_while_the_drill_goes_on()
    {
        var sim = UnderFire([Rifleman], [Leader, Second], rifleAt: RifleAgainstTheLeaderBesideTheOtherGun);
        ArrivesInTheDrill(sim, Move);
        sim.RunUntilOutOfAction(Leader, "rifle", SpecPlatoonOrders.WaitLimit);
        sim.RunUntilLogged<LeaderChanged>(HalfAMinute);
        sim.Step();
        Assert.True(DrillGoesOn(sim), "j1 should still be pinned");
        Assert.Empty(TookEffect(sim, Move));

        DrillEnds(sim, Rifleman);
        sim.Step();

        Assert.Equal(Second, Assert.Single(TookEffect(sim, Move)).AgentId);
    }

    [Fact]
    public void The_time_limit_runs_from_the_orders_arrival_also_under_the_successor()
    {
        var sim = UnderFire([Rifleman], [Leader, Second], rifleAt: RifleAgainstTheLeaderBesideTheOtherGun);
        var arrived = ArrivesInTheDrill(sim, Move);
        sim.RunUntilOutOfAction(Leader, "rifle", SpecPlatoonOrders.WaitLimit);

        var lapsed = sim.RunUntilLogged<PlatoonOrderLapsed>(FiveMinutes);

        Assert.Equal(arrived.Time + SpecPlatoonOrders.WaitLimit.TotalSeconds, lapsed.Time, precision: 9);
        Assert.Equal(Second, lapsed.AgentId);
    }

    /// <summary>The corridor starts at the leader; the successor, 40 m to the side, stands outside it.</summary>
    [Fact]
    public void A_waiting_order_is_validated_again_against_the_successor_when_it_would_take_effect()
    {
        var corridor = new MoveThroughCorridor(new Corridor(
            [Places[Leader], new Vec2(101, 201)], 20, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: []));
        var sim = UnderFire([Leader], [Leader, Second], rifleAt: RifleAgainstTheLeader);
        var arrived = ArrivesInTheDrill(sim, corridor);
        Assert.Empty(sim.Events.OfType<PlatoonOrderRefused>()); // the leader can take it
        sim.RunUntilOutOfAction(Leader, "rifle", SpecPlatoonOrders.WaitLimit);

        var refused = sim.RunUntilLogged<PlatoonOrderRefused>(TwoMinutes);

        Assert.Equal((Second, arrived.OrderId, OrderRejectionReason.OutsideCorridor), (refused.AgentId, refused.OrderId, refused.Reason));
        Assert.Null(sim.Unit(Second).CurrentOrder);
    }

    // ---- Criterion 11: an order from a person during the wait ----

    [Theory]
    [InlineData(nameof(MoveTo))]
    [InlineData(nameof(Stop))]
    [InlineData(nameof(ResumeMovement))]
    public void A_persons_order_takes_effect_at_once_and_cancels_the_waiting_order(string given)
    {
        var sim = UnderFire(Leader);
        var arrived = ArrivesInTheDrill(sim, Assault);

        var givenAt = sim.TimeSeconds;
        sim.Order(Leader, Orders[given]).Step();
        var tookEffectAt = sim.TimeSeconds;
        sim.RunFor(HalfAMinute);

        Assert.True(LeadersDrillEndedAt(sim, givenAt, tookEffectAt), "the person's order ends the drill at once");
        var lapsed = Assert.Single(sim.Events.OfType<PlatoonOrderLapsed>());
        Assert.InRange(lapsed.Time, givenAt, tookEffectAt);
        Assert.Equal((Leader, arrived.OrderId, "s1", OrderLapseReason.CancelledByPerson), (lapsed.AgentId, lapsed.OrderId, lapsed.SquadId, lapsed.Reason));
        Assert.Empty(TookEffect(sim, Assault));
    }

    [Fact]
    public void The_platoon_leader_hears_that_a_person_cancelled_its_order()
    {
        var sim = UnderFire(Leader);
        var arrived = ArrivesInTheDrill(sim, Assault);
        sim.Order(Leader, OtherMove);

        var told = LapseToldTo(sim, "jj");

        Assert.Equal((arrived.OrderId, "s1", OrderLapseReason.CancelledByPerson), (told.OrderId, told.SquadId, told.Reason));
    }

    [Fact]
    public void A_persons_mission_order_cancels_every_waiting_order()
    {
        var sim = UnderFire(Leader);
        var attack = ArrivesInTheDrill(sim, Assault);
        var posture = ArrivesInTheDrill(sim, Crouch);

        sim.Order(Leader, OtherMove).RunFor(HalfAMinute);

        Assert.Equal([attack.OrderId, posture.OrderId], sim.Events.OfType<PlatoonOrderLapsed>().Select(e => e.OrderId));
        Assert.Empty(TookEffect(sim, Assault));
        Assert.Empty(TookEffect(sim, Crouch));
    }

    [Fact]
    public void A_persons_squad_posture_leaves_the_order_waiting()
    {
        var sim = UnderFire(Leader);
        ArrivesInTheDrill(sim, Assault);

        sim.Order(Leader, Crouch).Step();
        Assert.Single(TookEffect(sim, Crouch)); // taken during the drill (P2)
        Assert.Empty(TookEffect(sim, Assault));
        DrillEnds(sim, Leader);
        sim.Step();

        Assert.Empty(sim.Events.OfType<PlatoonOrderLapsed>());
        Assert.Single(TookEffect(sim, Assault));
    }

    // ---- The log (ADR 0014) ----

    [Fact]
    public void A_lapsed_order_survives_a_round_trip_through_the_log()
    {
        var sim = UnderFire(Leader);
        ArrivesInTheDrill(sim, Assault);
        sim.Order(Leader, OtherMove).Step();

        var text = EventLog.ToJsonLines(sim.Events);

        Assert.Contains(nameof(PlatoonOrderLapsed), text, StringComparison.Ordinal);
        Assert.Equal(text, EventLog.ToJsonLines(EventLog.FromJsonLines(text)));
    }
}
