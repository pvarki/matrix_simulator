using Twin.Sim.Combat;
using Twin.Sim.Decisions;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.PlatoonOrders;

/// <summary>
/// Edge cases of a squad leader's reports about a platoon leader's order (backlog 0024), found while implementing them; the
/// main cases are in <see cref="PlatoonOrderReportTests"/> and <see cref="PlatoonOrderReportInContactTests"/>.
/// </summary>
public class PlatoonOrderReportEdgeTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(20);
    private static readonly Vec2 SquadAt = new(101, 101);
    private static readonly MoveTo Move = new(new Vec2(101, 201));

    private static readonly SquadSpec Small = new("s1", ["command", "support"],
    [
        SpecSquad.Member("rj", SquadRole.SquadLeader, "command", SpecSquad.Experienced),
        SpecSquad.Member("j1", SquadRole.Rifleman, "command", SpecSquad.Experienced),
        SpecSquad.Member("vj", SquadRole.SecondInCommand, "support", SpecSquad.Experienced),
    ]);

    /// <summary>A squad of three on open ground and jj, both with a radio, and a red fighter that holds fire.</summary>
    private static ScenarioRun OneSquad(string radio = "rj", Vec2? red = null) =>
        Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 300).Build())
            .WithFighter("jj", new Vec2(201, 21), Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquad(Small, SquadAt, rules: RulesOfEngagement.HoldFire)
            .WithFighter("red", red ?? new Vec2(381, 281), Side.Red, RulesOfEngagement.HoldFire)
            .WithRadio("jj").WithRadio(radio)
            .Build();

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    private static int TakesEffect(ScenarioRun sim, string squadId, Order order)
    {
        var id = sim.SendOrder("jj", squadId, order);
        sim.RunUntilOrderArrives(id, TwoMinutes);
        sim.Step();
        return id;
    }

    private static List<(int OrderId, SquadStage Stage, OrderEnd? End)> Said(ScenarioRun sim) =>
        [.. sim.Events.OfType<OrderReported>().Select(e => (e.OrderId, e.Stage, e.End))];

    /// <summary>An order for the leader alone is no mission for the squad, but its movement is over all the same.</summary>
    [Fact]
    public void An_order_to_fire_that_takes_the_leader_off_its_movement_interrupts_it()
    {
        var sim = OneSquad();
        var id = TakesEffect(sim, "s1", Move);
        sim.RunFor(TimeSpan.FromSeconds(20));

        sim.Order("rj", new FireAt("red")).Step();

        Assert.Equal([(id, SquadStage.Starting, null), (id, SquadStage.Interrupted, OrderEnd.NewOrder)], Said(sim));
    }

    /// <summary>ResumeMovement gives the squad no other task, so its start alone would not tell that the squad gave this one up.</summary>
    [Fact]
    public void An_objective_order_that_the_platoon_leaders_ResumeMovement_ends_is_reported_as_interrupted()
    {
        var sim = OneSquad();
        var take = TakesEffect(sim, "s1", new TakeObjective(Move.Destination));

        var resume = TakesEffect(sim, "s1", new ResumeMovement());
        sim.RunFor(TimeSpan.FromMinutes(5));

        Assert.Equal(
            [(take, SquadStage.Starting, null), (take, SquadStage.Interrupted, OrderEnd.NewOrder), (resume, SquadStage.Starting, null)],
            Said(sim));
    }

    /// <summary>The leader still makes its report, but with the squad's only radio out of use nobody hears it.</summary>
    [Fact]
    public void A_report_is_not_sent_when_nobody_in_the_squad_has_a_working_radio()
    {
        var sim = OneSquad(radio: "vj", red: new Vec2(107, 105));
        var id = TakesEffect(sim, "s1", Move);
        sim.RunUntilOutOfAction("vj", "red", TimeSpan.FromMinutes(10));
        var sentBefore = sim.Events.OfType<TransmissionQueued>().Count();

        sim.Order("rj", new Stop()).Step();

        Assert.Contains((id, SquadStage.Interrupted, OrderEnd.NewOrder), Said(sim));
        Assert.Equal(sentBefore, sim.Events.OfType<TransmissionQueued>().Count());
    }

    private static readonly (string Id, Vec2 At)[] WeakNear = [("red-a", new Vec2(90, 181)), ("red-b", new Vec2(110, 181))];

    private static readonly (string Id, Vec2 At)[] StrongFar =
    [
        ("red-a", new Vec2(70, 321)), ("red-b", new Vec2(90, 321)), ("red-c", new Vec2(110, 321)), ("red-d", new Vec2(130, 321)),
    ];

    /// <summary>
    /// The layout of <see cref="PlatoonOrderReportInContactTests"/>: the reference squad r1 in a row from rj at
    /// <paramref name="at"/>, facing north, on open ground. rj knows of every red fighter; they hold fire.
    /// </summary>
    private static ScenarioRun InContact((string Id, Vec2 At)[] reds, Vec2 at)
    {
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 400).Build())
            .WithFighter("jj", at - new Vec2(0, 30), Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquad(SpecSquad.Reference(), at, rules: RulesOfEngagement.ReturnFire, weapons: NeverHits)
            .WithRadio("jj").WithRadio("rj");
        foreach (var (id, redAt) in reds)
        {
            scenario.WithFighter(id, redAt, Side.Red, RulesOfEngagement.HoldFire);
        }

        return scenario.Build()
            .RunUntil(s => reds.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of every red fighter");
    }

    private static readonly DefendArea AreaNorth =
        new(DefenceArea.Circle(new Vec2(100, 181), 20), new ObservationSector(new Vec2(0, 1), 60));

    /// <summary>A squad that the enemy keeps from the place it is to defend does not defend it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_defence_the_squad_does_not_reach_is_reported_as_interrupted_at_assault_distance(bool area)
    {
        var sim = InContact(WeakNear, new Vec2(100, 41));
        var order = TakesEffect(sim, "r1", area ? AreaNorth : new Defend(AreaNorth.Area.Centre));

        sim.RunUntilLogged<AdvanceEnded>(e => e.Reason == AdvanceEndReason.AssaultDistance, Long, "the squad at assault distance");
        sim.RunFor(TimeSpan.FromSeconds(10));

        Assert.Equal([(order, SquadStage.Starting, null), (order, SquadStage.Interrupted, OrderEnd.AssaultDistance)], Said(sim));
    }

    /// <summary>ResumeMovement calls off the bounds toward the area, and the squad stays where it is.</summary>
    [Fact]
    public void A_defence_of_an_area_given_up_on_the_way_is_reported_as_interrupted()
    {
        var sim = InContact(WeakNear, new Vec2(100, 41));
        var order = TakesEffect(sim, "r1", AreaNorth);
        sim.RunFor(TimeSpan.FromSeconds(20));

        sim.Order("rj", new ResumeMovement()).RunFor(TwoMinutes);

        Assert.Equal([(order, SquadStage.Starting, null), (order, SquadStage.Interrupted, OrderEnd.NewOrder)], Said(sim));
    }

    /// <summary>
    /// The squad passes a strong enemy by bounds. ResumeMovement calls the bounds off and the squad has no movement to take up,
    /// so it stands still: the platoon leader has to hear of it, although it gave the order itself.
    /// </summary>
    [Fact]
    public void A_movement_order_that_the_platoon_leaders_ResumeMovement_calls_off_is_reported_as_interrupted()
    {
        var sim = InContact(StrongFar, new Vec2(100, 41));
        var move = TakesEffect(sim, "r1", new MoveTo(new Vec2(150, 71)));
        sim.RunUntil(s => SpecAdvance.Bounds(s).Count > 0, TwoMinutes, "the squad goes on by bounds");

        var resume = TakesEffect(sim, "r1", new ResumeMovement());

        Assert.Equal(
            [(move, SquadStage.Starting, null), (move, SquadStage.Interrupted, OrderEnd.NewOrder), (resume, SquadStage.Starting, null)],
            Said(sim));
    }

    /// <summary>
    /// The layout of <c>BreakContactRefinedTests</c> BC3b: the rally point lies in the enemy's sight, so the squad holds there
    /// without having broken contact.
    /// </summary>
    [Fact]
    public void Breaking_contact_that_ends_at_the_rally_point_still_in_contact_is_reported_as_interrupted()
    {
        var sim = InContact(StrongFar, new Vec2(100, 161));
        var order = TakesEffect(sim, "r1", new BreakContact(new Vec2(100, 116)));

        sim.RunUntilLogged<AdvanceEnded>(e => e.Reason == AdvanceEndReason.ObjectiveHeld, Long, "the squad holds at the rally point");
        sim.RunFor(TimeSpan.FromSeconds(10));

        Assert.Equal([(order, SquadStage.Starting, null), (order, SquadStage.Interrupted, OrderEnd.ObjectiveHeld)], Said(sim));
    }

    /// <summary>
    /// The leader's drill under fire keeps its movement order. A squad posture leaves the drill, and so the movement, alone; a
    /// squad formation ends the drill, and the movement with it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_movement_order_kept_through_the_leaders_drill_is_interrupted_only_by_an_order_that_ends_the_drill(bool formation)
    {
        var sim = Scenario.ForSquad()
            .WithSquadDoctrine(SpecPlatoonOrders.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 300).Build())
            .WithFighter("jj", new Vec2(301, 21), Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquad(Small, SquadAt, rules: RulesOfEngagement.ReturnFire, weapons: NeverHits)
            .WithFighter("gun", new Vec2(71, 21), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecSuppression.MachineGun))
            .WithRadio("jj").WithRadio("rj")
            .Build();
        var id = TakesEffect(sim, "s1", Move);
        sim.Order("gun", new FireAt("rj"));
        sim.RunUntil(s => s.Unit("rj").DrillStage == ContactDrillStage.ReturningFire, TwoMinutes, "rj returns fire");
        Assert.Equal([(id, SquadStage.Starting, null)], Said(sim)); // the drill does not end the order

        sim.Order("rj", formation ? new SetSquadFormation(SquadFormation.File) : new SetSquadPosture(Posture.Prone)).Step();

        Assert.Equal(formation ? 1 : 0, Said(sim).Count(r => r == (id, SquadStage.Interrupted, OrderEnd.NewOrder)));
        Assert.Equal(formation ? 2 : 1, Said(sim).Count);
    }

    /// <summary>
    /// The layout of <c>BreakContactTests</c> BC5: a strong enemy fires on a reconnoitring squad, and its leader breaks contact
    /// on its own. The reconnaissance is not done.
    /// </summary>
    [Fact]
    public void A_reconnaissance_that_the_leader_broke_off_is_reported_as_interrupted_when_the_contact_is_broken()
    {
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 320, heightMeters: 500)
                .WithHeights(p => Math.Max(0, 3 - (0.3 * Math.Abs(p.Y - 101)))).Build())
            .WithFighter("jj", new Vec2(100, 11), Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquad(SpecSquad.Reference(), new Vec2(100, 141), rules: RulesOfEngagement.ReturnFire, weapons: NeverHits)
            .WithRadio("jj").WithRadio("rj");
        for (var i = 0; i < 4; i++)
        {
            scenario.WithFighter($"red-{(char)('a' + i)}", new Vec2(170 + (i * 10), 261), Side.Red,
                i == 0 ? RulesOfEngagement.FreeFire : RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle));
        }

        var sim = scenario.Build();
        var order = TakesEffect(sim, "r1", new Reconnoitre(new Vec2(100, 481)));

        sim.RunUntilLogged<AdvanceEnded>(e => e.Reason == AdvanceEndReason.ContactBroken, Long, "rj breaks contact on its own");
        sim.RunFor(TimeSpan.FromSeconds(10));

        Assert.Equal([(order, SquadStage.Starting, null), (order, SquadStage.Interrupted, OrderEnd.ContactBroken)], Said(sim));
    }

    [Fact]
    public void Two_runs_with_reports_have_the_same_state_on_every_tick()
    {
        var first = OneSquad();
        var second = OneSquad();
        first.SendOrder("jj", "s1", Move);
        second.SendOrder("jj", "s1", Move);

        while (first.TimeSeconds < 200)
        {
            Assert.Equal(first.Step().Simulation.ComputeStateHash(), second.Step().Simulation.ComputeStateHash());
        }

        Assert.Equal([SquadStage.Starting, SquadStage.Done], first.OrderReportsTo("jj").Select(r => r.Stage));
    }
}
