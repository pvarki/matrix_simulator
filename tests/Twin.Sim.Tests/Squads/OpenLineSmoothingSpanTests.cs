using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Systems;
using Twin.Testing;

namespace Twin.Sim.Tests.Squads;

/// <summary>
/// The open line's wider smoothing span (backlog 0011 O1) lasts only while someone moves in the open line (review of
/// PR 71). Once the squad has changed to another formation its direction is smoothed over S2e's 15 m again, as for a
/// squad that was never in the open line. A member out of action does not count: it never acts on the change (its
/// formation stays the open line), so it would otherwise hold the span at 40 m. Checked on the leader's own direction in
/// the squad's layout on the first tick of its corridor order, once every able member has acted on the change: its route
/// starts east and soon bends south-east, so the 40 m span turns the direction farther toward the bend than the 15 m one.
/// The out-of-action member is set directly: a squad with a casualty halts today (SM9), so this cannot yet be seen on the
/// move; it will matter once casualty care exists.
/// </summary>
public class OpenLineSmoothingSpanTests
{
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);

    // An L-shaped corridor that turns right (south) on open ground, 100 m wide, as in the scenario tests of the open line.
    private static readonly IReadOnlyList<Vec2> Bend = [new(71, 281), new(281, 281), new(281, 71)];
    private static readonly Corridor BendCorridor = new(Bend, Width: 100, SoftMargin: 10, SpecV01.SoftPenalty, HardBoundaries: []);

    /// <summary>
    /// The leader's direction in the layout on the first tick of its corridor order, for a squad that starts in
    /// <paramref name="start"/>, with <paramref name="outOfAction"/> (if any) out of action before anything else, and changes
    /// to a wedge before it moves.
    /// </summary>
    private static Vec2 LeaderDirectionAtTheStart(SquadFormation start, string? outOfAction)
    {
        var sim = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 360, heightMeters: 360).Build())
            .WithSquad(SpecSquad.Reference() with { Formation = start }, Bend[0])
            .Build();
        if (outOfAction is not null)
        {
            sim.Unit(outOfAction).Health = Health.OutOfAction;
        }

        if (start != SquadFormation.Wedge)
        {
            sim.Command("rj", new SetSquadFormation(SquadFormation.Wedge));
            sim.RunUntil(
                s => SpecSquad.Reference().Members.Where(m => m.UnitId != outOfAction)
                    .All(m => s.Squad("r1").FormationOf(m.UnitId) == SquadFormation.Wedge),
                TenMinutes, "every able member has acted on the change to a wedge");
        }

        sim.Order("rj", new MoveThroughCorridor(BendCorridor)).Step();
        var layout = SquadSlots.Layout(sim.Simulation, sim.Squad("r1"))
            ?? throw new ScenarioAssertionException("the squad has no layout");
        return layout.Forward["rj"];
    }

    private static double DegreesBetween(Vec2 a, Vec2 b) =>
        Math.Acos(Math.Clamp(a.Normalized().Dot(b.Normalized()), -1, 1)) * 180 / Math.PI;

    [Theory]
    [InlineData(null)]
    [InlineData("k2")]
    public void After_a_change_from_the_open_line_to_a_wedge_the_squads_direction_is_smoothed_as_for_a_wedge(string? outOfAction)
    {
        // k2 is the open line's far right end (40 m out), so while it counted the span stayed at 40 m.
        var fromOpenLine = LeaderDirectionAtTheStart(SquadFormation.OpenLine, outOfAction);
        var wedgeAllAlong = LeaderDirectionAtTheStart(SquadFormation.Wedge, outOfAction);

        Assert.True(DegreesBetween(fromOpenLine, wedgeAllAlong) <= 1,
            $"after the change rj's direction is {fromOpenLine}, {DegreesBetween(fromOpenLine, wedgeAllAlong):0.#}° off {wedgeAllAlong}, " +
            "that of a squad in a wedge all along");
    }
}
