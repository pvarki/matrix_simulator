using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// Backlog 0014: the digging rules and the pits a scenario starts with are checked where they enter the simulation, as
/// in <see cref="SetupValidationTests"/>: a value no rule can work with throws <see cref="ArgumentOutOfRangeException"/>
/// naming the field.
/// </summary>
public class DiggingSetupValidationTests
{
    private static Simulation Flat(SimulationConfig? config = null) => new(TestTerrain.Flat(100), config);

    private static void Rejected(string paramName, Action action)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(action);
        Assert.Equal(paramName, error.ParamName);
    }

    [Theory]
    [InlineData("MaxProtection", -0.1)]
    [InlineData("MaxProtection", 1.1)]
    [InlineData("MaxProtection", double.NaN)]
    [InlineData("HalfGapSeconds", 0)]
    [InlineData("PitRadiusMeters", -1)]
    [InlineData("QuietAfterShotSeconds", -1)]
    [InlineData("MarkerProtection", 0)] // every pit would start dug in, and none would be logged
    [InlineData("MarkerProtection", SpecDigging.MaxProtection)] // no pit ever reaches it
    [InlineData("ScoreWeight", -1)]
    public void Invalid_digging_rules_are_rejected(string field, double value)
    {
        var rules = field switch
        {
            "MaxProtection" => DiggingRules.Default with { MaxProtection = value },
            "HalfGapSeconds" => DiggingRules.Default with { HalfGapSeconds = value },
            "PitRadiusMeters" => DiggingRules.Default with { PitRadiusMeters = value },
            "QuietAfterShotSeconds" => DiggingRules.Default with { QuietAfterShotSeconds = value },
            "MarkerProtection" => DiggingRules.Default with { MarkerProtection = value },
            "ScoreWeight" => DiggingRules.Default with { ScoreWeight = value },
            _ => throw new ArgumentOutOfRangeException(nameof(field)),
        };

        Rejected(field, () => Flat(new SimulationConfig { Digging = rules }));
    }

    [Fact]
    public void Missing_digging_rules_are_rejected() =>
        Assert.Throws<ArgumentNullException>(() => Flat(new SimulationConfig { Digging = null! }));

    [Theory]
    [InlineData(150, 50)]
    [InlineData(double.NaN, 50)]
    public void A_pit_off_the_map_is_rejected(double x, double y) =>
        Rejected("centre", () => Flat().AddPit(new Vec2(x, y), 0));
}
