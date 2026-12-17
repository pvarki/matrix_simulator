using Twin.Sim.Command;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Breaking contact out of the enemy's sight (backlog 0006, part A2g, EW6): the bounds back keep out of the enemy's sight
/// as EW1 and EW2 say where the ground lets them; with no concealed way back the teams bound back across open ground as
/// before A2g, without asking the platoon leader.
/// <para>
/// The reference squad stands in a row facing north from rj at (100, 161), 3 m apart, its weapons never hitting. Four red
/// fighters holding fire (a strong enemy) stand 160 m north, at x 70, 90, 110 and 130 on y = 321. The rally point is
/// (100, 41). The platoon leader would deny a request to bound into the enemy's sight (EW5), so a bound across open
/// ground shows that the squad leader did not ask.
/// </para>
/// </summary>
public class BreakContactConcealedTests
{
    private static readonly Vec2 Leader = new(100, 161);
    private static readonly Vec2 RallyPoint = new(100, 41);

    private static ScenarioRun Breaking(Func<Vec2, double> ground) =>
        ConcealedLayouts.Squad(ground, Leader, ConcealedLayouts.StrongReds, LeaderAnswer.Deny, heightMeters: 400)
            .Order("rj", new BreakContact(RallyPoint));

    [Fact]
    public void EW6_breaking_contact_the_teams_bound_back_out_of_the_enemy_s_sight_where_the_ground_lets_them()
    {
        // The gully: straight back the slope faces the reds; the gully west of the squad hides a way back over the crest.
        var sim = Breaking(ConcealedLayouts.Gully);

        sim.RunFor(TimeSpan.FromMinutes(12));

        Assert.True(SpecAdvance.Bounds(sim).Count >= 2, $"rj ordered {SpecAdvance.Bounds(sim).Count} bounds back");
        Assert.Empty(SpecAdvance.ExposedBoundWays(sim, ConcealedLayouts.Places(sim, ConcealedLayouts.StrongReds)));
        Assert.Empty(sim.Events.OfType<ExposedBoundRequested>());
    }

    [Fact]
    public void EW6_with_no_concealed_way_back_the_teams_bound_back_across_open_ground_without_asking()
    {
        // The bank of BreakContactTests: open ground in the reds' sight up to a bank 3 m high at y = 101, 60 m back.
        var sim = Breaking(p => Math.Max(0, 3 - (0.3 * Math.Abs(p.Y - 101))));

        sim.RunUntil(s => SpecAdvance.Bounds(s).Count >= 2, TimeSpan.FromMinutes(10), "rj has ordered two bounds back");

        Assert.Empty(sim.Events.OfType<ExposedBoundRequested>());
    }
}
