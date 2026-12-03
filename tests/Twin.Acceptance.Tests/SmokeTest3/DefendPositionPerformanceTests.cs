using System.Diagnostics;
using System.Globalization;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;
using Xunit.Abstractions;

namespace Twin.Acceptance.Tests.SmokeTest3;

/// <summary>
/// Backlog 0007, criterion 8: how long a fighter takes to choose a defensive position on the real MML area
/// <c>scenarios/st1</c>, for square areas of 100, 200 and 300 m centred 100 m ahead of it. The search runs in the tick
/// in which the <see cref="DefendPosition"/> order takes effect, so that tick is timed, once per size on a fresh
/// simulation: the search takes seconds (measured 2026-12-03: 7.7 s, 25 s and 49 s), so JIT warm-up and repeats do not
/// change the picture and would only make <c>./dev smoke</c> slower. No limit is asserted yet; the ticket's 50 ms target
/// is far off. See the output with <c>./dev smoke</c>. Wall-clock time is fine here: this is a measurement in a test,
/// not simulation logic.
/// </summary>
public class DefendPositionPerformanceTests(ITestOutputHelper output)
{
    private static readonly LoadedWorld St1 = ScenarioOnDisk.Load("st1").Definition.World;

    // The K2 points of EngagementOnSt1Tests: blue across a field from red, in ETRS-TM35FIN meters.
    private static readonly Vec2 Blue = Etrs(403871, 6687191);
    private static readonly Vec2 Red = Etrs(404009, 6687083);

    private static Vec2 Etrs(double easting, double northing) => St1.Origin.ToLocal(new EtrsPoint(easting, northing));

    [Theory]
    [InlineData(100)]
    [InlineData(200)]
    [InlineData(300)]
    public void C8_choosing_a_position_in_a_square_area_on_st1_is_measured_and_recorded(double sideMeters)
    {
        var time = Choose(sideMeters, out var chosen);

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"C8 st1 {sideMeters:0} x {sideMeters:0} m area: {time.TotalMilliseconds:0.0} ms; " +
            $"chosen {(chosen is null ? "none" : chosen.Position.ToString())}"));
        Assert.NotNull(chosen);
    }

    /// <summary>Times the tick in which the order takes effect on a fresh simulation.</summary>
    private static TimeSpan Choose(double sideMeters, out PositionChosen? chosen)
    {
        var towardRed = (Red - Blue).Normalized();
        var centre = Blue + (towardRed * 100);
        var half = new Vec2(sideMeters / 2, sideMeters / 2);
        var sim = Scenario.ForCombat().WithTerrain(St1.World)
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.HoldFire)
            .Build();
        sim.Order("blue", new DefendPosition(DefenceArea.Rectangle(centre - half, centre + half), new ObservationSector(towardRed, 60)));

        var started = Stopwatch.GetTimestamp();
        sim.Step();
        var elapsed = Stopwatch.GetElapsedTime(started);
        chosen = sim.Events.OfType<PositionChosen>().SingleOrDefault();
        return elapsed;
    }
}
