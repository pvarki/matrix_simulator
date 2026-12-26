using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Advancing by bounds, caterpillar style (backlog 0006, part A1, AD1–AD10). The squad leader takes an objective: the
/// teams bound past each other, one at a time, each to the best terrain from which it can fire, until the whole squad
/// holds the objective or the front team is at assault distance.
/// <para>
/// The layout: open flat ground 240 m × 320 m. The reference squad stands in a row facing north from rj at (100, 41),
/// 3 m apart: the command team (rj, j1, j2) at x 100–106, the point team (pj, k1, k2) at x 109–115, the support team
/// (vj, kk, t1) at x 118–124. Its weapons never hit, so nobody is hurt. Two red fighters holding fire lie 240 m north,
/// at (80, 281) and (120, 281). The objective is (100, 141), 100 m due north of rj, so the axis runs north along x = 100.
/// The teams take turns point, command, support. The order is given once rj knows of both red fighters, so the bounds
/// start from the row.
/// </para>
/// </summary>
public class CaterpillarAdvanceTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Advance = TimeSpan.FromMinutes(25);
    private static readonly Vec2 Leader = new(100, 41);
    private static readonly Vec2 Objective = new(100, 141);
    private static readonly Vec2 North = new(0, 1);
    private static readonly string[] Teams = [SpecSquad.CommandTeam, SpecSquad.PointTeam, SpecSquad.SupportTeam];
    private static readonly (string Id, Vec2 At)[] FarReds = [("red-a", new Vec2(80, 281)), ("red-b", new Vec2(120, 281))];

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    private static ScenarioRun Squad(
        (string Id, Vec2 At)[] reds, Func<SquadMemberSpec, WeaponProfile>? weapons = null, Func<Vec2, double>? heights = null)
    {
        var map = TestMap.Create(widthMeters: 240, heightMeters: 320);
        if (heights is not null)
        {
            map.WithHeights(heights);
        }

        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(map.Build())
            .WithSquad(SpecSquad.Reference(), Leader, rules: RulesOfEngagement.ReturnFire, weapons: weapons ?? NeverHits);
        foreach (var (id, at) in reds)
        {
            scenario.WithFighter(id, at, Side.Red, RulesOfEngagement.HoldFire);
        }

        var sim = scenario.Build();
        if (reds.Length > 0)
        {
            sim.RunUntil(s => reds.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of every red fighter");
        }

        return sim;
    }

    /// <summary>The far-reds layout with the objective ordered.</summary>
    private static ScenarioRun Ordered(Func<SquadMemberSpec, WeaponProfile>? weapons = null, Func<Vec2, double>? heights = null) =>
        Squad(FarReds, weapons, heights).Order("rj", new TakeObjective(Objective));

    private static ScenarioRun RunUntilBounds(ScenarioRun sim, int count) =>
        sim.RunUntil(s => SpecAdvance.Bounds(s).Count >= count, Advance, $"rj has ordered {count} bounds");

    private static AdvanceEnded RunUntilEnded(ScenarioRun sim)
    {
        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(), Advance, "the advance ends");
        return sim.Events.OfType<AdvanceEnded>().First();
    }

    /// <summary>
    /// Runs until the advance ends, and at the tick each bound is ordered records every team's progress along the axis
    /// (from <paramref name="axisStart"/>, northward).
    /// </summary>
    private static List<(SpecAdvance.Bound Bound, IReadOnlyDictionary<string, double> Progress, IReadOnlyDictionary<string, Vec2> Places)>
        RecordBoundsUntilEnded(ScenarioRun sim, Vec2 axisStart)
    {
        var seen = new List<(SpecAdvance.Bound, IReadOnlyDictionary<string, double>, IReadOnlyDictionary<string, Vec2>)>();
        sim.RunUntil(s =>
        {
            RecordNewBounds(s, seen, axisStart);
            return s.Events.OfType<AdvanceEnded>().Any();
        }, Advance, "the advance ends");
        return seen;
    }

    /// <summary>Adds to <paramref name="seen"/> each bound ordered since, as <see cref="RecordBoundsUntilEnded"/> records it.</summary>
    private static void RecordNewBounds(
        ScenarioRun s, List<(SpecAdvance.Bound, IReadOnlyDictionary<string, double>, IReadOnlyDictionary<string, Vec2>)> seen, Vec2 axisStart)
    {
        var bounds = SpecAdvance.Bounds(s);
        for (var i = seen.Count; i < bounds.Count; i++)
        {
            var places = Teams.ToDictionary(t => t, t => SpecAdvance.Place(s, t));
            seen.Add((bounds[i], places.ToDictionary(p => p.Key, p => SpecAdvance.Along(p.Value, axisStart, North)), places));
        }
    }

    private const string RjKnowsOfEveryRed = "rj knows of every red fighter";
    private const string FourBounds = "rj has ordered 4 bounds";
    private const string AdvanceEnds = "the advance ends";
    private const string SixtySecondsOn = "60 s after the advance ends";

    /// <summary>
    /// The far-reds advance, run once in stages for every fact that only reads it (they must not order, step or run it on):
    /// recorded as <see cref="RecordBoundsUntilEnded"/> does until four bounds are ordered and on until the advance ends,
    /// then 60 s on. A fact first requires the last stage it needs.
    /// </summary>
    private static readonly Lazy<AdvanceRun> FarRedsAdvance = new(() =>
    {
        var result = new AdvanceRun();
        var orderedAt = 0.0;
        result.Run = SharedRun.Start(RjKnowsOfEveryRed, () =>
            {
                var sim = Ordered();
                orderedAt = sim.TimeSeconds;
                return sim;
            })
            .Stage(FourBounds, sim => sim.RunUntil(s =>
            {
                RecordNewBounds(s, result.Record, Leader);
                return SpecAdvance.Bounds(s).Count >= 4 || s.Events.OfType<AdvanceEnded>().Any();
            }, Advance, FourBounds))
            .Stage(AdvanceEnds, sim =>
            {
                if (!sim.Events.OfType<AdvanceEnded>().Any())
                {
                    // Within the same 25 minutes from the order as a run of its own.
                    sim.RunUntil(s =>
                    {
                        RecordNewBounds(s, result.Record, Leader);
                        return s.Events.OfType<AdvanceEnded>().Any();
                    }, Advance - TimeSpan.FromSeconds(sim.TimeSeconds - orderedAt), AdvanceEnds);
                }

                result.End = sim.Events.OfType<AdvanceEnded>().First();
                result.HeldAt = sim.Squad("r1").Members.ToDictionary(m => m.UnitId, m => sim.Unit(m.UnitId).Position.Xy);
                result.BoundsAtEnd = SpecAdvance.Bounds(sim).Count;
            })
            .Stage(SixtySecondsOn, sim => sim.RunFor(TimeSpan.FromSeconds(60)));
        return result;
    });

    /// <summary>What <see cref="FarRedsAdvance"/> records; each value is set by the stage that reaches its moment.</summary>
    private sealed class AdvanceRun
    {
        public SharedRun Run { get; set; } = null!;

        /// <summary>The run, at the last stage it reached.</summary>
        public ScenarioRun Sim => Run.Sim;

        /// <summary>Each bound, with every team's progress and place at the tick it was ordered.</summary>
        public List<(SpecAdvance.Bound Bound, IReadOnlyDictionary<string, double> Progress, IReadOnlyDictionary<string, Vec2> Places)> Record { get; } = [];

        /// <summary>The end of the advance.</summary>
        public AdvanceEnded End { get; set; } = null!;

        /// <summary>Every member's place when the advance ended.</summary>
        public IReadOnlyDictionary<string, Vec2> HeldAt { get; set; } = null!;

        /// <summary>The bounds ordered when the advance ended.</summary>
        public int BoundsAtEnd { get; set; }
    }

    /// <summary>
    /// The advance with every blue weapon reaching only 30 m, run in stages until it ends, once for AD5 and AD10, which only
    /// read it; with the time it was ordered.
    /// </summary>
    private static readonly Lazy<(SharedRun Run, double OrderedAt)> ShortRangeAdvance = new(() =>
    {
        var ordered = 0.0;
        var run = SharedRun.Start(RjKnowsOfEveryRed, () =>
            {
                var sim = Ordered(weapons: m => SpecFiringPositions.ShortRange(NeverHits(m), 30));
                ordered = sim.TimeSeconds;
                return sim;
            })
            .Stage(AdvanceEnds, sim => RunUntilEnded(sim));
        return (run, ordered);
    });

    // ---- AD1: the order ----

    [Fact]
    public void AD1_only_a_squad_leader_takes_an_objective_and_only_one_on_the_map()
    {
        var sim = Squad(FarReds);

        Assert.Throws<OrderRejectedException>(() => sim.Order("k1", new TakeObjective(Objective)));
        Assert.Throws<OrderRejectedException>(() => sim.Order("red-a", new TakeObjective(Objective)));
        Assert.Throws<OrderRejectedException>(() => sim.Order("nobody", new TakeObjective(Objective)));
        Assert.Throws<OrderRejectedException>(() => sim.Order("rj", new TakeObjective(new Vec2(100, 400))));
    }

    [Fact]
    public void AD1_with_no_enemy_known_the_squad_moves_to_the_objective_in_formation_without_bounds()
    {
        var sim = Squad(reds: []).Order("rj", new TakeObjective(Objective));

        sim.RunUntil(s => s.Events.OfType<Arrived>().Any(e => e.AgentId == "rj"), TimeSpan.FromMinutes(5), "rj arrives");

        sim.Unit("rj").Should().BeAt(Objective, toleranceMeters: 2);
        Assert.Empty(SpecAdvance.Bounds(sim));
        Assert.DoesNotContain(sim.Squad("r1").Members, m => sim.Unit(m.UnitId).Activity == UnitActivity.MovingToFiringPosition);
    }

    // ---- AD2: one team at a time ----

    [Fact]
    public void AD2_only_one_team_bounds_at_a_time_and_the_next_bound_waits_until_the_team_that_moved_is_ready_to_fire()
    {
        var sim = Ordered();
        var violations = new List<string>();
        var checkedBounds = 0;

        sim.RunUntil(s =>
        {
            var moving = SpecAdvance.TeamsMoving(s);
            if (moving.Count > 1)
            {
                violations.Add($"t={s.TimeSeconds:0.##}: {string.Join(", ", moving)} bound together");
            }

            var bounds = SpecAdvance.Bounds(s);
            for (; checkedBounds < bounds.Count; checkedBounds++)
            {
                if (checkedBounds == 0)
                {
                    continue;
                }

                // Checked at the tick the new bound is ordered: the team that moved last must be ready to fire.
                var notReady = SpecAdvance.NotReadyToFire(s, bounds[checkedBounds - 1]);
                if (notReady.Count > 0)
                {
                    violations.Add($"t={s.TimeSeconds:0.##}: {bounds[checkedBounds].Team} ordered while " +
                        $"{string.Join(", ", notReady)} of the {bounds[checkedBounds - 1].Team} team were not ready to fire");
                }
            }

            return bounds.Count >= 4 && SpecAdvance.TeamsMoving(s).Count == 0;
        }, Advance, "four bounds done");

        Assert.True(violations.Count == 0, string.Join("\n", violations));
    }

    // ---- AD3: the place first ----

    [Fact]
    public void AD3_every_bound_goes_past_the_front_and_no_farther_than_the_longest_bound()
    {
        FarRedsAdvance.Value.Run.Require(AdvanceEnds);
        var record = FarRedsAdvance.Value.Record;

        Assert.NotEmpty(record);
        foreach (var (bound, progress, places) in record)
        {
            var front = progress.Values.Max();
            var frontPlace = places.Values.OrderByDescending(p => SpecAdvance.Along(p, Leader, North)).First();
            if (frontPlace.DistanceTo(Objective) <= SpecAdvance.ObjectiveRadiusMeters)
            {
                continue; // once the front is at the objective the bounds fill it (AD3, last sentence)
            }

            var ahead = SpecAdvance.Along(bound.Point, Leader, North) - front;
            Assert.True(ahead >= SpecAdvance.BoundMinAheadMeters - 1,
                $"t={bound.Time:0.##}: {bound.Team}'s bound to {bound.Point} ends {ahead:0.#} m ahead of the front");
            var length = bound.Point.DistanceTo(places[bound.Team]);
            Assert.True(length <= SpecAdvance.BoundMaxMeters + 1,
                $"t={bound.Time:0.##}: {bound.Team}'s bound to {bound.Point} is {length:0.#} m long");
        }
    }

    [Fact]
    public void AD3_a_team_fires_from_its_intermediate_point()
    {
        var sim = Ordered();
        RunUntilBounds(sim, 1);
        var first = SpecAdvance.Bounds(sim)[0];
        var members = SpecAdvance.TeamMembers(sim, first.Team);

        sim.RunUntil(s => members.All(m => s.ShotsBy(m).Any(e => e.Time > first.Time) &&
            s.Unit(m).Activity != UnitActivity.MovingToFiringPosition &&
            s.Unit(m).Position.Xy.DistanceTo(first.Point) <= SpecSquad.IntervalMeters + 2), Advance,
            $"every member of the {first.Team} team fires from its intermediate point");
    }

    [Fact]
    public void AD3_the_terrain_decides_a_hill_within_reach_beats_open_ground_just_ahead()
    {
        // A hill 20 m high, 30 m in radius (slopes of 0.67, walkable), to the north-east: its top is 54 m from the point
        // team, which bounds first. Open flat ground lies 10 m ahead of the row. The hill is out of every line of sight from
        // the row to the red fighters. With the terrain deciding (no charge for the length of the way, only for its open
        // part), the point team goes up the hill.
        var peak = new Vec2(160, 66);
        const double peakHeight = 20;
        double Hill(Vec2 p) => peakHeight * Math.Max(0, 1 - (p.DistanceTo(peak) / 30));
        var sim = Ordered(heights: Hill);

        RunUntilBounds(sim, 1);

        var first = SpecAdvance.Bounds(sim)[0];
        Assert.Equal(SpecSquad.PointTeam, first.Team);
        Assert.True(Hill(first.Point) >= peakHeight / 2,
            $"the point team's intermediate point {first.Point} lies {Hill(first.Point):0.#} m up, not on the hill");
    }

    // ---- AD4: the team then ----

    [Fact]
    public void AD4_the_teams_take_turns_point_command_support_so_the_machine_gun_supports_while_the_others_move()
    {
        FarRedsAdvance.Value.Run.Require(FourBounds); // until four bounds, or the advance ended before them
        var sim = FarRedsAdvance.Value.Sim;

        Assert.Equal(
            [SpecSquad.PointTeam, SpecSquad.CommandTeam, SpecSquad.SupportTeam, SpecSquad.PointTeam],
            SpecAdvance.Bounds(sim).Take(4).Select(b => b.Team));
    }

    [Fact]
    public void AD4_every_bound_goes_to_a_team_with_the_least_progress()
    {
        FarRedsAdvance.Value.Run.Require(AdvanceEnds);
        var record = FarRedsAdvance.Value.Record;

        foreach (var (bound, progress, _) in record)
        {
            var least = progress.Values.Min();
            Assert.True(progress[bound.Team] <= least + SpecAdvance.InLineDepthMeters + 1e-6,
                $"t={bound.Time:0.##}: {bound.Team} bounds at {progress[bound.Team]:0.#} m while a team is at {least:0.#} m");
        }
    }

    // ---- AD5: no position ----

    [Fact]
    public void AD5_with_no_position_to_fire_from_anywhere_the_squad_still_gets_to_the_objective()
    {
        // Every blue weapon reaches 30 m and the red fighters lie 140 m beyond the objective: no team can fire from any
        // point on the way, yet the squad bounds on until it holds the objective.
        ShortRangeAdvance.Value.Run.Require(AdvanceEnds);
        var sim = ShortRangeAdvance.Value.Run.Sim;
        var end = sim.Events.OfType<AdvanceEnded>().First();

        Assert.Equal(AdvanceEndReason.ObjectiveHeld, end.Reason);
        Assert.NotEmpty(SpecAdvance.Bounds(sim));
        foreach (var member in sim.Squad("r1").Members)
        {
            sim.Unit(member.UnitId).Should().BeAt(Objective, toleranceMeters: SpecAdvance.ObjectiveRadiusMeters);
        }
    }

    // ---- AD6: the bound as a command ----

    [Fact]
    public void AD6_each_member_of_the_bounding_team_sets_out_only_when_the_bound_command_reaches_it()
    {
        var sim = Ordered();
        RunUntilBounds(sim, 1);
        var first = SpecAdvance.Bounds(sim)[0];
        var members = SpecAdvance.TeamMembers(sim, first.Team);
        Assert.Equal("rj", first.LeaderId);

        sim.RunUntil(s => members.All(m => s.Events.OfType<ActivityChanged>()
            .Any(e => e.AgentId == m && e.Time >= first.Time && e.Activity == UnitActivity.MovingToFiringPosition)), TwoMinutes,
            $"every member of the {first.Team} team sets out");

        foreach (var member in members)
        {
            var received = sim.ReceivedBy(member, first.Command);
            Assert.NotNull(received);
            var setOut = sim.Events.OfType<ActivityChanged>()
                .First(e => e.AgentId == member && e.Time >= first.Time && e.Activity == UnitActivity.MovingToFiringPosition);
            Assert.True(setOut.Time >= received.Time - 1e-9,
                $"{member} set out at {setOut.Time:0.##} s, before the bound reached it at {received.Time:0.##} s");
        }
    }

    // ---- AD7: the end ----

    [Fact]
    public void AD7_the_advance_ends_when_the_whole_squad_holds_the_objective()
    {
        FarRedsAdvance.Value.Run.Require(AdvanceEnds);
        var (end, held) = (FarRedsAdvance.Value.End, FarRedsAdvance.Value.HeldAt);

        Assert.Equal(AdvanceEndReason.ObjectiveHeld, end.Reason);
        Assert.Equal("rj", end.AgentId);
        Assert.Equal("r1", end.SquadId);
        foreach (var (member, at) in held)
        {
            Assert.True(at.DistanceTo(Objective) <= SpecAdvance.ObjectiveRadiusMeters,
                $"{member} was at {at} when the advance ended, not at the objective {Objective}");
        }
    }

    [Fact]
    public void AD7_a_squad_holding_its_objective_stays_there_and_keeps_firing_although_the_enemy_is_farther_than_assault_distance()
    {
        // The red fighters lie 140 m beyond the objective, far outside assault distance: the squad does not go on.
        FarRedsAdvance.Value.Run.Require(SixtySecondsOn);
        var (sim, end, held, bounds) = (FarRedsAdvance.Value.Sim, FarRedsAdvance.Value.End, FarRedsAdvance.Value.HeldAt,
            FarRedsAdvance.Value.BoundsAtEnd); // the run is 60 s past the end

        Assert.Equal(bounds, SpecAdvance.Bounds(sim).Count);
        foreach (var (member, at) in held)
        {
            sim.Unit(member).Should().BeAt(at, toleranceMeters: 1);
        }

        Assert.Contains(sim.Squad("r1").Members, m => sim.ShotsBy(m.UnitId).Any(e => e.Time > end.Time));
    }

    [Fact]
    public void AD7_at_assault_distance_the_other_teams_come_level_and_the_advance_ends()
    {
        // The red fighters lie 140 m north of the row and the objective is their position: the front team gets within
        // 50 m of them long before the squad could hold it.
        (string, Vec2)[] reds = [("red-a", new Vec2(90, 181)), ("red-b", new Vec2(110, 181))];
        var sim = Squad(reds).Order("rj", new TakeObjective(new Vec2(100, 181)));

        var record = RecordBoundsUntilEnded(sim, Leader);
        var end = sim.Events.OfType<AdvanceEnded>().First();

        Assert.Equal(AdvanceEndReason.AssaultDistance, end.Reason);
        var progress = Teams.ToDictionary(t => t, t => SpecAdvance.Along(SpecAdvance.Place(sim, t), Leader, North));
        Assert.True(progress.Values.Max() - progress.Values.Min() <= SpecAdvance.InLineDepthMeters + 1,
            $"the teams should end level: {string.Join(", ", progress.Select(p => $"{p.Key} {p.Value:0.#} m"))}");

        // Once the front is at assault distance, no bound goes beyond it.
        foreach (var (bound, before, places) in record)
        {
            var nearest = places.Values.Min(p => reds.Min(r => p.DistanceTo(r.Item2)));
            if (nearest <= SpecAdvance.AssaultDistanceMeters)
            {
                Assert.True(SpecAdvance.Along(bound.Point, Leader, North) <= before.Values.Max() + 1,
                    $"t={bound.Time:0.##}: {bound.Team} bounds past the front at assault distance, to {bound.Point}");
            }
        }
    }

    // ---- AD8: an order overrides ----

    [Fact]
    public void AD8_a_stop_to_the_squad_leader_ends_the_advance_and_no_further_bound_is_ordered()
    {
        var sim = Ordered();
        RunUntilBounds(sim, 1);

        sim.Order("rj", new Stop()).Step();

        var end = Assert.Single(sim.Events.OfType<AdvanceEnded>());
        Assert.Equal(AdvanceEndReason.Order, end.Reason);
        sim.RunFor(TwoMinutes);
        Assert.Single(SpecAdvance.Bounds(sim));
    }

    // ---- AD9: determinism ----

    [Fact]
    public void AD9_the_same_seed_gives_the_same_bounds_and_the_same_state()
    {
        var a = Ordered();
        var b = Ordered();

        RunUntilBounds(a, 4);
        RunUntilBounds(b, 4);

        Assert.Equal(
            SpecAdvance.Bounds(a).Select(x => (x.Time, x.Team, x.Point)),
            SpecAdvance.Bounds(b).Select(x => (x.Time, x.Team, x.Point)));
        Assert.Equal(a.TimeSeconds, b.TimeSeconds);
        Assert.Equal(a.Simulation.ComputeStateHash(), b.Simulation.ComputeStateHash());
    }

    // ---- AD10: 0005 stands aside ----

    [Fact]
    public void AD10_while_the_squad_advances_no_member_or_team_leader_makes_a_firing_position_move_of_its_own()
    {
        // As in AD5 nobody can fire, which without the advance makes members report and team leaders move their teams
        // (backlog 0005).
        var (run, ordered) = ShortRangeAdvance.Value;
        run.Require(AdvanceEnds);
        var sim = run.Sim;

        Assert.DoesNotContain(sim.Events.OfType<CannotFireReported>(), e => e.Time > ordered);
        Assert.DoesNotContain(sim.Events.OfType<CommandIssued>(), e => e.Time > ordered &&
            e.Command.StartsWith(SpecFiringPositions.TeamMoveCommand, StringComparison.Ordinal));
    }
}
