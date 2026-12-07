using Twin.Sim.Command;
using Twin.Sim.Corridors;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// The open line (avorivi) on the move (backlog 0011 O1: OL1–OL6). Everyone is level with the squad leader, in the line
/// order of decision 20, 8 m apart: left to right t1, vj, kk, rj, j1, j2, pj, k1, k2, so the leader walks its route with
/// three members to its left and five to its right (40 m out). A line wider than the corridor's inner zone is compressed
/// evenly, or becomes a file if neighbours would be less than 1 m apart. On the move everyone observes ahead; the two
/// ends also observe their flank, the rear and the air. At the forest edge the squad deploys as from any formation
/// (10 m). Decided by the developer on 2026-12-07; the product owner has not confirmed Q9–Q13 yet.
/// </summary>
public class OpenLineTests
{
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);
    private static readonly Vec2 East = new(1, 0);
    private static readonly Vec2 West = new(-1, 0);
    private static readonly Vec2 North = new(0, 1);
    private static readonly Vec2 South = new(0, -1);

    // Open flat ground, 500 × 200 m; the squad starts on y = 101 with rj at x = 80, and the corridor runs east to
    // B = (420, 101). Left of the route is north.
    private static readonly Vec2 Start = new(80, 101);
    private static readonly Vec2 B = new(420, 101);

    // The line reaches 5 intervals (40 m) to the right of rj: a 100 m corridor holds it uncompressed.
    private static Corridor Straight(double width = 100) =>
        new([Start, B], width, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: []);

    private static ScenarioRun Squad(SquadFormation formation, Func<TestMap, TestMap>? terrain = null)
    {
        var map = (terrain ?? (m => m))(TestMap.Create(widthMeters: 500, heightMeters: 200));
        return Scenario.ForSquad()
            .WithTerrain(map.Build())
            .WithSquad(SpecSquad.Reference() with { Formation = formation }, Start)
            .Build();
    }

    private static FormationSlot OpenLine(string unitId) =>
        FormationSlots.For(SquadFormation.OpenLine, SpecSquad.Reference().Definition, SpecSquad.OpenLineIntervalMeters)
            .Single(s => s.UnitId == unitId);

    private static FormationSlot File(string unitId) =>
        FormationSlots.For(SquadFormation.File, SpecSquad.Reference().Definition, SpecSquad.IntervalMeters)
            .Single(s => s.UnitId == unitId);

    private static IEnumerable<string> Members => SpecSquad.Reference().Members.Select(m => m.UnitId).Where(id => id != "rj");

    private static Vec2 Slot(ScenarioRun sim, string unitId) =>
        sim.Simulation.SlotOf(unitId) ?? throw new ScenarioAssertionException($"{unitId} has no slot");

    private static ScenarioRun OnTheMove(ScenarioRun sim, double width = 100, double pastX = 200) =>
        sim.Order("rj", new MoveThroughCorridor(Straight(width)))
            .RunUntil(s => s.Unit("rj").Position.X > pastX, TenMinutes, $"rj past x = {pastX}");

    private static void ShouldHaveSlots(ScenarioRun sim, Func<string, FormationSlot> nominal, double scaleAcross = 1)
    {
        var leader = sim.Unit("rj").Position.Xy;
        foreach (var id in Members)
        {
            var slot = nominal(id);
            var expected = SquadMovementAssertions.OnStraightRoute(leader, East, slot with { Across = slot.Across * scaleAcross });
            Assert.True(Slot(sim, id).DistanceTo(expected) < 0.01, $"{id}'s slot is {Slot(sim, id)}, expected {expected}");
        }
    }

    [Fact]
    public void OL1_on_a_straight_route_each_slot_is_level_with_the_leader_8_m_apart_in_line_order()
    {
        var sim = OnTheMove(Squad(SquadFormation.OpenLine));

        ShouldHaveSlots(sim, OpenLine);
        Assert.Equal(SquadFormation.OpenLine, sim.Squad("r1").FormationOf("k2"));
    }

    [Fact]
    public void OL1_once_formed_up_the_members_keep_their_open_line_slots_on_the_move()
    {
        var sim = OnTheMove(Squad(SquadFormation.OpenLine));

        sim.ShouldAllBeInSlots("r1", toleranceMeters: 1);
    }

    [Fact]
    public void OL2_an_open_line_command_changes_the_squads_formation_at_once_and_is_logged()
    {
        var sim = OnTheMove(Squad(SquadFormation.File));

        sim.Command("rj", new SetSquadFormation(SquadFormation.OpenLine));

        Assert.Equal(SquadFormation.OpenLine, sim.Squad("r1").Formation);
        var changed = Assert.Single(sim.Events.OfType<FormationChanged>());
        Assert.Equal(("rj", "r1", SquadFormation.OpenLine), (changed.AgentId, changed.SquadId, changed.Formation));
    }

    [Fact]
    public void OL2_each_member_takes_its_open_line_slot_when_it_acts_on_the_command()
    {
        var sim = OnTheMove(Squad(SquadFormation.File));
        var command = sim.Command("rj", new SetSquadFormation(SquadFormation.OpenLine));

        // k2 (experienced) has acted at 1 s, pj at 3 s; k1 (inexperienced, through pj) only at 8 s.
        sim.RunFor(TimeSpan.FromSeconds(5));

        Assert.Equal(SquadFormation.OpenLine, sim.Squad("r1").FormationOf("k2"));
        Assert.Equal(SquadFormation.OpenLine, sim.Squad("r1").FormationOf("pj"));
        Assert.Equal(SquadFormation.File, sim.Squad("r1").FormationOf("k1"));
        var leader = sim.Unit("rj").Position.Xy;
        Assert.True(Slot(sim, "k1").DistanceTo(SquadMovementAssertions.OnStraightRoute(leader, East, File("k1"))) < 0.01,
            "k1 still has its file slot");

        sim.RunFor(TimeSpan.FromSeconds(30));
        sim.ShouldHaveActedOn("k1", command,
            SpecSquad.InexperiencedReactionSeconds + SpecSquad.RelaySeconds + SpecSquad.InexperiencedReactionSeconds);
        Assert.Equal(SquadFormation.OpenLine, sim.Squad("r1").FormationOf("k1"));
    }

    [Fact]
    public void OL2_after_the_change_the_squad_moves_on_in_the_open_line()
    {
        var sim = OnTheMove(Squad(SquadFormation.File), pastX: 120);
        sim.Command("rj", new SetSquadFormation(SquadFormation.OpenLine));

        sim.RunUntil(s => s.Unit("rj").Position.X > 300, TenMinutes, "rj past x = 300");

        ShouldHaveSlots(sim, OpenLine);
        sim.ShouldAllBeInSlots("r1", toleranceMeters: 1);
    }

    [Fact]
    public void OL3_an_open_line_wider_than_the_corridor_is_compressed_evenly_to_fit()
    {
        // Inner zone 40 m wide: the line reaches 40 m to the right of rj (k2), which scales to 20 m, so neighbours are
        // 4 m apart; rj stays on its path.
        const double width = 40;
        var sim = OnTheMove(Squad(SquadFormation.OpenLine), width);

        var scale = (width / 2) / (5 * SpecSquad.OpenLineIntervalMeters);
        ShouldHaveSlots(sim, OpenLine, scale);
        foreach (var id in Members)
        {
            Assert.True(Math.Abs(Slot(sim, id).Y - Start.Y) <= (width / 2) + 1e-9, $"{id}'s slot is outside the inner zone");
        }

        Assert.True(SpecSquad.OpenLineIntervalMeters * scale >= SpecSquad.MinimumGapMeters, "precondition: the gap stays at least 1 m");
    }

    [Fact]
    public void OL3_a_corridor_too_narrow_for_the_open_line_gives_a_file()
    {
        // Inner zone 8 m wide: scaling 40 m to 4 m would leave 0.8 m between neighbours, under the 1 m minimum. The file
        // keeps its own 10 m interval.
        var sim = OnTheMove(Squad(SquadFormation.OpenLine), width: 8);

        ShouldHaveSlots(sim, File);
        Assert.Equal(SquadFormation.File, sim.Squad("r1").FormationOf("k2"));
    }

    [Fact]
    public void OL4_a_slot_inside_a_building_moves_toward_the_leaders_path_to_the_nearest_usable_point()
    {
        // At B the open line's k2 slot (the right end) would be (420, 61), inside a building that fills x 414–426,
        // y 55–66; k1's slot (420, 69) is outside it.
        var sim = Squad(SquadFormation.OpenLine, m => m.Fill(TerrainClass.Building, 414, 55, 426, 66));

        sim.Order("rj", new MoveThroughCorridor(Straight())).RunUntilSquadSettled("r1", TenMinutes);

        var nominal = SquadMovementAssertions.OnStraightRoute(B, East, OpenLine("k2"));
        var slot = Slot(sim, "k2");
        Assert.Equal(nominal.X, slot.X, precision: 6);                      // on the line toward the path
        Assert.InRange(slot.Y, 66, 66 + SpecV01.CellSize);                  // just north of the building
        Assert.NotEqual(TerrainClass.Building, ((IWorldQuery)sim.Terrain).ClassAt(slot.X, slot.Y));
        sim.ShouldBeInSlot("k2", toleranceMeters: 1);
        sim.Unit("k2").Should().BeIdle();
    }

    // The squad walks east on open ground in an open line; after 60 s everyone follows its slot.
    private static ScenarioRun OnTheMoveEast(double width = 100)
    {
        var sim = Squad(SquadFormation.OpenLine);
        sim.Order("rj", new MoveThroughCorridor(Straight(width)));
        return sim.RunFor(TimeSpan.FromSeconds(60));
    }

    private static IEnumerable<string> Everyone => SpecSquad.Reference().Members.Select(m => m.UnitId);

    [Fact]
    public void OL5_on_the_move_everyone_in_the_open_line_observes_and_faces_ahead()
    {
        var sim = OnTheMoveEast();

        foreach (var id in Everyone)
        {
            sim.Unit(id).Should().Face(East).Observe(East);
        }
    }

    [Fact]
    public void OL5_only_the_ends_of_the_open_line_also_observe_their_flank_the_rear_and_the_air()
    {
        var sim = OnTheMoveEast();

        sim.Unit("t1").Should().Observe(North).Observe(West).NotObserve(South).WatchTheAir(); // the left end
        sim.Unit("k2").Should().Observe(South).Observe(West).NotObserve(North).WatchTheAir(); // the right end
        foreach (var id in new[] { "vj", "kk", "rj", "j1", "j2", "pj", "k1" })
        {
            sim.Unit(id).Should().NotObserve(North).NotObserve(South).NotObserve(West).NotWatchTheAir();
        }
    }

    [Fact]
    public void OL5_on_the_move_the_open_line_observes_all_round()
    {
        var sim = OnTheMoveEast();

        for (var degrees = 0; degrees < 360; degrees += 5)
        {
            var radians = degrees * Math.PI / 180;
            var direction = new Vec2(Math.Cos(radians), Math.Sin(radians));
            Assert.True(Everyone.Any(id => sim.Unit(id).Observes(direction)), $"nobody in the squad observes {direction}");
        }
    }

    [Fact]
    public void OL5_an_open_line_compressed_into_a_file_observes_as_a_file()
    {
        // File order pj, k1, k2, rj, j1, j2, vj, kk, t1: the point ahead, the others alternately left and right, the last
        // two also the rear and the air.
        var sim = OnTheMoveEast(width: 8);

        sim.Unit("pj").Should().Observe(East).NotObserve(North).NotObserve(South);
        sim.Unit("k1").Should().Observe(North).NotObserve(South);
        sim.Unit("k2").Should().Observe(South).NotObserve(North).NotWatchTheAir();
        sim.Unit("kk").Should().Observe(West).WatchTheAir();
        sim.Unit("t1").Should().Observe(West).WatchTheAir();
    }

    [Fact]
    public void OL6_a_squad_in_an_open_line_deploys_at_the_forest_edge_as_from_any_formation()
    {
        // The forest edge of SquadEdgeDeploymentTests: forest west of x = 250. The edge line keeps the 10 m interval (Q10).
        const double edgeX = 250;
        string[] lineOrder = ["t1", "vj", "kk", "rj", "j1", "j2", "pj", "k1", "k2"];
        const int leaderInLine = 3;
        var world = TestMap.Create(widthMeters: 500, heightMeters: 200, fill: TerrainClass.Forest)
            .Fill(TerrainClass.Open, edgeX, 0, 500, 200).Build();
        var sim = Scenario.ForSquad()
            .WithTerrain(world)
            .WithSquad(SpecSquad.Reference() with { Formation = SquadFormation.OpenLine }, Start)
            .WithLeader(LeaderAnswer.Grant, after: TimeSpan.FromSeconds(20), permitRadiusMeters: 10)
            .WithPermissionRules(threshold: SpecV01.PermissionThreshold, timeout: TimeSpan.FromSeconds(60))
            .Build();
        sim.Order("rj", new MoveThroughCorridor(new Corridor([Start, B], 60, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: [])));

        sim.RunUntil(s => s.Events.OfType<EdgeDeployed>().Any(), TimeSpan.FromMinutes(20), "squad deployed at the forest edge");

        for (var i = 0; i < lineOrder.Length; i++)
        {
            var id = lineOrder[i];
            var p = sim.Unit(id).Position.Xy;
            Assert.InRange(p.X, edgeX - SpecSquad.EdgeInsetMeters - 1, edgeX - SpecSquad.EdgeInsetMeters + 1);
            var y = Start.Y + ((leaderInLine - i) * SpecSquad.IntervalMeters);
            Assert.True(Math.Abs(p.Y - y) <= 1, $"{id} at {p} should stand at y = {y} (± 1 m) in the edge line");
        }
    }
}
