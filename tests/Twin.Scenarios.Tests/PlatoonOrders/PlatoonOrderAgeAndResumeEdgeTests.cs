using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Sim.Squads;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.PlatoonOrders;

/// <summary>
/// Edge cases of late orders and of <see cref="ResumeMovement"/> (backlog 0025), found in review; the main cases are in
/// <see cref="PlatoonOrderAgeTests"/> and <see cref="PlatoonOrderResumeTests"/>.
/// </summary>
public class PlatoonOrderAgeAndResumeEdgeTests
{
    private const string Leader = "s1-rj";
    private const string Second = "s1-vj";
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly WeaponProfile Harmless = SpecSuppression.NeverHits(SpecShooting.Rifle);
    private static readonly WeaponProfile Deadly = SpecShooting.Rifle with { HitProbabilityAtZero = 1, HitFalloffMeters = 10_000 };

    private static SquadSpec Pair(string id) => new(id, ["command", "support"],
    [
        SpecSquad.Member($"{id}-rj", SquadRole.SquadLeader, "command", SpecSquad.Experienced),
        SpecSquad.Member($"{id}-vj", SquadRole.SecondInCommand, "support", SpecSquad.Experienced),
    ]);

    // ---- ResumeMovement after an order that waits for the drill ----

    /// <summary>The leader, told to stop, is pinned on its way to cover by a gun that never hits.</summary>
    private static ScenarioRun Pinned(Scenario scenario)
    {
        var at = new Vec2(101, 101);
        return scenario
            .WithSquadDoctrine(SpecPlatoonOrders.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 300)
                .Fill(TerrainClass.Building, fromX: at.X - 9, fromY: at.Y - 6, toX: at.X - 5, toY: at.Y - 4)
                .Build())
            .WithFighter("jj", new Vec2(301, 21), Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquadPlaced(Pair("s1"), m => m.UnitId == Leader ? at : at + new Vec2(40, 0), rules: RulesOfEngagement.ReturnFire, weapon: Harmless)
            .WithFighter("gun", new Vec2(71, 21), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecSuppression.MachineGun))
            .WithRadio("jj").WithRadio(Leader)
            .Build()
            .Order(Leader, new Stop()).Step()
            .Order("gun", new FireAt(Leader))
            .RunUntil(s => s.Unit(Leader).DrillStage == ContactDrillStage.MovingToCover, TwoMinutes, "s1-rj on its way to cover");
    }

    /// <summary>The orders arrive during the drill, and it ends. Returns what the leader commands in the minute after, in order.</summary>
    private static List<string> CommandsAfterTheWait(ScenarioRun sim, params Order[] orders)
    {
        foreach (var order in orders)
        {
            sim.RunUntilOrderArrives(sim.SendOrder("jj", "s1", order), TwoMinutes);
        }

        var before = sim.Events.OfType<CommandIssued>().Count();
        sim.Order("gun", new CeaseFire());
        sim.RunUntil(s => s.Unit(Leader).DrillStage == ContactDrillStage.ReturningFire, TwoMinutes, "s1-rj returns fire");
        sim.RunFor(TimeSpan.FromMinutes(1));
        return sim.Events.OfType<CommandIssued>().Skip(before).Select(e => e.Command).ToList();
    }

    /// <summary>The leader of a squad ordered to move with a known enemy goes on by bounds (0006, AW16b).</summary>
    [Fact]
    public void Resume_movement_after_a_waiting_move_does_not_call_off_the_bounds()
    {
        var move = new MoveTo(new Vec2(161, 181));

        var alone = CommandsAfterTheWait(Pinned(Scenario.ForSquadSpotting()), move);
        var followed = CommandsAfterTheWait(Pinned(Scenario.ForSquadSpotting()), move, new ResumeMovement());

        Assert.Contains(alone, c => c.StartsWith("Bound", StringComparison.Ordinal));
        Assert.Equal(alone, followed);
    }

    /// <summary>Without the kit's spotting the squad never sees the gun as a new enemy, so it does not halt.</summary>
    [Fact]
    public void Resume_movement_replaces_a_waiting_attack_of_a_squad_that_never_halted()
    {
        var sim = Pinned(Scenario.ForSquad());
        Assert.False(sim.Squad("s1").IsHalted);

        var commands = CommandsAfterTheWait(sim, new Attack(new Vec2(71, 21)), new ResumeMovement());

        Assert.Empty(commands);
        Assert.Empty(sim.Events.OfType<SquadHalted>());
    }

    // ---- Late orders: the layout of PlatoonOrderAgeTests ----

    private static readonly Vec2 LeaderAt = new(221, 101);
    private static readonly Vec2 Goal = new(221, 201);

    private static readonly SortedDictionary<string, Order> Movements = new(StringComparer.Ordinal)
    {
        [nameof(MoveTo)] = new MoveTo(Goal),
        [nameof(MoveThroughCorridor)] = new MoveThroughCorridor(new Corridor(
            [LeaderAt, Goal], 40, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: [])),
        [nameof(Reconnoitre)] = new Reconnoitre(Goal),
    };

    /// <summary>
    /// A jammer keeps s1 from hearing jj, but not s2 between them. jj sends s1 <paramref name="older"/>, which only s2 hears,
    /// and then <paramref name="newer"/>; the jammer is shot, and s1 hears the newer order before s2's relay of the older.
    /// With <paramref name="leaderFalls"/> s1's leader is shot too, and its successor takes command only after both.
    /// </summary>
    private static ScenarioRun OlderArrivesLast(Order older, Order newer, bool leaderFalls = false)
    {
        var sim = Scenario.ForSquad()
            .WithSquadDoctrine(SpecPlatoonOrders.Doctrine with { TakeoverSeconds = 60 })
            .WithTerrain(TestMap.Create(widthMeters: 600, heightMeters: 300)
                .Fill(TerrainClass.Building, fromX: 401, fromY: 1, toX: 405, toY: 299) // s1 does not see the jammer
                .Build())
            .WithFighter("jj", new Vec2(21, 101), Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquadPlaced(Pair("s1"), m => m.UnitId == Leader ? LeaderAt : LeaderAt + new Vec2(40, 0), weapon: Harmless)
            .WithSquad(Pair("s2"), new Vec2(141, 101), weapon: Harmless)
            .WithFighter("jammer", new Vec2(521, 101), Side.Red, RulesOfEngagement.HoldFire)
            .WithFighter("marksman", new Vec2(521, 151), Side.Blue, RulesOfEngagement.HoldFire, Deadly)
            .WithRadio("jj").WithRadio(Leader).WithRadio(Second).WithRadio("s2-rj")
            .WithJammer("jammer");
        if (leaderFalls)
        {
            sim.WithFighter("rifle", LeaderAt + new Vec2(-50, 80), Side.Red, RulesOfEngagement.HoldFire, Deadly);
        }

        var run = sim.Build().Step();
        var olderId = run.SendOrder("jj", "s1", older);
        run.RunUntilLogged<TransmissionMissed>(e => e.AgentId == Leader && e.Reason == MissReason.Jammed, TwoMinutes, "s1 misses the order");
        var newerId = run.SendOrder("jj", "s1", newer);
        run.RunUntilOutOfAction("jammer", "marksman", SpecRadio.Order);
        if (leaderFalls)
        {
            run.RunUntilOutOfAction(Leader, "rifle", SpecRadio.Order);
        }

        var first = run.RunUntilOrderArrives(newerId, TwoMinutes);
        var last = run.RunUntilOrderArrives(olderId, TwoMinutes);
        Assert.True(first.Time < last.Time, "the newer order should arrive first");
        return run;
    }

    /// <summary>In the order they were given, the two would send the squad to the new place (developer, 2026-12-30).</summary>
    [Theory]
    [InlineData(nameof(MoveTo))]
    [InlineData(nameof(MoveThroughCorridor))]
    [InlineData(nameof(Reconnoitre))]
    public void A_movement_order_relayed_after_a_newer_resume_movement_is_carried_out(string older)
    {
        var sim = OlderArrivesLast(Movements[older], new ResumeMovement());

        sim.RunUntil(s => s.Unit(Leader).Position.Xy.DistanceTo(Goal) < 1, TimeSpan.FromMinutes(5), "s1-rj at the new place");
    }

    [Fact]
    public void The_successor_ignores_an_older_attack_that_arrived_after_a_stop_while_nobody_led_the_squad()
    {
        var sim = OlderArrivesLast(new Attack(Goal), new Stop(), leaderFalls: true);
        Assert.Null(sim.Squad("s1").LeaderId);

        sim.RunUntilLogged<LeaderChanged>(TwoMinutes);
        var place = sim.Unit(Second).Position.Xy;
        sim.RunFor(TimeSpan.FromSeconds(30));

        Assert.Null(sim.Unit(Second).CurrentOrder);
        Assert.Equal(place, sim.Unit(Second).Position.Xy);
        Assert.Empty(sim.Events.OfType<PlatoonOrderLapsed>());
    }
}
