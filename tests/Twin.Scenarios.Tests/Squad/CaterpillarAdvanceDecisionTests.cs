using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// The product owner's decisions on the A1 review (backlog 0006, part A1b, AB1–AB5; AB6 is in <c>SystemOrderTests</c>):
/// the objective order overrides a corridor it lies outside and the forest edge on the way, keeps a corridor it lies
/// inside, a new enemy ends the hold, and no bound ends inside assault distance.
/// <para>
/// The layout is <see cref="CaterpillarAdvanceTests"/>'s unless a test says otherwise: open flat ground 240 m × 320 m, the
/// reference squad in a row from rj at (100, 41) facing north, weapons that never hit, two red fighters holding fire at
/// (80, 281) and (120, 281).
/// </para>
/// </summary>
public class CaterpillarAdvanceDecisionTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Advance = TimeSpan.FromMinutes(25);
    private static readonly Vec2 Leader = new(100, 41);
    private static readonly (string Id, Vec2 At)[] FarReds = [("red-a", new Vec2(80, 281)), ("red-b", new Vec2(120, 281))];

    /// <summary>A corridor north along x = 100 from the squad leader: 20 m wide with 5 m soft margins (outer limit 15 m).</summary>
    private static readonly Corridor North =
        new([Leader, new Vec2(100, 301)], Width: 20, SoftMargin: 5, SoftPenalty: 1, HardBoundaries: []);

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    private static ScenarioRun Squad(
        Func<TestMap, TestMap>? map = null, (string Id, Vec2 At)[]? reds = null, Func<SquadMemberSpec, WeaponProfile>? weapons = null,
        params (string Id, Vec2 At)[] hidden)
    {
        reds ??= FarReds;
        var world = (map ?? (m => m))(TestMap.Create(widthMeters: 240, heightMeters: 320)).Build();
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(world)
            .WithSquad(SpecSquad.Reference(), Leader, rules: RulesOfEngagement.ReturnFire, weapons: weapons ?? NeverHits);
        foreach (var (id, at) in reds.Concat(hidden))
        {
            scenario.WithFighter(id, at, Side.Red, RulesOfEngagement.HoldFire);
        }

        var sim = scenario.Build();
        sim.RunUntil(s => reds.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of every red fighter in sight");
        return sim;
    }

    /// <summary>Runs until an advance ends after the first <paramref name="since"/> ends, and returns that end.</summary>
    private static AdvanceEnded RunUntilEnded(ScenarioRun sim, int since = 0)
    {
        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Count() > since, Advance, "the advance ends");
        return sim.Events.OfType<AdvanceEnded>().ElementAt(since);
    }

    /// <summary>
    /// The squad moves off along <see cref="North"/> for 10 s, so it has the corridor, then rj takes the objective; returns
    /// once the objective order has taken effect, with the number of advances that had ended by then.
    /// <para>
    /// Changed with AW16b and Q13 (product owner, 2026-12-03): the corridor order, given in contact, strikes the two red
    /// fighters on its route (AW15, AW16b), and the objective order ends that strike (AD8, reason <c>Order</c>). An objective
    /// order given in contact bounds as before (decided 2026-12-03: it does not break contact), so the tests look only at
    /// what follows it.
    /// </para>
    /// </summary>
    private static (ScenarioRun Sim, int EndedBefore, int BoundsBefore) AlongTheCorridorThenTake(ScenarioRun sim, Vec2 objective)
    {
        sim.Order("rj", new MoveThroughCorridor(North)).RunFor(TimeSpan.FromSeconds(10));
        sim.Order("rj", new TakeObjective(objective)).Step();
        return (sim, sim.Events.OfType<AdvanceEnded>().Count(), SpecAdvance.Bounds(sim).Count);
    }

    // ---- AB1, AB2: the corridor ----

    [Fact]
    public void AB1_an_objective_outside_the_corridor_overrides_it_and_the_squad_gets_there()
    {
        // (180, 141) lies 80 m east of the corridor's centerline, far beyond its 15 m outer limit.
        var objective = new Vec2(180, 141);
        var (sim, endedBefore, _) = AlongTheCorridorThenTake(Squad(), objective);

        var end = RunUntilEnded(sim, endedBefore);

        Assert.Equal(AdvanceEndReason.ObjectiveHeld, end.Reason);
        foreach (var member in sim.Squad("r1").Members)
        {
            sim.Unit(member.UnitId).Should().BeAt(objective, toleranceMeters: SpecAdvance.ObjectiveRadiusMeters);
        }
    }

    [Fact]
    public void AB2_an_objective_inside_the_corridor_keeps_it_and_no_bound_takes_a_member_outside_its_outer_limit()
    {
        var objective = new Vec2(100, 141);
        var (sim, endedBefore, boundsBefore) = AlongTheCorridorThenTake(Squad(), objective);
        var checkedBounds = boundsBefore; // the strike's bounds may leave the corridor (AW3); the objective's may not
        var violations = new List<string>();

        sim.RunUntil(s =>
        {
            var bounds = SpecAdvance.Bounds(s);
            for (; checkedBounds < bounds.Count; checkedBounds++)
            {
                // The bound's line: its middle and the members' spots at the squad interval on either side of it, across
                // the direction to the enemy (north here, so the line runs east–west).
                var bound = bounds[checkedBounds];
                var members = SpecAdvance.TeamMembers(s, bound.Team).Count;
                var halfLine = (members - 1) / 2.0 * SpecSquad.IntervalMeters;
                var off = Math.Abs(bound.Point.X - 100) + halfLine;
                if (off > North.OuterLimit + 1)
                {
                    violations.Add($"t={bound.Time:0.##}: {bound.Team}'s line at {bound.Point} reaches {off:0.#} m off the centerline");
                }
            }

            return s.Events.OfType<AdvanceEnded>().Count() > endedBefore;
        }, Advance, "the advance ends");

        Assert.True(violations.Count == 0, string.Join("\n", violations));
        Assert.Equal(AdvanceEndReason.ObjectiveHeld, sim.Events.OfType<AdvanceEnded>().ElementAt(endedBefore).Reason);
    }

    // ---- AB3: the forest edge ----

    [Fact]
    public void AB3_the_objective_order_overrides_the_forest_edge_on_the_way_without_asking_for_a_permit()
    {
        // The squad stands in a forest that ends 10 m north of it, at y = 51; the objective lies in the open beyond.
        var objective = new Vec2(100, 141);
        var sim = Squad(map: m => m.Fill(TerrainClass.Forest, fromX: 0, fromY: 0, toX: 240, toY: 51))
            .Order("rj", new TakeObjective(objective));

        var end = RunUntilEnded(sim);

        Assert.Equal(AdvanceEndReason.ObjectiveHeld, end.Reason);
        Assert.Empty(sim.Events.OfType<PermissionRequested>());
        foreach (var member in sim.Squad("r1").Members)
        {
            sim.Unit(member.UnitId).Should().BeAt(objective, toleranceMeters: SpecAdvance.ObjectiveRadiusMeters);
        }
    }

    // ---- AB4: a new enemy ends the hold ----

    [Fact]
    public void AB4_a_new_enemy_ends_the_hold_and_a_member_that_cannot_fire_at_it_reports_to_its_team_leader()
    {
        // Every blue weapon reaches 60 m, so from the objective nobody can fire at any red fighter: the squad gets there
        // all the same (AD5) and holds. red-c lies hidden behind a wall 20 m high (x 170–174, y 81–201) at (190, 141);
        // once the squad holds, it walks north past the wall's end into view, ahead of the squad (which watches north),
        // about 125 m from it.
        var objective = new Vec2(100, 141);
        var sim = Squad(
                map: m => m.WithMound(fromX: 170, fromY: 81, toX: 174, toY: 201, height: 20),
                weapons: m => SpecFiringPositions.ShortRange(NeverHits(m), 60),
                hidden: ("red-c", new Vec2(190, 141)))
            .Order("rj", new TakeObjective(objective));
        var end = RunUntilEnded(sim);
        Assert.Equal(AdvanceEndReason.ObjectiveHeld, end.Reason);
        Assert.False(sim.Simulation.KnowsOf("rj", "red-c"), "red-c should still be hidden when the squad holds");

        sim.Order("red-c", new MoveTo(new Vec2(190, 231)));
        sim.RunUntil(s => s.Simulation.KnowsOf("rj", "red-c"), TimeSpan.FromMinutes(5), "rj learns of red-c");
        var learned = sim.TimeSeconds;

        sim.RunUntil(s => s.Events.OfType<CannotFireReported>().Any(e => e.Time >= learned), TwoMinutes,
            "a member that cannot fire reports it (0005 applies again)");
    }

    // ---- AB5: no bound inside assault distance ----

    [Fact]
    public void AB5_no_bound_ends_nearer_than_assault_distance_to_a_known_enemy_and_the_advance_still_ends_there()
    {
        // As AD7's assault test: the red fighters lie 140 m north of the row and the objective is their position.
        (string, Vec2)[] reds = [("red-a", new Vec2(90, 181)), ("red-b", new Vec2(110, 181))];
        var sim = Squad(reds: reds).Order("rj", new TakeObjective(new Vec2(100, 181)));

        var end = RunUntilEnded(sim);

        Assert.Equal(AdvanceEndReason.AssaultDistance, end.Reason);
        foreach (var bound in SpecAdvance.Bounds(sim))
        {
            var nearest = reds.Min(r => bound.Point.DistanceTo(r.Item2));
            Assert.True(nearest >= SpecAdvance.AssaultDistanceMeters - 0.5,
                $"t={bound.Time:0.##}: {bound.Team}'s bound to {bound.Point} ends {nearest:0.#} m from an enemy");
        }
    }
}
