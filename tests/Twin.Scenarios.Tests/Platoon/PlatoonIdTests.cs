using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Platoon;

/// <summary>
/// A platoon and a squad never share an id (backlog 0025): the event log tells a platoon's command from a squad's only by
/// its field, so a shared id would read as either.
/// </summary>
public class PlatoonIdTests
{
    private static ScenarioRun Platoon() =>
        Scenario.ForPlatoon()
            .WithTerrain(TestMap.Create(widthMeters: 600, heightMeters: 300).Build())
            .WithPlatoon(SpecPlatoon.Reference(), new Twin.Sim.Geometry.Vec2(400, 151))
            .Build();

    [Fact]
    public void A_platoon_cannot_take_a_squads_id()
    {
        var sim = Platoon();
        var clash = new Twin.Sim.Platoons.PlatoonDefinition("r1",
            [new Twin.Sim.Platoons.PlatoonMember(SpecPlatoon.Messenger1, Twin.Sim.Platoons.PlatoonRole.PlatoonLeader)], []);

        var error = Assert.Throws<ArgumentException>(() => sim.Simulation.AddPlatoon(clash));
        Assert.Contains("a squad has this id", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_squad_cannot_take_a_platoons_id()
    {
        var sim = Platoon();
        var clash = new SquadDefinition(SpecPlatoon.PlatoonId, ["a"],
            [new SquadMember(SpecPlatoon.Squad(1).Members[0].UnitId, SquadRole.SquadLeader, "a")]);

        var error = Assert.Throws<ArgumentException>(() => sim.Simulation.AddSquad(clash));
        Assert.Contains("platoon has this id", error.Message, StringComparison.Ordinal);
    }
}
