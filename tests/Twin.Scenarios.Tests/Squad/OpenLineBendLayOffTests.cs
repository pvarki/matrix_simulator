using Twin.Sim.Corridors;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Round a bend the open line is laid off from not far from its leader (backlog 0011 O1, review of PR 71). The line's
/// direction is smoothed over its farthest slot (40 m), but the point the side slots are laid off from over at most 25 m.
/// Laid off from the middle of the 40 m chord, which sits well inside every bend of rj's route, the leader was not at
/// its place in the line for some 80 m of path round each bend: kk's slot came up to 23.3 m from rj on this corridor.
/// <para>
/// A compromise, decided by the developer on 2026-12-09: a span under about 25 m (S2e's 15 m, as the review proposed)
/// brings kk nearer, 13.7 m at 15 m, but then the point and the 40 m direction disagree so much round a bend that the
/// line moves sideways and back, and a member at a wing steps back (OpenLineTests, "the inside end never steps back").
/// At 25 m kk's slot stays within 17.5 m. Keeping the line at its leader round a bend is left for the open route
/// question of backlog 0011 (rj cuts every corner along the inner edge).
/// </para>
/// </summary>
public class OpenLineBendLayOffTests
{
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);

    // The L-shaped corridor of OpenLineTests: it turns right (south) on open ground, 100 m wide, so the line fits it
    // uncompressed. rj's route cuts the corner along the inner edge in 45° steps (the open route question of backlog 0011),
    // so the line rounds 45° bends both ways; kk, rj's neighbour on the left, is on the outside of the right turns and on
    // the inside of the left ones.
    private static readonly IReadOnlyList<Vec2> Bend = [new(71, 281), new(281, 281), new(281, 71)];
    private static readonly Corridor BendCorridor = new(Bend, Width: 100, SoftMargin: 10, SpecV01.SoftPenalty, HardBoundaries: []);

    [Fact]
    public void OL1_round_a_bend_the_leaders_neighbour_keeps_its_slot_within_18_m_of_the_leader()
    {
        // On a straight route kk's slot is one interval (8 m) left of rj. At a 45° left turn the 25 m chord's middle is
        // about 9.6 m inside the bend, and kk is on the inside: 17.5 m from rj. The 40 m chord's middle is about 15 m
        // inside, which put kk 23.3 m from rj.
        var sim = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 360, heightMeters: 360).Build())
            .WithSquad(SpecSquad.Reference() with { Formation = SquadFormation.OpenLine }, Bend[0])
            .Build()
            .Order("rj", new MoveThroughCorridor(BendCorridor));
        const double limit = 18;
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
