using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// The squad leader's own decision against a weak enemy (backlog 0006, part A2, AW1–AW7): in contact with at most three
/// enemy fighters and no heavy machine gun, it strikes at once on its own, taking the enemy's positions by bounds to the
/// end; against a strong enemy it holds and fires.
/// <para>
/// Open flat ground 240 m × 320 m. The reference squad stands in a row from rj at (100, 41) facing north. No order is
/// given to it unless a test says so. Red fighters hold fire.
/// </para>
/// </summary>
public class CaterpillarAdvanceStrikeTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan ThreeMinutes = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan Advance = TimeSpan.FromMinutes(25);
    private static readonly Vec2 Leader = new(100, 41);

    /// <summary>Two red fighters 140 m north of the row: a weak enemy. The middle of their positions is (100, 181).</summary>
    private static readonly (string Id, Vec2 At)[] WeakNear = [("red-a", new Vec2(90, 181)), ("red-b", new Vec2(110, 181))];

    private static readonly Vec2 WeakNearMiddle = new(100, 181);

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

    private static AdvanceEnded RunUntilEnded(ScenarioRun sim)
    {
        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(), Advance, "the advance ends");
        return sim.Events.OfType<AdvanceEnded>().First();
    }

    [Fact]
    public void AW1_against_a_weak_enemy_the_squad_leader_strikes_at_once_on_its_own()
    {
        var sim = Squad(WeakNear, NeverHits);

        sim.RunUntil(s => SpecAdvance.Bounds(s).Count > 0, TwoMinutes, "the first bound, with no order given");

        var issued = sim.Events.OfType<CommandIssued>().First(e => e.AgentId == "rj" && e.Command.StartsWith(nameof(TakeObjective), StringComparison.Ordinal));
        Assert.True(issued.Time <= SpecAdvance.Bounds(sim)[0].Time, "rj takes the objective before the first bound");
    }

    [Fact]
    public void AW2_AW3_the_squad_takes_the_enemy_positions_to_the_end_inside_assault_distance()
    {
        var sim = Squad(WeakNear, NeverHits);

        var end = RunUntilEnded(sim);

        // The enemy never goes out of action (nothing hits), so the strike ends with the squad on its positions.
        Assert.Equal(AdvanceEndReason.ObjectiveHeld, end.Reason);
        foreach (var member in sim.Squad("r1").Members)
        {
            sim.Unit(member.UnitId).Should().BeAt(WeakNearMiddle, toleranceMeters: SpecAdvance.ObjectiveRadiusMeters);
        }

        Assert.Contains(SpecAdvance.Bounds(sim), b => WeakNear.Min(r => b.Point.DistanceTo(r.At)) < SpecAdvance.AssaultDistanceMeters);
    }

    [Fact]
    public void AW4_the_strike_ends_when_every_known_enemy_is_out_of_action_and_the_squad_then_holds()
    {
        // The squad's weapons hit; the red fighters lie 240 m north, so the squad's fire puts them out of action before
        // it gets there.
        (string, Vec2)[] far = [("red-a", new Vec2(90, 281)), ("red-b", new Vec2(110, 281))];
        var sim = Squad(far);

        var end = RunUntilEnded(sim);
        Assert.Equal(AdvanceEndReason.EnemyDefeated, end.Reason);
        Assert.All(far, r => Assert.Equal(Health.OutOfAction, sim.Unit(r.Item1).Health));
        var bounds = SpecAdvance.Bounds(sim).Count;
        var held = sim.Squad("r1").Members.ToDictionary(m => m.UnitId, m => sim.Unit(m.UnitId).Position.Xy);

        sim.RunFor(TimeSpan.FromSeconds(60));

        Assert.Equal(bounds, SpecAdvance.Bounds(sim).Count);
        foreach (var (member, at) in held)
        {
            sim.Unit(member).Should().BeAt(at, toleranceMeters: 1);
        }
    }

    [Fact]
    public void AW5_against_a_strong_enemy_the_squad_leader_does_not_advance_on_its_own()
    {
        (string, Vec2)[] four =
        [
            ("red-a", new Vec2(70, 181)), ("red-b", new Vec2(90, 181)), ("red-c", new Vec2(110, 181)), ("red-d", new Vec2(130, 181)),
        ];
        var sim = Squad(four, NeverHits);
        sim.RunUntil(s => s.Squad("r1").EnemyEstimate.Fighters >= 4, TwoMinutes, "rj's estimate counts four enemies");

        sim.RunFor(ThreeMinutes);

        Assert.Empty(SpecAdvance.Bounds(sim));
        Assert.DoesNotContain(sim.Events.OfType<CommandIssued>(), e => e.Command.StartsWith(nameof(TakeObjective), StringComparison.Ordinal));
    }

    [Fact]
    public void AW6_an_order_to_the_squad_leader_before_it_strikes_means_it_does_not_strike()
    {
        var sim = Squad(WeakNear, NeverHits);
        sim.RunUntil(s => WeakNear.Any(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj learns of an enemy");

        sim.Order("rj", new Watch(new Vec2(0, 1))).RunFor(ThreeMinutes);

        Assert.Empty(SpecAdvance.Bounds(sim));
    }

    [Fact]
    public void AW8_a_hold_order_from_the_platoon_leader_stands_and_the_squad_leader_does_not_strike_an_enemy_learned_later()
    {
        // The platoon leader has the squad hold where it is and fix the enemy (another squad is to outflank): rj gets a
        // Watch order as soon as it learns of the first enemy. Later a third red fighter, hidden behind a wall 20 m high
        // (x 170–174, y 81–201) at (190, 141), walks north to y = 300, clear of the wall, into view: still a weak enemy,
        // but the order stands.
        (string, Vec2)[] hidden = [("red-c", new Vec2(190, 141))];
        var sim = Squad([.. WeakNear, .. hidden], NeverHits, map: m => m.WithMound(fromX: 170, fromY: 81, toX: 174, toY: 201, height: 20));
        sim.RunUntil(s => WeakNear.Any(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj learns of an enemy");
        sim.Order("rj", new Watch(new Vec2(0, 1))).RunFor(TimeSpan.FromSeconds(30));

        sim.Order("red-c", new MoveTo(new Vec2(190, 300)));
        sim.RunUntil(s => s.Simulation.KnowsOf("rj", "red-c"), TimeSpan.FromMinutes(5), "rj learns of red-c");
        sim.RunFor(ThreeMinutes);

        Assert.True(sim.Squad("r1").EnemyEstimate is { Fighters: <= 3, HeavyMachineGun: false }, "the enemy should still be weak");
        Assert.Empty(SpecAdvance.Bounds(sim));
    }

    [Fact]
    public void AW7_when_the_estimate_turns_strong_during_the_strike_the_squad_leader_stops_and_the_squad_holds()
    {
        // Two more red fighters hide behind a wall 20 m high (x 170–174, y 81–201) at (190, 141) and (195, 141). Once the
        // squad has bounded, they walk north to y = 300, clear of the wall, into view ahead of the squad: four enemies, a
        // strong one.
        (string, Vec2)[] hidden = [("red-c", new Vec2(190, 141)), ("red-d", new Vec2(195, 141))];
        var sim = Squad([.. WeakNear, .. hidden], NeverHits, map: m => m.WithMound(fromX: 170, fromY: 81, toX: 174, toY: 201, height: 20));
        sim.RunUntil(s => SpecAdvance.Bounds(s).Count > 0, TwoMinutes, "the strike's first bound");
        Assert.False(hidden.Any(r => sim.Simulation.KnowsOf("rj", r.Item1)), "the hidden pair should not be known yet");

        sim.Order("red-c", new MoveTo(new Vec2(190, 300))).Order("red-d", new MoveTo(new Vec2(195, 300)));
        var end = RunUntilEnded(sim);

        Assert.Equal(AdvanceEndReason.EnemyStrong, end.Reason);
        var bounds = SpecAdvance.Bounds(sim).Count;
        sim.RunFor(TwoMinutes);
        Assert.Equal(bounds, SpecAdvance.Bounds(sim).Count);
    }
}
