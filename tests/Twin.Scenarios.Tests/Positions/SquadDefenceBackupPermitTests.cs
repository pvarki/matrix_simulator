using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// The forest-edge permit of the backup positions (backlog 0011, stage E2) belongs to the positions the squad gives its
/// members. An order of the operator's takes none, even while the squad places itself for its backup positions. A
/// member given its own order leaves the squad, but the leader stays in it, so the leader's own
/// <see cref="DefendPosition"/> must not take the squad's permit (found in review, 2026-12-07).
/// <para>
/// The ground is <see cref="SquadDefenceBackupTests"/>'s forest: 400 by 600 m, forest north of y = 390 and open land
/// south of it. The squad defends a 40 m circle around (200, 440) against a threat from the north. Blue fighters hold
/// both flanks, so the backup step follows the primary positions.
/// </para>
/// </summary>
public class SquadDefenceBackupPermitTests
{
    private const double ForestEdgeY = 390;
    private static readonly Vec2 SquadAt = new(190, 440);
    private static readonly Vec2 Centre = new(200, 440);
    private static readonly ObservationSector Threat = new(new Vec2(0, 1), 60);

    /// <summary>The operator's area for the leader: a 20 m circle in the open, 70 m south of the forest edge.</summary>
    private static readonly DefenceArea InTheOpen = DefenceArea.Circle(new Vec2(200, ForestEdgeY - 70), 20);

    [Fact]
    public void A_leader_ordered_to_its_own_position_while_the_squad_places_itself_for_its_backup_positions_does_not_leave_the_forest()
    {
        var map = TestMap.Create(widthMeters: 400, heightMeters: 600)
            .Fill(TerrainClass.Forest, fromX: 0, fromY: ForestEdgeY, toX: 400, toY: 600);
        var sim = Scenario.ForSquad()
            .WithSquadDoctrine(SpecDefence.PreparingDoctrine)
            .WithTerrain(map.Build())
            .WithSquad(SpecSquad.Reference(), SquadAt)
            .WithFighter("n1", Centre + new Vec2(-150, 0), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("n2", Centre + new Vec2(150, 0), Side.Blue, RulesOfEngagement.HoldFire)
            .Build()
            .Order("rj", new DefendArea(DefenceArea.Circle(Centre, 40), Threat));
        sim.RunUntil(
            s => s.Events.OfType<SquadDefenceAssigned>().Any(e => e.Kind == PositionKind.Backup),
            TimeSpan.FromMinutes(30), "the leader places the squad for its backup positions");

        var world = Assert.IsAssignableFrom<IWorldQuery>(sim.Terrain);
        var leader = sim.Unit("rj").Position.Xy;
        Assert.True(world.ClassAt(leader.X, leader.Y) == TerrainClass.Forest, $"the ground: the leader stands at {leader}, out of the forest");
        var ordered = sim.TimeSeconds; // the leader may take its backup position on this tick, before the order
        sim.Order("rj", new DefendPosition(InTheOpen, Threat)).RunFor(TimeSpan.FromSeconds(5));

        Assert.Contains(sim.Events.OfType<PositionNotFound>(),
            e => e.AgentId == "rj" && e.Time > ordered && e.Reason == PositionNotFoundReason.NoReachablePoint);
        Assert.DoesNotContain(sim.Events.OfType<PositionChosen>(), e => e.AgentId == "rj" && e.Time > ordered);
    }
}
