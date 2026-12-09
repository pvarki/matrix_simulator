using Twin.Sim.Command;
using Twin.Sim.Events;
using Twin.Testing;

namespace Twin.Acceptance.Tests.SmokeTest1;

/// <summary>
/// The open-line demo <c>scenarios/st1-openline-ambush</c> (backlog 0011 O1) on the real map: the squad moves north
/// through the forest in the open line until red, east of the route, makes contact. "At first contact" is when anyone
/// first spots an enemy; it must come within 300 s, or every test fails, so none can pass on a run without contact. The forest has a rocky knoll and a cliff line on the right
/// wing's way, so the checks are on the line's shape, not on exact slots: members go round obstacles (SM2).
/// </summary>
public class St1OpenLineForestTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(300);

    private static readonly string[] Everyone = ["t1", "vj", "kk", "rj", "j1", "j2", "pj", "k1", "k2"];

    /// <summary>The open line's nominal width: eight intervals of 8 m, from t1 to k2.</summary>
    private const double LineWidth = 8 * SpecSquad.OpenLineIntervalMeters;

    private static ScenarioRun AtFirstContact() =>
        ScenarioOnDisk.Load("st1-openline-ambush").Start(LeaderAnswer.Grant)
            .RunUntil(s => s.Events.OfType<EnemySpotted>().Any(), Limit, "first contact: someone spots an enemy");

    [Fact]
    public void At_first_contact_the_squad_is_spread_across_the_route_as_a_line()
    {
        // Heading north: across is east-west. At least three quarters of the line's width, and at most two and a half
        // intervals deep (one member may be going round an obstacle).
        var sim = AtFirstContact();

        var xs = Everyone.Select(id => sim.Unit(id).Position.X).ToList();
        var ys = Everyone.Select(id => sim.Unit(id).Position.Y).ToList();
        Assert.True(xs.Max() - xs.Min() >= 0.75 * LineWidth, $"the squad is {xs.Max() - xs.Min():0.#} m wide, expected at least {0.75 * LineWidth} m");
        Assert.True(ys.Max() - ys.Min() <= 2.5 * SpecSquad.IntervalMeters, $"the squad is {ys.Max() - ys.Min():0.#} m deep");
    }

    [Fact]
    public void At_first_contact_the_ends_of_the_line_are_t1_to_the_west_and_k2_to_the_east()
    {
        var sim = AtFirstContact();

        Assert.Equal("t1", Everyone.MinBy(id => sim.Unit(id).Position.X));
        Assert.Equal("k2", Everyone.MaxBy(id => sim.Unit(id).Position.X));
    }

    [Fact]
    public void The_squad_has_walked_well_into_the_forest_before_first_contact()
    {
        // The route stays in the forest: nobody asks to cross a forest edge, and the leader is more than 60 m on its way
        // from its start at y = 680.
        var sim = AtFirstContact();

        Assert.Empty(sim.Events.OfType<PermissionRequested>());
        Assert.True(sim.Unit("rj").Position.Y - 680 >= 60, $"rj is only {sim.Unit("rj").Position.Y - 680:0.#} m on its way");
    }
}
