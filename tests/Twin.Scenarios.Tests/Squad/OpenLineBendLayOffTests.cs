using Twin.Sim.Corridors;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Round a bend the open line is laid off from near its leader (backlog 0011 O1, review of PR 71). The line's direction
/// is smoothed over its farthest slot (40 m), but the point the side slots are laid off from is smoothed over S2e's 15 m
/// only. Laid off from the middle of the 40 m chord, which sits well inside every bend of rj's route, the leader is not
/// at its place in the line for some 80 m of path round each bend: kk's slot lands on the wrong side of rj, up to 23 m
/// from it (measured on this corridor before the fix).
/// </summary>
public class OpenLineBendLayOffTests
{
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);

    // The L-shaped corridor of OpenLineTests: it turns right (south) on open ground, 100 m wide, so the line fits it
    // uncompressed. rj's route cuts the corner along the inner edge in 45° steps (the open route question of backlog 0011),
    // so the line rounds four bends of 45°; kk, rj's neighbour on the left, is on the outside of each.
    private static readonly IReadOnlyList<Vec2> Bend = [new(71, 281), new(281, 281), new(281, 71)];
    private static readonly Corridor BendCorridor = new(Bend, Width: 100, SoftMargin: 10, SpecV01.SoftPenalty, HardBoundaries: []);

    [Fact]
    public void OL1_round_a_bend_the_leaders_neighbour_keeps_its_slot_within_one_and_a_half_intervals_of_the_leader()
    {
        // On a straight route kk's slot is one interval (8 m) left of rj. At a 45° bend the 15 m chord's middle is about
        // 6 m inside the bend, which keeps kk's slot within 12 m of rj; the 40 m chord's is about 15 m inside.
        var sim = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 360, heightMeters: 360).Build())
            .WithSquad(SpecSquad.Reference() with { Formation = SquadFormation.OpenLine }, Bend[0])
            .Build()
            .Order("rj", new MoveThroughCorridor(BendCorridor));
        var limit = 1.5 * SpecSquad.OpenLineIntervalMeters;
        var worst = (Distance: 0.0, Time: 0.0, Leader: default(Vec2), Slot: default(Vec2));

        sim.RunUntil(s =>
        {
            var leader = s.Unit("rj").Position.Xy;
            if (s.Simulation.SlotOf("kk") is { } slot && slot.DistanceTo(leader) > worst.Distance)
            {
                worst = (slot.DistanceTo(leader), s.TimeSeconds, leader, slot);
            }

            return s.Unit("rj").CurrentOrder is null;
        }, TenMinutes, "rj arrived");

        Assert.True(worst.Distance <= limit,
            $"kk's slot was {worst.Distance:0.#} m from rj (limit {limit} m) at t={worst.Time:0.#} s: rj at {worst.Leader}, slot {worst.Slot}");
    }
}
