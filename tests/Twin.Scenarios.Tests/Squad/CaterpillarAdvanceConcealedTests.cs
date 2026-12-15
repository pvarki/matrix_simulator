using Twin.Sim.Command;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Bounding out of the enemy's sight (backlog 0006, part A2g, EW1 and EW2): no member's way to its bound's spot may lie
/// in a known enemy's sight for more than <see cref="SpecAdvance.ExposedShare"/> of the bound's progress along the axis
/// (these tests check a share of the way's length, which the stricter rule meets); a team with no such straight way goes
/// round by a concealed route, in file behind its team leader.
/// <para>
/// The reference squad stands in a row facing north from rj at (100, 41), 3 m apart: the command team (rj, j1, j2) at
/// x 100–106, the point team (pj, k1, k2) at x 109–115, the support team (vj, kk, t1) at x 118–124; the point team bounds
/// first. Its weapons never hit. Two red fighters holding fire stand 240 m north, at (80, 281) and (120, 281). The
/// objective is (100, 201). The ground is one of <see cref="ConcealedLayouts"/>: the fold (a sunken lane straight ahead)
/// or the wall and the dip (a hollow reached only round the end of a wall). The platoon leader denies a request to bound
/// into the enemy's sight (EW5), so every bound the squad leader orders here is one it chose as concealed.
/// </para>
/// </summary>
public class CaterpillarAdvanceConcealedTests
{
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan EightMinutes = TimeSpan.FromMinutes(8);
    private static readonly Vec2 Leader = new(100, 41);
    private static readonly Vec2 Objective = new(100, 201);

    /// <summary>The cut through the wall of <see cref="ConcealedLayouts.WallAndDip"/> (x 28–48, y 44–50).</summary>
    private static bool InTheCut(Vec2 p) => p.X is >= 28 and <= 48 && p.Y is >= 44 and <= 50;

    private static ScenarioRun Ordered(Func<Vec2, double> ground) =>
        ConcealedLayouts.Squad(ground, Leader, ConcealedLayouts.FarReds, LeaderAnswer.Deny).Order("rj", new TakeObjective(Objective));

    private static IReadOnlyList<Vec2> Reds(ScenarioRun sim) => ConcealedLayouts.Places(sim, ConcealedLayouts.FarReds);

    /// <summary>Runs until the first bound's team is ready to fire (AD2) and returns that bound with each member's way.</summary>
    private static (SpecAdvance.Bound Bound, IReadOnlyList<(string UnitId, IReadOnlyList<Vec2> Way)> Ways) FirstBound(ScenarioRun sim)
    {
        sim.RunUntil(s => SpecAdvance.Bounds(s).Count > 0, FiveMinutes, "rj orders a bound");
        var first = SpecAdvance.Bounds(sim)[0];
        sim.RunUntil(s => SpecAdvance.NotReadyToFire(s, first).Count == 0, EightMinutes, $"the {first.Team} team is ready to fire");
        return (first, [.. SpecAdvance.BoundWays(sim).Where(w => w.Bound == first).Select(w => (w.UnitId, w.Way))]);
    }

    // ---- EW1: no way more than the exposed share in sight ----

    [Fact]
    public void EW1_no_member_of_a_bounding_team_walks_more_than_the_exposed_share_of_its_way_in_the_enemy_s_sight()
    {
        // On the fold, the lane hides a way north from the row; beside it the ground is open and in the reds' sight.
        var sim = Ordered(ConcealedLayouts.Fold);

        sim.RunFor(EightMinutes);

        Assert.NotEmpty(SpecAdvance.Bounds(sim));
        Assert.Empty(SpecAdvance.ExposedBoundWays(sim, Reds(sim)));
    }

    // ---- EW2: straight when the straight way is concealed, otherwise round by a concealed route, in file ----

    [Fact]
    public void EW2_a_team_whose_straight_ways_are_concealed_goes_straight_in_its_line()
    {
        // Up the fold's lane the straight way of every member is concealed: no need to go round.
        var sim = Ordered(ConcealedLayouts.Fold);

        var (bound, ways) = FirstBound(sim);

        Assert.All(ways, w =>
        {
            var exposure = SpecAdvance.Exposure(sim, w.Way, Reds(sim));
            Assert.False(exposure.TooExposed, $"{w.UnitId} walked {exposure.LengthMeters:0.#} m, {exposure.ExposedMeters:0.#} m in sight");
            Assert.True(exposure.LengthMeters <= w.Way[0].DistanceTo(w.Way[^1]) + 2,
                $"{w.UnitId} of the {bound.Team} team walked {exposure.LengthMeters:0.#} m to a spot {w.Way[0].DistanceTo(w.Way[^1]):0.#} m away");
        });
    }

    [Fact]
    public void EW2_a_team_with_no_concealed_straight_way_goes_round_by_a_concealed_route()
    {
        // Behind the wall, every straight way north crosses open ground in sight. The way round: west behind the wall,
        // north through the cut in it, and along the dip's floor to its north rim.
        var sim = Ordered(ConcealedLayouts.WallAndDip());

        var (bound, ways) = FirstBound(sim);

        Assert.All(ways, w => Assert.True(w.Way.Any(InTheCut), $"{w.UnitId} of the {bound.Team} team did not go through the cut"));
        Assert.Empty(SpecAdvance.ExposedBoundWays(sim, Reds(sim)));
    }

    [Fact]
    public void EW2_on_a_concealed_route_the_team_follows_its_leader_in_file_in_squad_order()
    {
        // The team goes through the cut one after another, its leader first, each at least half a squad interval behind
        // the one ahead of it.
        var sim = Ordered(ConcealedLayouts.WallAndDip());

        var (bound, ways) = FirstBound(sim);

        var members = SpecAdvance.TeamMembers(sim, bound.Team);
        var entered = members.Select(m => ways.Single(w => w.UnitId == m).Way.ToList().FindIndex(p => InTheCut(p))).ToList();
        Assert.All(entered, e => Assert.True(e >= 0, "a member did not go through the cut"));
        for (var i = 1; i < members.Count; i++)
        {
            Assert.True(entered[i] > entered[i - 1], $"{members[i]} went through the cut before {members[i - 1]}");
            var ahead = ways.Single(w => w.UnitId == members[i - 1]).Way[entered[i]];
            var behind = ways.Single(w => w.UnitId == members[i]).Way[entered[i]];
            Assert.True(ahead.DistanceTo(behind) >= SpecSquad.IntervalMeters / 2,
                $"{members[i]} entered the cut {ahead.DistanceTo(behind):0.#} m behind {members[i - 1]}");
        }
    }
}
