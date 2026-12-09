using Twin.Sim.Command;
using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Scenarios;

/// <summary>
/// A squad section whose starting formation is wider than the corridor's inner zone (backlog 0011 O1, review of PR 71).
/// The members start where the squad would put them on the move (OL3, backlog 0004 S2a): compressed evenly across to fit
/// the inner zone, or in a file if neighbours would be less than 1 m apart. Before, the open line started uncompressed, so
/// in a corridor under 80 m wide k2 started outside the inner zone.
/// </summary>
public class ScenarioSquadCorridorFitTests
{
    private static readonly Vec2 Start = new(80, 101);
    private static readonly Vec2 East = new(1, 0);

    // ETRS points; local = ETRS − (385000, 6672000). The corridor runs east from the squad's start.
    private static string Scenario(string formation, double width) => $$"""
        {
          "schemaVersion": 1,
          "corridor": { "centerline": [[385080.0, 6672101.0], [385420.0, 6672101.0]], "width": {{width}}, "softMargin": 25, "softPenalty": 1 },
          "leader": { "answer": "grant", "delaySeconds": 20, "permitRadius": 10 },
          "squad": {
            "id": "r1",
            "start": [385080.0, 6672101.0],
            "formation": "{{formation}}",
            "teams": ["command", "point", "support"],
            "members": [
              { "id": "rj", "role": "squadLeader",     "team": "command" },
              { "id": "j1", "role": "rifleman",        "team": "command" },
              { "id": "j2", "role": "rifleman",        "team": "command" },
              { "id": "pj", "role": "teamLeader",      "team": "point" },
              { "id": "k1", "role": "rifleman",        "team": "point" },
              { "id": "k2", "role": "rifleman",        "team": "point" },
              { "id": "vj", "role": "secondInCommand", "team": "support" },
              { "id": "kk", "role": "machineGunner",   "team": "support", "weapon": "machineGun" },
              { "id": "t1", "role": "rifleman",        "team": "support" }
            ]
          }
        }
        """;

    [Theory]
    [InlineData("openLine", SquadFormation.OpenLine)]
    [InlineData("wedge", SquadFormation.Wedge)]
    public void A_starting_formation_wider_than_the_corridors_inner_zone_starts_compressed_evenly_to_fit(
        string name, SquadFormation formation)
    {
        // Inner zone 40 m wide (20 m each side): the open line reaches 40 m to the right (k2) and the wedge 28.3 m to each
        // side, so both are compressed; the formation stays the commanded one.
        const double width = 40;
        var simulation = TestScenarioFolder.Load(Scenario(name, width)).CreateSimulation(LeaderAnswer.Grant);

        Assert.Equal(formation, simulation.Squads.Single().Formation);
        var slots = FormationSlots.For(formation, SpecSquad.Reference().Definition, SpecSquad.IntervalOf(formation));
        var scale = (width / 2) / slots.Max(s => Math.Abs(s.Across));
        foreach (var slot in slots)
        {
            var expected = SquadMovementAssertions.OnStraightRoute(Start, East, slot with { Across = slot.Across * scale });
            var at = simulation.GetUnit(slot.UnitId).Position.Xy;
            Assert.True(at.DistanceTo(expected) < 0.01, $"{slot.UnitId} starts at {at}, expected its compressed slot {expected}");
        }
    }

    [Fact]
    public void An_open_line_in_a_corridor_too_narrow_for_it_starts_as_a_file()
    {
        // Inner zone 8 m wide: scaling 40 m to 4 m would leave 0.8 m between neighbours, under the 1 m minimum (OL3).
        var simulation = TestScenarioFolder.Load(Scenario("openLine", 8)).CreateSimulation(LeaderAnswer.Grant);

        foreach (var slot in FormationSlots.For(SquadFormation.File, SpecSquad.Reference().Definition, SpecSquad.IntervalMeters))
        {
            var expected = SquadMovementAssertions.OnStraightRoute(Start, East, slot);
            var at = simulation.GetUnit(slot.UnitId).Position.Xy;
            Assert.True(at.DistanceTo(expected) < 0.01, $"{slot.UnitId} starts at {at}, expected its file slot {expected}");
        }
    }
}
