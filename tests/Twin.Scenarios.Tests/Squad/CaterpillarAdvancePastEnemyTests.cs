using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Backlog 0006 part A2d: a transfer destroys an enemy off its route on the move (AW15b), also when the move is ordered in
/// contact (AW16b), and the squad's watch while it bounds past (WD1, WD2).
/// <para>
/// Open flat ground 480 m × 320 m. The reference squad, returning fire with weapons that never hit, stands in a row from
/// rj at (40, 41) and is ordered east to (440, 41): a route 400 m long, the direction of advance east. Red fighters,
/// holding fire, stand 130 m north of the route's middle: within half the route's length but beyond the 100 m cap, so
/// off the route (AW14).
/// </para>
/// </summary>
public class CaterpillarAdvancePastEnemyTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(40);

    private static readonly Vec2 Start = new(40, 41);
    private static readonly Vec2 East = new(440, 41);

    /// <summary>The direction of advance: straight along the route.</summary>
    private static readonly Vec2 Advance = (East - Start).Normalized();

    /// <summary>A weak enemy (two fighters) off the route.</summary>
    private static readonly (string Id, Vec2 At)[] OffTheRoute = [("red-a", new Vec2(230, 171)), ("red-b", new Vec2(250, 171))];

    /// <summary>A strong enemy (four fighters, 0004 UF8) off the route.</summary>
    private static readonly (string Id, Vec2 At)[] StrongOffTheRoute =
        [("red-a", new Vec2(220, 171)), ("red-b", new Vec2(235, 171)), ("red-c", new Vec2(250, 171)), ("red-d", new Vec2(265, 171))];

    private static readonly Vec2 EnemyMiddle = new(240, 171);

    private static readonly Vec2[] Enemy = [.. OffTheRoute.Select(r => r.At)];

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    private static ScenarioRun Lateral((string Id, Vec2 At)[] reds)
    {
        Assert.True(reds.All(r =>
                OffRoute(r.At) > SpecAdvance.NearRouteMaxMeters &&
                OffRoute(r.At) < SpecAdvance.NearRouteFraction * Start.DistanceTo(East)),
            "the layout: the enemy should be off the route");
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 480, heightMeters: 320).Build())
            .WithSquad(SpecSquad.Reference(), Start, rules: RulesOfEngagement.ReturnFire, weapons: NeverHits);
        foreach (var (id, at) in reds)
        {
            scenario.WithFighter(id, at, Side.Red, RulesOfEngagement.HoldFire);
        }

        return scenario.Build();
    }

    /// <summary>The squad ordered east, run until its leader knows of every red fighter.</summary>
    private static ScenarioRun Moving((string Id, Vec2 At)[] reds)
    {
        var sim = Lateral(reds).Order("rj", new MoveTo(East));
        sim.RunUntil(s => reds.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of every red fighter");
        return sim;
    }

    /// <summary>How far <paramref name="point"/> lies from the straight route.</summary>
    private static double OffRoute(Vec2 point)
    {
        var along = East - Start;
        var t = Math.Clamp((point - Start).Dot(along) / along.Dot(along), 0, 1);
        return point.DistanceTo(Start + (along * t));
    }

    private static int StrikesBy(ScenarioRun sim) => sim.Events.OfType<CommandIssued>()
        .Count(e => e.AgentId == "rj" && e.Command.StartsWith(nameof(TakeObjective), StringComparison.Ordinal));

    private static IEnumerable<string> InAction(ScenarioRun sim, string team) =>
        SpecAdvance.TeamMembers(sim, team).Where(id => sim.Unit(id).Health != Health.OutOfAction);

    private static IEnumerable<string> Members(ScenarioRun sim) =>
        SpecSquad.ReferenceTeams.SelectMany(t => InAction(sim, t));

    /// <summary>How far along the route a point lies.</summary>
    private static double Along(Vec2 point) => SpecAdvance.Along(point, Start, Advance);

    private static double Along(ScenarioRun sim, string id) => Along(sim.Unit(id).Position.Xy);

    private static string Foremost(ScenarioRun sim, string team) => InAction(sim, team).MaxBy(id => Along(sim, id))!;

    /// <summary>The team farthest along the route (its place farthest along): the point.</summary>
    private static string PointTeam(ScenarioRun sim) => SpecSquad.ReferenceTeams.MaxBy(t => Along(SpecAdvance.Place(sim, t)))!;

    /// <summary>True if no fighter of another team is farther along the route than <paramref name="team"/>'s foremost fighter.</summary>
    private static bool NobodyPast(ScenarioRun sim, string team)
    {
        var level = Along(sim, Foremost(sim, team));
        return SpecSquad.ReferenceTeams.Where(t => t != team).SelectMany(t => InAction(sim, t)).All(id => Along(sim, id) <= level);
    }

    /// <summary>
    /// Runs until a team that has bounded is the point and ready to fire (AD2), with no fighter of another team past its
    /// foremost fighter's level; then 5 s more (a reaction time). Returns the team.
    /// </summary>
    private static string UntilPointReady(ScenarioRun sim)
    {
        sim.RunUntil(s =>
            {
                var team = PointTeam(s);
                var bound = SpecAdvance.Bounds(s).LastOrDefault(b => b.Team == team);
                return bound is not null && SpecAdvance.NotReadyToFire(s, bound).Count == 0 && NobodyPast(s, team);
            }, Long, "a team that bounded is the point and ready to fire");
        var point = PointTeam(sim);
        sim.RunFor(TimeSpan.FromSeconds(5));
        Assert.True(PointTeam(sim) == point && NobodyPast(sim, point), "the layout: no team should have passed the point within 5 s");
        return point;
    }

    private static void AssertKeepsToTheRoute(IEnumerable<SpecAdvance.Bound> bounds)
    {
        Assert.All(bounds, b => Assert.True(OffRoute(b.Point) < OffRoute(EnemyMiddle) / 2,
            $"bound {b.Command.Command} should keep to the route, not go for the enemy"));
    }

    private const string RjKnowsOfEveryRed = "rj knows of every red fighter";
    private const string TwoBounds = "two bounds";
    private const string MinuteAfterTwoBounds = "a minute after the second bound";
    private const string AtItsDestination = "the whole squad at its destination";
    private const string AdvanceEnds = "the advance ends";
    private const string PointIsReady = "a team that bounded is the point and ready to fire";

    /// <summary>What <see cref="PastTheEnemy"/> and <see cref="PointReady"/> record; each value is set by the stage that reaches its moment.</summary>
    private static readonly PastRecord Recorded = new();

    private sealed class PastRecord
    {
        /// <summary>When <see cref="PastTheEnemy"/>'s move was ordered.</summary>
        public double MovedAt { get; set; }

        /// <summary>The bounds at the tick the second bound was ordered.</summary>
        public IReadOnlyList<SpecAdvance.Bound> TwoBounds { get; set; } = [];

        /// <summary>rj's strikes at the tick the second bound was ordered.</summary>
        public int StrikesAtTwoBounds { get; set; }

        /// <summary><see cref="PointReady"/>'s point team.</summary>
        public string Point { get; set; } = "";
    }

    /// <summary>
    /// The squad moving past the weak enemy, run once in stages for the AW15b facts, which only read it (they must not
    /// order, step or run it on): until two bounds are ordered, a minute on, on until the whole squad is at its destination,
    /// and until the advance ends.
    /// </summary>
    private static readonly SharedRun PastTheEnemy = SharedRun.Start(RjKnowsOfEveryRed, () =>
        {
            var sim = Moving(OffTheRoute);
            Recorded.MovedAt = sim.TimeSeconds;
            return sim;
        })
        .Stage(TwoBounds, sim =>
        {
            sim.RunUntil(s => SpecAdvance.Bounds(s).Count >= 2, TwoMinutes, TwoBounds);
            (Recorded.TwoBounds, Recorded.StrikesAtTwoBounds) = (SpecAdvance.Bounds(sim), StrikesBy(sim));
        })
        // The squad cannot cover the 400 m route within a minute of its second bound, so this minute cannot pass the
        // moment the whole squad is at its destination: the next stage stops on the same tick as a run of its own.
        .Stage(MinuteAfterTwoBounds, sim => sim.RunFor(TimeSpan.FromMinutes(1)))
        // Long from MovedAt, as in a run of its own.
        .Stage(AtItsDestination, sim => sim.RunUntil(
            s => Members(s).All(id => s.Unit(id).Position.Xy.DistanceTo(East) <= SpecAdvance.ObjectiveRadiusMeters),
            Long - TimeSpan.FromSeconds(sim.TimeSeconds - Recorded.MovedAt), AtItsDestination))
        .Stage(AdvanceEnds, sim => sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(), TwoMinutes, AdvanceEnds));

    /// <summary>
    /// The squad moving past the weak enemy, run as <see cref="UntilPointReady"/> does, once in stages for the WD1 and WD2
    /// facts that only read it.
    /// </summary>
    private static readonly SharedRun PointReady = SharedRun.Start(RjKnowsOfEveryRed, () => Moving(OffTheRoute))
        .Stage(PointIsReady, sim => Recorded.Point = UntilPointReady(sim));

    // ---- AW15b: a transfer destroys an enemy off its route on the move ----

    [Fact]
    public void AW15b_on_a_move_an_enemy_off_the_route_does_not_halt_the_squad_it_bounds_on_along_its_route()
    {
        PastTheEnemy.Require(TwoBounds);
        var (twoBounds, strikes) = (Recorded.TwoBounds, Recorded.StrikesAtTwoBounds); // at the tick the second bound was ordered

        Assert.Equal(0, strikes);
        AssertKeepsToTheRoute(twoBounds);
    }

    [Fact]
    public void AW15b_the_squad_fires_at_the_enemy_as_it_bounds_past()
    {
        var sim = PastTheEnemy.Require(MinuteAfterTwoBounds);
        var twoBounds = Recorded.TwoBounds;
        var firstBound = twoBounds[0].Time;
        var minuteAfterTwoBounds = twoBounds[^1].Time + 60; // as long as a run of its own would go

        var reds = OffTheRoute.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        Assert.Contains(sim.Events.OfType<ShotFired>(), e => e.Time >= firstBound && e.Time <= minuteAfterTwoBounds && reds.Contains(e.TargetId));
    }

    [Fact]
    public void AW15b_the_squad_gets_to_its_destination_and_holds_there()
    {
        var sim = PastTheEnemy.Require(AdvanceEnds); // the whole squad at its destination, and the advance ended

        Assert.Equal(AdvanceEndReason.ObjectiveHeld, sim.Events.OfType<AdvanceEnded>().Single().Reason);
        Assert.Equal(0, StrikesBy(sim));
    }

    [Fact]
    public void AW15b_a_strong_enemy_off_the_route_is_passed_the_same_way()
    {
        var sim = Moving(StrongOffTheRoute);

        sim.RunUntil(s => SpecAdvance.Bounds(s).Count >= 2, TwoMinutes, "two bounds");

        Assert.Equal(0, StrikesBy(sim));
        AssertKeepsToTheRoute(SpecAdvance.Bounds(sim));
    }

    // ---- AW16b: a move ordered in contact follows the same rules ----

    [Fact]
    public void AW16b_a_move_ordered_in_contact_passes_an_enemy_off_the_route_by_bounds_not_in_formation()
    {
        // The squad, with no order, learns of red; at once the platoon leader orders the move east. No point in standing
        // up in a fire fight and walking on as if the enemy were not there (product owner, 2026-12-03).
        var sim = Lateral(OffTheRoute);
        sim.RunUntil(s => OffTheRoute.Any(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj learns of an enemy");

        sim.Order("rj", new MoveTo(East));
        sim.RunUntil(s => SpecAdvance.Bounds(s).Count >= 2, TwoMinutes, "two bounds");

        Assert.Equal(0, StrikesBy(sim));
        AssertKeepsToTheRoute(SpecAdvance.Bounds(sim));
    }

    // ---- WD1: the watch while bounding past an enemy ----

    [Fact]
    public void WD1_while_a_team_bounds_past_the_enemy_it_watches_straight_forward_and_the_teams_in_place_watch_the_enemy()
    {
        var sim = Moving(OffTheRoute);
        sim.RunUntil(s =>
            {
                if (SpecAdvance.Bounds(s).Count == 0 || SpecAdvance.TeamsMoving(s) is not [var team])
                {
                    return false;
                }

                return InAction(s, team).All(id => s.Unit(id).Velocity.Length > 0.1) &&
                    Members(s).Where(id => s.Squad("r1").Member(id).Team != team).All(id => s.Unit(id).Velocity.Length <= 1e-9);
            }, Long, "one team running on a bound, the others in place");
        var moving = SpecAdvance.TeamsMoving(sim).Single();

        foreach (var id in InAction(sim, moving))
        {
            Assert.True(SpecWatch.WatchesToward(sim, id, Advance),
                $"{id} (moving) should watch straight forward: {SpecWatch.DescribeToward(sim, [id], Advance)}");
        }

        foreach (var id in Members(sim).Where(id => sim.Squad("r1").Member(id).Team != moving))
        {
            Assert.True(SpecWatch.WatchesAnyOf(sim, id, Enemy),
                $"{id} (in place) should watch the enemy: {SpecWatch.Describe(sim, [id], EnemyMiddle)}");
        }
    }

    [Fact]
    public void WD1_when_the_team_that_moved_is_the_point_and_ready_its_foremost_fighter_watches_straight_forward_and_the_others_the_enemy()
    {
        var sim = PointReady.Require(PointIsReady);
        var point = Recorded.Point;
        var foremost = Foremost(sim, point);

        Assert.True(SpecWatch.WatchesToward(sim, foremost, Advance),
            $"{foremost} (the point's foremost) should watch straight forward: {SpecWatch.DescribeToward(sim, [foremost], Advance)}");
        foreach (var id in InAction(sim, point).Where(id => id != foremost))
        {
            Assert.True(SpecWatch.WatchesAnyOf(sim, id, Enemy), $"{id} should watch the enemy: {SpecWatch.Describe(sim, [id], EnemyMiddle)}");
        }
    }

    [Fact]
    public void WD1_the_point_fighter_watches_forward_until_the_first_fighter_of_a_passing_team_has_passed_his_level_then_turns_to_the_enemy()
    {
        var sim = Moving(OffTheRoute);
        var point = UntilPointReady(sim);
        var fighter = Foremost(sim, point);
        var level = Along(sim, fighter);
        var turnedEarly = new List<string>();

        sim.RunUntil(s =>
            {
                var passed = SpecSquad.ReferenceTeams.Where(t => t != point).SelectMany(t => InAction(s, t)).Any(id => Along(s, id) > level);
                if (!passed && !SpecWatch.WatchesToward(s, fighter, Advance))
                {
                    turnedEarly.Add($"t={s.TimeSeconds:0.0}: {SpecWatch.DescribeToward(s, [fighter], Advance)}");
                }

                return passed;
            }, Long, $"a fighter of another team passes {fighter}'s level");

        Assert.True(turnedEarly.Count == 0, $"{fighter} should watch forward until passed; {string.Join(" | ", turnedEarly.Take(3))}");
        sim.RunUntil(s => SpecWatch.WatchesAnyOf(s, fighter, Enemy), TimeSpan.FromSeconds(10), $"{fighter} turns to the enemy");
    }

    // ---- WD2: a bound past an enemy ends in a line along the advance that can fire at it ----

    [Fact]
    public void WD2_a_team_that_bounds_past_the_enemy_ends_in_a_line_at_least_50_degrees_off_the_bearing_to_it()
    {
        var sim = PointReady.Require(PointIsReady);
        var point = Recorded.Point;

        var members = InAction(sim, point).Select(id => sim.Unit(id).Position.Xy).OrderBy(Along).ToList();
        var line = members[^1] - members[0];
        var bearing = EnemyMiddle - SpecAdvance.Place(sim, point);
        var angle = Math.Acos(Math.Abs(line.Normalized().Dot(bearing.Normalized()))) * 180 / Math.PI;

        Assert.True(line.Length >= SpecSquad.IntervalMeters, $"the team should stand in a line, not a clump: {line.Length:0.0} m from end to end");
        Assert.True(angle >= 50, $"the team's line should run at least 50° off the bearing to the enemy, so all can fire: {angle:0}°; members at {string.Join(", ", members)}");
    }
}
