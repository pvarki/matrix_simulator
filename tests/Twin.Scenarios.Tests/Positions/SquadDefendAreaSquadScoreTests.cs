using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// The squad takes a good position as a squad (backlog 0009, stage D3b, decided 2026-12-06). The leader still chooses
/// only the place and the slices; the fighters choose their own spots.
/// <list type="bullet">
/// <item>Every candidate place lies in the area: each slice's centre line at the place's middle depth.</item>
/// <item>A member with no field of fire in its slice walks into its slice, then holds and keeps looking.</item>
/// <item>The squad's score is led by sight: <c>total = 0.5 x combined + sight</c>; a member outside the place scores 0.</item>
/// <item>Spacing follows the area: a place is 30 m wide per member (no wider than the area, no narrower than 5 m per member).</item>
/// </list>
/// The ground is an open field unless a test says otherwise; the reference squad has nine members.
/// </summary>
public class SquadDefendAreaSquadScoreTests
{
    private static readonly SquadSpec Reference = SpecSquad.Reference();
    private static readonly Vec2 North = new(0, 1);
    private static readonly TimeSpan Calm = TimeSpan.FromMinutes(3);

    private static ScenarioRun Ordered(RasterWorld world, Vec2 at, DefenceArea area, Vec2 threat)
    {
        var sim = Scenario.ForSquad().WithTerrain(world).WithSquad(Reference, at).Build();
        sim.Order("rj", new DefendArea(area, new ObservationSector(threat, 60)));
        return sim;
    }

    private static RasterWorld Open() => TestMap.Create(widthMeters: 600, heightMeters: 600).Build();

    // Each scenario below is run once for every fact that only reads it (they must not order, step or run it on).

    /// <summary>The squad in a 300 m square with the threat to the north-east, after 15 s.</summary>
    private static readonly SharedRun AtAnAngle = SharedRun.Start("the squad in the 300 m square, the threat to the north-east, 15 s on", () =>
        Ordered(Open(), new Vec2(290, 300), Square(new Vec2(300, 300), 150), new Vec2(1, 1)).RunFor(TimeSpan.FromSeconds(15)));

    /// <summary>The squad in a circle of 50 m on an open field, the threat to the north, after three calm minutes.</summary>
    private static readonly SharedRun OpenCircle = SharedRun.Start("the squad in the 50 m circle, three calm minutes on", () =>
        Ordered(Open(), new Vec2(150, 150), DefenceArea.Circle(new Vec2(162, 150), 50), North).RunFor(Calm));

    private static readonly SharedRun InWideSquare = SharedRun.Start("the squad in the 300 m square, three calm minutes on", () => InNewSquare(150));
    private static readonly SharedRun InNarrowSquare = SharedRun.Start("the squad in the 100 m square, three calm minutes on", () => InNewSquare(50));

    /// <summary>The squad in a square of <paramref name="half"/> metres either side of (300, 300), the threat to the north, after three calm minutes.</summary>
    private static ScenarioRun InNewSquare(double half) =>
        Ordered(Open(), new Vec2(290, 300), Square(new Vec2(300, 300), half), North).RunFor(Calm);

    /// <summary>The shared run of <see cref="InNewSquare"/> for the 300 m (half 150) or the 100 m (half 50) square.</summary>
    private static ScenarioRun InSquare(double half) => half switch
    {
        150 => InWideSquare.Require(),
        50 => InNarrowSquare.Require(),
        _ => throw new ArgumentOutOfRangeException(nameof(half), half, "only the 300 m and the 100 m square are shared"),
    };

    private static DefenceArea Square(Vec2 centre, double half) =>
        DefenceArea.Rectangle(centre - new Vec2(half, half), centre + new Vec2(half, half));

    // ---------------------------------------------------------------- SB1: every candidate place lies in the area

    [Fact]
    public void SB1_with_the_threat_at_an_angle_to_a_square_every_candidate_place_lies_in_the_area()
    {
        var centre = new Vec2(300, 300);
        var area = Square(centre, 150);
        var threat = new Vec2(1, 1);
        var sim = AtAnAngle.Require();

        var assigned = sim.Events.OfType<SquadDefenceAssigned>().First();
        Assert.NotNull(assigned.Place);
        var forward = threat.Normalized();
        var left = SpecDefence.Left(threat);
        var places = (assigned.Alternatives ?? []).Select(a => a.Place).Append(assigned.Place).ToList();
        Assert.All(places, place =>
        {
            // The middle line at the place's middle depth, from the middle of its leftmost member's share to that of its rightmost.
            var share = (place.ToMeters - place.FromMeters) / Reference.Members.Count;
            var depth = (place.BackMeters + place.FrontMeters) / 2;
            foreach (var across in new[] { place.FromMeters + (share / 2), place.ToMeters - (share / 2) })
            {
                var point = centre + (left * across) + (forward * depth);
                Assert.True(area.Contains(point), $"the place {place} reaches outside the area at {point}");
            }
        });
    }

    [Fact]
    public void SB1_with_the_threat_at_an_angle_every_member_chooses_a_position_in_the_place()
    {
        var centre = new Vec2(300, 300);
        var area = Square(centre, 150);
        var threat = new Vec2(1, 1);
        var sim = AtAnAngle.Require();

        Assert.DoesNotContain(sim.Events, e => e is PositionNotFound);
        var place = sim.Events.OfType<SquadDefenceAssigned>().First().Place;
        Assert.NotNull(place);
        Assert.All(Reference.Members, m =>
        {
            var chosen = sim.Events.OfType<PositionChosen>().First(e => e.AgentId == m.UnitId).Position;
            var across = SpecDefence.Across(chosen, centre, threat);
            var along = SpecDefence.Along(chosen, centre, threat);
            Assert.True(area.Contains(chosen), $"{m.UnitId} chose {chosen}, outside the area");
            Assert.InRange(across, place.FromMeters - 0.01, place.ToMeters + 0.01);
            Assert.InRange(along, place.BackMeters - 0.01, place.FrontMeters + 0.01);
        });
    }

    // ---------------------------------------------------------------- SB2: a member with no field of fire walks into its slice

    /// <summary>
    /// The ground of <see cref="SquadDefendAreaKeepLookingTests"/> KL1: the strip x 150 to 250, y 140 to 160, the threat
    /// to the north, a wall just north of the support team's slice (x 217 to 250) and well past it. The support team
    /// starts at x 168 to 174, outside its slice.
    /// </summary>
    [Fact]
    public void SB2_a_member_with_no_field_of_fire_in_its_slice_walks_into_its_slice_before_it_looks_elsewhere()
    {
        var world = TestMap.Create(widthMeters: 400, heightMeters: 400)
            .Fill(TerrainClass.Building, fromX: 205, fromY: 165, toX: 290, toY: 167).Build();
        var area = DefenceArea.Rectangle(new Vec2(150, 140), new Vec2(250, 160));
        var sim = Ordered(world, new Vec2(150, 150), area, North).RunFor(Calm);

        var slice = sim.Events.OfType<SquadDefenceAssigned>().Single().Slices.Single(s => s.Team == SpecSquad.SupportTeam);
        var support = Reference.Members.Where(m => m.Team == SpecSquad.SupportTeam).Select(m => m.UnitId).ToList();
        Assert.All(support, id =>
        {
            var notFound = sim.Events.OfType<PositionNotFound>().Single(e => e.AgentId == id);
            var firstLook = sim.Events.OfType<PositionImproved>().FirstOrDefault(e => e.AgentId == id)?.Time ?? double.PositiveInfinity;
            var inSlice = sim.Events.OfType<AgentMoved>().Where(e => e.AgentId == id && e.Time > notFound.Time && e.Time < firstLook)
                .Any(e => SpecDefence.Across(e.Position.Xy, new Vec2(200, 150), North) <= slice.ToMeters + 0.01 &&
                          SpecDefence.Across(e.Position.Xy, new Vec2(200, 150), North) >= slice.FromMeters - 0.01);
            Assert.True(inSlice, $"{id} never stood in its slice ({slice.FromMeters:0} to {slice.ToMeters:0} m) before it looked elsewhere");
        });
    }

    // ---------------------------------------------------------------- SB3: the squad's score is led by sight

    [Fact]
    public void SB3_the_total_is_half_the_combined_score_plus_the_squads_sight()
    {
        var sim = OpenCircle.Require();

        var assigned = sim.Events.OfType<SquadDefenceAssigned>().Single();
        var ready = Assert.Single(sim.Events.OfType<SquadDefenceReady>());
        Assert.NotNull(assigned.Estimate);
        Assert.Equal((0.5 * assigned.Estimate.Combined) + assigned.Estimate.Sight, assigned.Estimate.Total, precision: 9);
        Assert.Equal((0.5 * ready.Score.Combined) + ready.Score.Sight, ready.Score.Total, precision: 9);
    }

    [Fact]
    public void SB3_on_an_open_field_every_point_of_the_threat_sector_is_covered()
    {
        var sim = OpenCircle.Require();

        var ready = Assert.Single(sim.Events.OfType<SquadDefenceReady>());
        Assert.Equal(1, ready.Score.Sight, precision: 9);
        Assert.True(ready.GoodEnough);
    }

    [Fact]
    public void SB3_a_member_outside_the_place_scores_nothing_and_sees_nothing()
    {
        // The squad of four of SquadDefendAreaPlaceTests PL4 in the strip x 150 to 450: places of 120 m. The east one
        // (x 330 to 450) is cut off by a river and estimated best; nobody gets there. The same ground as PL4.
        var squad = new SquadSpec("r4", [SpecSquad.CommandTeam, SpecSquad.SupportTeam],
        [
            SpecSquad.Member("rj", SquadRole.SquadLeader, SpecSquad.CommandTeam, SpecSquad.Experienced),
            SpecSquad.Member("j1", SquadRole.Rifleman, SpecSquad.CommandTeam, SpecSquad.Experienced),
            SpecSquad.Member("vj", SquadRole.SecondInCommand, SpecSquad.SupportTeam, SpecSquad.Experienced),
            SpecSquad.Member("kk", SquadRole.MachineGunner, SpecSquad.SupportTeam, SpecSquad.Experienced),
        ]);
        var world = TestMap.Create(widthMeters: 600, heightMeters: 600)
            .Fill(TerrainClass.Water, fromX: 326, fromY: 0, toX: 330, toY: 600)
            .Fill(TerrainClass.Building, fromX: 140, fromY: 285, toX: 235, toY: 290)
            .Fill(TerrainClass.Building, fromX: 240, fromY: 230, toX: 322, toY: 233)
            .Fill(TerrainClass.Building, fromX: 240, fromY: 278, toX: 322, toY: 281)
            .Build();
        var sim = Scenario.ForSquad().WithTerrain(world).WithSquad(squad, new Vec2(170, 250)).Build();
        sim.Order("rj", new DefendArea(DefenceArea.Rectangle(new Vec2(150, 200), new Vec2(450, 300)), new ObservationSector(North, 60)));
        sim.RunFor(Calm);

        var first = sim.Events.OfType<SquadDefenceReady>().First();
        Assert.Equal(new DefencePlace(FromMeters: -150, ToMeters: -30, BackMeters: -50, FrontMeters: 50), first.Place);
        Assert.All(first.Members, m =>
        {
            Assert.Equal(0, m.Score);
            Assert.Equal(0, m.Sight);
        });
        Assert.Equal(0, first.Score.Total);
        Assert.False(first.GoodEnough);
    }

    // ---------------------------------------------------------------- SB4: spacing follows the area

    [Theory]
    [InlineData(150, 270)] // a 300 m square: 30 m for each of nine members
    [InlineData(50, 100)] // a 100 m square: the whole width of the area
    public void SB4_a_place_is_thirty_metres_wide_per_member_but_no_wider_than_the_area(double half, double width)
    {
        var centre = new Vec2(300, 300);
        var sim = InSquare(half);

        var place = sim.Events.OfType<SquadDefenceAssigned>().First().Place;
        Assert.NotNull(place);
        Assert.Equal(width, place.ToMeters - place.FromMeters, precision: 6);
    }

    [Fact]
    public void SB4_in_a_larger_area_the_members_stand_further_apart()
    {
        double MeanGap(double half)
        {
            var centre = new Vec2(300, 300);
            var sim = InSquare(half);
            var across = Reference.Members.Select(m => SpecDefence.Across(sim.Unit(m.UnitId).Position.Xy, centre, North)).Order().ToList();
            return across.Zip(across.Skip(1), (a, b) => b - a).Average();
        }

        var wide = MeanGap(150);
        var narrow = MeanGap(50);
        Assert.True(wide >= 20, $"in a 300 m square the members stand {wide:0.0} m apart on average");
        Assert.True(narrow <= 15, $"in a 100 m square the members stand {narrow:0.0} m apart on average");
    }
}
