using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// A squad takes a defensive position (backlog 0009, stage D1). The squad leader gets <see cref="DefendArea"/>: an area
/// and the direction the threat is expected from. It divides the area into one slice per team, side by side across the
/// threat direction, and commands the squad; each member, when the command reaches it, chooses its own position in its
/// team's slice (backlog 0007) and observes its team's share of the threat sector. The leader logs
/// <see cref="SquadDefenceAssigned"/>.
/// <para>
/// The ground: an open, flat field. The reference squad (three teams of three) stands in a row along x from
/// (150, 150): the command team at x 150 to 156, the point team at 159 to 165, the support team at 168 to 174. The area
/// is a 50 m circle around the middle of the row, so the leader is in it. "Left" and "right" are as seen facing the
/// threat (<see cref="SpecDefence"/>).
/// </para>
/// <para>
/// The slices (decided 2026-12-05): the command team takes the middle slice; the other two teams take the side they
/// already stand on. With the threat to the north, west is left: the point team stands left of the support team, so the
/// slices from left to right are point, command, support. Every team has three members in action, so the slices are
/// equally wide: a third of the area's 100 m each.
/// </para>
/// <para>
/// The shares of the threat sector: the sector is divided evenly between the teams, left slice to left share, and each
/// share is widened by <see cref="SpecSquad.TeamShareWidening"/> of its width so neighbours overlap, as in fire
/// distribution (backlog 0004 S5b). A 60° threat sector gives three shares of 20°, widened to 30°, centred 20° left of
/// the threat's centre, on it, and 20° right of it.
/// </para>
/// </summary>
public class SquadDefendAreaTests
{
    private const double RadiusMeters = 50;
    private const double ThreatWidthDegrees = 60;
    private const double Tolerance = 0.01;

    private static readonly Vec2 North = new(0, 1);
    private static readonly Vec2 South = new(0, -1);
    private static readonly Vec2 East = new(1, 0);
    private static readonly Vec2 SquadAt = new(150, 150);
    private static readonly Vec2 Centre = new(162, 150);
    private static readonly DefenceArea Area = DefenceArea.Circle(Centre, RadiusMeters);
    private static readonly TimeSpan Calm = TimeSpan.FromMinutes(3);
    private static readonly SquadSpec Reference = SpecSquad.Reference();
    private static readonly IReadOnlyList<string> Members = Reference.Members.Select(m => m.UnitId).ToList();

    private static ObservationSector Threat(Vec2 direction) => new(direction, ThreatWidthDegrees);

    private static ScenarioRun Squad() => Scenario.ForSquad()
        .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 400).Build())
        .WithSquad(Reference, SquadAt)
        .Build();

    /// <summary>The squad ordered to defend <see cref="Area"/> against <paramref name="threat"/>, after three calm minutes.</summary>
    private static ScenarioRun Placed(Vec2 threat)
    {
        var sim = Squad();
        sim.Order("rj", new DefendArea(Area, Threat(threat)));
        return sim.RunFor(Calm);
    }

    /// <summary>
    /// <see cref="Placed"/> against a northern threat, run once for every fact that only reads it (they must not order,
    /// step or run it on).
    /// </summary>
    private static readonly SharedRun PlacedNorth = SharedRun.Start("the squad placed against a northern threat, three calm minutes on", () => Placed(North));

    private static string TeamOf(string unitId) => Reference.Members.Single(m => m.UnitId == unitId).Team;

    private static SquadDefenceAssigned Assigned(ScenarioRun sim) => sim.Events.OfType<SquadDefenceAssigned>().Single();

    private static DefenceSlice SliceOf(ScenarioRun sim, string unitId) => Assigned(sim).Slices.Single(s => s.Team == TeamOf(unitId));

    /// <summary>The first position <paramref name="unitId"/> chose.</summary>
    private static PositionChosen Chosen(ScenarioRun sim, string unitId) => sim.Events.OfType<PositionChosen>().First(e => e.AgentId == unitId);

    /// <summary>The slices from left to right, facing the threat.</summary>
    private static List<DefenceSlice> LeftToRight(ScenarioRun sim) => [.. Assigned(sim).Slices.OrderByDescending(s => s.FromMeters)];

    private static (double Across, double Along) Extent(ScenarioRun sim, Vec2 threat)
    {
        var across = Members.Select(id => SpecDefence.Across(sim.Unit(id).Position.Xy, Centre, threat)).ToList();
        var along = Members.Select(id => SpecDefence.Along(sim.Unit(id).Position.Xy, Centre, threat)).ToList();
        return (across.Max() - across.Min(), along.Max() - along.Min());
    }

    /// <summary>
    /// Every member observes one sector whose centre lies in the threat sector around <paramref name="threat"/>. (Only the
    /// middle team's share holds the threat's centre direction itself: the flank teams' shares lie to its sides.)
    /// </summary>
    private static void AssertEveryMemberObservesInto(ScenarioRun sim, Vec2 threat) =>
        Assert.All(Members, id =>
        {
            var observed = Assert.Single(sim.Unit(id).ObservationSectors);
            var off = Math.Abs(SpecDefence.TurnDegrees(threat, observed.Centre));
            Assert.True(off <= (ThreatWidthDegrees / 2) + Tolerance, $"{id} observes {off:0.#} degrees off the threat's centre, outside the threat sector");
        });

    // Criterion 1: every member ends in the area, occupying a position, observing its team's share.

    [Fact]
    public void SD1_every_member_ends_in_or_just_outside_the_area_crouching_in_its_position()
    {
        var sim = PlacedNorth.Require();

        Assert.All(Members, id =>
        {
            var unit = sim.Unit(id);
            var outside = unit.Position.Xy.DistanceTo(Centre) - RadiusMeters;
            Assert.True(outside <= SpecDefence.FreeMarginMeters + Tolerance, $"{id} at {unit.Position.Xy} is {outside:0.#} m outside the area");
            Assert.True(unit.IsIdle, $"{id} is still moving");
            Assert.Equal(Posture.Crouching, unit.Posture);
        });
    }

    [Fact]
    public void SD1_every_member_chooses_its_first_position_inside_its_teams_slice()
    {
        var sim = PlacedNorth.Require();

        Assert.All(Members, id =>
        {
            var slice = SliceOf(sim, id);
            var chosen = Chosen(sim, id).Position;
            var across = SpecDefence.Across(chosen, Centre, North);
            Assert.True(Area.Contains(chosen), $"{id} chose {chosen}, outside the area");
            Assert.True(across >= slice.FromMeters - Tolerance && across <= slice.ToMeters + Tolerance,
                $"{id} ({slice.Team}) chose {chosen}, {across:0.#} m left of the centre: outside its slice {slice.FromMeters:0.#} to {slice.ToMeters:0.#} m");
        });
    }

    [Fact]
    public void SD1_every_member_observes_its_teams_share_of_the_threat_sector()
    {
        var sim = PlacedNorth.Require();

        Assert.All(Members, id =>
        {
            var share = SliceOf(sim, id).Sector;
            var observed = Assert.Single(sim.Unit(id).ObservationSectors);
            Assert.Equal(share.WidthDegrees, observed.WidthDegrees, precision: 6);
            Assert.True(Math.Abs(SpecDefence.TurnDegrees(share.Centre, observed.Centre)) <= Tolerance,
                $"{id} observes toward {observed.Centre}, its team's share is centred on {share.Centre}");
        });
    }

    [Fact]
    public void SD1_the_members_stay_under_the_squads_command()
    {
        var sim = PlacedNorth.Require();

        Assert.All(Members, id => Assert.True(sim.Squad(Reference.Id).IsFollowing(id), $"{id} was detached from the squad"));
    }

    // Criterion 2: the leader divides the area; the members stand across the threat, the teams side by side.

    [Fact]
    public void SD2_the_leader_logs_one_assignment_with_the_threat_it_was_given()
    {
        var sim = PlacedNorth.Require();

        var assigned = Assigned(sim);

        Assert.Equal("rj", assigned.AgentId);
        Assert.Equal(Reference.Id, assigned.SquadId);
        Assert.Equal(Centre, assigned.Centre);
        Assert.Equal(Threat(North), assigned.Threat);
    }

    [Fact]
    public void SD2_the_area_is_cut_into_one_slice_per_team_side_by_side_with_the_command_team_in_the_middle()
    {
        var sim = PlacedNorth.Require();

        var slices = LeftToRight(sim);

        Assert.Equal([SpecSquad.PointTeam, SpecSquad.CommandTeam, SpecSquad.SupportTeam], slices.Select(s => s.Team));
        var third = 2 * RadiusMeters / 3;
        Assert.Equal(RadiusMeters, slices[0].ToMeters, precision: 6);             // the area's left edge
        Assert.Equal(RadiusMeters - third, slices[0].FromMeters, precision: 6);
        Assert.Equal(slices[0].FromMeters, slices[1].ToMeters, precision: 6);      // no gap, no overlap
        Assert.Equal(-RadiusMeters + third, slices[1].FromMeters, precision: 6);
        Assert.Equal(slices[1].FromMeters, slices[2].ToMeters, precision: 6);
        Assert.Equal(-RadiusMeters, slices[2].FromMeters, precision: 6);           // the area's right edge
    }

    [Fact]
    public void SD2_the_teams_shares_of_the_threat_sector_fan_out_left_to_right_and_overlap()
    {
        var sim = PlacedNorth.Require();

        var slices = LeftToRight(sim);

        var share = ThreatWidthDegrees / slices.Count;
        var widened = share * (1 + SpecSquad.TeamShareWidening);
        Assert.All(slices, s => Assert.Equal(widened, s.Sector.WidthDegrees, precision: 6));
        Assert.Equal(share, SpecDefence.TurnDegrees(North, slices[0].Sector.Centre), precision: 6);  // left of the centre
        Assert.Equal(0, SpecDefence.TurnDegrees(North, slices[1].Sector.Centre), precision: 6);
        Assert.Equal(-share, SpecDefence.TurnDegrees(North, slices[2].Sector.Centre), precision: 6); // right of it
    }

    [Fact]
    public void SD2_the_squad_stands_across_the_threat_direction_not_in_depth()
    {
        var sim = PlacedNorth.Require();

        var (across, along) = Extent(sim, North);

        Assert.True(across > along, $"the squad is {across:0.#} m wide across the threat and {along:0.#} m deep along it");
    }

    [Fact]
    public void SD2_the_members_do_not_bunch_up()
    {
        var sim = PlacedNorth.Require();

        var half = SpecSquad.IntervalMeters / 2;
        foreach (var a in Members)
        {
            foreach (var b in Members.Where(b => string.CompareOrdinal(a, b) < 0))
            {
                var gap = sim.Unit(a).Position.Xy.DistanceTo(sim.Unit(b).Position.Xy);
                Assert.True(gap >= half, $"{a} and {b} stand {gap:0.#} m apart, less than half the squad's interval ({half} m)");
            }
        }
    }

    // Criterion 3: turning the threat sector turns the line.

    [Fact]
    public void SD3_with_the_threat_behind_the_teams_swap_sides()
    {
        var sim = Placed(South);

        // Facing south, east is left: the support team stands left of the point team.
        Assert.Equal([SpecSquad.SupportTeam, SpecSquad.CommandTeam, SpecSquad.PointTeam], LeftToRight(sim).Select(s => s.Team));
        AssertEveryMemberObservesInto(sim, South);
    }

    [Fact]
    public void SD3_with_the_threat_to_the_east_the_line_runs_north_to_south()
    {
        var sim = Placed(East);

        var (across, along) = Extent(sim, East);

        Assert.True(across > along, $"the squad is {across:0.#} m wide north to south and {along:0.#} m deep east to west");
        AssertEveryMemberObservesInto(sim, East);
    }

    // Criterion 4: a member chooses its position only when the command reaches it.

    [Fact]
    public void SD4_the_leader_commands_the_squad_on_the_tick_the_order_takes_effect()
    {
        var sim = Squad();

        var command = sim.Command("rj", new DefendArea(Area, Threat(North)));

        Assert.Equal(SpecDefence.DefendAreaCommand, command.Command);
        Assert.Equal(command.Time, Assigned(sim).Time);
        Assert.Equal(command.Time, Chosen(sim, "rj").Time); // the leader takes its own position at once
    }

    [Fact]
    public void SD4_the_command_reaches_each_member_with_the_squads_delays()
    {
        var sim = Squad();

        var command = sim.Command("rj", new DefendArea(Area, Threat(North)));
        sim.RunFor(TimeSpan.FromSeconds(15));

        const double Experienced = SpecSquad.ExperiencedReactionSeconds;
        const double Inexperienced = SpecSquad.InexperiencedReactionSeconds;
        const double Relay = SpecSquad.RelaySeconds;
        sim.ShouldHaveActedOn("j2", command, Experienced);                          // experienced: straight from the leader
        sim.ShouldHaveActedOn("k2", command, Experienced);
        sim.ShouldHaveActedOn("vj", command, Experienced);
        sim.ShouldHaveActedOn("j1", command, Inexperienced);                        // the leader's own team
        sim.ShouldHaveActedOn("pj", command, Inexperienced);                        // a team leader
        sim.ShouldHaveActedOn("k1", command, Inexperienced + Relay + Inexperienced); // through pj
        sim.ShouldHaveActedOn("kk", command, Experienced + Relay + Inexperienced);   // through vj
        sim.ShouldHaveActedOn("t1", command, Experienced + Relay + Inexperienced);
    }

    [Fact]
    public void SD4_a_member_chooses_its_position_when_the_command_reaches_it_not_before()
    {
        var sim = Squad();

        var command = sim.Command("rj", new DefendArea(Area, Threat(North)));
        sim.RunFor(TimeSpan.FromSeconds(15));

        Assert.All(Members.Where(id => id != "rj"), id =>
        {
            var received = sim.ReceivedBy(id, command);
            Assert.NotNull(received);
            Assert.Equal(received.Time, Chosen(sim, id).Time);
        });
    }

    // Criterion 5: a squad away from the area goes there first.

    [Fact]
    public void SD5_a_squad_away_from_the_area_is_not_placed_before_its_leader_is_in_the_area()
    {
        var sim = Squad();
        var far = DefenceArea.Circle(new Vec2(162, 320), RadiusMeters);

        var before = sim.Unit("rj").Position.Xy.DistanceTo(far.Centre);

        sim.Order("rj", new DefendArea(far, Threat(North)));
        sim.RunFor(TimeSpan.FromSeconds(60)); // the leader first waits for the squad to form up behind it (0004 S2a)

        var after = sim.Unit("rj").Position.Xy.DistanceTo(far.Centre);
        Assert.DoesNotContain(sim.Events, e => e is SquadDefenceAssigned or PositionChosen);
        Assert.True(after < before - 5, $"the leader was {before:0.#} m from the area's centre and is {after:0.#} m from it after 60 s");
    }

    [Fact]
    public void SD5_a_squad_away_from_the_area_goes_there_and_is_then_placed()
    {
        var sim = Squad();
        var farCentre = new Vec2(162, 320);
        var far = DefenceArea.Circle(farCentre, RadiusMeters);

        sim.Order("rj", new DefendArea(far, Threat(North)));
        sim.RunUntil(s => s.Events.OfType<SquadDefenceAssigned>().Any(), TimeSpan.FromMinutes(10), "the leader places the squad");
        var assigned = Assigned(sim);
        sim.RunFor(Calm);

        Assert.True(far.Contains(sim.PositionAt("rj", assigned.Time)), "the leader placed the squad before it was in the area");
        Assert.All(Members, id =>
        {
            var outside = sim.Unit(id).Position.Xy.DistanceTo(farCentre) - RadiusMeters;
            Assert.True(outside <= SpecDefence.FreeMarginMeters + Tolerance, $"{id} at {sim.Unit(id).Position.Xy} is {outside:0.#} m outside the area");
            Assert.True(sim.Unit(id).IsIdle, $"{id} is still moving");
        });
    }

    // Criterion 6: only a squad leader may take the order; the area's limits are 0007's.

    [Fact]
    public void SD6_a_member_that_does_not_lead_the_squad_is_rejected()
    {
        var sim = Squad();

        Assert.Throws<OrderRejectedException>(() => sim.Order("vj", new DefendArea(Area, Threat(North))));
    }

    [Fact]
    public void SD6_a_fighter_in_no_squad_is_rejected()
    {
        var sim = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 400).Build())
            .WithFighter("alone", SquadAt, Side.Blue, RulesOfEngagement.HoldFire)
            .Build();

        Assert.Throws<OrderRejectedException>(() => sim.Order("alone", new DefendArea(Area, Threat(North))));
    }

    [Fact]
    public void SD6_an_unknown_unit_is_rejected()
    {
        var sim = Squad();

        Assert.Throws<OrderRejectedException>(() => sim.Order("nobody", new DefendArea(Area, Threat(North))));
    }

    [Fact]
    public void SD6_an_area_with_no_size_is_rejected()
    {
        var sim = Squad();

        Assert.Throws<OrderRejectedException>(() => sim.Order("rj", new DefendArea(DefenceArea.Circle(Centre, radiusMeters: 0), Threat(North))));
    }

    [Fact]
    public void SD6_an_area_wholly_outside_the_map_is_rejected()
    {
        var sim = Squad();

        Assert.Throws<OrderRejectedException>(() =>
            sim.Order("rj", new DefendArea(DefenceArea.Circle(new Vec2(900, 150), RadiusMeters), Threat(North))));
    }

    [Fact]
    public void SD6_an_area_more_than_300_m_across_is_rejected()
    {
        var sim = Squad();

        Assert.Throws<OrderRejectedException>(() =>
            sim.Order("rj", new DefendArea(DefenceArea.Rectangle(new Vec2(10, 100), new Vec2(320, 200)), Threat(North))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    [InlineData(360.5)]
    public void SD6_a_threat_sector_that_is_empty_or_wider_than_a_full_circle_is_rejected(double widthDegrees)
    {
        var sim = Squad();

        Assert.Throws<OrderRejectedException>(() => sim.Order("rj", new DefendArea(Area, new ObservationSector(North, widthDegrees))));
    }

    [Fact]
    public void SD6_a_threat_with_no_direction_is_rejected()
    {
        var sim = Squad();

        Assert.Throws<OrderRejectedException>(() =>
            sim.Order("rj", new DefendArea(Area, new ObservationSector(new Vec2(0, 0), ThreatWidthDegrees))));
    }

    // Criteria 7 and 8: determinism and the event log.

    [Fact]
    public void SD7_the_same_scenario_gives_byte_identical_logs()
    {
        var first = EventLog.ToJsonLines(PlacedNorth.Require().Events);
        var second = EventLog.ToJsonLines(Placed(North).Events); // a run of its own

        Assert.Contains(nameof(SquadDefenceAssigned), first, StringComparison.Ordinal);
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes(first), System.Text.Encoding.UTF8.GetBytes(second));
    }

    [Fact]
    public void SD7_the_same_scenario_gives_the_same_state_hash()
    {
        Assert.Equal(PlacedNorth.Require().Simulation.ComputeStateHash(), Placed(North).Simulation.ComputeStateHash());
    }

    [Fact]
    public void SD8_the_assignment_survives_a_round_trip_through_the_log()
    {
        var text = EventLog.ToJsonLines(PlacedNorth.Require().Events);

        var read = EventLog.FromJsonLines(text);

        Assert.Equal(text, EventLog.ToJsonLines(read));
        var before = Assigned(PlacedNorth.Require());
        var after = read.OfType<SquadDefenceAssigned>().Single();
        Assert.Equal(before.Threat, after.Threat);
        Assert.Equal(before.Centre, after.Centre);
        Assert.True(before.Slices.SequenceEqual(after.Slices), "the slices changed in the round trip");
    }
}
