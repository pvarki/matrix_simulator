using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Backlog 0015 B4, found in the review of PR #104: a member that heard of an enemy, with the report error, and then
/// sees it. It reports its own sighting once (Hugo, 2026-12-19), does not report the difference as a move after that,
/// and it does not hold the reported position as an exact sighting.
/// </summary>
public class ReportedContactSeenTests
{
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);

    [Fact]
    public void B4_a_member_that_heard_of_an_enemy_reports_its_own_sighting_once_when_it_sees_it()
    {
        // t1, kk and k2 spot red behind the file and report it. The other six hear of it first, turn to look and see red
        // themselves (SpottingLayouts.BehindTheFile): each of them then says where it sees red, once, as the three
        // spotters did. Without this an enemy that moved unseen after the report and came into view was never reported.
        var sim = SpottingLayouts.BehindTheFile();
        sim.RedStandsUp().RunUntilKnows("rj", "red", OneMinute);
        sim.RunFor(OneMinute);
        Assert.All(SpottingLayouts.Members, m => Assert.Equal(ContactSource.Observed, SpecTracking.Contact(sim, m, "red")?.Source));

        Assert.All(SpottingLayouts.Members, m =>
        {
            var own = sim.OwnWordsOf(m, "red");
            Assert.True(own.Count == 1, $"{m} sees red and should have said its own sighting once, but it said {own.Count}");
        });
    }

    [Fact]
    public void B4_a_member_that_heard_of_an_enemy_and_then_sees_it_reports_no_move_for_a_three_metre_step()
    {
        // t1 and kk see red behind the file and report it; the others hear, turn to look and see red themselves
        // (SpottingLayouts.BehindTheFile).
        var sim = SpottingLayouts.BehindTheFile();
        sim.RedStandsUp().RunUntilKnows("rj", "red", OneMinute);
        sim.RunFor(OneMinute);
        Assert.All(SpottingLayouts.Members, m => Assert.Equal(ContactSource.Observed, SpecTracking.Contact(sim, m, "red")?.Source));
        var before = sim.ReportsOf("red").Count;

        sim.Order("red", new MoveTo(new Vec2(201, 94))); // 3 m: less than TrackReportMeters (ET2)
        sim.RunFor(OneMinute);

        var after = sim.ReportsOf("red").Skip(before).ToList();
        Assert.True(after.Count == 0,
            $"{after.Count} reports after a 3 m step: " + string.Join(", ", after.Select(r => $"{r.AgentId} t={r.Time:0.#} {r.EnemyPosition}")));
    }

    /// <summary>
    /// The reference squad in a row from rj at (100, 41) east to t1 at (124, 41); red 140 m north at (118, 181). A forest
    /// at x 60–112, y 50–160 lies between red and rj and j1, which see red only by its muzzle flash; the members from pj
    /// east see it in the clear. Red fires single shots east at bravo, a lone blue fighter far from the squad.
    /// </summary>
    [Fact]
    public void B4_a_muzzle_flash_does_not_make_a_reported_position_an_exact_sighting()
    {
        var sim = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithCombatRules(SpecBelief.Rules)
            .WithTerrain(TestMap.Create(widthMeters: 260, heightMeters: 320)
                .Fill(TerrainClass.Forest, fromX: 60, fromY: 50, toX: 112, toY: 160).Build())
            .WithSquad(SpecSquad.Reference(), new Vec2(100, 41))
            .WithFighter("red", new Vec2(118, 181), Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithFighter("bravo", new Vec2(220, 181), Side.Blue, RulesOfEngagement.HoldFire)
            .Build()
            .Order("red", new Watch(new Vec2(1, 0)));
        sim.RunFor(TimeSpan.FromSeconds(20));

        // The first shot: rj spots red by its flash, then loses sight of it.
        FireOnce(sim);
        sim.RunFor(TimeSpan.FromSeconds(6));
        Assert.Equal(ContactSource.LastSeen, SpecTracking.Contact(sim, "rj", "red")?.Source);

        // Red walks 20 m north: the members who see it report the move, and rj hears where they say it is.
        var to = new Vec2(118, 201);
        sim.Order("red", new MoveTo(to));
        sim.RunUntil(s => s.Unit("red").Position.Xy.DistanceTo(to) <= 0.5, OneMinute, "red gets there");
        sim.RunFor(TimeSpan.FromSeconds(15));
        Assert.Equal(ContactSource.Reported, SpecTracking.Contact(sim, "rj", "red")?.Source);

        // The second shot: rj sees the flash again.
        sim.Order("red", new Watch(new Vec2(1, 0)));
        sim.RunFor(TimeSpan.FromSeconds(5));
        FireOnce(sim);
        sim.RunUntil(s => SpecTracking.Contact(s, "rj", "red")?.Source == ContactSource.Observed, TimeSpan.FromSeconds(2), "rj sees red's flash");

        // What rj believes covers where red is: within its radius, or within the move a member does not report (ET2).
        var known = SpecTracking.Contact(sim, "rj", "red")!;
        var off = known.Position.DistanceTo(to);
        Assert.True(off <= known.Radius + SpecTracking.TrackReportMeters,
            $"rj holds red as {known.Source} at {known.Position}, radius {known.Radius:0.#} m, but red is {off:0.#} m from there, at {to}");
    }

    private static void FireOnce(ScenarioRun sim)
    {
        sim.Order("red", new FireAt("bravo"));
        sim.RunUntilNextShot("red");
        sim.Order("red", new CeaseFire());
    }
}
