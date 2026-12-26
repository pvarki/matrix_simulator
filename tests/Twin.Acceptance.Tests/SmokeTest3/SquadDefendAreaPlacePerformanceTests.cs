using System.Globalization;
using Twin.Acceptance.Tests.Performance;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Testing;
using Xunit.Abstractions;

namespace Twin.Acceptance.Tests.SmokeTest3;

/// <summary>
/// Backlog 0009, stage D3: the leader's choice of a place must not hold the simulation. On the real MML area
/// <c>scenarios/st1</c> the reference squad (nine members) stands at the start of the corridor and its leader gets
/// <see cref="DefendArea"/> for the largest area an order may give, a square of 300 m around the squad, the threat along
/// the corridor. The leader estimates up to nine places on the tick it places the squad (about the cost of one member's
/// own search), then each member searches its slice. Every tick of the first 20 simulated seconds is timed in the test
/// thread's CPU time (<see cref="ThreadCpuTime"/>), after one warm-up run. See the output with <c>./dev smoke</c>.
/// </summary>
public class SquadDefendAreaPlacePerformanceTests(ITestOutputHelper output)
{
    /// <summary>The most one tick may take while the leader chooses and the squad is placed (<b>[PROPOSAL]</b>).</summary>
    private const double LimitSeconds = 1.0;

    [Fact]
    public void C17_no_tick_takes_longer_than_the_limit_while_the_leader_chooses_among_nine_places_on_st1()
    {
        Place(out _); // warm-up
        var slowest = Place(out var places);

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"C17 st1 squad of nine, 300 m square: slowest tick {slowest.TotalMilliseconds:0.0} ms of CPU time; {places} places estimated"));
        Assert.Equal(9, places);
        Assert.True(slowest.TotalSeconds < LimitSeconds,
            string.Create(CultureInfo.InvariantCulture, $"the slowest tick took {slowest.TotalSeconds:0.00} s of CPU time, limit {LimitSeconds} s"));
    }

    /// <summary>Orders the squad to defend and times the CPU time of every tick of the first 20 simulated seconds; returns the slowest.</summary>
    private static TimeSpan Place(out int places)
    {
        var st1 = ScenarioOnDisk.Load("st1").Definition;
        var start = st1.Corridor.Centerline[0];
        // The threat along the map axis nearest the corridor's direction, so that the square lies square to it and all nine
        // candidate places lie in it (stage D3b drops a place that reaches outside the area): the costliest case.
        var corridor = st1.Corridor.Centerline[1] - start;
        var ahead = Math.Abs(corridor.X) >= Math.Abs(corridor.Y) ? new Vec2(Math.Sign(corridor.X), 0) : new Vec2(0, Math.Sign(corridor.Y));
        var sim = Scenario.ForSquad()
            .WithTerrain(st1.World.World)
            .WithSquad(SpecSquad.Reference(), start)
            .Build();
        var half = new Vec2(150, 150);
        sim.Order("rj", new DefendArea(DefenceArea.Rectangle(start - half, start + half), new ObservationSector(ahead, 60)));

        var slowest = TimeSpan.Zero;
        for (var tick = 0; tick < 20 * SpecV01.TickRateHz; tick++)
        {
            var started = ThreadCpuTime.Now();
            sim.Step();
            var elapsed = ThreadCpuTime.Now() - started;
            slowest = elapsed > slowest ? elapsed : slowest;
        }

        var assigned = sim.Events.OfType<SquadDefenceAssigned>().First();
        places = 1 + (assigned.Alternatives?.Count ?? 0);
        return slowest;
    }
}
