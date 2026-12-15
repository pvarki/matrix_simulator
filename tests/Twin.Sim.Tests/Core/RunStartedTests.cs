using Twin.Sim.Command;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Terrain;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// Run metadata (backlog 0022): every simulation's event log starts with one <see cref="RunStarted"/> line at time 0
/// that says which run and which code produced it, so an odd replay can be rerun exactly. The seed, the tick rate and
/// the terrain checksum come from the simulation itself; the scenario, the variant, the engine version and the commit
/// come from whoever starts the run, through <see cref="RunInfo"/>, because the simulation never reads git or files for
/// them. None of it is part of the state hash.
/// </summary>
public class RunStartedTests
{
    private static readonly HeightmapTerrain Terrain = HeightmapTerrain.Flat(100, 100);

    private static SimulationConfig Config(RunInfo? run = null) =>
        run is null ? new SimulationConfig(TickRateHz: 2, Seed: 7) : new SimulationConfig(TickRateHz: 2, Seed: 7) { Run = run };

    // An agent scenario on the 500 m × 200 m flat world of TestScenarioFolder; the file's leader answers "grant".
    private const string AgentScenario = """
        {
          "schemaVersion": 1,
          "agent": { "id": "alpha", "start": [385080.0, 6672101.0] },
          "corridor": { "centerline": [[385080.0, 6672101.0], [385420.0, 6672101.0]], "width": 80, "softMargin": 25, "softPenalty": 1 },
          "leader": { "answer": "grant", "delaySeconds": 20, "permitRadius": 10 }
        }
        """;

    [Fact]
    public void A_new_simulation_logs_RunStarted_first_at_time_zero_with_its_seed_tick_rate_and_terrain()
    {
        var simulation = new Simulation(Terrain, Config());

        var run = Assert.IsType<RunStarted>(Assert.Single(simulation.EventLog));
        Assert.Equal(0, run.Time);
        Assert.Equal(7UL, run.Seed);
        Assert.Equal(2, run.TickRateHz);
        Assert.Equal(TerrainChecksum.Of(Terrain), run.Terrain);
    }

    [Fact]
    public void RunStarted_stays_the_only_run_line_and_the_first_after_units_are_placed_and_time_runs()
    {
        var simulation = new Simulation(Terrain, Config());
        simulation.AddUnit("alpha", new Vec2(10, 10), maxSpeedMps: 1);
        simulation.Issue("alpha", new MoveTo(new Vec2(60, 10)));
        simulation.Step();
        simulation.Step();
        IReadOnlyList<SimEvent> log = simulation.EventLog;

        Assert.IsType<RunStarted>(log[0]);
        Assert.Single(log.OfType<RunStarted>());
    }

    [Fact]
    public void The_scenario_variant_and_commit_the_caller_gives_are_logged()
    {
        var simulation = new Simulation(Terrain, Config(new RunInfo("st1-ambush", "Grant", "0123abc-dirty")));

        var run = Assert.IsType<RunStarted>(simulation.EventLog[0]);
        Assert.Equal("st1-ambush", run.Scenario);
        Assert.Equal("Grant", run.Variant);
        Assert.Equal("0123abc-dirty", run.Commit);
    }

    [Fact]
    public void Without_run_information_the_scenario_and_variant_are_empty_and_the_commit_is_unknown()
    {
        var run = Assert.IsType<RunStarted>(new Simulation(Terrain).EventLog[0]);

        Assert.Equal("", run.Scenario);
        Assert.Equal("", run.Variant);
        Assert.Equal("unknown", run.Commit);
    }

    [Fact]
    public void The_engine_version_the_caller_gives_is_logged()
    {
        var simulation = new Simulation(Terrain, Config(new RunInfo("st1-ambush", "Grant", "0123abc-dirty", EngineVersion: "1.0.0")));

        var run = Assert.IsType<RunStarted>(simulation.EventLog[0]);
        Assert.Equal("1.0.0", run.EngineVersion);
        Assert.Equal("0123abc-dirty", run.Commit);
    }

    [Fact]
    public void Without_run_information_the_engine_version_is_unknown()
    {
        var run = Assert.IsType<RunStarted>(new Simulation(Terrain).EventLog[0]);

        Assert.Equal("unknown", run.EngineVersion);
    }

    [Fact]
    public void Run_information_does_not_change_the_state_hash()
    {
        static Simulation Create(RunInfo run)
        {
            var simulation = new Simulation(Terrain, Config(run));
            simulation.AddUnit("alpha", new Vec2(10, 10), maxSpeedMps: 1);
            simulation.Issue("alpha", new MoveTo(new Vec2(60, 10)));
            return simulation;
        }

        var a = Create(new RunInfo("st1", "Grant", "aaaaaaa", EngineVersion: "1.0.0"));
        var b = Create(new RunInfo("st1-ambush", "Deny", "bbbbbbb-dirty", EngineVersion: "2.0.0"));
        for (var tick = 0; tick < 20; tick++)
        {
            Assert.Equal(a.ComputeStateHash(), b.ComputeStateHash());
            a.Step();
            b.Step();
        }
    }

    [Fact]
    public void A_scenario_file_logs_its_folder_name_as_the_scenario_and_the_answer_given_as_the_variant()
    {
        // TestScenarioFolder writes the scenario into a folder named "scenario". The answer given (Deny) wins over the
        // file's own (grant): the variant is what this run used.
        var simulation = TestScenarioFolder.Load(AgentScenario).CreateSimulation(LeaderAnswer.Deny);

        var run = Assert.IsType<RunStarted>(simulation.EventLog[0]);
        Assert.Equal("scenario", run.Scenario);
        Assert.Equal("Deny", run.Variant);
    }

    [Fact]
    public void A_scenario_file_logs_the_engine_version_and_commit_its_caller_gives()
    {
        var simulation = TestScenarioFolder.Load(AgentScenario).CreateSimulation(LeaderAnswer.Grant, "0123abc", engineVersion: "1.0.0");

        var run = Assert.IsType<RunStarted>(simulation.EventLog[0]);
        Assert.Equal("1.0.0", run.EngineVersion);
        Assert.Equal("0123abc", run.Commit);
    }
}
