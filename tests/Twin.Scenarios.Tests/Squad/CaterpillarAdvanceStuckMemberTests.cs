using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Backlog 0006 AD2 at the objective (AD7), an edge case found in review of the lone squad leader's bound loop
/// (<see cref="BreakContactLoneLeaderTests"/>): a team whose other members have reached the objective, but one of whose
/// members is unable to move short of it, got the same bound again and again. Its members unable to move do not hold a
/// bound up, so each bound counted as done as soon as the others stood at their spots. Once the member can move again,
/// the squad holds the objective.
/// <para>
/// The layout: open flat ground 240 m × 400 m. A squad of three stands in a row facing north, 3 m apart from (100, 161)
/// eastward: rj (squad leader, the command team), vj (second-in-command, the support team) and j1 (rifleman, the
/// command team), returning fire with weapons that never hit. The objective is (74.5, 161), to the west: rj and vj are
/// within its 30 m radius, j1 (31.5 m off) is not. One red fighter, red-mg, stands 160 m north at (100, 321), watching
/// south and holding fire until ordered; its machine gun never hits. Once rj knows of it, red-mg fires at j1 until it is
/// heavily suppressed, and keeps firing. Then rj is ordered to take the objective.
/// </para>
/// </summary>
public class CaterpillarAdvanceStuckMemberTests
{
    private static readonly TimeSpan HalfAMinute = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly Vec2 Leader = new(100, 161);
    private static readonly Vec2 Objective = new(74.5, 161);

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

    /// <summary>The layout with j1 heavily suppressed when rj is ordered to take the objective. Returns the time of the order.</summary>
    private static (ScenarioRun Sim, double OrderedAt) TakingTheObjectiveWithJ1UnderHeavyFire()
    {
        var sim = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 400).Build())
            .WithSquad(ThreeMembers(), Leader, rules: RulesOfEngagement.ReturnFire, weapon: SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithFighter("red-mg", new Vec2(100, 321), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecSuppression.MachineGun))
            .Build();
        sim.Order("red-mg", new Watch(new Vec2(0, -1)));

        sim.RunUntil(s => s.Simulation.KnowsOf("rj", "red-mg"), TwoMinutes, "rj knows of red-mg");
        sim.Order("red-mg", new FireAt("j1")).RunUntil(s => s.Unit("j1").IsHeavilySuppressed, OneMinute, "j1 heavily suppressed");
        var orderedAt = sim.TimeSeconds;
        sim.Order("rj", new TakeObjective(Objective));
        return (sim, orderedAt);
    }

    [Fact]
    public void AD2_a_team_kept_short_of_the_objective_by_a_member_unable_to_move_is_not_ordered_its_bound_over_and_over()
    {
        var (sim, orderedAt) = TakingTheObjectiveWithJ1UnderHeavyFire();

        var unableToMoveThroughout = true;
        sim.RunUntil(s =>
        {
            unableToMoveThroughout &= UnableToMove(s.Unit("j1"));
            return s.TimeSeconds >= orderedAt + HalfAMinute.TotalSeconds;
        }, OneMinute, "half a minute after the order");

        Assert.True(unableToMoveThroughout, "precondition: j1 is suppressed beyond crawling, unable to move, the whole half minute");
        Assert.True(sim.Unit("j1").Position.Xy.DistanceTo(Objective) > SpecAdvance.ObjectiveRadiusMeters,
            "precondition: j1 is still short of the objective");
        var bounds = SpecAdvance.Bounds(sim).Where(b => b.Time >= orderedAt).ToList();
        Assert.True(bounds.Count <= 1,
            $"rj ordered {bounds.Count} bounds in half a minute while j1 could not move: " +
            string.Join(", ", bounds.Take(5).Select(b => $"{b.Command.Command} at {b.Time:0.0} s")) + (bounds.Count > 5 ? ", ..." : ""));
    }

    [Fact]
    public void AD7_once_the_member_can_move_again_the_squad_holds_the_objective()
    {
        var (sim, _) = TakingTheObjectiveWithJ1UnderHeavyFire();
        sim.RunFor(HalfAMinute);

        sim.Order("red-mg", new CeaseFire());

        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(), TwoMinutes, "the advance ends");
        Assert.Equal(AdvanceEndReason.ObjectiveHeld, sim.Events.OfType<AdvanceEnded>().First().Reason);
        Assert.True(sim.Unit("j1").Position.Xy.DistanceTo(Objective) <= SpecAdvance.ObjectiveRadiusMeters + 1e-6,
            $"j1 at {sim.Unit("j1").Position.Xy} is within the objective's radius");
    }
}
