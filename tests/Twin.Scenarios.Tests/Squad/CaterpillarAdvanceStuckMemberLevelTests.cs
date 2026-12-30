using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Backlog 0006 AD2 at assault distance (AD7), an edge case found in review of the bound loop fix
/// (<see cref="CaterpillarAdvanceStuckMemberTests"/> has it at the objective): a team behind the front must come level,
/// but one of its members is unable to move far behind. Its other members come level, yet the team's place stays
/// behind, and each new bound put them on slightly different spots: the leader ordered bound after bound. Once the
/// member can move again, it comes level too, and the advance ends.
/// <para>
/// The layout: open flat ground 240 m × 400 m. A squad of three stands in a row facing north, 3 m apart from (100, 161)
/// eastward: rj (squad leader, the command team), vj (second-in-command, the support team) and j1 (rifleman, the command
/// team), returning fire with weapons that never hit. Two red fighters hold fire until ordered, with weapons that never
/// hit: red-a, a rifleman 54 m north at (103, 215), watching south, and red-mg, a machine gunner off to the south-east
/// at (206, 121), watching west. On seeing red-a, rj starts an advance on it by itself, which takes rj to (100, 173) and
/// vj to (103, 182). Meanwhile j1 walks back to (106, 121); red-mg fires at it from the side, so its fire passes nobody
/// else, until it is heavily suppressed, and keeps firing; j1 rejoins the squad. Then rj is ordered to take red-a's
/// position. The front (vj) is at assault distance, rj is level with it, and j1 is about 60 m behind.
/// </para>
/// </summary>
public class CaterpillarAdvanceStuckMemberLevelTests
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan ThreeMinutes = TimeSpan.FromMinutes(3);
    private static readonly Vec2 Leader = new(100, 161);
    private static readonly Vec2 Enemy = new(103, 215);
    private static readonly Vec2 Back = new(106, 121);
    private static readonly Vec2 North = new(0, 1);

    /// <summary>
    /// True while a regular soldier is suppressed beyond the light level (0003: at twice its threshold or more), or
    /// heavily: it does not move at all, not even crawling.
    /// </summary>
    private static bool UnableToMove(Unit unit) => unit.IsSuppressed &&
        unit.SuppressionPressure >= SpecSuppression.Rules.LightFactor * SpecSuppression.Regular.SuppressionThreshold;

    private static SquadSpec ThreeMembers() => new("r1", [SpecSquad.CommandTeam, SpecSquad.SupportTeam],
    [
        SpecSquad.Member("rj", SquadRole.SquadLeader, SpecSquad.CommandTeam, SpecSquad.Experienced),
        SpecSquad.Member("vj", SquadRole.SecondInCommand, SpecSquad.SupportTeam, SpecSquad.Experienced),
        SpecSquad.Member("j1", SquadRole.Rifleman, SpecSquad.CommandTeam, SpecSquad.Experienced),
    ]);

    /// <summary>The layout with j1 heavily suppressed, back in the squad, when rj is ordered. Returns the time of the order.</summary>
    private static (ScenarioRun Sim, double OrderedAt) TakingTheEnemyPositionWithJ1BehindUnderHeavyFire()
    {
        var sim = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 400).Build())
            .WithSquad(ThreeMembers(), Leader, rules: RulesOfEngagement.ReturnFire, weapon: SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithFighter("red-a", Enemy, Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithFighter("red-mg", new Vec2(206, 121), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecSuppression.MachineGun))
            .Build();
        sim.Order("red-a", new Watch(new Vec2(0, -1)));
        sim.Order("red-mg", new Watch(new Vec2(-1, 0)));

        sim.RunUntil(s => s.Simulation.KnowsOf("rj", "red-a"), TwoMinutes, "rj knows of red-a");
        sim.Order("j1", new MoveTo(Back))
            .RunUntil(s => s.Unit("j1").Position.Xy.DistanceTo(Back) <= 1, TwoMinutes, "j1 is back at (106, 121)");
        sim.Order("red-mg", new FireAt("j1")).RunUntil(s => s.Unit("j1").IsHeavilySuppressed, OneMinute, "j1 heavily suppressed");
        sim.Order("j1", new Rejoin());
        var orderedAt = sim.TimeSeconds;
        sim.Order("rj", new TakeObjective(Enemy));
        return (sim, orderedAt);
    }

    /// <summary>
    /// The ends of the advance rj was ordered: not of the one it started by itself on seeing red-a, which the order
    /// replaces.
    /// </summary>
    private static List<AdvanceEnded> EndsOfTheOrderedAdvance(ScenarioRun sim, double orderedAt) =>
        [.. sim.Events.OfType<AdvanceEnded>().Where(e => e.Time >= orderedAt && e.Reason != AdvanceEndReason.Order)];

    private static double Along(ScenarioRun sim, string unitId) => SpecAdvance.Along(sim.Unit(unitId).Position.Xy, Leader, North);

    private static string Bounds(ScenarioRun sim, double orderedAt)
    {
        var bounds = SpecAdvance.Bounds(sim).Where(b => b.Time >= orderedAt).ToList();
        return $"{bounds.Count} bounds: " + string.Join(", ", bounds.Take(5).Select(b => $"{b.Command.Command} at {b.Time:0.0} s")) +
            (bounds.Count > 5 ? ", ..." : "");
    }

    [Fact]
    public void AD2_a_team_kept_from_coming_level_by_a_member_unable_to_move_is_not_ordered_bound_after_bound()
    {
        var (sim, orderedAt) = TakingTheEnemyPositionWithJ1BehindUnderHeavyFire();

        var unableToMoveThroughout = true;
        sim.RunUntil(s =>
        {
            unableToMoveThroughout &= UnableToMove(s.Unit("j1"));
            return s.TimeSeconds >= orderedAt + Window.TotalSeconds;
        }, TwoMinutes, "a minute and a half after the order");

        Assert.True(unableToMoveThroughout, "precondition: j1 is suppressed beyond crawling, unable to move, the whole minute and a half");
        Assert.True(Along(sim, "vj") - Along(sim, "j1") > 2 * SpecAdvance.InLineDepthMeters,
            $"precondition: j1 is still far behind the front: vj {Along(sim, "vj"):0.#} m, j1 {Along(sim, "j1"):0.#} m along the axis");
        var bounds = SpecAdvance.Bounds(sim).Where(b => b.Time >= orderedAt).ToList();
        Assert.True(bounds.Count <= 1, $"rj ordered {Bounds(sim, orderedAt)} in a minute and a half while j1 could not move");
    }

    [Fact]
    public void AD7_once_the_member_can_move_again_it_comes_level_and_the_advance_ends()
    {
        var (sim, orderedAt) = TakingTheEnemyPositionWithJ1BehindUnderHeavyFire();
        sim.RunFor(Window);
        var ended = EndsOfTheOrderedAdvance(sim, orderedAt);
        Assert.True(ended.Count == 0, "the squad waits for j1 while it cannot move, but the advance " +
            string.Join(", ", ended.Select(e => $"ended {e.Reason} at {e.Time:0.0} s")) + $" after {Bounds(sim, orderedAt)}");

        sim.Order("red-mg", new CeaseFire());

        sim.RunUntil(s => EndsOfTheOrderedAdvance(s, orderedAt).Count > 0, ThreeMinutes, "the advance ends");
        Assert.Equal(AdvanceEndReason.AssaultDistance, EndsOfTheOrderedAdvance(sim, orderedAt)[0].Reason);
        Assert.True(Along(sim, "vj") - Along(sim, "j1") <= SpecAdvance.InLineDepthMeters * 2,
            $"j1 has come up: vj {Along(sim, "vj"):0.#} m, j1 {Along(sim, "j1"):0.#} m along the axis, after {Bounds(sim, orderedAt)}");
    }
}
