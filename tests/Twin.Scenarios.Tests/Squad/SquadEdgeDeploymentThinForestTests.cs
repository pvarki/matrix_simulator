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
/// Deploying at the forest edge where the forest gives no room for it (backlog 0004, S2c). Normally the RJ walks to a
/// point 5 m inside the edge, commands the deployment, the members take spots in a line 5 m inside the edge (those that do
/// not fit in further lines 10 m deeper each), and the RJ asks for permission when the line has formed, at the latest 60 s
/// after its command.
/// <list type="bullet">
/// <item>ED1: where no member can stand in a line at the edge (a forest strip too thin), the RJ walks to the last forest
/// point of its route before the edge and asks at once: it commands no deployment, nothing is logged as deployed, it
/// does not wait for the time limit, and the members keep their formation slots.</item>
/// <item>ED3: a member with no spot in any line keeps its own formation slot; no two members share a spot.</item>
/// <item>ED4: at a small clearing the line faces the way the route leaves the forest, and the squad deploys without
/// running into the time limit.</item>
/// </list>
/// <para>
/// Maps are 500 m × 200 m. The reference squad in wedge starts in a row on y = 101 with rj at (80, 101) and is ordered
/// east through a corridor along y = 101. The leader above grants after 20 s.
/// </para>
/// </summary>
public class SquadEdgeDeploymentThinForestTests
{
    private static readonly TimeSpan TwentyMinutes = TimeSpan.FromMinutes(20);
    private static readonly Vec2 East = new(1, 0);
    private static readonly Vec2 Start = new(80, 101);
    private static readonly Vec2 B = new(420, 101);

    // The forest's east edge, where the route leaves it, in the strip maps.
    private const double EdgeX = 250;

    // Open land with a forest strip across the whole map, from x = EdgeX − width to EdgeX.
    private static RasterWorld ForestStrip(double widthMeters) =>
        TestMap.Create(widthMeters: 500, heightMeters: 200).Fill(TerrainClass.Forest, EdgeX - widthMeters, 0, EdgeX, 200).Build();

    // A strip 6 m thick: nobody can stand 5 m inside its east edge and still be in the forest's line (the leader's own
    // point 5 m inside one edge is 1 m from the other).
    private const double TooThinMeters = 6;

    private static ScenarioRun Squad(RasterWorld world, Vec2 destination, double corridorWidth) =>
        Scenario.ForSquad()
            .WithTerrain(world)
            .WithSquad(SpecSquad.Reference() with { Formation = SquadFormation.Wedge }, Start)
            .WithLeader(LeaderAnswer.Grant, after: TimeSpan.FromSeconds(20), permitRadiusMeters: 10)
            .WithPermissionRules(threshold: SpecV01.PermissionThreshold, timeout: TimeSpan.FromSeconds(60))
            .Build()
            .Order("rj", new MoveThroughCorridor(
                new Corridor([Start, destination], corridorWidth, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: [])));

    private static ScenarioRun RunUntilTheLeaderAsks(ScenarioRun sim) =>
        sim.RunUntil(s => s.Events.OfType<PermissionRequested>().Any(e => e.AgentId == "rj"), TwentyMinutes, "rj asks");

    private static bool IsDeploymentCommand(CommandIssued e) =>
        e.AgentId == "rj" && e.Command.StartsWith(SpecSquad.DeployAtForestEdgeCommand, StringComparison.Ordinal);

    private static CommandIssued RunUntilDeploymentCommanded(ScenarioRun sim)
    {
        sim.RunUntil(s => s.Events.OfType<CommandIssued>().Any(IsDeploymentCommand), TwentyMinutes, "deployment commanded");
        return sim.Events.OfType<CommandIssued>().First(IsDeploymentCommand);
    }

    private static IEnumerable<string> Members => SpecSquad.Reference().Members.Select(m => m.UnitId).Where(id => id != "rj");

    private static Vec2 Slot(ScenarioRun sim, string unitId) =>
        sim.Simulation.SlotOf(unitId) ?? throw new ScenarioAssertionException($"{unitId} has no slot at t={sim.TimeSeconds:0.##} s");

    private static void NoTwoMembersShareASlot(ScenarioRun sim)
    {
        var slots = Members.Select(id => (Id: id, At: Slot(sim, id))).ToList();
        for (var i = 0; i < slots.Count; i++)
        {
            for (var j = i + 1; j < slots.Count; j++)
            {
                Assert.True(slots[i].At.DistanceTo(slots[j].At) >= 1,
                    $"{slots[i].Id}'s slot {slots[i].At} and {slots[j].Id}'s slot {slots[j].At} are less than 1 m apart, at t={sim.TimeSeconds:0.##} s");
            }
        }
    }

    [Fact]
    public void A_squad_crossing_a_forest_strip_too_thin_to_deploy_in_asks_from_inside_the_strip_without_deploying()
    {
        var world = ForestStrip(TooThinMeters);
        var sim = Squad(world, B, corridorWidth: 60);

        RunUntilTheLeaderAsks(sim);

        var request = sim.Events.OfType<PermissionRequested>().First(e => e.AgentId == "rj");
        Assert.Equal(HardBoundary.ForestEdgeId, request.BoundaryId);
        var leader = sim.Unit("rj").Position.Xy;
        Assert.True(world.ClassAt(leader.X, leader.Y) == TerrainClass.Forest && leader.X >= EdgeX - TooThinMeters && leader.X <= EdgeX,
            $"rj should ask from inside the forest strip (x {EdgeX - TooThinMeters}–{EdgeX}), but it asks at {leader} at t={request.Time:0.##} s");
        Assert.DoesNotContain(sim.Events.OfType<CommandIssued>(), IsDeploymentCommand);
        Assert.Empty(sim.Events.OfType<EdgeDeployed>());
    }

    [Fact]
    public void Before_a_forest_strip_too_thin_to_deploy_in_no_two_members_share_a_slot()
    {
        var sim = Squad(ForestStrip(TooThinMeters), B, corridorWidth: 60);

        RunUntilTheLeaderAsks(sim);

        NoTwoMembersShareASlot(sim);
    }

    [Fact]
    public void Members_with_no_spot_in_any_line_do_not_share_one_spot()
    {
        // A strip 12 m thick and a corridor 14 m wide: the first line, 5 m inside the edge, fits out to pj; k1 and k2 do not
        // fit it, and a second line 15 m inside the edge does not exist in a 12 m strip, nor any line behind it.
        var sim = Squad(ForestStrip(widthMeters: 12), B, corridorWidth: 14);
        RunUntilDeploymentCommanded(sim);

        // Long enough for every member to have acted on the command (k1, the slowest, 8 s after it).
        sim.RunFor(TimeSpan.FromSeconds(15));

        Assert.True(Slot(sim, "k1").DistanceTo(Slot(sim, "k2")) >= 1,
            $"k1 and k2 have no spot in any line and should keep their own slots, but k1's is {Slot(sim, "k1")} and k2's {Slot(sim, "k2")}");
        NoTwoMembersShareASlot(sim);
    }

    // All forest, with a clearing 10 m × 10 m on the route: x 250–260, y 96–106. The route ends in the clearing's middle.
    private static readonly Vec2 InTheClearing = new(255, 101);

    private static RasterWorld ForestWithASmallClearing() =>
        TestMap.Create(widthMeters: 500, heightMeters: 200, fill: TerrainClass.Forest).Fill(TerrainClass.Open, 250, 96, 260, 106).Build();

    [Fact]
    public void At_a_small_clearing_the_line_faces_the_way_the_route_leaves_the_forest()
    {
        var sim = Squad(ForestWithASmallClearing(), InTheClearing, corridorWidth: 60);
        RunUntilDeploymentCommanded(sim);

        // Long enough for every member to have acted on the command (k1, the slowest, 8 s after it).
        sim.RunFor(TimeSpan.FromSeconds(15));

        sim.Unit("rj").Should().Face(East);
    }

    [Fact]
    public void At_a_small_clearing_the_squad_deploys_before_the_time_limit()
    {
        var sim = Squad(ForestWithASmallClearing(), InTheClearing, corridorWidth: 60);
        var command = RunUntilDeploymentCommanded(sim);

        RunUntilTheLeaderAsks(sim);

        var request = sim.Events.OfType<PermissionRequested>().First(e => e.AgentId == "rj");
        Assert.True(sim.Events.OfType<EdgeDeployed>().Any(),
            $"the squad should have deployed when rj asks, {request.Time - command.Time:0.##} s after its command, but no EdgeDeployed is logged");
        Assert.True(request.Time < command.Time + SpecSquad.EdgeDeploymentSeconds,
            $"rj should ask before the {SpecSquad.EdgeDeploymentSeconds} s limit, but it asks {request.Time - command.Time:0.##} s after its command");
    }
}
