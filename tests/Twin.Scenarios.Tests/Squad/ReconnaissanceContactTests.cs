using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Backlog 0006 part A2d, RC1–RC3 (resolves Q11, Q12): on the platoon leader's order to reconnoitre, an enemy the squad
/// meets starts a reconnaissance contact, not a contact: the squad halts and stays quiet, returns fire if fired on, and
/// its teams watch by direction (the enemy, the main direction, the rest of the 360° and the air), without fire areas.
/// <para>
/// Open flat ground 320 m × 400 m. The reference squad stands in a row from rj at (100, 41) and is ordered to reconnoitre
/// (100, 381), north: its main direction. It goes in file, the point team first, then the command and support teams.
/// For the watch (RC3) one red fighter lies prone behind low cover (0.6 m, as in <see cref="SpottingLayouts"/>) either
/// ahead to the right at (230, 261) or behind to the right at (230, 61), and stands up once rj has passed y = 141.
/// </para>
/// </summary>
public class ReconnaissanceContactTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan ThreeMinutes = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);

    private static readonly Vec2 Start = new(100, 41);
    private static readonly Vec2 Point = new(100, 381);
    private static readonly Vec2 North = new(0, 1);

    /// <summary>Ahead of the squad and to its right, when it stands up.</summary>
    private static readonly Vec2 Ahead = new(230, 261);

    /// <summary>Behind the squad and to its right, when it stands up.</summary>
    private static readonly Vec2 Behind = new(230, 61);

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    /// <summary>Low cover south and west of <see cref="Ahead"/> and north and west of <see cref="Behind"/>.</summary>
    private static TestMap Cover(TestMap map) => map
        .WithMound(fromX: 215, fromY: 251, toX: 245, toY: 253, height: 0.6)
        .WithMound(fromX: 219, fromY: 253, toX: 221, toY: 275, height: 0.6)
        .WithMound(fromX: 215, fromY: 69, toX: 245, toY: 71, height: 0.6)
        .WithMound(fromX: 219, fromY: 51, toX: 221, toY: 69, height: 0.6);

    private static ScenarioRun Reconnoitring(
        (string Id, Vec2 At)[] reds, RulesOfEngagement squadRules, RulesOfEngagement redRules = RulesOfEngagement.HoldFire,
        RulesOfEngagement? firstRedRules = null, bool exactReports = false)
    {
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(Cover(TestMap.Create(widthMeters: 320, heightMeters: 400)).Build())
            .WithSquad(SpecSquad.Reference(), Start, rules: squadRules, weapons: NeverHits);
        if (exactReports)
        {
            scenario.WithCombatRules(SpecBelief.ExactReports);
        }

        foreach (var (id, at) in reds)
        {
            scenario.WithFighter(id, at, Side.Red, id == reds[0].Id && firstRedRules is { } first ? first : redRules);
        }

        return scenario.Build().Order("rj", new Reconnoitre(Point));
    }

    /// <summary>A weak enemy (two fighters) or a strong one (four, 0004 UF8), standing in the open north-east of the squad.</summary>
    private static (string Id, Vec2 At)[] InTheOpen(int count) =>
        [.. Enumerable.Range(0, count).Select(i => ($"red-{(char)('a' + i)}", new Vec2(170 + (i * 10), 161)))];

    private static IEnumerable<string> InAction(ScenarioRun sim, string team) =>
        SpecAdvance.TeamMembers(sim, team).Where(id => sim.Unit(id).Health != Health.OutOfAction);

    private static IEnumerable<string> Members(ScenarioRun sim) => SpecSquad.ReferenceTeams.SelectMany(t => InAction(sim, t));

    private static bool IsBlue(ScenarioRun sim, string id) => sim.Squad("r1").Members.Any(m => m.UnitId == id);

    private static int StrikesBy(ScenarioRun sim) => sim.Events.OfType<CommandIssued>()
        .Count(e => e.AgentId == "rj" && e.Command.StartsWith(nameof(TakeObjective), StringComparison.Ordinal));

    private static int FireDistributions(ScenarioRun sim) =>
        sim.Events.OfType<CommandIssued>().Count(e => e.AgentId == "rj" && e.Command == nameof(DirectSquadFire));

    /// <summary>The teams' roles when the leader learns of the enemy, by their places then.</summary>
    private sealed record Roles(string NearestEnemy, IReadOnlyList<string> ByMainDirection);

    /// <summary>
    /// The squad, holding fire, on its way north; red, hidden at <paramref name="red"/>, stands up once rj has passed
    /// y = 141. Runs until rj knows of red and returns the teams' roles at that moment.
    /// </summary>
    private static (ScenarioRun Sim, Roles Roles) InContact(Vec2 red)
    {
        var sim = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(Cover(TestMap.Create(widthMeters: 320, heightMeters: 400)).Build())
            .WithSquad(SpecSquad.Reference(), Start)
            .WithFighter("red", red, Side.Red, RulesOfEngagement.HoldFire)
            .Build()
            .Order("red", new SetPosture(Posture.Prone))
            .Order("rj", new Reconnoitre(Point));
        sim.RunUntil(s => s.Unit("rj").Position.Y > 141, TenMinutes, "rj past y = 141");
        Assert.False(sim.Simulation.KnowsOf("rj", "red"), "the layout: red should still be hidden");

        sim.RedStandsUp().RunUntil(s => s.Simulation.KnowsOf("rj", "red"), TwoMinutes, "rj knows of red");
        var nearest = SpecSquad.ReferenceTeams.MinBy(t => SpecAdvance.Place(sim, t).DistanceTo(red))!;
        var byMain = SpecSquad.ReferenceTeams.OrderByDescending(t => SpecAdvance.Place(sim, t).Y).ToList();
        return (sim, new Roles(nearest, byMain));
    }

    private static void AssertWatchesNorth(ScenarioRun sim, IEnumerable<string> ids)
    {
        foreach (var id in ids.Where(id => id != "kk"))
        {
            Assert.True(SpecWatch.WatchesToward(sim, id, North),
                $"{id} should watch north, the main direction: {SpecWatch.DescribeToward(sim, [id], North)}");
        }
    }

    // ---- RC1: the order ----

    [Fact]
    public void RC1_with_no_enemy_the_squad_goes_to_the_point_it_reconnoitres()
    {
        var sim = Reconnoitring([], RulesOfEngagement.HoldFire);

        sim.RunUntil(s => s.Unit("rj").Position.Xy.DistanceTo(Point) <= 1, TenMinutes, "rj at the point");
    }

    // ---- RC2: a reconnaissance contact ----

    [Theory]
    [InlineData(2)] // weak
    [InlineData(4)] // strong
    public void RC2_a_new_enemy_halts_the_squad_and_its_leader_neither_strikes_nor_distributes_fire_nor_does_anyone_fire(int reds)
    {
        // The squad returns fire, so on any other order its leader would distribute fire and, against a weak enemy, strike.
        var red = InTheOpen(reds);
        var sim = Reconnoitring(red, RulesOfEngagement.ReturnFire);
        sim.RunUntil(s => red.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of every red fighter");

        sim.RunFor(ThreeMinutes);

        Assert.True(sim.Squad("r1").IsHalted, "the squad should be halted");
        Assert.Empty(SpecAdvance.Bounds(sim));
        Assert.Equal(0, StrikesBy(sim));
        Assert.Equal(0, FireDistributions(sim));
        Assert.DoesNotContain(sim.Events.OfType<ShotFired>(), e => IsBlue(sim, e.AgentId));
    }

    [Theory]
    [InlineData(RulesOfEngagement.ReturnFire)]
    [InlineData(RulesOfEngagement.HoldFire)]
    public void RC2_fired_on_in_a_reconnaissance_contact_the_squad_returns_fire_whatever_its_rules(RulesOfEngagement rules)
    {
        // Q12 (product owner, 2026-12-03): it always returns fire, at the least to break contact; a squad told to hold
        // fire too.
        var sim = Reconnoitring(InTheOpen(1), rules, redRules: RulesOfEngagement.FreeFire)
            .Order("red-a", new Watch(new Vec2(0, -1))); // red faces the squad, so it sees it and opens fire
        sim.RunUntil(s => s.Events.OfType<ShotFired>().Any(e => e.AgentId == "red-a"), TwoMinutes, "red fires at the squad");

        sim.RunUntil(s => s.Events.OfType<ShotFired>().Any(e => IsBlue(s, e.AgentId) && e.TargetId == "red-a"),
            TimeSpan.FromMinutes(1), "the squad returns fire");
    }

    // ---- RC2b: fired on, a reconnaissance contact becomes a contact ----

    /// <summary>
    /// Two red fighters in the open: red-a fires on the squad (it faces it), red-b holds fire. Run until red-a fires.
    /// With <paramref name="exactReports"/> reports carry no report error (<see cref="SpecBelief.ExactReports"/>).
    /// </summary>
    private static ScenarioRun FiredOn(RulesOfEngagement rules, bool exactReports = false)
    {
        var sim = Reconnoitring(InTheOpen(2), rules, firstRedRules: RulesOfEngagement.FreeFire, exactReports: exactReports)
            .Order("red-a", new Watch(new Vec2(0, -1)));
        sim.RunUntil(s => s.Events.OfType<ShotFired>().Any(e => e.AgentId == "red-a"), TwoMinutes, "red-a fires at the squad");
        return sim;
    }

    [Theory]
    [InlineData(RulesOfEngagement.ReturnFire)]
    [InlineData(RulesOfEngagement.HoldFire)]
    public void RC2b_fired_on_the_reconnaissance_contact_becomes_a_contact_and_the_leader_distributes_fire(RulesOfEngagement rules)
    {
        // Product owner, 2026-12-03: fire is opened by the squad as a whole, at every target, as in a contact (most likely
        // followed by breaking contact, Q13). A squad told to hold fire returns fire too (Q12): fired on, it fights as one
        // returning fire.
        var sim = FiredOn(rules);

        sim.RunUntil(s => FireDistributions(s) > 0, TimeSpan.FromMinutes(1), "rj distributes fire");
    }

    [Theory]
    [InlineData(RulesOfEngagement.ReturnFire)]
    [InlineData(RulesOfEngagement.HoldFire)]
    public void RC2b_fired_on_the_squad_fires_at_every_enemy_not_only_at_the_one_firing(RulesOfEngagement rules)
    {
        // Exact reports: this behaviour is specified for them so far (backlog 0015 B4, open question).
        var sim = FiredOn(rules, exactReports: true);

        sim.RunUntil(s => s.Events.OfType<ShotFired>().Any(e => IsBlue(s, e.AgentId) && e.TargetId == "red-b"),
            TwoMinutes, "the squad fires at red-b, which holds fire");
    }

    // ---- RC3: the watch, by direction (±15°) ----

    [Fact]
    public void RC3_the_team_nearest_the_enemy_and_the_machine_gunner_watch_the_enemy()
    {
        var (sim, roles) = InContact(Ahead);
        sim.RunFor(TimeSpan.FromSeconds(60));

        foreach (var id in InAction(sim, roles.NearestEnemy).Append("kk").Distinct())
        {
            Assert.True(SpecWatch.WatchesAnyOf(sim, id, [Ahead]), $"{id} should watch the enemy: {SpecWatch.Describe(sim, [id], Ahead)}");
        }
    }

    [Fact]
    public void RC3_the_team_nearest_the_main_direction_watches_it()
    {
        // Red behind: the support team, at the file's tail, is nearest it; the point team, at the head, the main direction.
        var (sim, roles) = InContact(Behind);
        Assert.True(roles.NearestEnemy != roles.ByMainDirection[0], "the layout: different teams should be nearest the enemy and the main direction");
        sim.RunFor(TimeSpan.FromSeconds(60));

        AssertWatchesNorth(sim, InAction(sim, roles.ByMainDirection[0]));
    }

    [Fact]
    public void RC3_if_the_team_nearest_the_main_direction_watches_the_enemy_the_next_comes_up_alongside_it_and_watches_the_main_direction()
    {
        // Red ahead: the point team, at the file's head, is nearest both; the command team comes up alongside it.
        var (sim, roles) = InContact(Ahead);
        Assert.True(roles.NearestEnemy == roles.ByMainDirection[0], "the layout: the same team should be nearest the enemy and the main direction");
        var (first, next) = (roles.ByMainDirection[0], roles.ByMainDirection[1]);

        sim.RunUntil(s => Math.Abs(SpecAdvance.Place(s, next).Y - SpecAdvance.Place(s, first).Y) <= SpecAdvance.InLineDepthMeters &&
                InAction(s, next).All(id => s.Unit(id).Velocity.Length <= 1e-9),
            TwoMinutes, $"the {next} team comes up alongside the {first} team");
        sim.RunFor(TimeSpan.FromSeconds(10));

        AssertWatchesNorth(sim, InAction(sim, next));
    }

    [Fact]
    public void RC3_the_remaining_team_watches_the_air_and_the_squad_covers_every_direction()
    {
        var (sim, roles) = InContact(Ahead);
        var main = roles.ByMainDirection[0] == roles.NearestEnemy ? roles.ByMainDirection[1] : roles.ByMainDirection[0];
        var remaining = SpecSquad.ReferenceTeams.Single(t => t != roles.NearestEnemy && t != main);
        sim.RunFor(TimeSpan.FromSeconds(60));

        Assert.Contains(InAction(sim, remaining), id => sim.Unit(id).WatchesAir);
        Assert.DoesNotContain(InAction(sim, roles.NearestEnemy).Concat(InAction(sim, main)), id => id != "kk" && sim.Unit(id).WatchesAir);
        var uncovered = Enumerable.Range(0, 36).Select(i => i * 10.0)
            .Where(deg => !Members(sim).Any(id => sim.Unit(id).Observes(SpecSpotting.Turned(North, deg))))
            .ToList();
        Assert.True(uncovered.Count == 0, $"no member observes the directions {string.Join(", ", uncovered)}° (clockwise from north)");
    }
}
