using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Backlog 0014, decided for P3 (2026-12-07) and found untested in the review of PR #73 (2026-12-08): a pit a scenario
/// places is not logged. <see cref="PitDug"/> marks a pit whose protection reaches 50% while the run goes on, so a pit
/// placed already past it is never logged, though a soldier digs it deeper.
/// <para>The ground is <see cref="DiggingTests"/>': flat and open, 400 by 200 m, with digging on.</para>
/// </summary>
public class PlacedPitLogTests
{
    private static readonly Vec2 Here = new(100, 100);

    [Fact]
    public void A_pit_placed_already_dug_in_is_never_logged_though_a_soldier_digs_in_it()
    {
        var placed = TimeSpan.FromHours(1);
        var dig = TimeSpan.FromMinutes(10);
        Assert.True(SpecDigging.Protection(placed.TotalSeconds) >= SpecDigging.MarkerProtection, "the ground: the pit is not placed dug in");

        var sim = Scenario.ForCombat().WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 200).Build()).WithDigging()
            .WithPit(Here, placed)
            .WithFighter("a", Here, Side.Blue, RulesOfEngagement.HoldFire)
            .Build()
            .RunFor(dig);

        var pit = Assert.Single(sim.Pits);
        Assert.True(
            pit.DugSeconds >= (placed + dig).TotalSeconds - SpecV01.DtSeconds,
            $"the ground: a dug the placed pit for only {pit.DugSeconds - placed.TotalSeconds:0.#} s");
        Assert.DoesNotContain(sim.Events, e => e is PitDug);
    }
}
