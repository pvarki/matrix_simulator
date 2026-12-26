using Twin.Sim.Corridors;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// The open line where several of its slots have to give way (backlog 0011, O1; review of PR 71). Every open-line slot is
/// level with the RJ, so slots that move toward its path (out of the forest sideways, beyond the corridor's outer limit,
/// in impassable terrain) would all stop at the same point. Instead the first such member on a side stands at the edge,
/// level with the line, and each further one stands one open-line interval (8 m) behind the one before it, along the
/// RJ's path: a file along the edge, as a wedge's arm makes there.
/// </summary>
public class OpenLineGiveWayTests
{
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);
    private static readonly List<string> Members = SpecSquad.Reference().Members.Select(m => m.UnitId).ToList();

    // Open ground with a forest strip 40 m deep along the route (the forest's south edge is at y = 80): the open line is
    // 72 m wide, and its right wing reaches 40 m south of the RJ, so pj, k1 and k2 have slots south of the strip.
    private static readonly Vec2 Start = new(80, 101);
    private const double SouthEdgeY = 80;

    private static ScenarioRun OpenLineInAForestStrip() => Scenario.ForSquad()
        .WithTerrain(TestMap.Create(widthMeters: 500, heightMeters: 200).Fill(TerrainClass.Forest, 0, 81, 500, 121).Build())
        .WithSquad(SpecSquad.Reference() with { Formation = SquadFormation.OpenLine }, Start)
        .Build()
        .Order("rj", new MoveThroughCorridor(
            new Corridor([Start, new Vec2(420, 101)], Width: 100, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: [])));

    // The L-shaped corridor of OpenLineTests: it turns right (south) on open ground, 100 m wide with a 10 m soft margin.
    private static readonly IReadOnlyList<Vec2> Bend = [new(71, 281), new(281, 281), new(281, 71)];

    private static ScenarioRun OpenLineRoundABend() => Scenario.ForSquad()
        .WithTerrain(TestMap.Create(widthMeters: 360, heightMeters: 360).Build())
        .WithSquad(SpecSquad.Reference() with { Formation = SquadFormation.OpenLine }, Bend[0])
        .Build()
        .Order("rj", new MoveThroughCorridor(new Corridor(Bend, Width: 100, SoftMargin: 10, SpecV01.SoftPenalty, HardBoundaries: [])));

    private static Vec2 Slot(ScenarioRun sim, string unitId) =>
        sim.Simulation.SlotOf(unitId) ?? throw new ScenarioAssertionException($"{unitId} has no slot");

    /// <summary>The two members whose slots are closest to each other, and how far apart those slots are.</summary>
    private static (string A, string B, double Meters) ClosestSlots(ScenarioRun sim)
    {
        var closest = (A: "", B: "", Meters: double.MaxValue);
        var slots = Members.Select(id => Slot(sim, id)).ToList(); // each slot once: a slot lays out the whole squad
        for (var i = 0; i < Members.Count; i++)
        {
            for (var j = i + 1; j < Members.Count; j++)
            {
                var meters = slots[i].DistanceTo(slots[j]);
                if (meters < closest.Meters)
                {
                    closest = (Members[i], Members[j], meters);
                }
            }
        }

        return closest;
    }

    /// <summary>Runs until <paramref name="done"/> and returns the closest two slots seen on any step, with the time.</summary>
    private static (string A, string B, double Meters, double Time) ClosestSlotsUntil(ScenarioRun sim, Func<ScenarioRun, bool> done, string description)
    {
        var worst = (A: "", B: "", Meters: double.MaxValue, Time: 0.0);
        sim.RunUntil(
            s =>
            {
                var (a, b, meters) = ClosestSlots(s);
                if (meters < worst.Meters)
                {
                    worst = (a, b, meters, s.Simulation.TimeSeconds);
                }

                return done(s);
            },
            TenMinutes,
            description);
        return worst;
    }

    [Fact]
    public void In_a_forest_strip_narrower_than_the_open_line_no_two_members_share_a_slot()
    {
        var sim = OpenLineInAForestStrip().RunUntil(s => s.Unit("rj").Position.X > 150, TenMinutes, "rj past x = 150");

        var worst = ClosestSlotsUntil(sim, s => s.Unit("rj").Position.X > 350, "rj past x = 350");

        Assert.True(worst.Meters >= SpecSquad.MinimumGapMeters,
            $"at t = {worst.Time} s the slots of {worst.A} and {worst.B} are {worst.Meters:F2} m apart; at least {SpecSquad.MinimumGapMeters} m expected");
    }

    [Fact]
    public void Members_whose_slots_are_outside_the_forest_strip_follow_in_a_file_along_its_edge()
    {
        var sim = OpenLineInAForestStrip().RunUntil(s => s.Unit("rj").Position.X > 250, TenMinutes, "rj past x = 250");

        // In the line order outward from rj on its right: j1 (8 m) and j2 (16 m) fit in the strip; pj, k1 and k2 do not.
        var rj = sim.Unit("rj").Position.Xy;
        var behind = 0.0;
        foreach (var id in new[] { "pj", "k1", "k2" })
        {
            var expected = new Vec2(rj.X - behind, SouthEdgeY);
            Assert.True(Slot(sim, id).DistanceTo(expected) <= 1,
                $"{id}'s slot is {Slot(sim, id)}; expected at the strip's edge {behind} m behind the line, at {expected}");
            behind += SpecSquad.OpenLineIntervalMeters;
        }
    }

    [Fact]
    public void Round_the_bends_of_a_corridor_no_two_members_of_the_open_line_share_a_slot()
    {
        var sim = OpenLineRoundABend().RunFor(TimeSpan.FromMinutes(1));

        var worst = ClosestSlotsUntil(sim, s => s.Unit("rj").Position.Xy.DistanceTo(Bend[^1]) < 1, "rj at the corridor's end");

        Assert.True(worst.Meters >= SpecSquad.MinimumGapMeters,
            $"at t = {worst.Time} s the slots of {worst.A} and {worst.B} are {worst.Meters:F2} m apart; at least {SpecSquad.MinimumGapMeters} m expected");
    }
}
