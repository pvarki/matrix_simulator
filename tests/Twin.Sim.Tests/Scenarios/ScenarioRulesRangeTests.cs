using System.Reflection;
using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Movement;
using Twin.Sim.Scenarios;
using Twin.Sim.Squads;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Sim.Tests.Scenarios;

/// <summary>
/// A value in a scenario's <c>rules</c> section that would break a run fails at load, naming the key's path and its valid
/// range (pvarki/markdown-projectmatrix-pm#87 review). Every number is set to 0 in turn: either the file fails to load
/// that way, or a fire fight with that value runs for 40 s without an error. The numeric keys are found from the rule
/// records the way the loader reads them, so a key added later is checked too. A movement speed of 0 is valid (the
/// terrain is impassable), but not where a unit has to stand.
/// </summary>
public class ScenarioRulesRangeTests
{
    // ETRS points; local = ETRS − (385000, 6672000). The map is 300 m × 160 m: forest where the squad starts (x < 100) and
    // around the red riflemen (x 180–260, y 90–160), open land elsewhere. The squad advances east along y = 80 into their
    // fire (a rifle and a heavy machine gun), so it spots, takes cover, drills, advances and fights.
    private static TerrainClass Terrain(Vec2 at) =>
        at.X < 100 || (at.X is >= 180 and < 260 && at.Y is >= 90 and < 160) ? TerrainClass.Forest : TerrainClass.Open;

    private static string File(string rules) => $$"""
        {
          "schemaVersion": {{ScenarioDefinition.CurrentSchemaVersion}},
          "seed": 1,
          "dtSeconds": 0.5,
          "rules": {{rules}},
          "units": [
            { "id": "red-1", "position": [385200.0, 6672110.0], "side": "red", "rules": "freeFire", "posture": "prone", "watchToward": [385100.0, 6672080.0] },
            { "id": "red-2", "position": [385205.0, 6672120.0], "side": "red", "rules": "freeFire", "posture": "prone", "watchToward": [385100.0, 6672080.0],
              "weapon": "heavyMachineGun" }
          ],
          "squads": [
            { "id": "blue", "side": "blue", "start": [385060.0, 6672080.0], "formation": "wedge", "rules": "freeFire", "teams": ["a"],
              "members": [
                { "id": "rj", "role": "squadLeader", "team": "a" }, { "id": "j1", "role": "rifleman", "team": "a" },
                { "id": "kk", "role": "machineGunner", "team": "a", "weapon": "machineGun" } ],
              "corridor": { "centerline": [[385060.0, 6672080.0], [385280.0, 6672080.0]], "width": 100, "softMargin": 20, "softPenalty": 1 } }
          ],
          "leader": { "answer": "grant", "delaySeconds": 10, "permitRadius": 25 }
        }
        """;

    private static ScenarioDefinition Load(string rules) =>
        TestScenarioFolder.Load(File(rules), widthMeters: 300, heightMeters: 160, terrain: Terrain);

    /// <summary>The rule records a <c>rules</c> section maps to, by section path.</summary>
    private static readonly (string Section, Type Record)[] Sections =
    [
        ("combat", typeof(CombatRules)),
        ("squad", typeof(SquadDoctrine)),
        ("movement.infantry", typeof(MovementProfile)),
        ("weapons.rifle", typeof(WeaponProfile)),
        ("weapons.machineGun", typeof(WeaponProfile)),
        ("weapons.heavyMachineGun", typeof(WeaponProfile)),
    ];

    /// <summary>The path of every number a <c>rules</c> section can hold (a record's settable double or int).</summary>
    private static List<string> NumericKeys()
    {
        var keys = new List<string>();
        foreach (var (section, record) in Sections)
        {
            Walk(section, record, keys);
        }

        return keys;
    }

    private static void Walk(string section, Type record, List<string> keys)
    {
        foreach (var property in record.GetProperties(BindingFlags.Public | BindingFlags.Instance).OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            if (property.SetMethod is not { IsPublic: true })
            {
                continue;
            }

            var key = $"{section}.{char.ToLowerInvariant(property.Name[0])}{property.Name[1..]}";
            if (property.PropertyType == typeof(double) || property.PropertyType == typeof(int))
            {
                keys.Add(key);
            }
            else if (property.PropertyType.IsClass && property.PropertyType.Assembly == typeof(CombatRules).Assembly)
            {
                Walk(key, property.PropertyType, keys);
            }
        }
    }

    private static string Nested(string path, string value) =>
        path.Split('.').Reverse().Aggregate(value, (inner, name) => $$"""{ "{{name}}": {{inner}} }""");

    /// <summary>Within the run, the fight uses what the rules calibrate: every weapon fires, a fighter drills, the squad advances.</summary>
    [Fact]
    public void The_fire_fight_exercises_the_rules_within_its_run()
    {
        var log = RunToEnd(Load("{}")).EventLog;

        var shooters = log.OfType<ShotFired>().Select(s => s.AgentId).ToList();
        Assert.Contains("red-1", shooters); // rifle
        Assert.Contains("kk", shooters); // machine gun
        Assert.Contains("red-2", shooters); // heavy machine gun
        Assert.Contains(log, e => e is ContactDrillStageChanged);
        Assert.Contains(log, e => e is SuppressionStarted);
        Assert.Contains(log, e => e is AdvanceEnded);
    }

    /// <summary>
    /// Values out of range that the sweep cannot catch: above the range, below 0, and zeros that do not throw but would
    /// make the fight nonsense (a forest attenuation of 0 makes every sight line in the open NaN, so nobody sees anyone
    /// there; a crack radius of 0 with no dispersion makes suppression NaN).
    /// </summary>
    [Theory]
    [InlineData("weapons.rifle.hitProbabilityAtZero", "1.5", "from 0 to 1")]
    [InlineData("weapons.machineGun.hitProbabilityAtZero", "2", "from 0 to 1")]
    [InlineData("weapons.rifle.hitProbabilityAtZero", "-0.5", "from 0 to 1")]
    [InlineData("combat.sightSampleMeters", "-1", "above 0")]
    [InlineData("weapons.rifle.roundsPerBurst", "-1", "above 0")]
    [InlineData("combat.forestAttenuationMeters", "0", "above 0")]
    [InlineData("combat.suppression.crackRadiusMeters", "0", "above 0")]
    public void A_rules_value_out_of_its_range_fails_at_load_with_its_path_and_range(string key, string value, string range)
    {
        var error = Assert.Throws<InvalidDataException>(() => Load(Nested(key, value)));

        Assert.Contains($"$.rules.{key}:", error.Message, StringComparison.Ordinal);
        Assert.Contains(range, error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Sets each numeric key to 0 in turn, in parallel (each run is its own simulation), and lists every key that breaks
    /// the contract with its problem.
    /// </summary>
    [Fact]
    public void A_rules_value_of_0_fails_at_load_with_its_path_and_range_or_the_run_works()
    {
        var keys = NumericKeys();
        Assert.True(keys.Count > 100, $"only {keys.Count} numeric keys found");
        Assert.Contains("combat.sightSampleMeters", keys);
        Assert.Contains("squad.advance.searchGridMeters", keys);
        Assert.Contains("weapons.heavyMachineGun.roundsPerBurst", keys);

        var problems = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(keys, key =>
        {
            if (ZeroProblem(key) is { } problem)
            {
                problems.Add($"{key}: {problem}");
            }
        });

        Assert.True(problems.IsEmpty, string.Join(Environment.NewLine, problems.Order(StringComparer.Ordinal)));
    }

    /// <summary>What goes wrong when <paramref name="key"/> is 0, or null if the file fails as it should or the run works.</summary>
    private static string? ZeroProblem(string key)
    {
        ScenarioDefinition scenario;
        try
        {
            scenario = Load(Nested(key, "0"));
        }
        catch (InvalidDataException error)
        {
            return error.Message.Contains("unknown key", StringComparison.Ordinal) || // not a rules key (squad.coverFire's values)
                (error.Message.Contains($"$.rules.{key}", StringComparison.Ordinal) && error.Message.Contains("above 0", StringComparison.Ordinal))
                ? null
                : $"fails at load without its path and range: {error.Message}";
        }

        try
        {
            RunToEnd(scenario);
            return null;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return $"loads, then the run fails: {error.GetBaseException().Message}";
        }
    }

    /// <summary>
    /// Runs <paramref name="scenario"/> for up to 40 s of simulated time, or until its run is over. A run that throws fails
    /// the test; one that takes more than 30 s of real time (a loop that never ends) fails it too.
    /// </summary>
    private static Simulation RunToEnd(ScenarioDefinition scenario)
    {
        var simulation = scenario.CreateSimulation(LeaderAnswer.Grant);
        var end = RunEnd.ForScenario(scenario, simulation);
        var run = Task.Run(() =>
        {
            do
            {
                simulation.Step();
            }
            while (!end.IsOver() && simulation.TimeSeconds < 40);
        });
        if (!run.Wait(TimeSpan.FromSeconds(30)))
        {
            throw new TimeoutException($"the run did not finish; it was at {simulation.TimeSeconds} s");
        }

        return simulation;
    }
}
