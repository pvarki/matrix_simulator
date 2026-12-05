using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Edge cases of backlog 0006 A1c found in review: the move in formation through a kept corridor must not ask to leave
/// the forest (AB3 still holds), and must not get stuck when the squad leader is not on the corridor's way to the
/// objective. Open flat ground 240 m × 320 m, the reference squad in a row from rj at (100, 41), no enemy.
/// </summary>
public class CaterpillarAdvanceCorridorEdgeCaseTests
{
    private static readonly Vec2 Leader = new(100, 41);

    private static readonly Corridor North =
        new([Leader, new Vec2(100, 301)], Width: 20, SoftMargin: 5, SoftPenalty: 1, HardBoundaries: []);

    private static ScenarioRun Squad(TestMap map) =>
        Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(map.Build())
            .WithSquad(SpecSquad.Reference(), Leader, rules: RulesOfEngagement.ReturnFire)
            .WithLeader(LeaderAnswer.Deny, after: TimeSpan.FromSeconds(20), permitRadiusMeters: 30)
            .WithPermissionRules(threshold: SpecV01.PermissionThreshold, timeout: TimeSpan.FromSeconds(60))
            .Build();

    [Fact]
    public void Before_contact_the_move_through_a_kept_corridor_leaves_the_forest_without_asking()
    {
        // The squad stands in a forest that ends at y = 91; the objective lies in the open beyond, inside the corridor. The
        // platoon leader would deny a request, so a squad that asked would never get out.
        var objective = new Vec2(100, 181);
        var sim = Squad(TestMap.Create(widthMeters: 240, heightMeters: 320).Fill(TerrainClass.Forest, 0, 0, 240, 91));
        sim.Order("rj", new MoveThroughCorridor(North)).RunFor(TimeSpan.FromSeconds(2));

        sim.Order("rj", new TakeObjective(objective));
        sim.RunUntil(s => s.Events.OfType<Arrived>().Any(e => e.AgentId == "rj"), TimeSpan.FromMinutes(10), "rj arrives");

        sim.Unit("rj").Should().BeAt(objective, toleranceMeters: 2);
        Assert.DoesNotContain(sim.Events.OfType<PermissionRequested>(), e => e.BoundaryId == HardBoundary.ForestEdgeId);
    }

    [Fact]
    public void Before_contact_a_squad_leader_already_past_an_objective_in_its_corridor_still_gets_to_it()
    {
        // rj walks the corridor to y = 201 and is then sent back to (100, 141), behind it: the corridor's way ends at the
        // objective, so it cannot route from where rj stands; rj must not stand blocked for good.
        var objective = new Vec2(100, 141);
        var sim = Squad(TestMap.Create(widthMeters: 240, heightMeters: 320));
        sim.Order("rj", new MoveThroughCorridor(North))
            .RunUntil(s => s.Unit("rj").Position.Y >= 201, TimeSpan.FromMinutes(10), "rj walks past y = 201");

        sim.Order("rj", new TakeObjective(objective));
        sim.RunUntil(s => s.Unit("rj").Position.Xy.DistanceTo(objective) <= 2, TimeSpan.FromMinutes(10), "rj gets to the objective");

        Assert.DoesNotContain(sim.Events.OfType<Blocked>(), e => e.AgentId == "rj");
    }
}
