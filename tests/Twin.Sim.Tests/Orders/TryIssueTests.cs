using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Sim.Tests.Orders;

/// <summary>
/// <see cref="Simulation.TryIssue"/> (ADR 0020 step 1): an invalid order comes back as an <see cref="OrderRejection"/>
/// with a reason instead of an exception, and is logged as <see cref="OrderRejected"/>. A valid order is queued exactly
/// as <see cref="Simulation.Issue"/> queues it. <see cref="Simulation.Issue"/> throws and logs nothing; its exception
/// carries the same reason. The event names the order by its type only: a record's text depends on the culture and on
/// property names (review of PR B, 2026-12-17).
/// </summary>
public class TryIssueTests
{
    /// <summary>
    /// A 100 m × 60 m raster map with water at its east end; the reference squad (leader "rj") at (21, 21), a red fighter
    /// "red" in no squad at (21, 41) and "walker", a unit that neither fights nor has a movement profile, at (50, 30).
    /// </summary>
    private static ScenarioRun World() => Scenario.ForSquad()
        .WithTerrain(TestMap.Create(widthMeters: 100, heightMeters: 60).Fill(TerrainClass.Water, 80, 30, 100, 50).Build())
        .WithSquad(SpecSquad.Reference(), new Vec2(21, 21))
        .WithFighter("red", new Vec2(21, 41), Side.Red, RulesOfEngagement.HoldFire)
        .WithUnit("walker", new Vec2(50, 30))
        .Build();

    /// <summary>A red fighter at (10, 10) on a 1 km raster map is ordered to defend <paramref name="area"/>, facing north.</summary>
    private static OrderRejection? DefendFromTheCorner(DefenceArea area)
    {
        var sim = Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 1000, heightMeters: 1000).Build())
            .WithFighter("red", new Vec2(10, 10), Side.Red, RulesOfEngagement.HoldFire)
            .Build();

        return sim.Simulation.TryIssue("red", new DefendPosition(area, new ObservationSector(new Vec2(0, 1), 90)));
    }

    private static Corridor CorridorAlong(params Vec2[] centerline) =>
        new(centerline, Width: 10, SoftMargin: 2, SoftPenalty: 1, HardBoundaries: []);

    /// <summary>One case per reason: the scenario, the unit and an order the validator rejects for that reason.</summary>
    private static readonly SortedDictionary<OrderRejectionReason, (Func<ScenarioRun> Arrange, string UnitId, Order Order)> Cases =
        new()
        {
            [OrderRejectionReason.NotIssuable] = (World, "rj", new DeployAtForestEdge()),
            [OrderRejectionReason.UnknownUnit] = (World, "nobody", new MoveTo(new Vec2(30, 30))),
            [OrderRejectionReason.OutOfAction] = (
                () =>
                {
                    var sim = World();
                    sim.Unit("red").Health = Health.OutOfAction;
                    return sim;
                },
                "red", new MoveTo(new Vec2(30, 30))),
            [OrderRejectionReason.NotAFighter] = (World, "walker", new SetPosture(Posture.Prone)),
            [OrderRejectionReason.NotASquadLeader] = (World, "red", new SetSquadPosture(Posture.Prone)),
            [OrderRejectionReason.NotASquadMember] = (World, "red", new Rejoin()),
            [OrderRejectionReason.InvalidValue] = (World, "red", new SetPosture((Posture)7)),
            [OrderRejectionReason.OffTheMap] = (World, "red", new MoveTo(new Vec2(5000, 30))),
            [OrderRejectionReason.NoMovementProfile] = (
                World, "walker", new MoveThroughCorridor(CorridorAlong(new Vec2(50, 30), new Vec2(70, 30)))),
            [OrderRejectionReason.NeedsRasterWorld] = (
                () => Scenario.ForCombat().WithFighter("red", new Vec2(21, 41), Side.Red, RulesOfEngagement.HoldFire).Build(),
                "red", new MoveThroughCorridor(CorridorAlong(new Vec2(21, 41), new Vec2(60, 41)))),
            [OrderRejectionReason.OutsideCorridor] = (
                World, "red", new MoveThroughCorridor(CorridorAlong(new Vec2(50, 10), new Vec2(70, 10)))),
            [OrderRejectionReason.ImpassableTerrain] = (
                World, "red", new MoveThroughCorridor(CorridorAlong(new Vec2(21, 41), new Vec2(90, 41)))),
            [OrderRejectionReason.InvalidTarget] = (World, "red", new FireAt("nobody")),
        };

    /// <summary>Every reason, for the theory below.</summary>
    public static TheoryData<OrderRejectionReason> Reasons => [.. Enum.GetValues<OrderRejectionReason>()];

    [Fact]
    public void A_valid_order_is_accepted_and_takes_effect_as_if_issued()
    {
        var tried = World();
        var issued = World();

        var rejection = tried.Simulation.TryIssue("red", new MoveTo(new Vec2(40, 41)));
        issued.Simulation.Issue("red", new MoveTo(new Vec2(40, 41)));
        tried.Step(5);
        issued.Step(5);

        Assert.Null(rejection);
        Assert.Equal(UnitActivity.Moving, tried.Unit("red").Activity);
        Assert.Equal(issued.Simulation.ComputeStateHash(), tried.Simulation.ComputeStateHash());
        Assert.Equal(EventLog.ToJsonLines(issued.Events), EventLog.ToJsonLines(tried.Events));
    }

    [Fact]
    public void Every_reason_has_a_case()
    {
        Assert.Equal(Enum.GetValues<OrderRejectionReason>(), Cases.Keys);
    }

    [Theory]
    [MemberData(nameof(Reasons))]
    public void An_invalid_order_is_rejected_with_its_reason(OrderRejectionReason reason)
    {
        var (arrange, unitId, order) = Cases[reason];
        var sim = arrange();

        var rejection = sim.Simulation.TryIssue(unitId, order);

        Assert.NotNull(rejection);
        Assert.Equal(reason, rejection.Reason);
    }

    // The two limits of the position search are cost guards, not military reasons (the developer, 2026-12-17): a far area
    // means more time, and the platoon leader keeps the area to what a squad can defend. Until they go, they are invalid values.
    // TODO: an area can still be turned down for a real reason. Example: the position was reconnoitred from the map only,
    // so nobody has seen the ground, and when the squad leader gets there the position does not work. Options to model:
    // the squad leader reports that positions cannot be set up there (a refusal), or proposes another position (a
    // proposed change). Neither is an order rejection at issue time: both come later, from the squad leader.
    [Fact]
    public void A_defence_area_larger_than_the_position_search_allows_is_an_invalid_value()
    {
        var rejection = DefendFromTheCorner(DefenceArea.Rectangle(new Vec2(20, 20), new Vec2(420, 420)));

        Assert.Equal(OrderRejectionReason.InvalidValue, rejection?.Reason);
    }

    [Fact]
    public void A_defence_area_farther_than_the_position_search_reaches_is_an_invalid_value()
    {
        var rejection = DefendFromTheCorner(DefenceArea.Rectangle(new Vec2(900, 900), new Vec2(960, 960)));

        Assert.Equal(OrderRejectionReason.InvalidValue, rejection?.Reason);
    }

    [Fact]
    public void A_rejection_is_logged_with_the_order_its_reason_and_text()
    {
        var sim = World().Step(10);
        var order = new MoveTo(new Vec2(5000, 30));

        var rejection = sim.Simulation.TryIssue("red", order);

        Assert.NotNull(rejection);
        var logged = Assert.Single(sim.Events.OfType<OrderRejected>());
        Assert.Equal(
            new OrderRejected(sim.Simulation.TimeSeconds, "red", "MoveTo", OrderRejectionReason.OffTheMap, rejection.Text),
            logged);
    }

    [Fact]
    public void A_rejected_order_changes_no_state_and_queues_nothing()
    {
        var tried = World().Order("red", new MoveTo(new Vec2(40, 41))).Step(5);
        var untouched = World().Order("red", new MoveTo(new Vec2(40, 41))).Step(5);
        var before = tried.Simulation.ComputeStateHash();

        tried.Simulation.TryIssue("red", new MoveTo(new Vec2(5000, 30)));
        var after = tried.Simulation.ComputeStateHash();
        tried.Step(20);
        untouched.Step(20);

        Assert.Equal(before, after);
        Assert.Equal(untouched.Simulation.ComputeStateHash(), tried.Simulation.ComputeStateHash());
    }

    [Fact]
    public void Issue_still_throws_the_same_message_and_logs_nothing()
    {
        var sim = World();
        var order = new MoveTo(new Vec2(5000, 30));
        var rejection = World().Simulation.TryIssue("red", order);

        var error = Assert.Throws<OrderRejectedException>(() => sim.Simulation.Issue("red", order));

        Assert.Equal(rejection?.Text, error.Message);
        Assert.Empty(sim.Events.OfType<OrderRejected>());
    }

    [Fact]
    public void Issue_throws_with_the_reason_of_the_rejection()
    {
        var error = Assert.Throws<OrderRejectedException>(() => World().Simulation.Issue("red", new MoveTo(new Vec2(5000, 30))));

        Assert.Equal(OrderRejectionReason.OffTheMap, error.Reason);
    }

    [Fact]
    public void The_first_failing_check_decides_the_reason()
    {
        // Both an unknown unit and an undefined posture: the unit is looked up first.
        var rejection = World().Simulation.TryIssue("nobody", new SetPosture((Posture)7));

        Assert.Equal(OrderRejectionReason.UnknownUnit, rejection?.Reason);
    }

    [Fact]
    public void A_missing_order_or_unit_id_is_a_programming_error_not_a_rejection()
    {
        var sim = World();

        Assert.Throws<ArgumentNullException>(() => sim.Simulation.TryIssue("red", null!));
        Assert.Throws<ArgumentNullException>(() => sim.Simulation.TryIssue(null!, new MoveTo(new Vec2(30, 30))));
        Assert.Throws<ArgumentNullException>(() => sim.Simulation.Issue(null!, new MoveTo(new Vec2(30, 30))));
        Assert.Empty(sim.Events.OfType<OrderRejected>());
    }

    // An accepted order takes effect at the next tick. If its unit goes out of action in between, the order is dropped
    // and logged as rejected, the same for Issue and TryIssue (the developer, 2026-12-17).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_order_whose_unit_goes_out_of_action_before_it_takes_effect_is_dropped_and_logged(bool tryIssue)
    {
        var sim = World();
        var order = new MoveTo(new Vec2(40, 41));
        if (tryIssue)
        {
            Assert.Null(sim.Simulation.TryIssue("red", order));
        }
        else
        {
            sim.Simulation.Issue("red", order);
        }

        sim.Unit("red").Health = Health.OutOfAction;
        sim.Step(5);

        var logged = Assert.Single(sim.Events.OfType<OrderRejected>());
        Assert.Equal(("red", "MoveTo", OrderRejectionReason.OutOfAction), (logged.AgentId, logged.Order, logged.Reason));
        Assert.Equal("Unit 'red' is out of action.", logged.Text);
        Assert.Equal(new Vec2(21, 41), sim.Unit("red").Position.Xy);
        Assert.NotEqual(UnitActivity.Moving, sim.Unit("red").Activity);
    }

    [Fact]
    public void An_order_rejection_round_trips_through_the_event_log()
    {
        var rejected = new OrderRejected(
            12.5, "red", "MoveTo", OrderRejectionReason.OffTheMap,
            "Destination (5000, 30) is outside the map.");

        var read = EventLog.FromJsonLines(EventLog.ToJsonLines([rejected]));

        Assert.Equal(rejected, Assert.Single(read));
    }
}
