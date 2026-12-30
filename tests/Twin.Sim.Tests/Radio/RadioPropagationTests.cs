using Twin.Sim.Geometry;
using Twin.Sim.Radio;
using Twin.Testing;

namespace Twin.Sim.Tests.Radio;

/// <summary>
/// The link budget of backlog 0027 task 2: received power is the sender's power plus both antenna gains minus the
/// log-distance path loss over the distance between the antennas, minus the knife-edge loss that the worst ridge adds to
/// the ground line between them. Expectations come from the formulas in <see cref="SpecRadio"/>.
/// </summary>
public class RadioPropagationTests
{
    private const double Y = 50;
    private static readonly Vec2 From = new(100, Y);
    private static readonly Vec2 To = new(1100, Y);

    private static double Received(TestMap map) =>
        RadioPropagation.ReceivedPowerDbm(map.Build(), SpecRadio.Handheld, From, SpecRadio.Handheld, To, RadioRules.Default);

    [Fact]
    public void Over_flat_ground_the_loss_is_the_log_distance_path_loss()
    {
        var map = TestMap.Create(widthMeters: 1200, heightMeters: 100);

        Assert.Equal(SpecRadio.HandheldPowerDbm - SpecRadio.FlatPathLossDb(To.X - From.X), Received(map), precision: 6);
    }

    [Fact]
    public void Evenly_sloping_ground_adds_no_ridge_loss_and_the_distance_is_between_the_antennas()
    {
        const double slope = 0.05;
        var map = TestMap.Create(widthMeters: 1200, heightMeters: 100).WithHeights(p => slope * p.X);
        var rise = slope * (To.X - From.X);
        var between = Math.Sqrt(((To.X - From.X) * (To.X - From.X)) + (rise * rise));

        Assert.Equal(SpecRadio.HandheldPowerDbm - SpecRadio.FlatPathLossDb(between), Received(map), precision: 3);
    }

    [Fact]
    public void A_ridge_above_the_ground_line_adds_its_knife_edge_loss()
    {
        const double ridge = 30;
        var map = TestMap.Create(widthMeters: 1200, heightMeters: 100).WithRidge(590, 610, ridge);
        var expectedLoss =
            SpecRadio.KnifeEdgeLossDb(SpecRadio.FresnelParameter(ridge - SpecRadio.HandheldAntennaHeightMeters, 500, 500)) -
            SpecRadio.KnifeEdgeLossDb(SpecRadio.FresnelParameter(-SpecRadio.HandheldAntennaHeightMeters, 500, 500));

        var loss = SpecRadio.HandheldPowerDbm - SpecRadio.FlatPathLossDb(To.X - From.X) - Received(map);

        Assert.Equal(expectedLoss, loss, tolerance: 0.05);
    }

    [Theory]
    [InlineData(-1.0, 0.0)]
    [InlineData(0.0, 6.0)]
    [InlineData(1.0, 13.9)]
    [InlineData(2.0, 19.0)]
    public void The_knife_edge_loss_follows_itu_r_p526(double v, double expectedDb) =>
        Assert.Equal(expectedDb, RadioPropagation.KnifeEdgeLossDb(v), tolerance: 0.1);

    [Fact]
    public void A_stronger_sender_raises_the_received_power_by_the_difference()
    {
        var world = TestMap.Create(widthMeters: 1200, heightMeters: 100).Build();
        var strong = SpecRadio.Handheld with { TransmitPowerDbm = SpecRadio.HandheldPowerDbm + 7 };

        var difference = RadioPropagation.ReceivedPowerDbm(world, strong, From, SpecRadio.Handheld, To, RadioRules.Default) -
            RadioPropagation.ReceivedPowerDbm(world, SpecRadio.Handheld, From, SpecRadio.Handheld, To, RadioRules.Default);

        Assert.Equal(7, difference, precision: 6);
    }
}
