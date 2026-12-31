using Twin.Testing;

namespace Twin.Sim.Tests.Scenarios;

/// <summary>
/// A corridor order that the simulation would reject fails when the scenario loads, naming its JSON path
/// (pvarki/markdown-projectmatrix-pm#87 review), instead of loading and then throwing when the run starts: a width of 0 or
/// less, a centerline of fewer than two points, a negative soft margin or penalty, or a start outside the corridor's outer
/// limit (half the width plus the soft margin). The rules are those of <c>Simulation.Issue</c>.
/// </summary>
public class ScenarioCorridorErrorTests
{
    // ETRS points; local = ETRS − (385000, 6672000). The map is 500 m × 200 m. Each corridor runs east along its start's
    // northing, 80 m wide with a 25 m soft margin, so its outer limit is 65 m from the centerline.
    private const string V2 = """
        {
          "schemaVersion": 2,
          "units": [
            { "id": "alpha", "position": [385080.0, 6672160.0], "side": "blue",
              "corridor": { "centerline": [[385080.0, 6672160.0], [385420.0, 6672160.0]], "width": 80, "softMargin": 25, "softPenalty": 1 } }
          ],
          "squads": [
            { "id": "r1", "side": "blue", "start": [385080.0, 6672040.0], "formation": "file", "teams": ["a"],
              "members": [ { "id": "rj", "role": "squadLeader", "team": "a" }, { "id": "k1", "role": "rifleman", "team": "a" } ],
              "corridor": { "centerline": [[385080.0, 6672040.0], [385420.0, 6672040.0]], "width": 80, "softMargin": 25, "softPenalty": 1 } }
          ],
          "leader": { "answer": "grant", "delaySeconds": 20, "permitRadius": 10 }
        }
        """;

    private const string V1Agent = """
        {
          "schemaVersion": 1,
          "agent": { "id": "alpha", "start": [385080.0, 6672101.0] },
          "corridor": { "centerline": [[385080.0, 6672101.0], [385420.0, 6672101.0]], "width": 80, "softMargin": 25, "softPenalty": 1 },
          "leader": { "answer": "grant", "delaySeconds": 20, "permitRadius": 10 }
        }
        """;

    private static string Edit(string json, string find, string replace)
    {
        Assert.Contains(find, json, StringComparison.Ordinal); // the edit must change something
        var index = json.IndexOf(find, StringComparison.Ordinal);
        return string.Concat(json.AsSpan(0, index), replace, json.AsSpan(index + find.Length));
    }

    [Fact]
    public void The_valid_files_load_and_start()
    {
        foreach (var json in new[] { V2, V1Agent })
        {
            TestScenarioFolder.Load(json).CreateSimulation(Command.LeaderAnswer.Grant).Step();
        }
    }

    [Theory]
    // The unit's corridor is the first one in V2, the squad's the second.
    [InlineData("v2", "\"width\": 80", "\"width\": 0", "$.units[0].corridor.width")]
    [InlineData("v2", "\"width\": 80", "\"width\": -5", "$.units[0].corridor.width")]
    [InlineData("v2", "\"softMargin\": 25", "\"softMargin\": -1", "$.units[0].corridor.softMargin")]
    [InlineData("v2", "\"softPenalty\": 1", "\"softPenalty\": -1", "$.units[0].corridor.softPenalty")]
    [InlineData("v2", "\"position\": [385080.0, 6672160.0]", "\"position\": [385080.0, 6672090.0]", "$.units[0].position")]
    [InlineData("v2", "\"start\": [385080.0, 6672040.0]", "\"start\": [385080.0, 6672110.0]", "$.squads[0].start")]
    [InlineData("v2", "[[385080.0, 6672160.0], [385420.0, 6672160.0]]", "[[385080.0, 6672160.0]]", "$.units[0].corridor.centerline")]
    [InlineData("v1", "\"width\": 80", "\"width\": 0", "$.corridor.width")]
    [InlineData("v1", "[[385080.0, 6672101.0], [385420.0, 6672101.0]]", "[[385080.0, 6672101.0]]", "$.corridor.centerline")]
    [InlineData("v1", "\"start\": [385080.0, 6672101.0]", "\"start\": [385080.0, 6672180.0]", "$.agent.start")]
    public void A_corridor_order_the_simulation_would_reject_fails_at_load_with_its_path(string file, string find, string replace, string path)
    {
        var json = Edit(file == "v1" ? V1Agent : V2, find, replace);

        var error = Assert.Throws<InvalidDataException>(() => TestScenarioFolder.Load(json));

        Assert.Contains(path + ":", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_squads_corridor_width_of_0_fails_at_load_with_its_path()
    {
        var json = Edit(V2, "\"centerline\": [[385080.0, 6672040.0], [385420.0, 6672040.0]], \"width\": 80",
            "\"centerline\": [[385080.0, 6672040.0], [385420.0, 6672040.0]], \"width\": 0");

        var error = Assert.Throws<InvalidDataException>(() => TestScenarioFolder.Load(json));

        Assert.Contains("$.squads[0].corridor.width:", error.Message, StringComparison.Ordinal);
    }
}
