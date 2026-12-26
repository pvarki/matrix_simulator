using System.Globalization;
using Twin.Acceptance.Tests.Performance;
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
/// in which the <see cref="DefendPosition"/> order takes effect, so that tick is timed on a fresh simulation, in the test
/// thread's CPU time (<see cref="ThreadCpuTime"/>), after one warm-up choice (JIT, caches). See the output with
/// <c>./dev smoke</c>.
/// <para>
/// Measured on a developer laptop (2026-12-03): the exhaustive search took 7.7 s, 25 s and 49 s; the bounded search
/// (at most 1500 sight lines) takes about 0.10 s, 0.20 s and 0.22 s. The ticket's 50 ms target is not met yet. The
/// limit asserted here, <see cref="LimitSeconds"/>, catches the search growing with the area again, not a slower
/// machine: 1 s, about five times the laptop's worst case. It was 3 s for a while after the Windows CI runner took
/// 1.02 s of wall-clock time for the 300 m area, waiting for a core beside the other test assemblies (#139); in CPU
/// time that choice takes about 0.06 s there. The sight-line cap, not the clock, is what bounds the work.
/// </para>
/// </summary>
public class DefendPositionPerformanceTests(ITestOutputHelper output)
{
    /// <summary>The most one choice may take on st1, for any area the order accepts.</summary>
    private const double LimitSeconds = 1.0;

    private static readonly LoadedWorld St1 = ScenarioOnDisk.Load("st1").Definition.World;

    // The K2 points of EngagementOnSt1Tests: blue across a field from red, in ETRS-TM35FIN meters.
    private static readonly Vec2 Blue = Etrs(403871, 6687191);
    private static readonly Vec2 Red = Etrs(404009, 6687083);

    private static Vec2 Etrs(double easting, double northing) => St1.Origin.ToLocal(new EtrsPoint(easting, northing));

    [Theory]
    [InlineData(100)]
    [InlineData(200)]
    [InlineData(300)]
    public void C8_choosing_a_position_in_a_square_area_on_st1_takes_under_the_limit(double sideMeters)
    {
        Choose(100, out _); // warm-up
        var time = Choose(sideMeters, out var chosen);

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"C8 st1 {sideMeters:0} x {sideMeters:0} m area: {time.TotalMilliseconds:0.0} ms of CPU time " +
            $"({chosen?.SightLines} sight lines, {chosen?.SpotsLooked} spots); " +
            $"chosen {(chosen is null ? "none" : chosen.Position.ToString())}"));
        Assert.NotNull(chosen);
        Assert.True(time.TotalSeconds < LimitSeconds,
            string.Create(CultureInfo.InvariantCulture, $"choosing took {time.TotalSeconds:0.00} s of CPU time, limit {LimitSeconds} s"));
    }

    /// <summary>Times the CPU time of the tick in which the order takes effect on a fresh simulation.</summary>
    private static TimeSpan Choose(double sideMeters, out PositionChosen? chosen)
    {
        var towardRed = (Red - Blue).Normalized();
        var centre = Blue + (towardRed * 100);
        var half = new Vec2(sideMeters / 2, sideMeters / 2);
        var sim = Scenario.ForCombat().WithTerrain(St1.World)
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.HoldFire)
            .Build();
        sim.Order("blue", new DefendPosition(DefenceArea.Rectangle(centre - half, centre + half), new ObservationSector(towardRed, 60)));

        var started = ThreadCpuTime.Now();
        sim.Step();
        var elapsed = ThreadCpuTime.Now() - started;
        chosen = sim.Events.OfType<PositionChosen>().SingleOrDefault();
        return elapsed;
    }
}
