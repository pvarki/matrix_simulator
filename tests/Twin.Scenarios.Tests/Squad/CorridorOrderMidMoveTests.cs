using Twin.Sim.Corridors;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// A corridor order that reaches a squad already on the move (backlog 0004, S2a and S2e): the squad takes the corridor on
/// the tick the order arrives, and the leader is paced by the formation the corridor allows from that tick on, not by the
/// one the squad walked in before it. Found in review of #149.
/// </summary>
public class CorridorOrderMidMoveTests
{
    // Open flat ground, 500 × 200 m. The squad stands in a row on y = 101 from x = 80 eastward and walks east in a wedge
    // toward B = (420, 101) on a plain move order. A minute on, the leader is ordered through a corridor along the same
    // line, 4 m wide: too narrow for the wedge (21.2 m left and 35.4 m right of the leader), so the squad must form a file.
    private static readonly Vec2 Start = new(80, 101);
    private static readonly Vec2 B = new(420, 101);

    [Fact]
    public void Leader_waits_for_its_wedge_to_close_into_a_file_on_the_tick_a_narrow_corridor_order_arrives()
    {
        var sim = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 500, heightMeters: 200).Build())
            .WithSquad(SpecSquad.Reference() with { Formation = SquadFormation.Wedge }, Start)
            .Build();
        sim.Order("rj", new MoveTo(B)).RunFor(TimeSpan.FromMinutes(1));
        var before = sim.Unit("rj").Position.Xy;
        Assert.True(sim.Unit("rj").Position.Xy.DistanceTo(Start) > 20, "premise: the squad is on the move");

        var narrow = new Corridor([Start, B], Width: 4, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: []);
        sim.Order("rj", new MoveThroughCorridor(narrow)).Step();

        // The wedge's wings stand more than the straggler distance to the side of their file slots, so the leader halts.
        var moved = sim.Unit("rj").Position.Xy.DistanceTo(before);
        Assert.True(moved < 1e-9, $"rj walked {moved:F2} m on the tick its corridor order arrived, paced by the wedge it left");
    }
}
