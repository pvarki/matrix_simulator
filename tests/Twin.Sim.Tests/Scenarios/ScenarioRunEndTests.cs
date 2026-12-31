using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Events;
using Twin.Sim.Scenarios;
using Twin.Testing;

namespace Twin.Sim.Tests.Scenarios;

/// <summary>
/// When the run of a scenario file is over (<see cref="RunEnd.ForScenario"/>, pvarki/markdown-projectmatrix-pm#87 review):
/// not before everyone with a corridor order, every squad and every unit, has arrived or is blocked. A short corridor and a
/// long one tell a run that ends on the first arrival from one that waits for all. A unit that stops under fire, or is put
/// out of action, has not arrived: such a run ends as a squad run does, when one side has nobody in action or nobody has
/// fired for <see cref="RunEnd.QuietSeconds"/>.
/// </summary>
public class ScenarioRunEndTests
{
    // ETRS points; local = ETRS − (385000, 6672000). The map is 500 m × 200 m, open land. Short corridors end at x = 180,
    // long ones at x = 420.
    private const string Short = """{ "centerline": [[385080.0, 6672YYY.0], [385180.0, 6672YYY.0]], "width": 40, "softMargin": 10, "softPenalty": 1 }""";
    private const string Long = """{ "centerline": [[385080.0, 6672YYY.0], [385420.0, 6672YYY.0]], "width": 40, "softMargin": 10, "softPenalty": 1 }""";

    private static string Corridor(string shape, int northing) => shape.Replace("YYY", northing.ToString("000", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);

    private static string Squad(string id, int northing, string corridor) => $$"""
        { "id": "{{id}}", "side": "blue", "start": [385080.0, 6672{{northing:000}}.0], "formation": "file", "teams": ["a"],
          "members": [ { "id": "{{id}}-sl", "role": "squadLeader", "team": "a" }, { "id": "{{id}}-k", "role": "rifleman", "team": "a" } ],
          "corridor": {{Corridor(corridor, northing)}} }
        """;

    private static string Unit(string id, int northing, string corridor) => $$"""
        { "id": "{{id}}", "position": [385080.0, 6672{{northing:000}}.0], "side": "blue", "corridor": {{Corridor(corridor, northing)}} }
        """;

    private static string File(string units, string squads) => $$"""
        {
          "schemaVersion": 2,
          "seed": 1,
          "dtSeconds": 0.5,
          "units": [ {{units}} ],
          "squads": [ {{squads}} ],
          "leader": { "answer": "grant", "delaySeconds": 20, "permitRadius": 10 }
        }
        """;

    /// <summary>Runs the scenario until its <see cref="RunEnd"/> says it is over, failing after an hour of simulated time.</summary>
    private static Simulation RunToEnd(string json)
    {
        var scenario = TestScenarioFolder.Load(json);
        var simulation = scenario.CreateSimulation(LeaderAnswer.Grant);
        var end = RunEnd.ForScenario(scenario, simulation);
        do
        {
            simulation.Step();
        }
        while (!end.IsOver() && simulation.TimeSeconds < 3600);

        Assert.True(end.IsOver(), $"the run was not over after {simulation.TimeSeconds} s");
        return simulation;
    }

    /// <summary>A red rifleman past the end of the long corridor, watching down it and firing at anyone it sees.</summary>
    private const string Rifleman = """
        { "id": "red", "position": [385470.0, 6672165.0], "side": "red", "rules": "freeFire", "watchToward": [385080.0, 6672160.0] }
        """;

    private static bool HasArrived(Simulation simulation, string id) =>
        simulation.EventLog.OfType<Arrived>().Any(a => a.AgentId == id);

    [Fact]
    public void A_run_with_two_squads_on_their_own_corridors_ends_when_both_have_arrived()
    {
        var simulation = RunToEnd(File(units: "", squads: Squad("near", 40, Short) + "," + Squad("far", 160, Long)));

        Assert.True(HasArrived(simulation, "near-sl"), "the near squad's leader arrived");
        Assert.True(HasArrived(simulation, "far-sl"), $"the far squad's leader arrived; the run ended at {simulation.TimeSeconds} s");
    }

    [Fact]
    public void A_run_with_two_units_on_their_own_corridors_ends_when_both_have_arrived()
    {
        var simulation = RunToEnd(File(units: Unit("near", 40, Short) + "," + Unit("far", 160, Long), squads: ""));

        Assert.True(HasArrived(simulation, "near"), "the near unit arrived");
        Assert.True(HasArrived(simulation, "far"), $"the far unit arrived; the run ended at {simulation.TimeSeconds} s");
    }

    [Fact]
    public void A_run_with_a_unit_under_fire_ends_on_arrival_on_one_side_out_of_action_or_on_quiet()
    {
        var simulation = RunToEnd(File(units: Unit("blue", 160, Long) + "," + Rifleman, squads: ""));

        var blue = simulation.GetUnit("blue");
        var red = simulation.GetUnit("red");
        var lastShot = simulation.EventLog.OfType<ShotFired>().Select(s => s.Time).DefaultIfEmpty(0).Max();
        Assert.True(
            HasArrived(simulation, "blue") || blue.Health == Health.OutOfAction || red.Health == Health.OutOfAction ||
            simulation.TimeSeconds - lastShot >= RunEnd.QuietSeconds,
            $"the run ended at {simulation.TimeSeconds} s with blue {blue.Activity} and the last shot at {lastShot} s");
    }

    [Fact]
    public void A_run_with_a_squad_and_a_unit_on_corridors_ends_when_both_have_arrived()
    {
        var simulation = RunToEnd(File(units: Unit("far", 160, Long), squads: Squad("near", 40, Short)));

        Assert.True(HasArrived(simulation, "near-sl"), "the squad's leader arrived");
        Assert.True(HasArrived(simulation, "far"), $"the unit arrived; the run ended at {simulation.TimeSeconds} s");
    }
}
