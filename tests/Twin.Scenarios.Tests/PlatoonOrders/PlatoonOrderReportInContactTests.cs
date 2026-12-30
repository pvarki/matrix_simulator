using Twin.Sim.Combat;
using Twin.Sim.Decisions;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.PlatoonOrders;

/// <summary>
/// What a squad leader reports about a platoon leader's order when the squad meets the enemy (backlog 0024, R1 and of R5
/// when it is sent). A squad that has halted, or holds between bounds, stands still short of its destination: that is not
/// an arrival. The rest is in <see cref="PlatoonOrderReportTests"/>.
/// <para>
/// Open ground 240 m × 400 m. The reference squad r1 stands in a row from rj at (100, 41), facing north, and jj 30 m behind
/// it; both leaders carry radios. The red fighters hold fire, and the squad's weapons never hit unless a test says so.
/// </para>
/// </summary>
public class PlatoonOrderReportInContactTests
{
    private const double OneTick = SpecV01.DtSeconds + 1e-9;
    private static readonly Vec2 LeaderAt = new(100, 41);
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(20);

    private static readonly (string Id, Vec2 At)[] WeakNear = [("red-a", new Vec2(90, 181)), ("red-b", new Vec2(110, 181))];

    private static readonly (string Id, Vec2 At)[] Strong =
    [
        ("red-a", new Vec2(70, 321)), ("red-b", new Vec2(90, 321)), ("red-c", new Vec2(110, 321)), ("red-d", new Vec2(130, 321)),
    ];

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    private static ScenarioRun Squad(
        (string Id, Vec2 At)[] reds, Func<TestMap, TestMap>? map = null, Vec2? at = null, bool hits = false,
        RulesOfEngagement rules = RulesOfEngagement.ReturnFire)
    {
        var leaderAt = at ?? LeaderAt;
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain((map ?? (m => m))(TestMap.Create(widthMeters: 240, heightMeters: 400)).Build())
            .WithFighter("jj", leaderAt - new Vec2(0, 30), Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquad(SpecSquad.Reference(), leaderAt, rules: rules, weapons: hits ? null : NeverHits)
            .WithRadio("jj").WithRadio("rj");
        foreach (var (id, redAt) in reds)
        {
            scenario.WithFighter(id, redAt, Side.Red, RulesOfEngagement.HoldFire);
        }

        return scenario.Build();
    }

    private static ScenarioRun KnowsOfAll(ScenarioRun sim, (string Id, Vec2 At)[] reds) =>
        sim.RunUntil(s => reds.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of every red fighter in sight");

    private static int TakesEffect(ScenarioRun sim, Order order)
    {
        var id = sim.SendOrder("jj", "r1", order);
        sim.RunUntilOrderArrives(id, TwoMinutes);
        sim.Step();
        return id;
    }

    /// <summary>Runs until an advance ends for <paramref name="reason"/>, and on for two minutes.</summary>
    private static AdvanceEnded RunPastTheEnd(ScenarioRun sim, AdvanceEndReason reason)
    {
        var ended = sim.RunUntilLogged<AdvanceEnded>(e => e.Reason == reason, Long, $"an advance ends: {reason}");
        sim.RunFor(TwoMinutes);
        return ended;
    }

    private static OrderReported Ended(ScenarioRun sim, int orderId) =>
        Assert.Single(sim.Events.OfType<OrderReported>(), e => e.OrderId == orderId && e.Stage != SquadStage.Starting);

    private static void ShouldHaveReported(ScenarioRun sim, int orderId, SquadStage stage, OrderEnd end, double at)
    {
        var report = Ended(sim, orderId);
        Assert.Equal((stage, end), (report.Stage, report.End));
        Assert.InRange(report.Time, at - 1e-9, at + OneTick);
    }

    // ---- A movement order that meets the enemy ----

    /// <summary>
    /// red-c walks out from behind a wall and the moving squad, holding fire, halts on it. The order still stands: once jj
    /// has the squad go on, it arrives.
    /// </summary>
    [Fact]
    public void A_squad_that_halts_on_an_enemy_reports_the_movement_order_done_only_when_it_has_gone_on_and_arrived()
    {
        var sim = Squad([("red-c", new Vec2(190, 141))], m => m.WithMound(fromX: 170, fromY: 31, toX: 174, toY: 201, height: 20),
            rules: RulesOfEngagement.HoldFire);
        var move = TakesEffect(sim, new MoveTo(new Vec2(100, 161)));
        sim.Order("red-c", new MoveTo(new Vec2(190, 300)));
        sim.RunUntilLogged<SquadHalted>(TwoMinutes);
        sim.RunFor(TwoMinutes);
        Assert.True(sim.SquadSettled("r1"), "precondition: the halted squad stands still, as one that has arrived does");
        Assert.DoesNotContain(sim.Events.OfType<OrderReported>(), e => e.Stage != SquadStage.Starting);

        TakesEffect(sim, new ResumeMovement());
        sim.RunUntilSquadSettled("r1", Long);
        var arrivedAt = sim.TimeSeconds;
        sim.RunFor(TimeSpan.FromSeconds(10));

        ShouldHaveReported(sim, move, SquadStage.Done, OrderEnd.Arrived, arrivedAt);
    }

    /// <summary>Past a strong enemy the squad goes by bounds and holds at its destination: for a movement order, that is arriving.</summary>
    [Fact]
    public void A_movement_order_carried_out_by_bounds_past_the_enemy_is_reported_as_arrived()
    {
        var sim = KnowsOfAll(Squad(Strong), Strong);
        var move = TakesEffect(sim, new MoveTo(new Vec2(150, 71)));

        var held = RunPastTheEnd(sim, AdvanceEndReason.ObjectiveHeld);

        ShouldHaveReported(sim, move, SquadStage.Done, OrderEnd.Arrived, held.Time);
    }

    /// <summary>
    /// The leader leaves the movement to strike a weak enemy on its own (0006, AW16b). When the strike is over the squad
    /// holds and waits for the platoon leader (AW4), short of where it was sent.
    /// </summary>
    [Fact]
    public void A_movement_order_the_leader_left_to_strike_is_reported_as_interrupted_when_the_enemy_is_defeated()
    {
        (string, Vec2)[] far = [("red-a", new Vec2(90, 281)), ("red-b", new Vec2(110, 281))];
        var sim = Squad(far, hits: true);
        var move = TakesEffect(sim, new MoveTo(new Vec2(100, 341)));

        var defeated = RunPastTheEnd(sim, AdvanceEndReason.EnemyDefeated);

        Assert.True(sim.Unit("rj").Position.Y < 200, "precondition: the squad holds short of its destination");
        ShouldHaveReported(sim, move, SquadStage.Interrupted, OrderEnd.EnemyDefeated, defeated.Time);
    }

    /// <summary>As above, but two more red fighters walk out from behind a wall during the strike (0006, AW7).</summary>
    [Fact]
    public void A_movement_order_the_leader_left_to_strike_is_reported_as_interrupted_when_the_enemy_turns_out_strong()
    {
        var sim = Squad([.. WeakNear, ("red-c", new Vec2(190, 141)), ("red-d", new Vec2(195, 141))],
            m => m.WithMound(fromX: 170, fromY: 81, toX: 174, toY: 201, height: 20));
        var move = TakesEffect(KnowsOfAll(sim, WeakNear), new MoveTo(new Vec2(100, 341)));
        sim.RunFor(TimeSpan.FromMinutes(1));

        sim.Order("red-c", new MoveTo(new Vec2(190, 300))).Order("red-d", new MoveTo(new Vec2(195, 300)));
        var strong = RunPastTheEnd(sim, AdvanceEndReason.EnemyStrong);

        ShouldHaveReported(sim, move, SquadStage.Interrupted, OrderEnd.EnemyStrong, strong.Time);
    }

    // ---- Other missions that end in contact ----

    [Fact]
    public void An_objective_order_that_ends_at_assault_distance_is_reported_done_with_that_end()
    {
        var sim = KnowsOfAll(Squad(WeakNear), WeakNear);
        var take = TakesEffect(sim, new TakeObjective(new Vec2(100, 181)));

        var ended = RunPastTheEnd(sim, AdvanceEndReason.AssaultDistance);

        ShouldHaveReported(sim, take, SquadStage.Done, OrderEnd.AssaultDistance, ended.Time);
    }

    /// <summary>
    /// The ground of <c>BreakContactTests</c>: a bank along y = 101 between the squad and the rally point. The squad is out
    /// of contact behind it, and then walks on to the rally point and holds there: one order, one end.
    /// </summary>
    [Fact]
    public void Breaking_contact_is_reported_done_once_when_the_contact_is_broken()
    {
        var sim = KnowsOfAll(
            Squad(Strong, m => m.WithHeights(p => Math.Max(0, 3 - (0.3 * Math.Abs(p.Y - 101)))), at: new Vec2(100, 161)), Strong);
        var order = TakesEffect(sim, new BreakContact(new Vec2(100, 41)));

        var broken = sim.RunUntilLogged<AdvanceEnded>(e => e.Reason == AdvanceEndReason.ContactBroken, Long, "contact broken");
        sim.RunUntilLogged<Arrived>(e => e.AgentId == "rj" && e.Time > broken.Time, Long, "rj at the rally point");
        sim.RunFor(TwoMinutes);

        ShouldHaveReported(sim, order, SquadStage.Done, OrderEnd.ContactBroken, broken.Time);
    }

    // ---- An order that waits, and one that a successor takes over ----

    private static readonly MoveTo North = new(new Vec2(101, 201));

    private static SquadSpec Pair => new("s1", ["command", "support"],
    [
        SpecSquad.Member("s1-rj", SquadRole.SquadLeader, "command", SpecSquad.Experienced),
        SpecSquad.Member("s1-vj", SquadRole.SecondInCommand, "support", SpecSquad.Experienced),
    ]);

    /// <summary>
    /// The layout of <see cref="PlatoonOrderWaitEdgeTests"/>: a machine gun that never hits pins s1's leader on its way to
    /// cover, so an order that arrives now waits.
    /// </summary>
    private static ScenarioRun LeaderPinned() => Scenario.ForSquad()
        .WithSquadDoctrine(SpecPlatoonOrders.Doctrine)
        .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 300)
            .Fill(TerrainClass.Building, fromX: 92, fromY: 95, toX: 96, toY: 97)
            .Build())
        .WithFighter("jj", new Vec2(301, 21), Side.Blue, RulesOfEngagement.HoldFire)
        .WithSquadPlaced(Pair, m => m.UnitId == "s1-rj" ? new Vec2(101, 101) : new Vec2(141, 101),
            rules: RulesOfEngagement.ReturnFire, weapon: SpecSuppression.NeverHits(SpecShooting.Rifle))
        .WithFighter("gun", new Vec2(71, 21), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecSuppression.MachineGun))
        .WithRadio("jj").WithRadio("s1-rj").WithRadio("s1-vj")
        .Build()
        .Order("s1-rj", new Stop()).Step()
        .Order("gun", new FireAt("s1-rj"))
        .RunUntil(s => s.Unit("s1-rj").DrillStage == ContactDrillStage.MovingToCover, TwoMinutes, "s1-rj on its way to cover");

    [Fact]
    public void An_order_that_waits_for_the_drill_is_reported_as_started_only_when_it_takes_effect()
    {
        var sim = LeaderPinned();
        var id = sim.SendOrder("jj", "s1", North);
        sim.RunUntilOrderArrives(id, TwoMinutes);
        sim.RunFor(TimeSpan.FromSeconds(20));
        Assert.DoesNotContain(sim.Events.OfType<CommandIssued>(), e => e.Command == North.ToString());
        Assert.Empty(sim.Events.OfType<OrderReported>());

        sim.Order("gun", new CeaseFire());
        var effect = sim.RunUntilLogged<CommandIssued>(e => e.Command == North.ToString(), TwoMinutes, "the order takes effect");

        Assert.Equal(new OrderReported(effect.Time, "s1-rj", id, "s1", SquadStage.Starting, null),
            Assert.Single(sim.Events.OfType<OrderReported>()));
    }

    [Fact]
    public void An_order_replaced_while_it_waits_is_never_reported()
    {
        var sim = LeaderPinned();
        sim.RunUntilOrderArrives(sim.SendOrder("jj", "s1", new Attack(North.Destination)), TwoMinutes);
        var newer = sim.SendOrder("jj", "s1", North);
        sim.RunUntilOrderArrives(newer, TwoMinutes);

        sim.Order("gun", new CeaseFire());
        sim.RunUntilLogged<CommandIssued>(e => e.Command == North.ToString(), TwoMinutes, "the newer order takes effect");

        Assert.Equal((newer, SquadStage.Starting), Assert.Single(sim.Events.OfType<OrderReported>().Select(e => (e.OrderId, e.Stage))));
    }

    /// <summary>
    /// As in <c>OrderBriefTests</c> SU2, vj has heard the leader's brief and carries on with the order after it falls. A
    /// person then stops the squad: vj tells the platoon leader which of its orders that ended.
    /// </summary>
    [Fact]
    public void The_successor_reports_on_the_order_it_carries_on_with()
    {
        var start = new Vec2(80, 101);
        var sim = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 500, heightMeters: 200).Build())
            .WithFighter("jj", new Vec2(80, 41), Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquad(SpecSquad.Reference(), start)
            .WithFighter("red", start + new Vec2(0, 5), Side.Red, RulesOfEngagement.HoldFire)
            .WithRadio("jj").WithRadio("rj").WithRadio("vj")
            .Build();
        var move = new MoveTo(new Vec2(420, 101));
        var id = TakesEffect(sim, move);
        sim.RunFor(TimeSpan.FromSeconds(5)); // vj has heard it after 1 s
        sim.RunUntilOutOfAction("rj", "red", TimeSpan.FromMinutes(10));
        sim.RunUntil(s => s.Squad("r1").LeaderId == "vj", TwoMinutes, "vj in command");
        Assert.Equal(move, sim.Unit("vj").CurrentOrder);
        Assert.DoesNotContain(sim.Events.OfType<OrderReported>(), e => e.Stage != SquadStage.Starting); // the order goes on

        sim.Order("vj", new Stop()).Step();
        var stoppedAt = sim.TimeSeconds;
        sim.RunUntil(s => s.OrderReportsTo("jj").Any(r => r.Stage != SquadStage.Starting), TwoMinutes, "the end reaches jj");

        Assert.Equal(new OrderReported(stoppedAt, "vj", id, "r1", SquadStage.Interrupted, OrderEnd.NewOrder), Ended(sim, id));
        Assert.Equal("vj", sim.OrderReportsTo("jj")[^1].LeaderId);
    }
}
