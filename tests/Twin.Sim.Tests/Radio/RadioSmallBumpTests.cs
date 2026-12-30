using Twin.Sim.Geometry;
using Twin.Sim.Radio;
using Twin.Testing;

namespace Twin.Sim.Tests.Radio;

/// <summary>
/// Backlog 0027 task 2, found in review: the log-distance path loss already stands for the ground under the antennas, so
/// a ridge costs only what it adds to that ground, and a bump of a centimeter next to nothing.
/// </summary>
public class RadioSmallBumpTests
{
    [Fact]
    public void A_bump_of_a_centimeter_costs_next_to_nothing()
    {
        var from = new Vec2(100, 50);
        var to = new Vec2(1100, 50);
        var map = TestMap.Create(widthMeters: 1200, heightMeters: 100).WithRidge(590, 610, 0.01);

        var received = RadioPropagation.ReceivedPowerDbm(
            map.Build(), SpecRadio.Handheld, from, SpecRadio.Handheld, to, RadioRules.Default);

        Assert.Equal(SpecRadio.HandheldPowerDbm - SpecRadio.FlatPathLossDb(to.X - from.X), received, tolerance: 0.1);
    }
}
