using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Backlog 0006 part A2b (AW13–AW18): a transfer gets there, but an enemy on or near the route, if weak, is struck so it
/// cannot shoot the squad in the back; an attack finishes its enemy; the platoon leader's orders and the hold-fire rule stand
/// over the squad leader's own strike.
/// <para>
/// Two layouts on open flat ground, red fighters holding fire. <b>The lateral move</b>: 480 m × 320 m, the reference squad
/// in a row from rj at (40, 41), moving east to (440, 41), a route 400 m long. <b>The attack</b>: 240 m × 320 m, rj at
/// (100, 41), as in <see cref="CaterpillarAdvanceMissionTests"/>. Blue weapons never hit unless a test says so.
/// </para>
/// </summary>
public class CaterpillarAdvanceRouteTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan ThreeMinutes = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(40);

    private static readonly Vec2 Start = new(40, 41);
    private static readonly Vec2 East = new(440, 41);

    /// <summary>A weak enemy 60 m north of the lateral route's middle: on or near it (100 m on a 400 m route).</summary>
    private static readonly (string Id, Vec2 At)[] NearTheRoute = [("red-a", new Vec2(230, 101)), ("red-b", new Vec2(250, 101))];

    private static readonly Vec2 NearTheRouteMiddle = new(240, 101);

    private static readonly Vec2 AttackLeader = new(100, 41);
    private static readonly (string Id, Vec2 At)[] WeakNear = [("red-a", new Vec2(90, 181)), ("red-b", new Vec2(110, 181))];
    private static readonly Vec2 WeakNearMiddle = new(100, 181);

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    private static ScenarioRun Squad(
        (string Id, Vec2 At)[] reds, Vec2 leader, double widthMeters, Func<SquadMemberSpec, WeaponProfile>? weapons = null,
        RulesOfEngagement rules = RulesOfEngagement.ReturnFire)
    {
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: widthMeters, heightMeters: 320).Build())
            .WithSquad(SpecSquad.Reference(), leader, rules: rules, weapons: weapons);
        foreach (var (id, at) in reds)
        {
            scenario.WithFighter(id, at, Side.Red, RulesOfEngagement.HoldFire);
        }

        return scenario.Build();
    }

    private static ScenarioRun Lateral((string Id, Vec2 At)[] reds, Func<SquadMemberSpec, WeaponProfile>? weapons = null) =>
        Squad(reds, Start, widthMeters: 480, weapons);

    private static ScenarioRun AttackLayout(
        (string Id, Vec2 At)[] reds, Func<SquadMemberSpec, WeaponProfile>? weapons = null,
        RulesOfEngagement rules = RulesOfEngagement.ReturnFire) =>
        Squad(reds, AttackLeader, widthMeters: 240, weapons, rules);

    /// <summary>How far <paramref name="point"/> lies from the straight route from <paramref name="from"/> to <paramref name="to"/>.</summary>
    private static double OffRoute(Vec2 point, Vec2 from, Vec2 to)
    {
        var along = to - from;
        var t = Math.Clamp((point - from).Dot(along) / along.Dot(along), 0, 1);
        return point.DistanceTo(from + (along * t));
    }

    private static int StrikesBy(ScenarioRun sim, string leaderId) => sim.Events.OfType<CommandIssued>()
        .Count(e => e.AgentId == leaderId && e.Command.StartsWith(nameof(TakeObjective), StringComparison.Ordinal));

    private static IEnumerable<string> InAction(ScenarioRun sim) =>
        sim.Squad("r1").Members.Select(m => m.UnitId).Where(id => sim.Unit(id).Health != Health.OutOfAction);

    private static bool AllWithin(ScenarioRun sim, Vec2 point, double meters) =>
        InAction(sim).All(id => sim.Unit(id).Position.Xy.DistanceTo(point) <= meters);

    // ---- AW14, AW15: a movement order meets an enemy ----

    [Fact]
    public void AW15_on_a_move_a_weak_enemy_near_the_route_is_struck()
    {
        Assert.True(NearTheRoute.All(r => OffRoute(r.At, Start, East) < SpecAdvance.NearRouteMeters(Start.DistanceTo(East))),
            "the layout: the enemy should be near the route");
        var sim = Lateral(NearTheRoute, NeverHits).Order("rj", new MoveTo(East));

        sim.RunUntil(s => SpecAdvance.Bounds(s).Count > 0, TwoMinutes, "the strike's first bound");

        Assert.Equal(1, StrikesBy(sim, "rj"));
    }

    [Fact]
    public void AW14_AW15b_on_a_long_move_an_enemy_beyond_the_cap_is_off_the_route_and_the_squad_bounds_on_past_it()
    {
        // Changed with AW15b (product owner, 2026-12-03): the squad no longer halts and waits for orders, it bounds on
        // along its route; it does not strike the enemy.
        // 130 m north of a 400 m route: within half its length, but beyond the 100 m cap.
        (string Id, Vec2 At)[] beyondTheCap = [("red-a", new Vec2(230, 171)), ("red-b", new Vec2(250, 171))];
        var route = Start.DistanceTo(East);
        Assert.True(beyondTheCap.All(r =>
                OffRoute(r.At, Start, East) > SpecAdvance.NearRouteMaxMeters &&
                OffRoute(r.At, Start, East) < SpecAdvance.NearRouteFraction * route),
            "the layout: the enemy should be beyond the cap but within the fraction");
        var sim = Lateral(beyondTheCap, NeverHits).Order("rj", new MoveTo(East));
        sim.RunUntil(s => beyondTheCap.Any(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj learns of an enemy");

        sim.RunFor(ThreeMinutes);

        Assert.NotEmpty(SpecAdvance.Bounds(sim));
        Assert.All(SpecAdvance.Bounds(sim), b => Assert.True(OffRoute(b.Point, Start, East) < SpecAdvance.NearRouteMaxMeters / 2,
            $"bound {b.Command.Command} should keep to the route"));
        Assert.Equal(0, StrikesBy(sim, "rj"));
    }

    [Fact]
    public void AW14_on_a_short_move_the_band_is_half_the_route_and_an_enemy_beyond_it_is_off_the_route()
    {
        // A 120 m move: the band is 60 m. The enemy lies 80 m north of the route, within the cap but beyond the band.
        var shortEnd = new Vec2(160, 41);
        (string Id, Vec2 At)[] beyondTheBand = [("red-a", new Vec2(90, 121)), ("red-b", new Vec2(110, 121))];
        Assert.True(beyondTheBand.All(r =>
                OffRoute(r.At, Start, shortEnd) > SpecAdvance.NearRouteMeters(Start.DistanceTo(shortEnd)) &&
                OffRoute(r.At, Start, shortEnd) < SpecAdvance.NearRouteMaxMeters),
            "the layout: the enemy should be beyond the band but within the cap");
        var sim = Lateral(beyondTheBand, NeverHits).Order("rj", new MoveTo(shortEnd));
        sim.RunUntil(s => beyondTheBand.Any(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj learns of an enemy");

        sim.RunFor(ThreeMinutes);

        // Off the route, it is not struck; the squad bounds on along its route (AW15b, changed 2026-12-03).
        Assert.NotEmpty(SpecAdvance.Bounds(sim));
        Assert.All(SpecAdvance.Bounds(sim), b => Assert.True(OffRoute(b.Point, Start, shortEnd) < OffRoute(new Vec2(100, 121), Start, shortEnd) / 2,
            $"bound {b.Command.Command} should keep to the route"));
        Assert.Equal(0, StrikesBy(sim, "rj"));
    }

    // ---- AW16: an order given in contact goes on ----

    [Fact]
    public void AW16b_a_move_ordered_in_contact_strikes_a_weak_enemy_near_the_route_as_any_move_does()
    {
        // Changed with AW16b (product owner, 2026-12-03; was: the squad walks on to its destination, no strike). One red
        // fighter near the route. The squad, with no order, learns of it; at once the platoon leader orders the move east.
        // The move follows AW15: a weak enemy near the route is struck.
        (string Id, Vec2 At)[] red = [("red-a", NearTheRouteMiddle)];
        var sim = Lateral(red, NeverHits);
        sim.RunUntil(s => s.Simulation.KnowsOf("rj", "red-a"), TwoMinutes, "rj learns of red");

        sim.Order("rj", new MoveTo(East));
        sim.RunUntil(s => SpecAdvance.Bounds(s).Count > 0, TwoMinutes, "the strike's first bound");

        Assert.Equal(1, StrikesBy(sim, "rj"));
    }

    [Fact]
    public void AW16c_a_move_ordered_in_contact_passes_a_strong_enemy_near_the_route_by_bounds()
    {
        // Product owner, 2026-12-03: there must be a way to move in a fight even against a strong enemy, or no manoeuvre in
        // contact can be made. Four red fighters (strong, 0004 UF8) 60 m north of the route's middle, near the route. The
        // squad, with no order, learns of them all; then the platoon leader orders the move east. It goes on by bounds,
        // firing (AW15b), and does not strike. (A strong enemy the squad meets on the move, with no new order, still halts
        // it: AW5.)
        (string Id, Vec2 At)[] strong =
            [("red-a", new Vec2(220, 101)), ("red-b", new Vec2(235, 101)), ("red-c", new Vec2(250, 101)), ("red-d", new Vec2(265, 101))];
        var sim = Lateral(strong, NeverHits);
        sim.RunUntil(s => strong.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of every red fighter");
        var ordered = sim.TimeSeconds;

        sim.Order("rj", new MoveTo(East));
        sim.RunUntil(s => SpecAdvance.Bounds(s).Count(b => b.Time >= ordered) >= 2, TwoMinutes, "two bounds after the order");

        Assert.DoesNotContain(sim.Events.OfType<CommandIssued>(), e =>
            e.AgentId == "rj" && e.Time >= ordered && e.Command.StartsWith(nameof(TakeObjective), StringComparison.Ordinal));
    }

    // ---- AW17: taking an objective strikes a weak enemy near the route, then goes on ----

    [Fact]
    public void AW17_while_taking_an_objective_the_squad_strikes_a_weak_enemy_near_the_route()
    {
        // Nothing hits, so the enemy stays in action: the squad takes its positions and stays in them (AW13).
        var sim = Lateral(NearTheRoute, NeverHits).Order("rj", new TakeObjective(East));

        sim.RunUntil(s => AllWithin(s, NearTheRouteMiddle, SpecAdvance.ObjectiveRadiusMeters), Long,
            "the whole squad on the enemy's positions");
    }

    [Fact]
    public void AW17_once_the_enemy_near_the_route_is_out_of_action_the_squad_goes_on_to_its_objective()
    {
        var sim = Lateral(NearTheRoute).Order("rj", new TakeObjective(East));

        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(e => e.Reason == AdvanceEndReason.ObjectiveHeld), Long,
            "the squad holds its objective");

        Assert.All(NearTheRoute, r => Assert.Equal(Health.OutOfAction, sim.Unit(r.Id).Health));
        Assert.True(AllWithin(sim, East, SpecAdvance.ObjectiveRadiusMeters), "the whole squad should be on its objective");
    }

    // ---- AW13: an attack finishes its enemy ----

    [Fact]
    public void AW13_an_attack_whose_enemy_survives_stays_in_its_positions_and_fights_it()
    {
        // Replaces the provisional rule (go on past an enemy still in action), rejected by the product owner 2026-12-02.
        var objective = new Vec2(100, 281);
        var sim = AttackLayout(WeakNear, NeverHits).Order("rj", new Attack(objective));
        sim.RunUntil(s => AllWithin(s, WeakNearMiddle, SpecAdvance.ObjectiveRadiusMeters), Long,
            "the whole squad on the enemy's positions");

        sim.RunFor(TimeSpan.FromMinutes(20));

        Assert.All(WeakNear, r => Assert.NotEqual(Health.OutOfAction, sim.Unit(r.Id).Health));
        Assert.Empty(sim.Events.OfType<AdvanceEnded>());
        Assert.True(InAction(sim).All(id => sim.Unit(id).Position.Y <= WeakNearMiddle.Y + SpecAdvance.ObjectiveRadiusMeters),
            "no member should have gone on toward the objective");
    }

    [Fact]
    public void AW13_an_enemy_that_moves_away_from_its_positions_is_struck_again_where_it_is()
    {
        var sim = AttackLayout(WeakNear, NeverHits).Order("rj", new Attack(new Vec2(100, 281)));
        sim.RunUntil(s => AllWithin(s, WeakNearMiddle, SpecAdvance.ObjectiveRadiusMeters), Long,
            "the whole squad on the enemy's positions");
        sim.RunFor(TimeSpan.FromSeconds(60)); // the squad settles on the positions it took

        // The pair withdraws 100 m east and 60 m south, in view on the open ground.
        (string Id, Vec2 At)[] withdrawn = [("red-a", new Vec2(195, 121)), ("red-b", new Vec2(215, 121))];
        sim.Order("red-a", new MoveTo(withdrawn[0].At)).Order("red-b", new MoveTo(withdrawn[1].At));
        // Under the squad's fire the pair is suppressed and crawls: the withdrawal takes minutes. The squad follows it as
        // it goes (A2c).
        sim.RunUntil(s => withdrawn.All(r => s.Unit(r.Id).Position.Xy.DistanceTo(r.At) <= 1), Long, "the pair has withdrawn");

        // The squad strikes where its leader believes the pair is (backlog 0015 B4: reports carry an error), so the test
        // measures from that belief, and checks the belief is within the report error of the truth (Arttu, 2026-12-14).
        sim.RunUntil(s => BelievedMiddleOf(s, "rj", "red-a", "red-b") is { } believed &&
                          AllWithin(s, believed, SpecAdvance.ObjectiveRadiusMeters), Long,
            "the whole squad on where rj believes the enemy's new positions are");
        foreach (var (id, _) in withdrawn)
        {
            var truth = sim.Unit(id).Position.Xy;
            var range = InAction(sim).Max(m => sim.Unit(m).Position.Xy.DistanceTo(truth));
            var believed = SpecTracking.KnownPosition(sim, "rj", id)!.Value;
            Assert.True(believed.DistanceTo(truth) <= SpecBelief.ReportErrorBound(range) + 1e-6,
                $"rj believes {id} at {believed}, {believed.DistanceTo(truth):0.#} m from where it is: more than a report's error");
        }
    }

    /// <summary>The middle of where <paramref name="agentId"/> believes the enemies are; null if it knows any of them not.</summary>
    private static Vec2? BelievedMiddleOf(ScenarioRun sim, string agentId, params string[] enemyIds)
    {
        var known = enemyIds.Select(id => SpecTracking.KnownPosition(sim, agentId, id)).ToList();
        return known.Any(p => p is null)
            ? null
            : new Vec2(known.Average(p => p!.Value.X), known.Average(p => p!.Value.Y));
    }

    // ---- AW18: hold fire stops the squad leader's own strike ----

    [Fact]
    public void AW18_a_squad_leader_holding_fire_does_not_strike_on_its_own()
    {
        var sim = AttackLayout(WeakNear, NeverHits, RulesOfEngagement.HoldFire);
        sim.RunUntil(s => WeakNear.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of both red fighters");

        sim.RunFor(ThreeMinutes);

        Assert.Empty(SpecAdvance.Bounds(sim));
        Assert.Equal(0, StrikesBy(sim, "rj"));
    }

    [Fact]
    public void AW18_the_platoon_leaders_attack_still_applies_to_a_squad_holding_fire()
    {
        var sim = AttackLayout(WeakNear, NeverHits, RulesOfEngagement.HoldFire).Order("rj", new Attack(new Vec2(100, 281)));

        sim.RunUntil(s => SpecAdvance.Bounds(s).Count > 0, TwoMinutes, "the attack's first bound");
    }
}
