using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Sim.Tests.Scenarios;

/// <summary>
/// Scenario format v2 (<c>schemaVersion: 2</c>, pvarki/markdown-projectmatrix-pm#87): <c>units</c> and <c>squads</c> in
/// place of v1's <c>agent</c>, <c>squad</c>, <c>enemies</c> and <c>corridor</c>. Every unit is a fighter and needs a side;
/// each unit or squad has a profile and an optional corridor order; there can be any number of squads, on any side. A
/// leader is needed only when someone has a corridor order.
/// </summary>
public class ScenarioV2Tests
{
    // ETRS points; local = ETRS − (385000, 6672000). The map is 500 m × 200 m.
    private const string Reference = """
        {
          "schemaVersion": 2,
          "seed": 1,
          "dtSeconds": 0.5,
          "units": [
            { "id": "alpha", "position": [385080.0, 6672101.0], "side": "blue", "profile": "infantry", "canRappel": false,
              "corridor": { "centerline": [[385080.0, 6672101.0], [385420.0, 6672101.0]], "width": 80, "softMargin": 25, "softPenalty": 1 } },
            { "id": "red-mg", "position": [385300.0, 6672150.0], "side": "red", "rules": "holdFire", "weapon": "machineGun",
              "experience": "conscript", "unit": "red", "posture": "prone", "watchToward": [385300.0, 6672050.0] }
          ],
          "squads": [
            { "id": "r1", "side": "blue", "start": [385080.0, 6672040.0], "formation": "wedge", "rules": "freeFire", "teams": ["a"],
              "members": [ { "id": "rj", "role": "squadLeader", "team": "a" }, { "id": "k1", "role": "rifleman", "team": "a" } ],
              "corridor": { "centerline": [[385080.0, 6672040.0], [385420.0, 6672040.0]], "width": 80, "softMargin": 25, "softPenalty": 1 } },
            { "id": "r2", "side": "red", "start": [385420.0, 6672170.0], "teams": ["b"],
              "members": [ { "id": "vj", "role": "squadLeader", "team": "b", "weapon": "rifle" }, { "id": "t1", "role": "rifleman", "team": "b" } ],
              "corridor": { "centerline": [[385420.0, 6672170.0], [385080.0, 6672170.0]], "width": 80, "softMargin": 25, "softPenalty": 1 } }
          ],
          "leader": { "answer": "grant", "delaySeconds": 20, "permitRadius": 10 },
          "permission": { "threshold": 1.5, "timeoutSeconds": 120 }
        }
        """;

    private static string Edit(string find, string replace, string json = Reference)
    {
        Assert.Contains(find, json, StringComparison.Ordinal); // the edit must change something
        return json.Replace(find, replace, StringComparison.Ordinal);
    }

    private static InvalidDataException Fails(string json, Func<Vec2, TerrainClass>? terrain = null) =>
        Assert.Throws<InvalidDataException>(() => TestScenarioFolder.Load(json, terrain: terrain));

    private static Simulation Started(string json)
    {
        var simulation = TestScenarioFolder.Load(json).CreateSimulation(LeaderAnswer.Grant);
        simulation.Step();
        return simulation;
    }

    [Fact]
    public void Units_are_placed_with_side_rules_weapon_experience_unit_posture_and_watch()
    {
        var scenario = TestScenarioFolder.Load(Reference);
        var mg = scenario.Units.Single(u => u.Id == "red-mg");
        var fighter = new Combatant(Side.Red, RulesOfEngagement.HoldFire, WeaponProfile.MachineGun, "red", Experience.Conscript);

        Assert.Equal(fighter, mg.Combatant);
        Assert.Equal((new Vec2(300, 150), Posture.Prone, (Vec2?)new Vec2(300, 50)), (mg.Position, mg.Posture, mg.WatchToward));

        var simulation = scenario.CreateSimulation(LeaderAnswer.Grant);
        for (var i = 0; i < 4; i++)
        {
            simulation.Step();
        }

        var unit = simulation.GetUnit("red-mg");
        Assert.Equal(fighter, unit.Combatant);
        Assert.Equal(Posture.Prone, unit.Posture);
        Assert.True(unit.WatchDirection.DistanceTo(new Vec2(0, -1)) < 1e-9, $"red-mg watches {unit.WatchDirection}, expected south");
    }

    [Fact]
    public void A_unit_with_a_corridor_gets_the_order_and_one_without_gets_none()
    {
        var scenario = TestScenarioFolder.Load(Reference);
        var simulation = scenario.CreateSimulation(LeaderAnswer.Grant);
        simulation.Step();

        var order = Assert.IsType<MoveThroughCorridor>(simulation.GetUnit("alpha").CurrentOrder);
        Assert.Equal(scenario.Units.Single(u => u.Id == "alpha").Corridor, order.Corridor);
        Assert.Equal(new Vec2(420, 101), order.Corridor.Centerline[^1]);
        Assert.False(simulation.GetUnit("red-mg").CurrentOrder is MoveTo or MoveThroughCorridor, "red-mg has no corridor");
    }

    [Theory]
    [InlineData("")]
    [InlineData(", \"posture\": \"prone\"")] // only a fighter can take a posture (code review: it crashed in CreateSimulation)
    [InlineData(", \"weapon\": \"rifle\"")]
    public void A_unit_without_a_side_fails_at_load_naming_the_side_key(string extra)
    {
        var error = Fails(Edit("\"side\": \"blue\", \"profile\": \"infantry\", \"canRappel\": false", "\"profile\": \"infantry\", \"canRappel\": false" + extra));

        Assert.Contains("$.units[0].side:", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_side_other_than_blue_or_red_fails_at_load()
    {
        var error = Fails(Edit("\"side\": \"blue\", \"profile\"", "\"side\": \"green\", \"profile\""));

        Assert.Contains("$.units[0].side:", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_lone_unit_with_a_side_can_fight()
    {
        const string json = """
            {
              "schemaVersion": 2,
              "units": [
                { "id": "alpha", "position": [385080.0, 6672101.0], "side": "blue",
                  "corridor": { "centerline": [[385080.0, 6672101.0], [385420.0, 6672101.0]], "width": 80, "softMargin": 25, "softPenalty": 1 } }
              ],
              "leader": { "answer": "grant", "delaySeconds": 20, "permitRadius": 10 }
            }
            """;

        var alpha = Started(json).GetUnit("alpha");

        Assert.Equal(Side.Blue, alpha.Combatant?.Side);
        Assert.IsType<MoveThroughCorridor>(alpha.CurrentOrder);
    }

    [Fact]
    public void Two_squads_on_opposite_sides_each_form_and_get_their_own_corridor()
    {
        var simulation = Started(Reference);
        string[] members = ["rj", "k1", "vj", "t1"];

        Assert.Equal(["r1", "r2"], simulation.Squads.Select(s => s.Id).Order(StringComparer.Ordinal));
        Assert.Equal(
            [Side.Blue, Side.Blue, Side.Red, Side.Red],
            members.Select(id => simulation.GetUnit(id).Combatant!.Side));
        Assert.Equal(RulesOfEngagement.FreeFire, simulation.GetUnit("k1").Combatant!.Rules);
        Assert.Equal(WeaponProfile.Rifle, simulation.GetUnit("t1").Combatant!.Weapon);
        Assert.Equal(new Vec2(420, 40), Assert.IsType<MoveThroughCorridor>(simulation.GetUnit("rj").CurrentOrder).Corridor.Centerline[^1]);
        Assert.Equal(new Vec2(80, 170), Assert.IsType<MoveThroughCorridor>(simulation.GetUnit("vj").CurrentOrder).Corridor.Centerline[^1]);
    }

    [Fact]
    public void A_file_without_orders_and_without_leader_loads_and_has_no_leader()
    {
        const string json = """
            {
              "schemaVersion": 2,
              "units": [ { "id": "blue-1", "position": [385080.0, 6672101.0], "side": "blue" } ]
            }
            """;

        var scenario = TestScenarioFolder.Load(json);

        Assert.Null(scenario.Config.Leader);
        Assert.Throws<InvalidOperationException>(() => scenario.Leader);
        Assert.Throws<InvalidOperationException>(() => scenario.AgentId);
        Assert.Equal(new Vec2(80, 101), scenario.CreateSimulation(LeaderAnswer.Deny).GetUnit("blue-1").Position.Xy);
    }

    [Fact]
    public void A_corridor_order_without_a_leader_fails_naming_the_leader_key()
    {
        var error = Fails(Edit("  \"leader\": { \"answer\": \"grant\", \"delaySeconds\": 20, \"permitRadius\": 10 },\n", string.Empty));

        Assert.Contains("$.leader:", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"id\": \"k1\"", "\"id\": \"alpha\"", "$.squads[0].members[1].id")]
    [InlineData("\"id\": \"r2\"", "\"id\": \"red-mg\"", "$.squads[1].id")]
    [InlineData("\"id\": \"vj\"", "\"id\": \"r1\"", "$.squads[1].members[0].id")]
    public void Ids_are_unique_across_units_squads_and_members(string find, string replace, string path)
    {
        var error = Fails(Edit(find, replace));

        Assert.Contains(path + ":", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"agent\": { \"id\": \"x\", \"start\": [385080.0, 6672101.0] },", "$.agent")]
    [InlineData("\"enemies\": [],", "$.enemies")]
    [InlineData("\"squad\": {},", "$.squad")]
    [InlineData("\"corridor\": {},", "$.corridor")]
    [InlineData("\"doctrine\": {},", "$.doctrine")]
    public void A_v1_key_in_a_v2_file_is_unknown(string section, string path)
    {
        var error = Fails(Edit("\"schemaVersion\": 2,", "\"schemaVersion\": 2, " + section));

        Assert.Contains(path + ":", error.Message, StringComparison.Ordinal);
        Assert.Contains("unknown", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("\"canRappel\"", "\"canRapel\"", "$.units[0].canRapel")]
    [InlineData("\"side\": \"red\", \"rules\"", "\"sidee\": \"red\", \"rules\"", "$.units[1].sidee")]
    [InlineData("\"weapon\": \"rifle\"", "\"weapn\": \"rifle\"", "$.squads[1].members[0].weapn")]
    [InlineData("\"formation\"", "\"formaton\"", "$.squads[0].formaton")]
    public void An_unknown_key_in_a_v2_section_names_its_path(string find, string replace, string path)
    {
        var error = Fails(Edit(find, replace));

        Assert.Contains(path + ":", error.Message, StringComparison.Ordinal);
        Assert.Contains("unknown", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_unit_position_in_water_fails_naming_its_path()
    {
        var error = Fails(Reference, terrain: at => at.X > 290 && at.X < 310 && at.Y > 140 && at.Y < 160 ? TerrainClass.Water : TerrainClass.Open);

        Assert.Contains("$.units[1].position:", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Version_3_is_rejected()
    {
        var error = Fails(Edit("\"schemaVersion\": 2", "\"schemaVersion\": 3"));

        Assert.Contains("$.schemaVersion:", error.Message, StringComparison.Ordinal);
    }
}
