using Twin.Sim.Radio;
using Twin.Testing;

namespace Twin.Sim.Tests.Radio;

/// <summary>
/// Backlog 0027 task 2, found in review: the propagation rules are checked when the simulation is made, so a bad value
/// fails at once instead of silently making every listener hear, or never, or looping.
/// </summary>
public class RadioRulesValidationTests
{
    /// <summary>Rules with one value out of range, by name.</summary>
    public static TheoryData<string> Invalid => [.. Cases.Keys];

    private static readonly SortedDictionary<string, RadioRules> Cases = new(StringComparer.Ordinal)
    {
        ["exponent zero"] = RadioRules.Default with { PathLossExponent = 0 },
        ["reference distance zero"] = RadioRules.Default with { ReferenceDistanceMeters = 0 },
        ["profile step zero"] = RadioRules.Default with { ProfileStepMeters = 0 },
        ["profile step not finite"] = RadioRules.Default with { ProfileStepMeters = double.PositiveInfinity },
        ["relay delay negative"] = RadioRules.Default with { RelayDelaySeconds = -1 },
        ["jamming margin not a number"] = RadioRules.Default with { JammingMarginDb = double.NaN },
    };

    [Theory]
    [MemberData(nameof(Invalid))]
    public void A_simulation_with_a_propagation_rule_out_of_range_is_refused(string name) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new Simulation(TestTerrain.Flat(100), new SimulationConfig { Radio = Cases[name] }));

    [Fact]
    public void A_negative_jamming_margin_is_allowed() =>
        Assert.NotNull(new Simulation(
            TestTerrain.Flat(100), new SimulationConfig { Radio = RadioRules.Default with { JammingMarginDb = -3 } }));
}
