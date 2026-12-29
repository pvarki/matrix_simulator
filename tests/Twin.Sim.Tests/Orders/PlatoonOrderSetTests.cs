using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Sim.Tests.Orders;

/// <summary>
/// Which orders a platoon leader may give a squad (backlog 0025, "The first order set is today's squad orders"): not a
/// squad leader's own fire commands, nor orders for one fighter. Every public order is in one of the two lists, so a new
/// order has to be placed in one.
/// </summary>
public class PlatoonOrderSetTests
{
    private static readonly Vec2 Point = new(50, 80);
    private static readonly ObservationSector North = new(new Vec2(0, 1), 90);

    private static readonly SortedDictionary<string, Order> Allowed = ByName(
        new MoveTo(Point),
        new MoveThroughCorridor(new Corridor([new Vec2(20, 20), Point], 20, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: [])),
        new TakeObjective(Point),
        new Attack(Point),
        new Defend(Point),
        new DefendArea(DefenceArea.Circle(Point, 20), North),
        new Reconnoitre(Point),
        new BreakContact(Point),
        new ResumeMovement(),
        new Stop(),
        new SetSquadFormation(SquadFormation.Wedge),
        new SetSquadPosture(Posture.Prone));

    private static readonly SortedDictionary<string, Order> NotAllowed = ByName(
        new DirectSquadFire(),
        new SquadCeaseFire(),
        new FireAt("red"),
        new CeaseFire(),
        new SetPosture(Posture.Prone),
        new Watch(new Vec2(0, 1)),
        new DefendPosition(DefenceArea.Circle(Point, 20), North),
        new Rejoin());

    /// <summary>The orders a platoon leader may give, for the theory.</summary>
    public static TheoryData<string> AllowedNames => [.. Allowed.Keys];

    /// <summary>The orders it may not give, for the theory.</summary>
    public static TheoryData<string> NotAllowedNames => [.. NotAllowed.Keys];

    private static SortedDictionary<string, Order> ByName(params Order[] orders) =>
        new(orders.ToDictionary(o => o.GetType().Name), StringComparer.Ordinal);

    private static SendOrderResult Send(Order order) =>
        Scenario.ForSquad().WithTerrain(TestTerrain.Flat(100))
            .WithFighter("jj", new Vec2(50, 10), Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquad(SpecSquad.Reference("s1"), new Vec2(20, 40))
            .WithRadio("jj")
            .Build().Simulation.TrySendOrder("jj", new PlatoonOrder("s1", order));

    [Theory]
    [MemberData(nameof(AllowedNames))]
    public void A_platoon_leader_may_give_a_squad_order(string name) => Assert.Equal(1, Send(Allowed[name]).OrderId);

    [Theory]
    [MemberData(nameof(NotAllowedNames))]
    public void A_platoon_leader_may_not_give_a_squad_leaders_own_command_or_one_fighters_order(string name)
    {
        var result = Send(NotAllowed[name]);

        Assert.Null(result.OrderId);
        Assert.Equal(SendOrderRejectionReason.NotAPlatoonOrder, result.Rejection?.Reason);
        Assert.Contains(name, result.Rejection!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_public_order_is_in_one_of_the_two_lists()
    {
        var all = typeof(Order).Assembly.GetTypes()
            .Where(t => t.IsPublic && !t.IsAbstract && t.IsSubclassOf(typeof(Order)))
            .Select(t => t.Name).Order(StringComparer.Ordinal);

        Assert.Equal(all, Allowed.Keys.Concat(NotAllowed.Keys).Order(StringComparer.Ordinal));
    }
}
