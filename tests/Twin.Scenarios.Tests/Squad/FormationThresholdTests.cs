using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Two limits of formations on the move (backlog 0004, S2a: FO3 and FO4). A wedge compressed to fit a corridor keeps at
/// least 1 m between neighbouring slots across; compressed to exactly 1 m it is still a wedge, not a file. A formation
/// command for the formation the squad is already in is commanded as any other, but changes nothing, so no formation
/// change is logged.
/// <para>
/// Open flat ground 500 m × 200 m, as in <see cref="FormationTests"/>: the reference squad starts in a row on y = 101
/// with rj at x = 80, and the corridor runs east to (420, 101).
/// </para>
/// </summary>
public class FormationThresholdTests
{
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);
    private static readonly Vec2 East = new(1, 0);
    private static readonly double S = SpecSquad.WedgeStepMeters;
    private static readonly Vec2 Start = new(80, 101);
    private static readonly Vec2 B = new(420, 101);

    private static Corridor Straight(double width) =>
        new([Start, B], width, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: []);

    private static ScenarioRun OnTheMove(SquadFormation formation, double corridorWidth) =>
        Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 500, heightMeters: 200).Build())
            .WithSquad(SpecSquad.Reference() with { Formation = formation }, Start)
            .Build()
            .Order("rj", new MoveThroughCorridor(Straight(corridorWidth)))
            .RunUntil(s => s.Unit("rj").Position.X > 200, TenMinutes, "rj past x = 200");

    private static FormationSlot Nominal(SquadFormation formation, string unitId) =>
        FormationSlots.For(formation, SpecSquad.Reference().Definition, SpecSquad.IntervalMeters).Single(s => s.UnitId == unitId);

    private static IEnumerable<string> Members => SpecSquad.Reference().Members.Select(m => m.UnitId).Where(id => id != "rj");

    private static Vec2 Slot(ScenarioRun sim, string unitId) =>
        sim.Simulation.SlotOf(unitId) ?? throw new ScenarioAssertionException($"{unitId} has no slot");

    [Fact]
    public void A_wedge_compressed_to_exactly_the_minimum_gap_stays_a_wedge()
    {
        // Inner zone 10 m wide: the wedge reaches 5 steps out to the right of rj (k2, 35.4 m), which scale to 5 m, so each
        // step out becomes exactly 1 m, the minimum gap.
        const double width = 10;
        var sim = OnTheMove(SquadFormation.Wedge, width);

        var leader = sim.Unit("rj").Position.Xy;
        var scale = (width / 2) / (5 * S);
        foreach (var id in Members)
        {
            var nominal = Nominal(SquadFormation.Wedge, id);
            var expected = SquadMovementAssertions.OnStraightRoute(leader, East, nominal with { Across = nominal.Across * scale });
            Assert.True(Slot(sim, id).DistanceTo(expected) < 0.01,
                $"{id}'s slot is {Slot(sim, id)}, expected the compressed wedge slot {expected}");
        }
    }

    [Fact]
    public void A_formation_command_for_the_formation_the_squad_is_in_logs_no_formation_change()
    {
        var sim = OnTheMove(SquadFormation.File, corridorWidth: 80);

        var command = sim.Command("rj", new SetSquadFormation(SquadFormation.File)); // fails if rj commands nothing

        Assert.Equal(("rj", "r1"), (command.AgentId, command.SquadId));
        Assert.Equal(SquadFormation.File, sim.Squad("r1").Formation);
        Assert.Empty(sim.Events.OfType<FormationChanged>());
    }
}
