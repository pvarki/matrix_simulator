using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// The squad's mission and the squad leader's own strike (backlog 0006, part A2 refined, AW9–AW12): defend (no strike, no
/// chase), attack (strike every enemy met, weak or strong, then go on), and taking an objective (go on past a weak enemy).
/// <para>
/// Open flat ground 240 m × 320 m. The reference squad stands in a row from rj at (100, 41) facing north. Red fighters
/// hold fire. Blue weapons never hit unless a test says so.
/// </para>
/// </summary>
public class CaterpillarAdvanceMissionTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan ThreeMinutes = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(40);
    private static readonly Vec2 Leader = new(100, 41);

    private static readonly (string Id, Vec2 At)[] WeakNear = [("red-a", new Vec2(90, 181)), ("red-b", new Vec2(110, 181))];

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    private static ScenarioRun Squad(
        (string Id, Vec2 At)[] reds, Func<SquadMemberSpec, WeaponProfile>? weapons = null, Func<TestMap, TestMap>? map = null)
    {
        var world = (map ?? (m => m))(TestMap.Create(widthMeters: 240, heightMeters: 320)).Build();
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(world)
            .WithSquad(SpecSquad.Reference(), Leader, rules: RulesOfEngagement.ReturnFire, weapons: weapons);
        foreach (var (id, at) in reds)
        {
            scenario.WithFighter(id, at, Side.Red, RulesOfEngagement.HoldFire);
        }

        return scenario.Build();
    }

    private static int StrikesBy(ScenarioRun sim, string leaderId) => sim.Events.OfType<CommandIssued>()
        .Count(e => e.AgentId == leaderId && e.Command.StartsWith(nameof(TakeObjective), StringComparison.Ordinal));

    // ---- AW10: defend ----

    [Fact]
    public void AW10_a_squad_defending_where_it_stands_does_not_strike_a_weak_enemy()
    {
        var sim = Squad(WeakNear, NeverHits).Order("rj", new Defend(Leader));
        sim.RunUntil(s => WeakNear.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of both red fighters");

        sim.RunFor(ThreeMinutes);

        Assert.Empty(SpecAdvance.Bounds(sim));
        Assert.Equal(0, StrikesBy(sim, "rj"));
    }

    [Fact]
    public void AW10_a_squad_sent_to_defend_a_point_goes_there_and_then_holds_without_striking()
    {
        // The point (100, 101) lies 60 m north of the row; the weak enemy is 80 m beyond it. In contact the squad bounds
        // there (as on TakeObjective), and holds: it does not go on to strike.
        var point = new Vec2(100, 101);
        var sim = Squad(WeakNear, NeverHits);
        sim.RunUntil(s => WeakNear.Any(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj learns of an enemy");
        sim.Order("rj", new Defend(point));

        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(), Long, "the squad gets to the point");
        var bounds = SpecAdvance.Bounds(sim).Count;
        sim.RunFor(ThreeMinutes);

        Assert.Equal(AdvanceEndReason.ObjectiveHeld, sim.Events.OfType<AdvanceEnded>().First().Reason);
        foreach (var member in sim.Squad("r1").Members)
        {
            sim.Unit(member.UnitId).Should().BeAt(point, toleranceMeters: SpecAdvance.ObjectiveRadiusMeters);
        }

        Assert.Equal(bounds, SpecAdvance.Bounds(sim).Count);
        Assert.True(sim.Squad("r1").Members.All(m => WeakNear.All(r => sim.Unit(m.UnitId).Position.Xy.DistanceTo(r.At) > 50)),
            "no member should have gone on toward the enemy");
    }

    // ---- AW11: attack ----

    [Fact]
    public void AW11_an_attack_strikes_the_weak_enemy_met_on_the_way_and_then_goes_on_to_its_objective()
    {
        // Attack north to (100, 281). The weak enemy lies on the way at y = 181; the squad's weapons hit, so it is put out
        // of action, and the squad goes on to the objective.
        var objective = new Vec2(100, 281);
        var sim = Squad(WeakNear).Order("rj", new Attack(objective));

        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(e => e.Reason == AdvanceEndReason.ObjectiveHeld), Long,
            "the squad holds the attack's objective");

        Assert.All(WeakNear, r => Assert.Equal(Health.OutOfAction, sim.Unit(r.Id).Health));
        foreach (var member in sim.Squad("r1").Members.Where(m => sim.Unit(m.UnitId).Health != Health.OutOfAction))
        {
            sim.Unit(member.UnitId).Should().BeAt(objective, toleranceMeters: SpecAdvance.ObjectiveRadiusMeters);
        }
    }

    [Fact]
    public void AW11_an_attack_strikes_a_strong_enemy_too_and_does_not_break_off()
    {
        (string, Vec2)[] four =
        [
            ("red-a", new Vec2(70, 181)), ("red-b", new Vec2(90, 181)), ("red-c", new Vec2(110, 181)), ("red-d", new Vec2(130, 181)),
        ];
        var objective = new Vec2(100, 281);
        var sim = Squad(four).Order("rj", new Attack(objective));

        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(e => e.Reason == AdvanceEndReason.ObjectiveHeld), Long,
            "the squad holds the attack's objective");

        Assert.DoesNotContain(sim.Events.OfType<AdvanceEnded>(), e => e.Reason == AdvanceEndReason.EnemyStrong);
        Assert.All(four, r => Assert.Equal(Health.OutOfAction, sim.Unit(r.Item1).Health));
    }

    // ---- AW12: taking an objective goes on ----

    [Fact]
    public void AW12_while_taking_an_objective_a_weak_enemy_met_on_the_way_does_not_divert_the_squad()
    {
        // The squad takes (100, 141). A weak enemy lies 240 m north; a third red fighter hidden behind a wall 20 m high
        // (x 170–174, y 81–201) at (190, 141) walks into view (to y = 300) once the squad has bounded. The squad goes on to
        // its objective: rj takes no objective of its own.
        (string, Vec2)[] far = [("red-a", new Vec2(80, 281)), ("red-b", new Vec2(120, 281))];
        var objective = new Vec2(100, 141);
        var sim = Squad([.. far, ("red-c", new Vec2(190, 141))], NeverHits,
            map: m => m.WithMound(fromX: 170, fromY: 81, toX: 174, toY: 201, height: 20));
        sim.RunUntil(s => far.All(r => s.Simulation.KnowsOf("rj", r.Item1)), TwoMinutes, "rj knows of the far pair");
        sim.Order("rj", new TakeObjective(objective));
        sim.RunUntil(s => SpecAdvance.Bounds(s).Count > 0, TwoMinutes, "the first bound");

        sim.Order("red-c", new MoveTo(new Vec2(190, 300)));
        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(), Long, "the advance ends");

        Assert.Equal(AdvanceEndReason.ObjectiveHeld, sim.Events.OfType<AdvanceEnded>().First().Reason);
        Assert.True(sim.Simulation.KnowsOf("rj", "red-c"), "rj should have learned of red-c on the way");
        Assert.Equal(1, StrikesBy(sim, "rj")); // only the brief of the order it was given
    }
}
