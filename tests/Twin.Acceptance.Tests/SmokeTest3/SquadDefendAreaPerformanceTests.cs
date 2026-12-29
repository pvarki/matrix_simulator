using System.Globalization;
using Twin.Acceptance.Tests.Performance;
using Twin.Sim.Events;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Testing;
using Xunit.Abstractions;

namespace Twin.Acceptance.Tests.SmokeTest3;

/// <summary>
/// Backlog 0009, criterion 9: placing a squad must not hold the simulation. On the real MML area <c>scenarios/st1</c>
/// the reference squad (nine members) stands at the start of the corridor and its leader gets
/// <see cref="DefendArea"/> for a 50 m circle around the squad, the threat along the corridor. Each member chooses its
/// position on the tick the command reaches it (0007's bounded search, 0.1 to 0.2 s each on a developer laptop), so
/// every tick of the first 20 simulated seconds is timed in the test thread's CPU time (<see cref="ThreadCpuTime"/>),
/// after one warm-up run (JIT, caches). See the output with <c>./dev smoke</c>.
/// <para>
/// The squad stands in deep forest there, so several members find no field of fire in their slices and log
/// <see cref="PositionNotFound"/> instead of <see cref="PositionChosen"/> (backlog 0007's rule; they then hold and keep
/// looking). Either way the member has searched, which is what costs time: the test checks that all nine did.
/// </para>
/// </summary>
public class SquadDefendAreaPerformanceTests(ITestOutputHelper output)
{
    /// <summary>The most one tick may take while the squad is placed (<b>[PROPOSAL]</b>).</summary>
    private const double LimitSeconds = 1.0;

    [Fact]
    public void C9_no_tick_takes_longer_than_the_limit_while_a_squad_of_nine_is_placed_on_st1()
    {
        Place(out _); // warm-up
        var slowest = Place(out var searched);

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"C9 st1 squad of nine: slowest tick {slowest.TotalMilliseconds:0.0} ms of CPU time; {searched} members searched for a position"));
        Assert.Equal(SpecSquad.Reference().Members.Count, searched);
        Assert.True(slowest.TotalSeconds < LimitSeconds,
            string.Create(CultureInfo.InvariantCulture, $"the slowest tick took {slowest.TotalSeconds:0.00} s of CPU time, limit {LimitSeconds} s"));
    }

    /// <summary>Orders the squad to defend and times the CPU time of every tick of the first 20 simulated seconds; returns the slowest.</summary>
    private static TimeSpan Place(out int searched)
    {
        var st1 = ScenarioOnDisk.Load("st1").Definition;
        var start = st1.Corridor.Centerline[0];
        var ahead = (st1.Corridor.Centerline[1] - start).Normalized();
        var sim = Scenario.ForSquad()
            .WithTerrain(st1.World.World)
            .WithSquad(SpecSquad.Reference(), start)
            .Build();
        sim.Order("rj", new DefendArea(DefenceArea.Circle(start, radiusMeters: 50), new ObservationSector(ahead, 60)));

        var slowest = TimeSpan.Zero;
        for (var tick = 0; tick < 20 * SpecV01.TickRateHz; tick++)
        {
            var started = ThreadCpuTime.Now();
            sim.Step();
            var elapsed = ThreadCpuTime.Now() - started;
            slowest = elapsed > slowest ? elapsed : slowest;
        }

        searched = sim.Events.Where(e => e is PositionChosen or PositionNotFound).Select(e => e.AgentId).Distinct(StringComparer.Ordinal).Count();
        return slowest;
    }
}
