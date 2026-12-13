using Twin.Sim.Terrain;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// Run information is logged as is in <see cref="Events.RunStarted"/> (backlog 0022), so a missing value is refused when
/// the simulation is created: a null would not read back as it was written.
/// </summary>
public class RunInfoValidationTests
{
    private static readonly HeightmapTerrain Terrain = HeightmapTerrain.Flat(100, 100);

    public static TheoryData<string> Fields => ["Scenario", "Variant", "Commit", "EngineVersion"];

    [Theory]
    [MemberData(nameof(Fields))]
    public void A_run_information_field_that_is_null_is_refused(string field)
    {
        var run = field switch
        {
            "Scenario" => RunInfo.None with { Scenario = null! },
            "Variant" => RunInfo.None with { Variant = null! },
            "Commit" => RunInfo.None with { Commit = null! },
            _ => RunInfo.None with { EngineVersion = null! },
        };

        var error = Assert.Throws<ArgumentNullException>(() => new Simulation(Terrain, new SimulationConfig(TickRateHz: 2, Seed: 7) { Run = run }));

        Assert.Contains(field, error.ParamName, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_run_information_is_refused()
    {
        Assert.Throws<ArgumentNullException>(() => new Simulation(Terrain, new SimulationConfig(TickRateHz: 2, Seed: 7) { Run = null! }));
    }
}
