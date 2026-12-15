using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// A formation command for the formation the squad is already in changes nothing, but it is still a command (backlog
/// 0004, S2a: FO3): it goes out to the members through the chain of command, so a leader can repeat a command that did
/// not reach everyone.
/// <para>
/// Open flat ground 500 m × 200 m, as in <see cref="FormationTests"/>: the reference squad starts in a row on y = 101
/// with rj at x = 80, and the corridor runs east to (420, 101).
/// </para>
/// </summary>
public class FormationCommandRepeatTests
{
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);
    private static readonly Vec2 Start = new(80, 101);
    private static readonly Vec2 B = new(420, 101);

    [Fact]
    public void A_formation_command_for_the_formation_the_squad_is_in_still_reaches_every_member()
    {
        var corridor = new Corridor([Start, B], 80, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: []);
        var sim = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 500, heightMeters: 200).Build())
            .WithSquad(SpecSquad.Reference() with { Formation = SquadFormation.File }, Start)
            .Build()
            .Order("rj", new MoveThroughCorridor(corridor))
            .RunUntil(s => s.Unit("rj").Position.X > 200, TenMinutes, "rj past x = 200");

        var command = sim.Command("rj", new SetSquadFormation(SquadFormation.File));
        var members = SpecSquad.Reference().Members.Select(m => m.UnitId).Where(id => id != "rj").ToList();
        sim.RunUntil(
            s => members.All(id => s.Events.OfType<CommandReceived>().Any(e => e.CommandId == command.CommandId && e.AgentId == id)),
            TimeSpan.FromMinutes(1),
            "every member has acted on the repeated command");

        Assert.Empty(sim.Events.OfType<FormationChanged>());
    }
}
