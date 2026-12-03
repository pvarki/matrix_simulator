using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// The corridor and the caterpillar advance (backlog 0006, part A1c, AC1–AC2): before contact the move to the objective is
/// a normal movement order and keeps to the corridor; in contact the squad leader may ask its platoon leader for
/// permission to bound across a drawn hard boundary of the corridor it keeps.
/// <para>
/// Open flat ground 240 m × 320 m; the reference squad in a row from rj at (100, 41) facing north, weapons that never hit.
/// </para>
/// </summary>
public class CaterpillarAdvanceCorridorTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Advance = TimeSpan.FromMinutes(25);
    private static readonly TimeSpan LeaderDelay = TimeSpan.FromSeconds(20);
    private static readonly Vec2 Leader = new(100, 41);

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    private static Scenario Layout(LeaderAnswer answer = LeaderAnswer.Grant) =>
        Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 320).Build())
            .WithSquad(SpecSquad.Reference(), Leader, rules: RulesOfEngagement.ReturnFire, weapons: NeverHits)
            .WithLeader(answer, after: LeaderDelay, permitRadiusMeters: 30)
            .WithPermissionRules(threshold: SpecV01.PermissionThreshold, timeout: TimeSpan.FromSeconds(60));

    // ---- AC1: before contact, a normal movement order ----

    [Fact]
    public void AC1_before_contact_the_squad_moves_to_an_objective_inside_its_corridor_through_the_corridor()
    {
        // An L-shaped corridor: north along x = 100 to (100, 141), then east to (200, 141); 20 m wide with 5 m soft margins
        // (outer limit 15 m). The objective (190, 141) lies on its second leg. A straight line from the squad to it cuts
        // the corner far outside the corridor. No enemy is about.
        var corridor = new Corridor([Leader, new Vec2(100, 141), new Vec2(200, 141)], Width: 20, SoftMargin: 5, SoftPenalty: 1,
            HardBoundaries: []);
        var objective = new Vec2(190, 141);
        var sim = Layout().Build();
        sim.Order("rj", new MoveThroughCorridor(corridor)).RunFor(TimeSpan.FromSeconds(2));
        var since = sim.Trail("rj").Count - 1;

        sim.Order("rj", new TakeObjective(objective));
        sim.RunUntil(s => s.Events.OfType<Arrived>().Any(e => e.AgentId == "rj"), TimeSpan.FromMinutes(10), "rj arrives");

        sim.Unit("rj").Should().BeAt(objective, toleranceMeters: 2);
        Assert.Empty(SpecAdvance.Bounds(sim));
        var outside = sim.Trail("rj").Skip(since)
            .Select(p => (Point: p, Off: Segments.DistanceToPolyline(p, corridor.Centerline)))
            .Where(p => p.Off > corridor.OuterLimit + 1)
            .ToList();
        Assert.True(outside.Count == 0,
            $"rj left the corridor, e.g. at {outside.FirstOrDefault().Point} ({outside.FirstOrDefault().Off:0.#} m off its centerline)");
    }

    // ---- AC2: permission to bound across a drawn boundary ----

    // A straight corridor north along x = 100, outer limit 15 m (x 85–115). A road crosses it at y = 101 from x = 91 to the
    // east, past the corridor: the gap on its west side (x 85–91) lets one walker through, so the corridor's route needs
    // no permission, but no team line of three at the 10 m interval gets past it without crossing it.
    private static readonly HardBoundary Road = new("road", [new Vec2(91, 101), new Vec2(140, 101)], BoundarySource.Order);

    private static readonly Corridor North =
        new([Leader, new Vec2(100, 301)], Width: 20, SoftMargin: 5, SoftPenalty: 1, HardBoundaries: [Road]);

    private static readonly Vec2 Objective = new(100, 141);

    /// <summary>
    /// Two red fighters holding fire 240 m north; once rj knows of them it sets off along the corridor for 10 s, then takes
    /// the objective (inside the corridor, beyond the road), so the corridor is kept (AB2).
    /// </summary>
    private static ScenarioRun InContactBeforeTheRoad(LeaderAnswer answer)
    {
        var sim = Layout(answer)
            .WithFighter("red-a", new Vec2(80, 281), Side.Red, RulesOfEngagement.HoldFire)
            .WithFighter("red-b", new Vec2(120, 281), Side.Red, RulesOfEngagement.HoldFire)
            .Build();
        sim.RunUntil(s => s.Simulation.KnowsOf("rj", "red-a") && s.Simulation.KnowsOf("rj", "red-b"), TwoMinutes,
            "rj knows of both red fighters");
        sim.Order("rj", new MoveThroughCorridor(North)).RunFor(TimeSpan.FromSeconds(10));
        Assert.DoesNotContain(sim.Events.OfType<PermissionRequested>(), e => e.BoundaryId == Road.Id);
        return sim.Order("rj", new TakeObjective(Objective));
    }

    [Fact]
    public void AC2_with_no_way_on_without_crossing_the_squad_leader_asks_to_cross_and_on_a_grant_the_squad_bounds_on_to_the_objective()
    {
        // Changed with AW16b and Q13 (product owner, 2026-12-03): the corridor order, given in contact, strikes the two red
        // fighters on its route, and the objective order ends that strike (AD8, reason Order). An objective order given in
        // contact bounds as before (it does not break contact), so the test looks only at what follows it.
        var sim = InContactBeforeTheRoad(LeaderAnswer.Grant).Step();
        var endedBefore = sim.Events.OfType<AdvanceEnded>().Count();
        var boundsBefore = SpecAdvance.Bounds(sim).Count;

        var end = sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Count() > endedBefore, Advance, "the advance ends")
            .Events.OfType<AdvanceEnded>().ElementAt(endedBefore);

        Assert.Equal(AdvanceEndReason.ObjectiveHeld, end.Reason);
        var request = Assert.Single(sim.Events.OfType<PermissionRequested>(), e => e.BoundaryId == Road.Id);
        Assert.Equal("rj", request.AgentId);
        var answer = sim.Events.OfType<PermissionAnswered>().First(e => e.BoundaryId == Road.Id);
        Assert.Equal(LeaderAnswer.Grant, answer.Answer);

        // Every bound beyond the road came after the grant; the ones before it stayed short of the road.
        foreach (var bound in SpecAdvance.Bounds(sim).Skip(boundsBefore).Where(b => b.Time < answer.Time))
        {
            Assert.True(bound.Point.Y < Road.Line[0].Y,
                $"t={bound.Time:0.##}: {bound.Team} bounded to {bound.Point}, across the road before the grant");
        }
    }

    [Fact]
    public void AC2_on_a_denial_the_squad_does_not_cross_and_the_squad_leader_does_not_ask_again()
    {
        var sim = InContactBeforeTheRoad(LeaderAnswer.Deny);
        sim.RunUntil(s => s.Events.OfType<PermissionAnswered>().Any(e => e.BoundaryId == Road.Id), Advance, "the answer comes");

        sim.RunFor(TimeSpan.FromMinutes(5));

        var request = Assert.Single(sim.Events.OfType<PermissionRequested>(), e => e.BoundaryId == Road.Id);
        Assert.Equal("rj", request.AgentId);
        foreach (var member in sim.Squad("r1").Members)
        {
            var across = sim.Trail(member.UnitId).Where(p => p.Y > Road.Line[0].Y && p.X > Road.Line[0].X).ToList();
            Assert.True(across.Count == 0, $"{member.UnitId} went across the road, e.g. to {across.FirstOrDefault()}");
        }

        Assert.DoesNotContain(sim.Events.OfType<AdvanceEnded>(), e => e.Reason == AdvanceEndReason.ObjectiveHeld);
    }
}
