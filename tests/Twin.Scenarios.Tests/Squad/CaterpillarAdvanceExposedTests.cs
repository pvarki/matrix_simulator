using Twin.Sim.Command;
using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// No concealed bound: the squad leader asks its platoon leader (backlog 0006, part A2g, EW5). In an advance the RJ never
/// bounds a team into the enemy's sight on its own. When no team has a concealed bound it asks
/// (<see cref="ExposedBoundRequested"/>) and holds while it waits. A grant lets a concealed route reach farther and leave
/// the corridor, and failing that the bounds go as before A2g; a denial, or no answer within the permission timeout,
/// keeps the squad where it is.
/// <para>
/// The reference squad stands in a row facing north from rj at (100, 41), 3 m apart, its weapons never hitting. Two red
/// fighters holding fire stand 240 m north, at (80, 281) and (120, 281). The ground is open and flat (every way is in
/// the reds' sight, as in <see cref="CaterpillarAdvanceTests"/>, objective (100, 141)) or one of
/// <see cref="ConcealedLayouts"/> (objective 160 m north of rj). The platoon leader answers after 20 s; the permission
/// timeout is 60 s.
/// </para>
/// </summary>
public class CaterpillarAdvanceExposedTests
{
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan EightMinutes = TimeSpan.FromMinutes(8);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);
    private static readonly Vec2 Leader = new(100, 41);

    private static Scenario WithTimeout(Scenario scenario) =>
        scenario.WithPermissionRules(threshold: SpecV01.PermissionThreshold, timeout: Timeout);

    /// <summary>Open flat ground, the objective (100, 141) ordered.</summary>
    private static ScenarioRun OnOpenGround(LeaderAnswer answer) =>
        ConcealedLayouts.Squad(_ => 0, Leader, ConcealedLayouts.FarReds, answer, configure: WithTimeout)
            .Order("rj", new TakeObjective(new Vec2(100, 141)));

    private static Dictionary<string, Vec2> Places(ScenarioRun sim) =>
        SpecSquad.Reference().Members.ToDictionary(m => m.UnitId, m => sim.Unit(m.UnitId).Position.Xy);

    private static void HoldsWhereItWas(ScenarioRun sim, IReadOnlyDictionary<string, Vec2> places) =>
        Assert.All(places, p => Assert.True(sim.Unit(p.Key).Position.Xy.DistanceTo(p.Value) <= 5,
            $"{p.Key} moved {sim.Unit(p.Key).Position.Xy.DistanceTo(p.Value):0.#} m from where the squad was ordered on"));

    // ---- Asking only when no team has a concealed bound ----

    [Fact]
    public void EW5_with_a_concealed_bound_at_hand_the_squad_leader_does_not_ask()
    {
        // On the fold the lane hides a way north (EW1), so the first bound needs no permission.
        var sim = ConcealedLayouts.Squad(ConcealedLayouts.Fold, Leader, ConcealedLayouts.FarReds, LeaderAnswer.Deny)
            .Order("rj", new TakeObjective(new Vec2(100, 201)));

        sim.RunUntil(s => SpecAdvance.Bounds(s).Count > 0, FiveMinutes, "rj orders a bound");

        Assert.Empty(sim.Events.OfType<ExposedBoundRequested>());
    }

    [Fact]
    public void EW5_with_no_concealed_bound_the_squad_leader_asks_the_platoon_leader_once_and_holds_until_the_grant()
    {
        var sim = OnOpenGround(LeaderAnswer.Grant);
        var places = Places(sim);

        sim.RunUntil(s => s.Events.OfType<ExposedBoundAnswered>().Any(), TimeSpan.FromMinutes(2), "the platoon leader answers");
        HoldsWhereItWas(sim, places);
        Assert.Empty(SpecAdvance.Bounds(sim));
        sim.RunUntil(s => SpecAdvance.Bounds(s).Count >= 3, TimeSpan.FromMinutes(15), "rj has ordered three bounds");

        var request = Assert.Single(sim.Events.OfType<ExposedBoundRequested>());
        var answer = Assert.Single(sim.Events.OfType<ExposedBoundAnswered>());
        Assert.Equal("rj", request.AgentId);
        Assert.Equal("rj", answer.AgentId);
        Assert.Equal(LeaderAnswer.Grant, answer.Answer);
        Assert.InRange(answer.Time - request.Time, 20 - 0.5, 20 + 0.5);
    }

    // ---- A denial or no answer: the squad holds ----

    [Fact]
    public void EW5_after_a_denial_the_squad_holds_where_it_is_and_does_not_ask_again()
    {
        var sim = OnOpenGround(LeaderAnswer.Deny);
        var places = Places(sim);

        sim.RunFor(TimeSpan.FromMinutes(10));

        Assert.Single(sim.Events.OfType<ExposedBoundRequested>());
        Assert.Equal(LeaderAnswer.Deny, Assert.Single(sim.Events.OfType<ExposedBoundAnswered>()).Answer);
        Assert.Empty(SpecAdvance.Bounds(sim));
        HoldsWhereItWas(sim, places);
    }

    [Fact]
    public void EW5_with_no_answer_within_the_timeout_the_squad_holds_as_after_a_denial()
    {
        var sim = OnOpenGround(LeaderAnswer.NoAnswer);
        var places = Places(sim);

        sim.RunFor(TimeSpan.FromMinutes(10));

        var request = Assert.Single(sim.Events.OfType<ExposedBoundRequested>());
        var answer = Assert.Single(sim.Events.OfType<ExposedBoundAnswered>());
        Assert.Equal(LeaderAnswer.NoAnswer, answer.Answer);
        Assert.InRange(answer.Time - request.Time, Timeout.TotalSeconds - 0.5, Timeout.TotalSeconds + 0.5);
        Assert.Empty(SpecAdvance.Bounds(sim));
        HoldsWhereItWas(sim, places);
    }

    // ---- A grant: a concealed route may go farther ----

    [Fact]
    public void EW5_after_a_grant_a_concealed_route_may_reach_farther_than_a_bound()
    {
        // The wall and the dip with the cut far west, at x 4–24: more than BoundMaxMeters from every team's place, but
        // within DetourMaxMeters. The squad stands from rj at (120, 41); the reds 240 m north at (100, 281), (140, 281).
        (string, Vec2)[] reds = [("red-a", new Vec2(100, 281)), ("red-b", new Vec2(140, 281))];
        var sim = ConcealedLayouts.Squad(ConcealedLayouts.WallAndDip(cutWest: 4, eastEnd: 124), new Vec2(120, 41), reds, LeaderAnswer.Grant)
            .Order("rj", new TakeObjective(new Vec2(120, 201)));

        sim.RunUntil(s => SpecAdvance.Bounds(s).Count > 0, FiveMinutes, "rj orders a bound");
        var first = SpecAdvance.Bounds(sim)[0];
        sim.RunUntil(s => SpecAdvance.NotReadyToFire(s, first).Count == 0, EightMinutes, $"the {first.Team} team is ready to fire");

        var answer = Assert.Single(sim.Events.OfType<ExposedBoundAnswered>());
        Assert.Equal(LeaderAnswer.Grant, answer.Answer);
        Assert.True(first.Time >= answer.Time, "rj bounded before the platoon leader's grant");
        Assert.All(SpecAdvance.BoundWays(sim).Where(w => w.Bound == first), w =>
            Assert.True(w.Way.Any(p => p.X is >= 4 and <= 24 && p.Y is >= 44 and <= 50), $"{w.UnitId} did not go through the cut"));
        Assert.Empty(SpecAdvance.ExposedBoundWays(sim, ConcealedLayouts.Places(sim, reds)));
    }

    [Fact]
    public void EW5_after_a_grant_a_concealed_route_may_leave_the_corridor()
    {
        // The wall and the dip, the squad keeping a corridor north along x = 112 whose outer limit (30 m) leaves out the
        // cut (x 28–48) but takes in the east part of the dip. Inside the corridor no route is concealed.
        var corridor = new Corridor([new Vec2(112, 41), new Vec2(112, 241)], Width: 50, SoftMargin: 5, SoftPenalty: 1, HardBoundaries: []);
        var sim = ConcealedLayouts.Squad(ConcealedLayouts.WallAndDip(), Leader, ConcealedLayouts.FarReds, LeaderAnswer.Grant);
        sim.Order("rj", new MoveThroughCorridor(corridor)).RunFor(TimeSpan.FromSeconds(1));
        sim.Order("rj", new TakeObjective(new Vec2(112, 201)));

        sim.RunUntil(s => SpecAdvance.Bounds(s).Count > 0, FiveMinutes, "rj orders a bound");
        var first = SpecAdvance.Bounds(sim)[0];
        sim.RunUntil(s => SpecAdvance.NotReadyToFire(s, first).Count == 0, EightMinutes, $"the {first.Team} team is ready to fire");

        var answer = Assert.Single(sim.Events.OfType<ExposedBoundAnswered>());
        Assert.Equal(LeaderAnswer.Grant, answer.Answer);
        Assert.True(first.Time >= answer.Time, "rj bounded before the platoon leader's grant");
        Assert.All(SpecAdvance.BoundWays(sim).Where(w => w.Bound == first), w =>
            Assert.True(w.Way.Any(p => p.X is >= 28 and <= 48 && p.Y is >= 44 and <= 50), $"{w.UnitId} did not go through the cut"));
        Assert.Empty(SpecAdvance.ExposedBoundWays(sim, ConcealedLayouts.Places(sim, ConcealedLayouts.FarReds)));
    }
}
