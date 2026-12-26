using Twin.Sim.Corridors;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// SM2 (backlog 0004, S2a) at sharp bends and above 2 Hz: a squad gets round a hairpin, inside the corridor's outer
/// limit, without getting stuck at it, also when a step runs past a waypoint of its route. A step is short at a high
/// tick rate (0.065 m at 20 Hz) and must not end outside the limit, which is not convex round the inside of a bend.
/// </summary>
public class SquadHairpinTests
{
    private static readonly TimeSpan FifteenMinutes = TimeSpan.FromMinutes(15);

    [Fact]
    public void A_squad_gets_round_a_hairpin_bend_inside_the_corridor_at_20_Hz()
    {
        // A hairpin: east 220 m, then back north-west at an acute angle. 30 m wide, 10 m soft margin (outer limit 25 m).
        // Members on the inside of the turn walk along the outer limit and must neither cross it nor get stuck at it.
        IReadOnlyList<Vec2> centerline = [new(41, 41), new(261, 41), new(110, 210)];
        var corridor = new Corridor(centerline, Width: 30, SoftMargin: 10, SpecV01.SoftPenalty, HardBoundaries: []);
        var sim = SquadThrough(corridor, hz: 20);

        sim.Order("rj", new MoveThroughCorridor(corridor)).RunUntilSquadSettled("r1", FifteenMinutes);

        ShouldAllStayInside(sim, corridor, hz: 20);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(20)]
    public void No_member_leaves_the_corridor_when_its_step_runs_past_a_waypoint_of_its_route(int hz)
    {
        // A narrower hairpin: 20 m wide, 10 m soft margin (outer limit 20 m). A member going round the inside of the turn
        // follows a local route whose waypoints lie on the limit; a step that reaches one carries on along the next leg.
        // Without an exact check this fails two ways: on rj, whose path search arcs cut the inner corner between their
        // samples, and on members (j1) if their straight-move check samples the line.
        IReadOnlyList<Vec2> centerline = [new(41, 41), new(261, 41), new(100, 180)];
        var corridor = new Corridor(centerline, Width: 20, SoftMargin: 10, SpecV01.SoftPenalty, HardBoundaries: []);
        var sim = SquadThrough(corridor, hz);

        sim.Order("rj", new MoveThroughCorridor(corridor)).RunUntilSquadSettled("r1", FifteenMinutes);

        ShouldAllStayInside(sim, corridor, hz);
    }

    private static ScenarioRun SquadThrough(Corridor corridor, int hz) =>
        Scenario.ForSquad()
            .WithTickRate(hz)
            .WithTerrain(TestMap.Create(widthMeters: 300, heightMeters: 300).Build())
            .WithSquad(SpecSquad.Reference() with { Formation = SquadFormation.Wedge }, corridor.Centerline[0])
            .Build();

    private static void ShouldAllStayInside(ScenarioRun sim, Corridor corridor, int hz)
    {
        foreach (var member in SpecSquad.Reference().Members)
        {
            var farthest = sim.Trail(member.UnitId).Max(p => TestGeometry.DistanceToPolyline(p, corridor.Centerline));
            Assert.True(farthest <= corridor.OuterLimit + 1e-6,
                $"{member.UnitId} went {farthest:0.###} m from the centerline at {hz} Hz (outer limit {corridor.OuterLimit} m)");
        }
    }
}
