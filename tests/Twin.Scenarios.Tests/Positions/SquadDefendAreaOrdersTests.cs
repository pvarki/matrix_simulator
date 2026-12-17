using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// A squad's defence of an area and the leader's next orders (backlog 0009, "The end of the order"; added after the
/// review of stage D1). A new <see cref="DefendArea"/> replaces the defence: the leader divides the area again. Another
/// mission order or <see cref="Stop"/> ends it: the members give up their positions. A posture command does not.
/// Also: a squad of two teams has no middle slice.
/// <para>
/// The ground and the squad are those of <see cref="SquadDefendAreaTests"/>: an open field, the reference squad in a row
/// along x from (150, 150), a 50 m circle around the middle of the row.
/// </para>
/// </summary>
public class SquadDefendAreaOrdersTests
{
    private static readonly Vec2 North = new(0, 1);
    private static readonly Vec2 South = new(0, -1);
    private static readonly Vec2 Centre = new(162, 150);
    private static readonly DefenceArea Area = DefenceArea.Circle(Centre, radiusMeters: 50);
    private static readonly TimeSpan Calm = TimeSpan.FromMinutes(3);
    private static readonly SquadSpec Reference = SpecSquad.Reference();
    private static readonly IReadOnlyList<string> Members = Reference.Members.Select(m => m.UnitId).ToList();

    private static ObservationSector Threat(Vec2 direction) => new(direction, 60);

    private static ScenarioRun Squad(SquadSpec squad) => Scenario.ForSquad()
        .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 400).Build())
        .WithSquad(squad, new Vec2(150, 150))
        .Build();

    /// <summary>The reference squad, placed in <see cref="Area"/> against a threat to the north for three calm minutes.</summary>
    private static ScenarioRun Placed()
    {
        var sim = Squad(Reference);
        sim.Order("rj", new DefendArea(Area, Threat(North)));
        return sim.RunFor(Calm);
    }

    private static List<string> Holding(ScenarioRun sim) => [.. Members.Where(id => sim.Unit(id).CurrentOrder is DefendPosition)];

    [Fact]
    public void SO1_a_new_defend_area_order_divides_the_area_again_for_the_new_threat()
    {
        var sim = Placed();

        sim.Order("rj", new DefendArea(Area, Threat(South)));
        sim.RunFor(Calm);

        var assignments = sim.Events.OfType<SquadDefenceAssigned>().ToList();
        Assert.Equal(2, assignments.Count);
        Assert.Equal(Threat(South), assignments[1].Threat);
        Assert.All(Members, id =>
        {
            var team = Reference.Members.Single(m => m.UnitId == id).Team;
            var share = assignments[1].Slices.Single(s => s.Team == team).Sector;
            Assert.Equal(share, Assert.Single(sim.Unit(id).ObservationSectors));
            Assert.True(sim.Unit(id).IsIdle, $"{id} is still moving");
        });
    }

    [Fact]
    public void SO1_every_member_chooses_a_new_position_on_the_new_order()
    {
        var sim = Placed();
        var turnedAt = sim.TimeSeconds;

        sim.Order("rj", new DefendArea(Area, Threat(South)));
        sim.RunFor(TimeSpan.FromSeconds(15));

        Assert.All(Members, id => Assert.Contains(sim.Events.OfType<PositionChosen>(), e => e.AgentId == id && e.Time > turnedAt));
    }

    [Fact]
    public void SO2_stop_ends_the_defence_and_the_members_give_up_their_positions()
    {
        var sim = Placed();
        Assert.Equal(Members, Holding(sim));

        sim.Order("rj", new Stop()).Step();

        Assert.Empty(Holding(sim));
    }

    [Fact]
    public void SO2_a_move_order_ends_the_defence_and_the_squad_moves_off()
    {
        var sim = Placed();
        var destination = new Vec2(162, 330);

        sim.Order("rj", new MoveTo(destination));
        sim.RunUntil(s => s.Unit("rj").Position.Xy.DistanceTo(destination) < 1, TimeSpan.FromMinutes(10), "the leader at its destination");

        Assert.Empty(Holding(sim));
        Assert.Single(sim.Events.OfType<SquadDefenceAssigned>());
        // The members followed in formation: none is left in the area it defended.
        Assert.All(Members, id => Assert.False(Area.Contains(sim.Unit(id).Position.Xy), $"{id} stayed in the area at {sim.Unit(id).Position.Xy}"));
    }

    [Fact]
    public void SO3_a_posture_command_does_not_end_the_defence()
    {
        var sim = Placed();

        sim.Order("rj", new SetSquadPosture(Posture.Prone));
        sim.RunFor(TimeSpan.FromSeconds(15));

        Assert.Equal(Members, Holding(sim));
        Assert.Single(sim.Events.OfType<SquadDefenceAssigned>());
    }

    [Fact]
    public void SO4_a_squad_of_two_teams_gets_two_slices_side_by_side_with_no_middle()
    {
        // Two teams of two in a row along x: the command team at x 150 and 153, the support team at 156 and 159.
        var squad = new SquadSpec("r2", [SpecSquad.CommandTeam, SpecSquad.SupportTeam],
        [
            SpecSquad.Member("rj", SquadRole.SquadLeader, SpecSquad.CommandTeam, SpecSquad.Experienced),
            SpecSquad.Member("j1", SquadRole.Rifleman, SpecSquad.CommandTeam, SpecSquad.Experienced),
            SpecSquad.Member("vj", SquadRole.SecondInCommand, SpecSquad.SupportTeam, SpecSquad.Experienced),
            SpecSquad.Member("t1", SquadRole.Rifleman, SpecSquad.SupportTeam, SpecSquad.Experienced),
        ]);
        var sim = Squad(squad);

        sim.Order("rj", new DefendArea(Area, Threat(North)));
        sim.RunFor(TimeSpan.FromSeconds(10));

        // Facing north, west is left: the command team stands left of the support team. Two members each: half the area each.
        var slices = sim.Events.OfType<SquadDefenceAssigned>().Single().Slices.OrderByDescending(s => s.FromMeters).ToList();
        Assert.Equal([SpecSquad.CommandTeam, SpecSquad.SupportTeam], slices.Select(s => s.Team));
        Assert.Equal(50, slices[0].ToMeters, precision: 6);
        Assert.Equal(0, slices[0].FromMeters, precision: 6);
        Assert.Equal(0, slices[1].ToMeters, precision: 6);
        Assert.Equal(-50, slices[1].FromMeters, precision: 6);
        Assert.All(squad.Members, m => Assert.Contains(sim.Events.OfType<PositionChosen>(), e => e.AgentId == m.UnitId));
    }
}
