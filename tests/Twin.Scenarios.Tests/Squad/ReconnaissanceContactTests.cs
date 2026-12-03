using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Backlog 0006 part A2d, RC1–RC3 (resolves Q11, Q12): on the platoon leader's order to reconnoitre, an enemy the squad
/// meets starts a reconnaissance contact, not a contact: the squad halts and stays quiet, and its teams watch by
/// direction (the enemy, the main direction, the rest of the 360° and the air), without fire areas.
/// <para>
/// Open flat ground 320 m × 320 m. The reference squad stands in a row from rj at (100, 41) and is ordered to reconnoitre
/// (100, 281), north: its main direction. Red fighters stand north-east of it, at about 50° off that direction.
/// </para>
/// </summary>
public class ReconnaissanceContactTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan ThreeMinutes = TimeSpan.FromMinutes(3);

    private static readonly Vec2 Point = new(100, 281);
    private static readonly Vec2 North = new(0, 1);
    private static readonly Vec2 Red = new(230, 161);

    /// <summary>A weak enemy (two fighters) or a strong one (four, 0004 UF8), all standing near <see cref="Red"/>.</summary>
    private static (string Id, Vec2 At)[] Reds(int count) =>
        [.. Enumerable.Range(0, count).Select(i => ($"red-{(char)('a' + i)}", Red + new Vec2(i * 10, 0)))];

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    private static ScenarioRun Reconnoitring(
        (string Id, Vec2 At)[] reds, RulesOfEngagement squadRules, RulesOfEngagement redRules = RulesOfEngagement.HoldFire)
    {
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 320, heightMeters: 320).Build())
            .WithSquad(SpecSquad.Reference(), new Vec2(100, 41), rules: squadRules, weapons: NeverHits);
        foreach (var (id, at) in reds)
        {
            scenario.WithFighter(id, at, Side.Red, redRules);
        }

        return scenario.Build().Order("rj", new Reconnoitre(Point));
    }

    private static IEnumerable<string> InAction(ScenarioRun sim, string team) =>
        SpecAdvance.TeamMembers(sim, team).Where(id => sim.Unit(id).Health != Health.OutOfAction);

    private static IEnumerable<string> Members(ScenarioRun sim) => SpecSquad.ReferenceTeams.SelectMany(t => InAction(sim, t));

    private static bool IsBlue(ScenarioRun sim, string id) => sim.Squad("r1").Members.Any(m => m.UnitId == id);

    private static int StrikesBy(ScenarioRun sim) => sim.Events.OfType<CommandIssued>()
        .Count(e => e.AgentId == "rj" && e.Command.StartsWith(nameof(TakeObjective), StringComparison.Ordinal));

    private static int FireDistributions(ScenarioRun sim) =>
        sim.Events.OfType<CommandIssued>().Count(e => e.AgentId == "rj" && e.Command == nameof(DirectSquadFire));

    /// <summary>
    /// The squad, holding fire, in a reconnaissance contact with two red fighters: run until rj knows of both, then 30 s
    /// (time for the watch to be given). Returns the teams from nearest the enemy to farthest (by their places).
    /// </summary>
    private static (ScenarioRun Sim, string Nearest, string Next, string Remaining) InContact()
    {
        var reds = Reds(2);
        var sim = Reconnoitring(reds, RulesOfEngagement.HoldFire);
        sim.RunUntil(s => reds.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of both red fighters");
        sim.RunFor(TimeSpan.FromSeconds(30));
        var teams = SpecSquad.ReferenceTeams.OrderBy(t => SpecAdvance.Place(sim, t).DistanceTo(Red)).ToList();
        return (sim, teams[0], teams[1], teams[2]);
    }

    // ---- RC1: the order ----

    [Fact]
    public void RC1_with_no_enemy_the_squad_goes_to_the_point_it_reconnoitres()
    {
        var sim = Reconnoitring([], RulesOfEngagement.HoldFire);

        sim.RunUntil(s => s.Unit("rj").Position.Xy.DistanceTo(Point) <= 1, TimeSpan.FromMinutes(10), "rj at the point");
    }

    // ---- RC2: a reconnaissance contact ----

    [Theory]
    [InlineData(2)] // weak
    [InlineData(4)] // strong
    public void RC2_a_new_enemy_halts_the_squad_and_its_leader_neither_strikes_nor_distributes_fire_nor_does_anyone_fire(int reds)
    {
        // The squad returns fire, so on any other order its leader would distribute fire and, against a weak enemy, strike.
        var red = Reds(reds);
        var sim = Reconnoitring(red, RulesOfEngagement.ReturnFire);
        sim.RunUntil(s => red.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of every red fighter");

        sim.RunFor(ThreeMinutes);

        Assert.True(sim.Squad("r1").IsHalted, "the squad should be halted");
        Assert.Empty(SpecAdvance.Bounds(sim));
        Assert.Equal(0, StrikesBy(sim));
        Assert.Equal(0, FireDistributions(sim));
        Assert.DoesNotContain(sim.Events.OfType<ShotFired>(), e => IsBlue(sim, e.AgentId));
    }

    [Fact]
    public void RC2_fired_on_in_a_reconnaissance_contact_the_squad_returns_fire()
    {
        // Q12 (product owner, 2026-12-03): it always returns fire, at the least to break contact.
        var sim = Reconnoitring(Reds(1), RulesOfEngagement.ReturnFire, redRules: RulesOfEngagement.FreeFire);
        sim.RunUntil(s => s.Events.OfType<ShotFired>().Any(e => e.AgentId == "red-a"), TwoMinutes, "red fires at the squad");

        sim.RunUntil(s => s.Events.OfType<ShotFired>().Any(e => IsBlue(s, e.AgentId) && e.TargetId == "red-a"),
            TimeSpan.FromMinutes(1), "the squad returns fire");
    }

    // ---- RC3: the watch, by direction ----

    [Fact]
    public void RC3_the_team_nearest_the_enemy_and_the_machine_gunner_watch_the_enemy()
    {
        var (sim, nearest, _, _) = InContact();

        foreach (var id in InAction(sim, nearest).Append("kk").Distinct())
        {
            Assert.True(SpecWatch.WatchesPoint(sim, id, Red), $"{id} should watch the enemy: {SpecWatch.Describe(sim, [id], Red)}");
        }
    }

    [Fact]
    public void RC3_the_next_team_watches_the_main_direction()
    {
        var (sim, _, next, _) = InContact();

        foreach (var id in InAction(sim, next).Where(id => id != "kk"))
        {
            Assert.True(SpecWatch.WatchesToward(sim, id, North),
                $"{id} should watch north, the main direction: {SpecWatch.OffDegrees(sim, id, North):0}° off");
        }
    }

    [Fact]
    public void RC3_the_remaining_team_watches_the_air_and_the_squad_covers_every_direction()
    {
        var (sim, nearest, next, remaining) = InContact();

        Assert.Contains(InAction(sim, remaining), id => sim.Unit(id).WatchesAir);
        Assert.DoesNotContain(InAction(sim, nearest).Concat(InAction(sim, next)), id => id != "kk" && sim.Unit(id).WatchesAir);
        var uncovered = Enumerable.Range(0, 36).Select(i => i * 10.0)
            .Where(deg => !Members(sim).Any(id => sim.Unit(id).Observes(SpecSpotting.Turned(North, deg))))
            .ToList();
        Assert.True(uncovered.Count == 0, $"no member observes the directions {string.Join(", ", uncovered)}° (clockwise from north)");
    }
}
