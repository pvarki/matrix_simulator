using Twin.Sim.Combat;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The belief values of backlog 0015 B3 (ADR 0019 Q1, Q2) in the simulation's defaults equal <see cref="SpecBelief"/>,
/// value by value, so each comparison has two independent sides (as <see cref="SpecDefaultsTests"/>). Observation off is
/// exact belief: no position error, and no contact ages or is forgotten.
/// </summary>
public class BeliefSpecDefaultsTests
{
    [Fact]
    public void ObservationRules_belief_defaults_equal_backlog_spec()
    {
        var rules = ObservationRules.Default;

        Assert.Equal(SpecBelief.FiredUponBearingErrorDegrees, rules.FiredUponBearingErrorDegrees);
        Assert.Equal(SpecBelief.FiredUponRangeErrorFraction, rules.FiredUponRangeErrorFraction);
        Assert.Equal(SpecBelief.RadiusGrowthMetersPerSecond, rules.RadiusGrowthMetersPerSecond);
        Assert.Equal(SpecBelief.ForgetRadiusMeters, rules.ForgetRadiusMeters);
        Assert.Equal(SpecBelief.FiredUponMemorySeconds, rules.FiredUponMemorySeconds);
        Assert.Equal(SpecBelief.OpenLineErrorFactor, rules.OpenLineErrorFactor);
        Assert.Equal(SpecBelief.ReportBearingErrorDegrees, rules.ReportBearingErrorDegrees);
        Assert.Equal(SpecBelief.ReportRangeErrorFraction, rules.ReportRangeErrorFraction);
    }

    [Fact]
    public void Observation_off_is_exact_belief()
    {
        var rules = ObservationRules.Off;

        Assert.Equal(0, rules.FiredUponBearingErrorDegrees);
        Assert.Equal(0, rules.FiredUponRangeErrorFraction);
        Assert.Equal(0, rules.ReportBearingErrorDegrees);
        Assert.Equal(0, rules.ReportRangeErrorFraction);
        Assert.Equal(0, rules.RadiusGrowthMetersPerSecond);
        Assert.Equal(double.PositiveInfinity, rules.ForgetRadiusMeters);
    }
}
