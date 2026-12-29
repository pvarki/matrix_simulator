using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// The squad leader chooses where in the ordered area the squad stands, and reconsiders it (backlog 0009, stage D3).
/// <para>
/// A <i>place</i> is a band of the area across the threat direction: 30 m wide for each member in action (stage D3b), and
/// 100 m deep; no larger than the area. The leader estimates up to nine places (left, middle, right; front,
/// middle, back) from the map: one sample spot per member along the place's middle line, the mean of the spots'
/// position scores (combined, the machine gunner counting three times) and the share of the threat sector they cover
/// (sight, stage D3b): <c>total = 0.5 x combined + sight</c>. It places the squad in the best: the slices are cut from the place.
/// </para>
/// <para>
/// When every member holds its position the leader works out the same score from where the members really are and logs
/// <see cref="SquadDefenceReady"/>. Under 0.6, or with more than one member in three seeing nothing of the threat
/// sector, the place is not good enough: the leader places the squad again in the untried place with the best estimate,
/// if that estimate is higher than what the squad achieved. At most two moves for one order.
/// </para>
/// <para>
/// A place is measured from the area's centre: <c>FromMeters</c> to <c>ToMeters</c> across the threat (positive to the
/// left, facing it), <c>BackMeters</c> to <c>FrontMeters</c> along it (positive toward the threat). In every scenario
/// here the threat is to the north, so left is west.
/// </para>
/// </summary>
public class SquadDefendAreaPlaceTests
{
    private static readonly Vec2 North = new(0, 1);
    private static readonly ObservationSector Threat = new(North, 60);
    private static readonly TimeSpan Calm = TimeSpan.FromMinutes(3);
    private static readonly SquadSpec Reference = SpecSquad.Reference();

    /// <summary>The strip x 150 to 450, y 200 to 300: three places wide for a small squad, one place deep. Its centre is (300, 250).</summary>
    private static readonly DefenceArea Strip = DefenceArea.Rectangle(new Vec2(150, 200), new Vec2(450, 300));
    private static readonly Vec2 StripCentre = new(300, 250);

    /// <summary>A squad of four: a command team and a support team with the machine gunner. Its place is 120 m wide.</summary>
    private static SquadSpec Four() => new("r4", [SpecSquad.CommandTeam, SpecSquad.SupportTeam],
    [
        SpecSquad.Member("rj", SquadRole.SquadLeader, SpecSquad.CommandTeam, SpecSquad.Experienced),
        SpecSquad.Member("j1", SquadRole.Rifleman, SpecSquad.CommandTeam, SpecSquad.Experienced),
        SpecSquad.Member("vj", SquadRole.SecondInCommand, SpecSquad.SupportTeam, SpecSquad.Experienced),
        SpecSquad.Member("kk", SquadRole.MachineGunner, SpecSquad.SupportTeam, SpecSquad.Experienced),
    ]);

    private static ScenarioRun Ordered(RasterWorld world, SquadSpec squad, Vec2 at, DefenceArea area)
    {
        var sim = Scenario.ForSquad().WithTerrain(world).WithSquad(squad, at).Build();
        sim.Order("rj", new DefendArea(area, Threat));
        return sim;
    }

    private static List<SquadDefenceAssigned> Assignments(ScenarioRun sim) => [.. sim.Events.OfType<SquadDefenceAssigned>()];

    private static List<SquadDefenceReady> Readies(ScenarioRun sim) => [.. sim.Events.OfType<SquadDefenceReady>()];

    /// <summary>True if <paramref name="point"/> lies in <paramref name="place"/> of an area centred on <paramref name="centre"/>, threat north.</summary>
    private static bool InPlace(DefencePlace place, Vec2 centre, Vec2 point)
    {
        var across = SpecDefence.Across(point, centre, North);
        var along = SpecDefence.Along(point, centre, North);
        return across >= place.FromMeters - 0.01 && across <= place.ToMeters + 0.01 &&
               along >= place.BackMeters - 0.01 && along <= place.FrontMeters + 0.01;
    }

    // ---------------------------------------------------------------- PL1: the leader chooses the place it estimates best

    /// <summary>
    /// An open field with a wall of buildings just north of the strip's western part (x 100 to 270, y 305 to 310). The
    /// reference squad (nine members) needs a place 270 m wide: against the west edge (x 150 to 420), in the middle
    /// (165 to 435) or against the east edge (180 to 450). Behind the wall the threat sector cannot be seen; the east
    /// place has the fewest sample spots behind it.
    /// </summary>
    // Each scenario below is run once for every fact that only reads it (they must not order, step or run it on).
    private static readonly SharedRun WallBeforeTheWestRun = SharedRun.Start("the squad ordered behind the wall to the west, 15 s on", () => WallBeforeTheWest().RunFor(TimeSpan.FromSeconds(15)));
    private static readonly SharedRun OpenFieldRun = SharedRun.Start("the squad on the open field, three calm minutes on", () => OpenField().RunFor(Calm));
    private static readonly SharedRun TheBestPlaceCannotBeReachedRun = SharedRun.Start("the best place out of reach, three calm minutes on", () => TheBestPlaceCannotBeReached().RunFor(Calm));

    private static ScenarioRun WallBeforeTheWest()
    {
        var world = TestMap.Create(widthMeters: 600, heightMeters: 600)
            .Fill(TerrainClass.Building, fromX: 100, fromY: 305, toX: 270, toY: 310).Build();
        return Ordered(world, Reference, new Vec2(300, 250), Strip);
    }

    [Fact]
    public void PL1_the_leader_places_the_squad_in_the_part_of_the_area_that_sees_the_threat_sector()
    {
        var sim = WallBeforeTheWestRun.Require();

        var assigned = Assignments(sim)[0];
        // Against the east (right) edge: from 150 m right of the centre to 120 m left of it; the strip's whole depth.
        Assert.NotNull(assigned.Place);
        Assert.Equal(-150, assigned.Place.FromMeters, precision: 6);
        Assert.Equal(120, assigned.Place.ToMeters, precision: 6);
        Assert.Equal(-50, assigned.Place.BackMeters, precision: 6);
        Assert.Equal(50, assigned.Place.FrontMeters, precision: 6);
    }

    [Fact]
    public void PL1_the_event_gives_the_estimate_of_the_chosen_place_and_of_the_others()
    {
        var sim = WallBeforeTheWestRun.Require();

        var assigned = Assignments(sim)[0];
        Assert.NotNull(assigned.Estimate);
        Assert.NotNull(assigned.Alternatives);
        // Three places across, one in depth: two others. The chosen one has the highest total and sees the most.
        Assert.Equal(2, assigned.Alternatives.Count);
        Assert.All(assigned.Alternatives, other =>
        {
            Assert.True(other.Score.Total < assigned.Estimate.Total, $"{other.Place} is estimated {other.Score.Total}, the chosen place {assigned.Estimate.Total}");
            Assert.True(other.Score.Sight < assigned.Estimate.Sight, $"{other.Place} sees {other.Score.Sight}, the chosen place {assigned.Estimate.Sight}");
        });
        Assert.Equal((0.5 * assigned.Estimate.Combined) + assigned.Estimate.Sight, assigned.Estimate.Total, precision: 9);
    }

    [Fact]
    public void PL1_the_slices_are_cut_from_the_place_and_every_member_chooses_its_position_in_it()
    {
        var sim = WallBeforeTheWestRun.Require();

        var assigned = Assignments(sim)[0];
        Assert.NotNull(assigned.Place);
        Assert.Equal(assigned.Place.ToMeters, assigned.Slices.Max(s => s.ToMeters), precision: 6);
        Assert.Equal(assigned.Place.FromMeters, assigned.Slices.Min(s => s.FromMeters), precision: 6);
        Assert.All(Reference.Members, m =>
        {
            var chosen = sim.Events.OfType<PositionChosen>().First(e => e.AgentId == m.UnitId);
            Assert.True(InPlace(assigned.Place, StripCentre, chosen.Position), $"{m.UnitId} chose {chosen.Position}, outside the place {assigned.Place}");
        });
    }

    // ---------------------------------------------------------------- PL2: an area no larger than one place

    [Fact]
    public void PL2_in_an_area_no_larger_than_one_place_the_place_is_the_whole_area()
    {
        var area = DefenceArea.Circle(new Vec2(162, 150), radiusMeters: 50);
        var sim = Ordered(TestMap.Create(widthMeters: 400, heightMeters: 400).Build(), Reference, new Vec2(150, 150), area)
            .RunFor(TimeSpan.FromSeconds(15));

        var assigned = Assert.Single(Assignments(sim));
        Assert.Equal(new DefencePlace(FromMeters: -50, ToMeters: 50, BackMeters: -50, FrontMeters: 50), assigned.Place);
        Assert.NotNull(assigned.Estimate);
        Assert.NotNull(assigned.Alternatives);
        Assert.Empty(assigned.Alternatives);
    }

    // ---------------------------------------------------------------- PL3: the leader reconsiders when the squad is placed

    private static ScenarioRun OpenField() =>
        Ordered(TestMap.Create(widthMeters: 400, heightMeters: 400).Build(), Reference, new Vec2(150, 150),
            DefenceArea.Circle(new Vec2(162, 150), radiusMeters: 50));

    [Fact]
    public void PL3_the_leader_reports_the_achieved_score_once_when_the_last_member_holds_its_position()
    {
        var sim = OpenFieldRun.Require();

        var ready = Assert.Single(Readies(sim));
        Assert.Equal("rj", ready.AgentId);
        Assert.Equal(Assignments(sim)[0].Place, ready.Place);
        // Not before the last member chose its position; and every member in action is in the report.
        Assert.True(ready.Time >= sim.Events.OfType<PositionChosen>().Where(e => e.Time <= ready.Time).Max(e => e.Time));
        Assert.Equal(Reference.Members.Select(m => m.UnitId).Order(), ready.Members.Select(m => m.AgentId).Order());
        Assert.Equal((0.5 * ready.Score.Combined) + ready.Score.Sight, ready.Score.Total, precision: 9);
    }

    [Fact]
    public void PL3_on_an_open_field_the_place_is_good_enough_and_the_squad_stays()
    {
        var sim = OpenFieldRun.Require();

        Assert.True(Assert.Single(Readies(sim)).GoodEnough);
        Assert.Single(Assignments(sim));
    }

    [Fact]
    public void PL3_the_machine_gunner_counts_three_times_in_the_squads_score()
    {
        var sim = OpenFieldRun.Require();

        var ready = Assert.Single(Readies(sim));
        Assert.All(ready.Members, m => Assert.Equal(m.AgentId == "kk" ? 3 : 1, m.Weight));
        var weights = ready.Members.Sum(m => m.Weight);
        Assert.Equal(ready.Members.Sum(m => m.Weight * m.Score) / weights, ready.Score.Combined, precision: 9);
        // Its weight in the squad's sight: SquadCoverageTests (stage D3b).
    }

    // ---------------------------------------------------------------- PL4: not good enough: the leader places the squad again

    /// <summary>
    /// The squad of four in the strip; its place is 120 m wide: west (x 150 to 270), middle (240 to 360) or east (330 to
    /// 450). The east place is open and is estimated best, but a river right across the map (x 326 to 330) cuts it off:
    /// nobody can get there, though everybody sees across. The squad stands in the west place behind a wall 35 m to the
    /// north (x 140 to 235, y 285 to 290), where it sees nothing of the threat sector. Most of the middle place can be
    /// reached. From the map it looks poorer than it is: two walls (x 240 to 322, y 230 to 233 and y 278 to 281) stand in
    /// front of most of the spots the leader looks at; north of the second wall, in the place, the members can stand and
    /// see.
    /// </summary>
    private static ScenarioRun TheBestPlaceCannotBeReached()
    {
        var world = TestMap.Create(widthMeters: 600, heightMeters: 600)
            .Fill(TerrainClass.Water, fromX: 326, fromY: 0, toX: 330, toY: 600)
            .Fill(TerrainClass.Building, fromX: 140, fromY: 285, toX: 235, toY: 290)
            .Fill(TerrainClass.Building, fromX: 240, fromY: 230, toX: 322, toY: 233)
            .Fill(TerrainClass.Building, fromX: 240, fromY: 278, toX: 322, toY: 281)
            .Build();
        return Ordered(world, Four(), new Vec2(170, 250), Strip);
    }

    private static readonly DefencePlace East = new(FromMeters: -150, ToMeters: -30, BackMeters: -50, FrontMeters: 50);
    private static readonly DefencePlace Middle = new(FromMeters: -60, ToMeters: 60, BackMeters: -50, FrontMeters: 50);

    [Fact]
    public void PL4_a_place_the_members_cannot_take_is_found_not_good_enough()
    {
        var sim = TheBestPlaceCannotBeReachedRun.Require();

        Assert.Equal(East, Assignments(sim)[0].Place);
        var first = Readies(sim)[0];
        Assert.Equal(East, first.Place);
        Assert.False(first.GoodEnough);
        // Nobody got there: every member holds where it stood, seeing nothing of the threat sector.
        Assert.All(first.Members, m => Assert.Equal(0, m.Sight));
    }

    [Fact]
    public void PL4_the_leader_then_places_the_squad_in_the_next_best_place()
    {
        var sim = TheBestPlaceCannotBeReachedRun.Require();

        var assignments = Assignments(sim);
        Assert.Equal(2, assignments.Count);
        Assert.Equal(Middle, assignments[1].Place);
        Assert.True(assignments[1].Time >= Readies(sim)[0].Time);
        Assert.All(Four().Members, m =>
        {
            var chosen = sim.Events.OfType<PositionChosen>().First(e => e.AgentId == m.UnitId && e.Time >= assignments[1].Time);
            Assert.True(InPlace(Middle, StripCentre, chosen.Position), $"{m.UnitId} chose {chosen.Position}, outside the middle place");
            Assert.True(sim.Unit(m.UnitId).IsIdle, $"{m.UnitId} is still moving");
        });
    }

    [Fact]
    public void PL4_there_the_place_is_good_enough_and_the_squad_stays()
    {
        var sim = TheBestPlaceCannotBeReachedRun.Require();

        var readies = Readies(sim);
        Assert.Equal(2, readies.Count);
        Assert.Equal(Middle, readies[1].Place);
        Assert.True(readies[1].GoodEnough);
        Assert.True(readies[1].Score.Total > readies[0].Score.Total);
        Assert.Equal(2, Assignments(sim).Count);
    }

    // ---------------------------------------------------------------- PL5: when the squad stays although the place is poor

    [Fact]
    public void PL5_with_no_other_place_the_squad_stays_in_a_place_that_is_not_good_enough()
    {
        // The yard of SquadDefendAreaKeepLookingTests: the map is built up but for the strip that holds the squad and the area.
        var world = TestMap.Create(widthMeters: 400, heightMeters: 400, fill: TerrainClass.Building)
            .Fill(TerrainClass.Open, fromX: 140, fromY: 135, toX: 260, toY: 165).Build();
        var sim = Ordered(world, Reference, new Vec2(150, 150), DefenceArea.Rectangle(new Vec2(150, 140), new Vec2(250, 160)))
            .RunFor(Calm);

        Assert.False(Assert.Single(Readies(sim)).GoodEnough);
        Assert.Single(Assignments(sim));
    }

    [Fact]
    public void PL5_the_leader_moves_the_squad_at_most_twice_for_one_order()
    {
        // The squad of four shut in a yard (x 285 to 315, y 285 to 315) in the middle of an area with nine places, all
        // open and all out of reach: every place it tries is not good enough, and others always look better.
        var world = TestMap.Create(widthMeters: 600, heightMeters: 600)
            .Fill(TerrainClass.Building, fromX: 280, fromY: 280, toX: 320, toY: 320)
            .Fill(TerrainClass.Open, fromX: 285, fromY: 285, toX: 315, toY: 315)
            .Build();
        var area = DefenceArea.Rectangle(new Vec2(150, 150), new Vec2(450, 450));
        var sim = Ordered(world, Four(), new Vec2(290, 300), area).RunFor(TimeSpan.FromMinutes(5));

        var assignments = Assignments(sim);
        Assert.Equal(3, assignments.Count);
        Assert.Equal(3, assignments.Select(a => a.Place).Distinct().Count());
        Assert.Equal(8, assignments[0].Alternatives?.Count);
        var readies = Readies(sim);
        Assert.Equal(3, readies.Count);
        Assert.All(readies, r => Assert.False(r.GoodEnough));
    }

    // ---------------------------------------------------------------- PL6: determinism and the log

    [Fact]
    public void PL6_the_same_scenario_gives_byte_identical_logs_and_the_same_state_hash()
    {
        var first = TheBestPlaceCannotBeReachedRun.Require();
        var second = TheBestPlaceCannotBeReached().RunFor(Calm); // a run of its own

        var text = EventLog.ToJsonLines(first.Events);
        Assert.Contains(nameof(SquadDefenceReady), text, StringComparison.Ordinal);
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes(text), System.Text.Encoding.UTF8.GetBytes(EventLog.ToJsonLines(second.Events)));
        Assert.Equal(first.Simulation.ComputeStateHash(), second.Simulation.ComputeStateHash());
    }

    [Fact]
    public void PL6_the_place_the_estimates_and_the_report_survive_a_round_trip_through_the_log()
    {
        var sim = TheBestPlaceCannotBeReachedRun.Require();
        var text = EventLog.ToJsonLines(sim.Events);

        var read = EventLog.FromJsonLines(text);

        Assert.Equal(text, EventLog.ToJsonLines(read));
        var before = Assignments(sim)[0];
        var after = read.OfType<SquadDefenceAssigned>().First();
        Assert.Equal(before.Place, after.Place);
        Assert.Equal(before.Estimate, after.Estimate);
        Assert.True(before.Alternatives!.SequenceEqual(after.Alternatives!), "the other places changed in the round trip");
        var ready = Readies(sim)[0];
        var readBack = read.OfType<SquadDefenceReady>().First();
        Assert.Equal(ready.Place, readBack.Place);
        Assert.Equal(ready.Score, readBack.Score);
        Assert.Equal(ready.GoodEnough, readBack.GoodEnough);
        Assert.True(ready.Members.SequenceEqual(readBack.Members), "the members' scores changed in the round trip");
    }
}
