using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// A leader turning back on its own trail (backlog 0004, the path the formation is laid along; found with 0006 A2e BC4):
/// the members' slots stay around the leader, as on the way out. Before the fix the route ahead dropped the trail's
/// 0.5 m steps one at a time, so on the way back the slots lay up to 100 m off the leader.
/// <para>
/// Open flat ground 240 m × 300 m. The reference squad in file stands in a row from rj at (100, 61); rj is ordered north to
/// (100, 221), then back south to where it started.
/// </para>
/// </summary>
public class SquadTurnBackTests
{
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);
    private static readonly Vec2 Start = new(100, 61);
    private static readonly Vec2 North = new(100, 221);

    private static double FarthestSlotFromTheLeader(ScenarioRun sim) => sim.Squad("r1").Members
        .Where(m => m.UnitId != "rj")
        .Select(m => sim.Simulation.SlotOf(m.UnitId))
        .Where(slot => slot is not null)
        .Select(slot => slot!.Value.DistanceTo(sim.Unit("rj").Position.Xy))
        .DefaultIfEmpty(0)
        .Max();

    /// <summary>Gives rj a move and runs until it arrives, returning the farthest any member's slot lay from it meanwhile.</summary>
    private static double MoveAndMeasure(ScenarioRun sim, Vec2 destination, string description)
    {
        var orderedAt = sim.TimeSeconds;
        var farthest = 0.0;
        sim.Order("rj", new MoveTo(destination));
        sim.RunUntil(s =>
        {
            farthest = Math.Max(farthest, FarthestSlotFromTheLeader(s));
            return s.Events.OfType<Arrived>().Any(e => e.AgentId == "rj" && e.Time > orderedAt);
        }, TenMinutes, description);
        return farthest;
    }

    [Fact]
    public void A_leader_turning_back_on_its_own_trail_keeps_its_members_slots_around_it_as_on_the_way_out()
    {
        var sim = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 300).Build())
            .WithSquad(SpecSquad.Reference(), Start)
            .Build();
        var outward = MoveAndMeasure(sim, North, "rj arrives north");

        var back = MoveAndMeasure(sim, Start, "rj arrives back where it started");

        Assert.True(back <= outward + 5,
            $"on the way back a slot lay {back:0.#} m from rj; on the way out at most {outward:0.#} m");
    }
}
