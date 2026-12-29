using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees a platoon leader's order on its way (backlog 0025): that there is one, which squad
/// it is for and every value of the order. Follows <see cref="RadioStateHashTests"/>.
/// </summary>
public class PlatoonOrderStateHashTests
{
    private static ulong HashAfterSending(string squadId, Order order)
    {
        var sim = Scenario.ForSquad().WithTerrain(TestTerrain.Flat(200))
            .WithFighter("jj", new Vec2(100, 10), Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquad(SpecSquad.Reference("s1"), new Vec2(20, 40))
            .WithRadio("jj")
            .WithFighter("rj2", new Vec2(150, 40), Side.Blue, RulesOfEngagement.HoldFire)
            .Build();
        sim.Simulation.AddSquad(new("s2", ["one"], [new("rj2", Twin.Sim.Squads.SquadRole.SquadLeader, "one")]));
        sim.SendOrder("jj", squadId, order);
        return sim.Simulation.ComputeStateHash();
    }

    // The two corridors differ only in their centerline, a list that a record's text does not show.
    private static MoveThroughCorridor Through(Vec2 to) =>
        new(new Corridor([new Vec2(20, 40), to], 20, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: []));

    [Fact]
    public void Sending_the_same_order_gives_the_same_hash() =>
        Assert.Equal(HashAfterSending("s1", new Stop()), HashAfterSending("s1", new Stop()));

    [Fact]
    public void Orders_to_different_squads_hash_differently() =>
        Assert.NotEqual(HashAfterSending("s1", new Stop()), HashAfterSending("s2", new Stop()));

    [Fact]
    public void Orders_with_different_values_hash_differently() =>
        Assert.NotEqual(HashAfterSending("s1", Through(new Vec2(20, 120))), HashAfterSending("s1", Through(new Vec2(120, 40))));
}
