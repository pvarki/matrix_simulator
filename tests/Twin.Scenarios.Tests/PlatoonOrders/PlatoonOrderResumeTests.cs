using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.PlatoonOrders;

/// <summary>
/// The platoon leader's <see cref="ResumeMovement"/> and a mission order that waits at the squad for the drill under fire
/// (backlog 0025; Hugo, PR #175; developer, 2026-12-30). <see cref="ResumeMovement"/> ends an attack, so the two together
/// would leave the squad with neither. The later order wins: it replaces every waiting mission order except one that is
/// itself a movement (<see cref="MoveTo"/>, <see cref="MoveThroughCorridor"/>, <see cref="Reconnoitre"/>), which it leaves
/// as it is.
/// <para>
/// Squad s1 was on its way south when it saw a machine gun and halted; its leader has been told to stop there, and its
/// movement is suspended. The gun, which never hits, then pins the leader on its way to cover. The other waiting rules are
/// in <see cref="PlatoonOrderWaitTests"/>.
/// </para>
/// </summary>
public class PlatoonOrderResumeTests
{
    private const string Leader = "s1-rj";
    private static readonly Vec2 LeaderAt = new(101, 101);
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);

    /// <summary>The movement the halt suspended.</summary>
    private static readonly MoveTo Onward = new(new Vec2(101, 61));

    private static readonly Vec2 Elsewhere = new(161, 181);
    private static readonly Attack Assault = new(new Vec2(71, 21));

    private static readonly SortedDictionary<string, Order> Orders = new(StringComparer.Ordinal)
    {
        [nameof(Attack)] = Assault,
        [nameof(TakeObjective)] = new TakeObjective(Elsewhere),
        [nameof(Defend)] = new Defend(Elsewhere),
        [nameof(DefendArea)] = new DefendArea(DefenceArea.Circle(Elsewhere, radiusMeters: 30), new ObservationSector(new Vec2(0, -1), 60)),
        [nameof(BreakContact)] = new BreakContact(Elsewhere),
        [nameof(Stop)] = new Stop(),
        [nameof(MoveTo)] = new MoveTo(Elsewhere),
        [nameof(MoveThroughCorridor)] = new MoveThroughCorridor(new Corridor(
            [LeaderAt, Elsewhere], 40, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: [])),
        [nameof(Reconnoitre)] = new Reconnoitre(Elsewhere),
    };

    private static readonly SquadSpec Squad = new("s1", ["command", "support"],
    [
        SpecSquad.Member(Leader, SquadRole.SquadLeader, "command", SpecSquad.Experienced),
        SpecSquad.Member("s1-vj", SquadRole.SecondInCommand, "support", SpecSquad.Experienced),
    ]);

    private static ScenarioRun Pinned(bool halted)
    {
        var sim = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecPlatoonOrders.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 300)
                .Fill(TerrainClass.Building, fromX: LeaderAt.X - 9, fromY: LeaderAt.Y - 6, toX: LeaderAt.X - 5, toY: LeaderAt.Y - 4)
                .Build())
            .WithFighter("jj", new Vec2(301, 21), Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquadPlaced(Squad, m => m.UnitId == Leader ? LeaderAt : LeaderAt + new Vec2(40, 0),
                rules: RulesOfEngagement.ReturnFire, weapon: SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithFighter("gun", new Vec2(71, 21), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecSuppression.MachineGun))
            .WithRadio("jj").WithRadio(Leader)
            .Build();
        if (halted)
        {
            sim.Order(Leader, Onward).RunUntil(s => s.Squad("s1").IsHalted, TwoMinutes, "s1 halts on the gun");
        }

        return sim.Order(Leader, new Stop()).Step()
            .Order("gun", new FireAt(Leader))
            .RunUntil(s => s.Unit(Leader).DrillStage == ContactDrillStage.MovingToCover, TwoMinutes, "s1-rj on its way to cover");
    }

    /// <summary>jj gives the orders one after another, and they all arrive during the drill. Then the fire ends, and with it the wait.</summary>
    private static ScenarioRun AfterTheWait(ScenarioRun sim, params Order[] orders)
    {
        foreach (var order in orders)
        {
            sim.RunUntilOrderArrives(sim.SendOrder("jj", "s1", order), TwoMinutes);
        }

        Assert.Equal(ContactDrillStage.MovingToCover, sim.Unit(Leader).DrillStage);
        sim.Order("gun", new CeaseFire());
        sim.RunUntil(s => s.Unit(Leader).DrillStage == ContactDrillStage.ReturningFire, TwoMinutes, "s1-rj returns fire");
        return sim.Step();
    }

    private static List<CommandIssued> TookEffect(ScenarioRun sim, Order order) =>
        sim.Events.OfType<CommandIssued>().Where(e => e.SquadId == "s1" && e.Command == order.ToString()).ToList();

    [Fact]
    public void After_a_waiting_attack_and_a_resume_movement_the_squad_moves_on_to_where_it_was_going()
    {
        var sim = AfterTheWait(Pinned(halted: true), Assault, new ResumeMovement());

        Assert.Empty(TookEffect(sim, Assault));
        Assert.Single(sim.Events.OfType<SquadResumed>());
        sim.RunUntil(s => s.Unit(Leader).Position.Xy.DistanceTo(Onward.Destination) < 1, TwoMinutes, "s1-rj where it was going");
    }

    /// <summary>With a waiting <see cref="Stop"/> this holds already: the stop leaves the suspended movement standing.</summary>
    [Theory]
    [InlineData(nameof(Attack))]
    [InlineData(nameof(TakeObjective))]
    [InlineData(nameof(Defend))]
    [InlineData(nameof(DefendArea))]
    [InlineData(nameof(BreakContact))]
    [InlineData(nameof(Stop))]
    public void Resume_movement_replaces_a_waiting_mission_order_that_is_no_movement(string waiting)
    {
        var sim = AfterTheWait(Pinned(halted: true), Orders[waiting], new ResumeMovement());

        Assert.Equal(Onward, sim.Unit(Leader).CurrentOrder);
    }

    /// <summary>The movement order is what the squad then takes up, as before.</summary>
    [Theory]
    [InlineData(nameof(MoveTo))]
    [InlineData(nameof(MoveThroughCorridor))]
    [InlineData(nameof(Reconnoitre))]
    public void Resume_movement_leaves_a_waiting_movement_order_as_it_is(string waiting)
    {
        var sim = AfterTheWait(Pinned(halted: true), Orders[waiting], new ResumeMovement());

        Vec2? goesTo = sim.Unit(Leader).CurrentOrder switch
        {
            MoveTo move => move.Destination,
            MoveThroughCorridor through => through.Destination,
            _ => null,
        };
        Assert.Equal(Elsewhere, goesTo);
    }

    /// <summary>As a person's <see cref="ResumeMovement"/> does (Hugo, PR #173): the platoon leader took the attack back.</summary>
    [Fact]
    public void Resume_movement_replaces_a_waiting_attack_also_when_the_squad_is_not_halted()
    {
        var sim = AfterTheWait(Pinned(halted: false), Assault, new ResumeMovement());

        Assert.Empty(TookEffect(sim, Assault));
    }

    [Fact]
    public void An_attack_that_arrives_after_a_waiting_resume_movement_is_carried_out()
    {
        var sim = AfterTheWait(Pinned(halted: true), new ResumeMovement(), Assault);

        Assert.Single(TookEffect(sim, Assault));
        Assert.Empty(sim.Events.OfType<AdvanceEnded>());
    }

    [Fact]
    public void The_replaced_attack_is_neither_refused_nor_lapsed()
    {
        var sim = AfterTheWait(Pinned(halted: true), Assault, new ResumeMovement());
        sim.RunFor(SpecPlatoonOrders.WaitLimit);

        Assert.Empty(TookEffect(sim, Assault));
        Assert.Empty(sim.Events.OfType<PlatoonOrderRefused>());
        Assert.Empty(sim.Events.OfType<PlatoonOrderLapsed>());
    }
}
