using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// A squad member that finds no position in its team's slice keeps looking (backlog 0009, decided 2026-12-05). It logs
/// <see cref="PositionNotFound"/>, as a lone fighter does (backlog 0007), but it keeps its order: it holds where it
/// stands, crouching, observing its team's share of the threat sector, and while calm it looks around every few seconds
/// for a spot it can fire from, as a fighter improving its position does (backlog 0008, PR #61). Its slice is a score
/// term for those looks, not a wall. Finding nothing after several looks, it stays where it is. Since stage D3b it first
/// walks into its slice (decided 2026-12-06).
/// <para>
/// The ground: an open field with a wall of buildings. The reference squad stands in a row along x from (150, 150); the
/// area is the strip x 150 to 250, y 140 to 160; the threat is to the north. Facing north, the slices from left (west)
/// to right are point (x 150 to 183), command (183 to 217) and support (217 to 250). The support team's share of the
/// threat sector lies 5° to 35° right of north.
/// </para>
/// </summary>
public class SquadDefendAreaKeepLookingTests
{
    private static readonly Vec2 North = new(0, 1);
    private static readonly DefenceArea Area = DefenceArea.Rectangle(new Vec2(150, 140), new Vec2(250, 160));
    private static readonly SquadSpec Reference = SpecSquad.Reference();
    private static readonly IReadOnlyList<string> Support =
        Reference.Members.Where(m => m.Team == SpecSquad.SupportTeam).Select(m => m.UnitId).ToList();
    private static readonly IReadOnlyList<string> Others =
        Reference.Members.Where(m => m.Team != SpecSquad.SupportTeam).Select(m => m.UnitId).ToList();

    /// <summary>The squad ordered to defend <see cref="Area"/> on <paramref name="world"/>, after three calm minutes.</summary>
    private static ScenarioRun Placed(RasterWorld world)
    {
        var sim = Scenario.ForSquad().WithTerrain(world).WithSquad(Reference, new Vec2(150, 150)).Build();
        sim.Order("rj", new DefendArea(Area, new ObservationSector(North, 60)));
        return sim.RunFor(TimeSpan.FromMinutes(3));
    }

    /// <summary>
    /// A wall just north of the support team's slice and well past it to the east (x 205 to 290, y 165 to 167): from every
    /// spot of the slice the team's share is blocked. West of the wall's end, and beyond the wall, the share is open.
    /// </summary>
    /// <summary>The squad placed behind <see cref="WallBeforeTheSupportTeam"/>, run once for the facts that only read it.</summary>
    private static readonly SharedRun WallBeforeTheSupportTeamRun = SharedRun.Start("the squad placed behind the wall, three calm minutes on", () => Placed(WallBeforeTheSupportTeam()));

    private static RasterWorld WallBeforeTheSupportTeam() => TestMap.Create(widthMeters: 400, heightMeters: 400)
        .Fill(TerrainClass.Building, fromX: 205, fromY: 165, toX: 290, toY: 167).Build();

    /// <summary>
    /// A yard among buildings: the whole map is built up but for the strip x 140 to 260, y 135 to 165, which holds the
    /// squad and the area. No spot of the yard sees 50 m or more to the north, and the members cannot leave it.
    /// </summary>
    private static RasterWorld Yard() => TestMap.Create(widthMeters: 400, heightMeters: 400, fill: TerrainClass.Building)
        .Fill(TerrainClass.Open, fromX: 140, fromY: 135, toX: 260, toY: 165).Build();

    [Fact]
    public void KL1_a_member_with_no_field_of_fire_in_its_slice_says_so_once()
    {
        var sim = WallBeforeTheSupportTeamRun.Require();

        Assert.All(Support, id =>
        {
            var notFound = Assert.Single(sim.Events.OfType<PositionNotFound>(), e => e.AgentId == id);
            Assert.Equal(PositionNotFoundReason.NoFieldOfFire, notFound.Reason);
        });
        Assert.DoesNotContain(sim.Events.OfType<PositionNotFound>(), e => Others.Contains(e.AgentId));
    }

    [Fact]
    public void KL1_it_keeps_looking_and_moves_to_a_spot_it_can_fire_from()
    {
        var sim = WallBeforeTheSupportTeamRun.Require();

        Assert.All(Support, id =>
        {
            var notFound = sim.Events.OfType<PositionNotFound>().Single(e => e.AgentId == id);
            var moves = sim.Events.OfType<PositionImproved>().Where(e => e.AgentId == id).ToList();
            Assert.NotEmpty(moves);
            Assert.All(moves, e => Assert.True(e.Time > notFound.Time, $"{id} moved at {e.Time}, before it found no position at {notFound.Time}"));
            Assert.True(moves[^1].After.FieldOfFire > 0, $"{id} ended at {moves[^1].To} with no field of fire");
            sim.Unit(id).Should().BeAt(moves[^1].To);
        });
    }

    [Fact]
    public void KL1_it_keeps_its_order_and_observes_its_teams_share_all_along()
    {
        var sim = WallBeforeTheSupportTeamRun.Require();

        var share = sim.Events.OfType<SquadDefenceAssigned>().Single().Slices.Single(s => s.Team == SpecSquad.SupportTeam).Sector;
        Assert.All(Support, id =>
        {
            Assert.IsType<DefendPosition>(sim.Unit(id).CurrentOrder);
            Assert.Equal(share, Assert.Single(sim.Unit(id).ObservationSectors));
            Assert.Equal(Posture.Crouching, sim.Unit(id).Posture);
            Assert.True(sim.Unit(id).IsIdle, $"{id} is still moving");
        });
    }

    [Fact]
    public void KL2_with_no_field_of_fire_anywhere_it_can_go_every_member_goes_to_its_slice_and_holds()
    {
        // Stage D3b (decided 2026-12-06): a member with no field of fire in its slice walks into its slice, then holds.
        var sim = Placed(Yard());

        Assert.DoesNotContain(sim.Events, e => e is PositionChosen or PositionImproved);
        var slices = sim.Events.OfType<SquadDefenceAssigned>().Single().Slices;
        foreach (var member in Reference.Members)
        {
            var id = member.UnitId;
            var slice = slices.Single(s => s.Team == member.Team);
            Assert.Single(sim.Events.OfType<PositionNotFound>(), e => e.AgentId == id);
            Assert.InRange(SpecDefence.Across(sim.Unit(id).Position.Xy, Area.Centre, North), slice.FromMeters - 0.01, slice.ToMeters + 0.01);
            Assert.IsType<DefendPosition>(sim.Unit(id).CurrentOrder);
            Assert.Equal(Posture.Crouching, sim.Unit(id).Posture);
            Assert.True(sim.Unit(id).IsIdle, $"{id} is still moving");
        }
    }
}
