using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Squads;

/// <summary>
/// Forming a squad checks its formation (backlog 0004, S1: SQ2). A squad's formation must be one the simulation defines
/// (<see cref="SquadFormation"/>); a number that is none of them is refused when the squad is formed, as a formation
/// command with one is.
/// <para>
/// The reference squad's fighters stand in a row on open ground 200 m × 60 m, none of them in a squad yet.
/// </para>
/// </summary>
public class SquadFormationValidationTests
{
    private static ScenarioRun ReferenceFightersWithoutSquad()
    {
        var scenario = Scenario.ForSquad().WithTerrain(TestMap.Create(widthMeters: 200, heightMeters: 60).Build());
        var x = 21.0;
        foreach (var member in SpecSquad.Reference().Members)
        {
            scenario.WithFighter(member.UnitId, new Vec2(x, 21), Side.Blue, RulesOfEngagement.HoldFire, experience: member.Experience);
            x += Scenario.SquadSpacingMeters;
        }

        return scenario.Build();
    }

    [Fact]
    public void A_squad_with_an_undefined_formation_is_refused()
    {
        var sim = ReferenceFightersWithoutSquad();
        var definition = SpecSquad.Reference().Definition with { Formation = (SquadFormation)99 };

        Assert.Throws<ArgumentException>(() => sim.Simulation.AddSquad(definition));
    }
}
