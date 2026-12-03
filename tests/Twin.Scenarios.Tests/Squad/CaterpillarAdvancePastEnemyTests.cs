using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Backlog 0006 part A2d: a transfer destroys an enemy off its route on the move (AW15b), and the squad's watch while it
/// bounds past (WD1, WD2).
/// <para>
/// Open flat ground 480 m × 320 m. The reference squad, returning fire with weapons that never hit, stands in a row from
/// rj at (40, 41) and is ordered east to (440, 41): a route 400 m long. Red fighters, holding fire, stand 130 m north of
/// the route's middle: within half the route's length but beyond the 100 m cap, so off the route (AW14).
/// </para>
/// </summary>
public class CaterpillarAdvancePastEnemyTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(40);

    private static readonly Vec2 Start = new(40, 41);
    private static readonly Vec2 East = new(440, 41);

    /// <summary>A weak enemy (two fighters) off the route.</summary>
    private static readonly (string Id, Vec2 At)[] OffTheRoute = [("red-a", new Vec2(230, 171)), ("red-b", new Vec2(250, 171))];

    /// <summary>A strong enemy (four fighters, 0004 UF8) off the route.</summary>
    private static readonly (string Id, Vec2 At)[] StrongOffTheRoute =
        [("red-a", new Vec2(220, 171)), ("red-b", new Vec2(235, 171)), ("red-c", new Vec2(250, 171)), ("red-d", new Vec2(265, 171))];

    private static readonly Vec2 EnemyMiddle = new(240, 171);

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    /// <summary>The squad ordered east, run until its leader knows of every red fighter.</summary>
    private static ScenarioRun Moving((string Id, Vec2 At)[] reds)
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

        var sim = scenario.Build().Order("rj", new MoveTo(East));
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

    private static Vec2 Forward(ScenarioRun sim, string id) => East - sim.Unit(id).Position.Xy;

    private static string Foremost(ScenarioRun sim, string team) => InAction(sim, team).MaxBy(id => sim.Unit(id).Position.X)!;

    /// <summary>The team farthest along the route (its place farthest east): the point.</summary>
    private static string PointTeam(ScenarioRun sim) => SpecSquad.ReferenceTeams.MaxBy(t => SpecAdvance.Place(sim, t).X)!;

    /// <summary>
    /// Runs until a team that has bounded is the point and ready to fire (AD2), with no member of another team past its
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

    private static bool NobodyPast(ScenarioRun sim, string team)
    {
        var level = sim.Unit(Foremost(sim, team)).Position.X;
        return SpecSquad.ReferenceTeams.Where(t => t != team).SelectMany(t => InAction(sim, t)).All(id => sim.Unit(id).Position.X <= level);
    }

    // ---- AW15b: a transfer destroys an enemy off its route on the move ----

    [Fact]
    public void AW15b_on_a_move_an_enemy_off_the_route_does_not_halt_the_squad_it_bounds_on_along_its_route()
    {
        var sim = Moving(OffTheRoute);

        sim.RunUntil(s => SpecAdvance.Bounds(s).Count >= 2, TwoMinutes, "two bounds");

        Assert.Equal(0, StrikesBy(sim));
        Assert.All(SpecAdvance.Bounds(sim), b => Assert.True(OffRoute(b.Point) < OffRoute(EnemyMiddle) / 2,
            $"bound {b.Command.Command} should keep to the route, not go for the enemy"));
    }

    [Fact]
    public void AW15b_the_squad_fires_at_the_enemy_as_it_bounds_past()
    {
        var sim = Moving(OffTheRoute);
        sim.RunUntil(s => SpecAdvance.Bounds(s).Count >= 2, TwoMinutes, "two bounds");
        var firstBound = SpecAdvance.Bounds(sim)[0].Time;

        sim.RunFor(TimeSpan.FromMinutes(1));

        var reds = OffTheRoute.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        Assert.Contains(sim.Events.OfType<ShotFired>(), e => e.Time >= firstBound && reds.Contains(e.TargetId));
    }

    [Fact]
    public void AW15b_the_squad_gets_to_its_destination_and_holds_there()
    {
        var sim = Moving(OffTheRoute);

        sim.RunUntil(s => Members(s).All(id => s.Unit(id).Position.Xy.DistanceTo(East) <= SpecAdvance.ObjectiveRadiusMeters),
            Long, "the whole squad at its destination");
        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(), TwoMinutes, "the advance ends");

        Assert.Equal(AdvanceEndReason.ObjectiveHeld, sim.Events.OfType<AdvanceEnded>().Single().Reason);
        Assert.Equal(0, StrikesBy(sim));
    }

    [Fact]
    public void AW15b_a_strong_enemy_off_the_route_is_passed_the_same_way()
    {
        var sim = Moving(StrongOffTheRoute);

        sim.RunUntil(s => SpecAdvance.Bounds(s).Count >= 2, TwoMinutes, "two bounds");

        Assert.Equal(0, StrikesBy(sim));
        Assert.All(SpecAdvance.Bounds(sim), b => Assert.True(OffRoute(b.Point) < OffRoute(EnemyMiddle) / 2,
            $"bound {b.Command.Command} should keep to the route"));
    }

    // ---- WD1: the watch while bounding past an enemy ----

    [Fact]
    public void WD1_while_a_team_bounds_past_the_enemy_it_watches_forward_and_the_teams_in_place_watch_the_enemy()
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
            Assert.True(SpecWatch.WatchesToward(sim, id, Forward(sim, id)),
                $"{id} (moving) should watch forward: {SpecWatch.Describe(sim, [id], East)}");
        }

        foreach (var id in Members(sim).Where(id => sim.Squad("r1").Member(id).Team != moving))
        {
            Assert.True(SpecWatch.WatchesPoint(sim, id, EnemyMiddle),
                $"{id} (in place) should watch the enemy: {SpecWatch.Describe(sim, [id], EnemyMiddle)}");
        }
    }

    [Fact]
    public void WD1_when_the_team_that_moved_is_the_point_and_ready_its_foremost_fighter_watches_forward_and_the_rest_the_enemy()
    {
        var sim = Moving(OffTheRoute);
        var point = UntilPointReady(sim);
        var foremost = Foremost(sim, point);

        Assert.True(SpecWatch.WatchesToward(sim, foremost, Forward(sim, foremost)),
            $"{foremost} (the point's foremost) should watch forward: {SpecWatch.Describe(sim, [foremost], East)}");
        foreach (var id in InAction(sim, point).Where(id => id != foremost))
        {
            Assert.True(SpecWatch.WatchesPoint(sim, id, EnemyMiddle), $"{id} should watch the enemy: {SpecWatch.Describe(sim, [id], EnemyMiddle)}");
        }
    }

    [Fact]
    public void WD1_the_point_fighter_watches_forward_until_a_passing_team_has_passed_his_level_and_then_turns_to_the_enemy()
    {
        // "Passed his level": the passing team's place (the mean of its members) lies farther east than he stands.
        var sim = Moving(OffTheRoute);
        var point = UntilPointReady(sim);
        var fighter = Foremost(sim, point);
        var level = sim.Unit(fighter).Position.X;
        var turnedEarly = new List<string>();

        sim.RunUntil(s =>
            {
                var passed = SpecSquad.ReferenceTeams.Where(t => t != point).Any(t => SpecAdvance.Place(s, t).X > level);
                if (!passed && !SpecWatch.WatchesToward(s, fighter, Forward(s, fighter)))
                {
                    turnedEarly.Add($"t={s.TimeSeconds:0.0}: {SpecWatch.Describe(s, [fighter], East)}");
                }

                return passed;
            }, Long, $"a team passes {fighter}'s level");

        Assert.True(turnedEarly.Count == 0, $"{fighter} should watch forward until passed; {string.Join(" | ", turnedEarly.Take(3))}");
        sim.RunUntil(s => SpecWatch.WatchesPoint(s, fighter, EnemyMiddle), TimeSpan.FromSeconds(10), $"{fighter} turns to the enemy");
    }

    // ---- WD2: a bound past an enemy ends in a line facing it ----

    [Fact]
    public void WD2_a_team_that_bounds_past_the_enemy_ends_in_a_line_facing_it_along_the_direction_of_movement()
    {
        var sim = Moving(OffTheRoute);
        var point = UntilPointReady(sim);

        var members = InAction(sim, point).Select(id => sim.Unit(id).Position.Xy).OrderBy(p => p.X).ToList();
        var line = members[^1] - members[0];
        var bearing = EnemyMiddle - SpecAdvance.Place(sim, point);
        var angle = Math.Acos(Math.Abs(line.Normalized().Dot(bearing.Normalized()))) * 180 / Math.PI;

        Assert.True(line.Length >= SpecSquad.IntervalMeters, $"the team should stand in a line, not a clump: {line.Length:0.0} m from end to end");
        Assert.True(angle >= 60, $"the team's line should face the enemy (run across the bearing to it): {angle:0}° from the bearing; members at {string.Join(", ", members)}");
    }
}
