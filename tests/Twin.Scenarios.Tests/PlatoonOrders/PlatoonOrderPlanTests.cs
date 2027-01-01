using Twin.Sim.Combat;
using Twin.Sim.Decisions.Planning;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.PlatoonOrders;

/// <summary>
/// A plan of platoon orders (backlog 0025, criterion 5): a step of the planner engine (0023) holds an order for a squad, and
/// a scripted platoon leader carries out a plan built by hand, over the radio net.
/// <para>
/// The platoon leader jj stands south of two squads on open ground, 200 m apart, with no enemy. The plan:
/// 1. s1 moves up to its position. 2. s2 moves to its waiting place, once s1 has its order. 3. s2 moves on to the line, once
/// both are where they were sent.
/// </para>
/// </summary>
public class PlatoonOrderPlanTests
{
    private const double AtPlaceMeters = 1;
    private static readonly Vec2 Position = new(101, 161);
    private static readonly Vec2 WaitingPlace = new(301, 131);
    private static readonly Vec2 Line = new(301, 201);
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);

    private static readonly PlanTask Support = PlanTask.Of("support", "s1");
    private static readonly PlanTask Approach = PlanTask.Of("approach", "s2");
    private static readonly PlanTask Close = PlanTask.Of("close", "s2");

    private static readonly IReadOnlyList<PlanStep<PlatoonOrder>> HandBuiltPlan = PlanWith(Position, WaitingPlace);

    private static IReadOnlyList<PlanStep<PlatoonOrder>> PlanWith(Vec2 position, Vec2 waitingPlace) =>
    [
        new(1, Support, new PlatoonOrder("s1", new MoveTo(position)), []),
        new(2, Approach, new PlatoonOrder("s2", new MoveTo(waitingPlace)), [StepCondition.Active(1)]),
        new(3, Close, new PlatoonOrder("s2", new MoveTo(Line)), [StepCondition.Done(1), StepCondition.Done(2)]),
    ];

    private static SquadSpec Pair(string id) => new(id, ["command", "support"],
    [
        SpecSquad.Member($"{id}-rj", SquadRole.SquadLeader, "command", SpecSquad.Experienced),
        SpecSquad.Member($"{id}-vj", SquadRole.SecondInCommand, "support", SpecSquad.Experienced),
    ]);

    private static ScenarioRun TwoSquads() => Scenario.ForSquad()
        .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 300).Build())
        .WithFighter("jj", new Vec2(201, 21), Side.Blue, RulesOfEngagement.HoldFire)
        .WithSquad(Pair("s1"), new Vec2(101, 101))
        .WithSquad(Pair("s2"), new Vec2(301, 101))
        .WithRadio("jj").WithRadio("s1-rj").WithRadio("s2-rj")
        .Build();

    private static double MetersFrom(ScenarioRun sim, string unitId, Vec2 place) =>
        sim.Unit(unitId).Position.Xy.DistanceTo(place);

    [Fact]
    public void The_planner_gives_the_hand_built_plan_with_a_platoon_order_in_each_step()
    {
        var domain = new PlanningDomain<PlatoonOrder>(
            [
                new("support", t => new PlatoonOrder(t.Arguments[0], new MoveTo(Position))),
                new("approach", t => new PlatoonOrder(t.Arguments[0], new MoveTo(WaitingPlace))),
                new("close", t => new PlatoonOrder(t.Arguments[0], new MoveTo(Line))),
            ],
            [
                new Method("attack", "support-and-close", (_, _) => MethodOutcome.Subtasks(
                    Subtask.Of(Support),
                    Subtask.Of(Approach).StartWhen(StartCondition.Active(0)),
                    Subtask.Of(Close).StartWhen(StartCondition.Done(0), StartCondition.Done(1)))),
            ]);

        var plan = Planner.Plan(domain, new PlanningState([]), PlanTask.Of("attack", "E"), SearchLimits.Unlimited);

        Assert.Equal(HandBuiltPlan.Select(s => (s.Number, s.Task, s.Action)), plan.Steps.Select(s => (s.Number, s.Task, s.Action)));
        Assert.Equal(HandBuiltPlan.Select(s => s.StartWhen), plan.Steps.Select(s => s.StartWhen));
    }

    [Fact]
    public void A_scripted_leader_carries_out_a_plan_of_platoon_orders()
    {
        var sim = TwoSquads();

        new ScriptedPlanLeader(sim, "jj", HandBuiltPlan).RunUntilPlanDone(TenMinutes);

        Assert.InRange(MetersFrom(sim, "s1-rj", Position), 0, AtPlaceMeters);
        Assert.InRange(MetersFrom(sim, "s2-rj", Line), 0, AtPlaceMeters);
        Assert.Equal(["s1", "s2", "s2"], sim.Events.OfType<PlatoonOrderSent>().Select(e => e.SquadId));
        Assert.All(sim.Events.OfType<PlatoonOrderSent>(), e => Assert.Equal("jj", e.AgentId));
    }

    [Fact]
    public void A_step_that_waits_for_an_active_step_starts_while_that_step_goes_on()
    {
        var sim = TwoSquads();

        new ScriptedPlanLeader(sim, "jj", HandBuiltPlan).RunUntilSent(2, TenMinutes);

        Assert.Equal("s1", Assert.Single(sim.Events.OfType<PlatoonOrderArrived>()).SquadId);
        sim.RunUntilLogged<PlatoonOrderArrived>(e => e.SquadId == "s2", TenMinutes);
        Assert.InRange(MetersFrom(sim, "s1-rj", Position), 10, 59); // it started 60 m away: still on its way
    }

    /// <summary>In the first case s1 is the last to arrive, in the second s2: the step waits for both.</summary>
    [Theory]
    [InlineData(161, 131)]
    [InlineData(111, 171)]
    public void A_step_that_waits_for_done_steps_starts_when_both_squads_are_where_they_were_sent(double positionY, double waitingPlaceY)
    {
        var position = Position with { Y = positionY };
        var waitingPlace = WaitingPlace with { Y = waitingPlaceY };
        var sim = TwoSquads();

        new ScriptedPlanLeader(sim, "jj", PlanWith(position, waitingPlace)).RunUntilSent(3, TenMinutes);

        Assert.InRange(MetersFrom(sim, "s1-rj", position), 0, AtPlaceMeters);
        Assert.InRange(MetersFrom(sim, "s2-rj", waitingPlace), 0, AtPlaceMeters);
    }

    /// <summary>The scripted leader itself: a squad that refuses its order stands still, which must not count as done.</summary>
    [Fact]
    public void A_refused_order_fails_the_run_instead_of_counting_as_done()
    {
        var leader = new ScriptedPlanLeader(TwoSquads(), "jj", PlanWith(new Vec2(101, 9000), WaitingPlace));

        var failure = Assert.Throws<ScenarioAssertionException>(() => leader.RunUntilPlanDone(TenMinutes));

        Assert.Contains(nameof(OrderRejectionReason.OffTheMap), failure.Message, StringComparison.Ordinal);
    }

    /// <summary>As above for an order that never took effect: s1's leader is pinned on its way to cover past the time limit.</summary>
    [Fact]
    public void A_lapsed_order_fails_the_run_instead_of_counting_as_done()
    {
        var sim = Scenario.ForSquad()
            .WithSquadDoctrine(SpecPlatoonOrders.WithWaitLimit(TimeSpan.FromSeconds(20)))
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 300)
                .Fill(TerrainClass.Building, fromX: 92, fromY: 95, toX: 96, toY: 97)
                .Build())
            .WithFighter("jj", new Vec2(201, 21), Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquadPlaced(Pair("s1"), m => m.UnitId == "s1-rj" ? new Vec2(101, 101) : new Vec2(141, 101),
                rules: RulesOfEngagement.ReturnFire, weapon: SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithSquad(Pair("s2"), new Vec2(301, 101))
            .WithFighter("gun", new Vec2(71, 21), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecSuppression.MachineGun))
            .WithRadio("jj").WithRadio("s1-rj").WithRadio("s2-rj")
            .Build()
            .Order("s1-rj", new Stop()).Step()
            .Order("gun", new FireAt("s1-rj"))
            .RunUntil(s => s.Unit("s1-rj").DrillStage == ContactDrillStage.MovingToCover, TenMinutes, "s1-rj on its way to cover");
        var leader = new ScriptedPlanLeader(sim, "jj", [HandBuiltPlan[0]]);

        var failure = Assert.Throws<ScenarioAssertionException>(() => leader.RunUntilPlanDone(TenMinutes));

        Assert.Contains(nameof(OrderLapseReason.WaitTimedOut), failure.Message, StringComparison.Ordinal);
    }
}
