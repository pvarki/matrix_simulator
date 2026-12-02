using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Edge cases of backlog 0006 A2 found in review: an attack whose enemy survives, an attack ordered at the enemy's
/// position, a squad that reaches its objective in formation and closes up on it, and moving on after the leader's own
/// strike. The layout is <see cref="CaterpillarAdvanceMissionTests"/>'s: open flat ground 240 m × 320 m, the reference
/// squad in a row from rj at (100, 41) facing north, red fighters holding fire.
/// </summary>
public class CaterpillarAdvanceMissionEdgeCaseTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(40);
    private static readonly Vec2 Leader = new(100, 41);
    private static readonly (string Id, Vec2 At)[] WeakNear = [("red-a", new Vec2(90, 181)), ("red-b", new Vec2(110, 181))];

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    private static ScenarioRun Squad((string Id, Vec2 At)[] reds, Func<SquadMemberSpec, WeaponProfile>? weapons = null)
    {
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 320).Build())
            .WithSquad(SpecSquad.Reference(), Leader, rules: RulesOfEngagement.ReturnFire, weapons: weapons);
        foreach (var (id, at) in reds)
        {
            scenario.WithFighter(id, at, Side.Red, RulesOfEngagement.HoldFire);
        }

        return scenario.Build();
    }

    private static void AllAt(ScenarioRun sim, Vec2 point)
    {
        foreach (var member in sim.Squad("r1").Members.Where(m => sim.Unit(m.UnitId).Health != Health.OutOfAction))
        {
            sim.Unit(member.UnitId).Should().BeAt(point, toleranceMeters: SpecAdvance.ObjectiveRadiusMeters);
        }
    }

    [Fact]
    public void An_attack_whose_enemy_survives_takes_its_positions_and_goes_on_to_the_objective()
    {
        // Nothing hits: the weak enemy at y = 181 is never put out of action. The squad takes its positions, and then goes
        // on to the attack's objective, 100 m beyond (the decision for this case is provisional, see backlog 0006).
        var objective = new Vec2(100, 281);
        var sim = Squad(WeakNear, NeverHits).Order("rj", new Attack(objective));

        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(), Long, "the attack ends");

        Assert.Equal(AdvanceEndReason.ObjectiveHeld, sim.Events.OfType<AdvanceEnded>().First().Reason);
        AllAt(sim, objective);
        Assert.Contains(SpecAdvance.Bounds(sim), b => WeakNear.Min(r => b.Point.DistanceTo(r.At)) <= SpecAdvance.ObjectiveRadiusMeters);
    }

    [Fact]
    public void An_attack_ordered_at_the_enemy_position_bounds_into_it()
    {
        var sim = Squad(WeakNear, NeverHits);
        sim.RunUntil(s => WeakNear.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of both");

        sim.Order("rj", new Attack(new Vec2(100, 181)));
        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(), Long, "the attack ends");

        Assert.NotEmpty(SpecAdvance.Bounds(sim));
        Assert.Equal(AdvanceEndReason.ObjectiveHeld, sim.Events.OfType<AdvanceEnded>().First().Reason);
        AllAt(sim, new Vec2(100, 181));
    }

    [Fact]
    public void A_squad_that_takes_its_objective_in_formation_closes_up_on_it_and_holds_it()
    {
        // No enemy: the squad goes in formation (a file 80 m deep is longer than the objective's radius) and closes up.
        var objective = new Vec2(100, 181);
        var sim = Squad([]).Order("rj", new TakeObjective(objective));

        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(), Long, "the advance ends");

        Assert.Equal(AdvanceEndReason.ObjectiveHeld, sim.Events.OfType<AdvanceEnded>().First().Reason);
        AllAt(sim, objective);
    }

    [Fact]
    public void After_its_own_strike_the_squad_holds_and_moves_on_only_when_ordered_to()
    {
        // On a move north the squad meets a weak enemy, strikes it (its weapons hit) and holds (AW4); ResumeMovement takes
        // it on to its destination.
        var destination = new Vec2(100, 281);
        var sim = Squad(WeakNear).Order("rj", new MoveTo(destination));
        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(), Long, "the strike ends");
        Assert.Equal(AdvanceEndReason.EnemyDefeated, sim.Events.OfType<AdvanceEnded>().First().Reason);
        var held = sim.Unit("rj").Position.Xy;

        sim.RunFor(TimeSpan.FromSeconds(60));
        sim.Unit("rj").Should().BeAt(held, toleranceMeters: 1);

        sim.Order("rj", new ResumeMovement());
        sim.RunUntil(s => s.Unit("rj").Position.Xy.DistanceTo(destination) <= 1, Long, "rj gets to its destination");
    }
}
