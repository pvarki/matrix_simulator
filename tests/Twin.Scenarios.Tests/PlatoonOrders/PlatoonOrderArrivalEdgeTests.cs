using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.PlatoonOrders;

/// <summary>
/// Edge cases of a platoon leader's order arriving at a squad (backlog 0025), found in review; the main cases are in
/// <see cref="PlatoonOrderTripTests"/>. The platoon leader jj stands south of one squad of three on open ground.
/// </summary>
public class PlatoonOrderArrivalEdgeTests
{
    private static readonly Vec2 SquadAt = new(101, 101);
    private static readonly MoveTo Move = new(new Vec2(101, 201));
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly ObservationSector North = new(new Vec2(0, 1), 90);

    private static readonly SquadSpec Squad = new("s1", ["command", "support"],
    [
        SpecSquad.Member("rj", SquadRole.SquadLeader, "command", SpecSquad.Experienced),
        SpecSquad.Member("j1", SquadRole.Rifleman, "command", SpecSquad.Experienced),
        SpecSquad.Member("vj", SquadRole.SecondInCommand, "support", SpecSquad.Experienced),
    ]);

    private static readonly SortedDictionary<string, Order> Malformed = new(StringComparer.Ordinal)
    {
        ["corridor order without a corridor"] = new MoveThroughCorridor(null!),
        ["corridor without a centerline"] =
            new MoveThroughCorridor(new Corridor(null!, 20, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: [])),
        ["defence without an area"] = new DefendArea(null!, North),
        ["defence without a threat sector"] = new DefendArea(DefenceArea.Circle(SquadAt, 20), null!),
    };

    /// <summary>The malformed orders, for the theory.</summary>
    public static TheoryData<string> MalformedNames => [.. Malformed.Keys];

    private static Scenario OneSquad() =>
        Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 300).Build())
            .WithFighter("jj", new Vec2(201, 21), Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquad(Squad, SquadAt)
            .WithRadio("jj")
            .WithRadio("vj");

    /// <summary>An order read from a file may leave a part out: the squad refuses it, like any order it cannot take.</summary>
    [Theory]
    [MemberData(nameof(MalformedNames))]
    public void A_malformed_order_is_refused_on_arrival_and_the_run_can_be_hashed_all_the_way(string name)
    {
        var sim = OneSquad().Build();

        var id = sim.SendOrder("jj", "s1", Malformed[name]);
        sim.Simulation.ComputeStateHash(); // on its way
        sim.RunUntilOrderArrives(id, TwoMinutes);
        sim.Simulation.ComputeStateHash(); // among the messages received

        Assert.Equal(OrderRejectionReason.InvalidValue, Assert.Single(sim.Events.OfType<PlatoonOrderRefused>()).Reason);
    }

    [Fact]
    public void The_member_who_heard_the_order_sends_the_refusal_when_the_leaders_radio_is_on_another_net()
    {
        var sim = OneSquad().WithRadio("rj", "p2").Build();

        sim.SendOrder("jj", "s1", new MoveTo(new Vec2(101, 9000)));
        sim.RunUntil(s => s.Simulation.MessagesReceivedBy("jj").Count > 0, TwoMinutes, "the answer reaches jj");

        Assert.Equal("vj", Assert.Single(sim.Simulation.MessagesReceivedBy("jj")).SenderId);
    }

    /// <summary>What becomes of the order after that is settled with the waits of backlog 0025.</summary>
    [Fact]
    public void An_order_heard_while_the_squad_has_no_leader_does_not_take_effect_then()
    {
        // The order is sent as red opens fire, with a time on the air that ends 2 s after the leader has fallen.
        Scenario WithRed() => OneSquad().WithFighter("red", SquadAt + new Vec2(0, 6), Side.Red, RulesOfEngagement.HoldFire);
        var fallsAt = WithRed().Build().RunUntilOutOfAction("rj", "red", TimeSpan.FromMinutes(5));
        var sim = WithRed().WithRadioRules(RadioRules.Default with { OrderSeconds = fallsAt + 2 }).Build();

        sim.SendOrder("jj", "s1", Move);
        sim.RunUntilOutOfAction("rj", "red", TimeSpan.FromMinutes(5));
        sim.RunUntilLogged<TransmissionReceived>(TwoMinutes, "vj hears the order");
        sim.Step();

        Assert.Null(sim.Squad("s1").LeaderId);
        Assert.All(Squad.Members, m => Assert.Null(sim.Unit(m.UnitId).CurrentOrder));
    }
}
