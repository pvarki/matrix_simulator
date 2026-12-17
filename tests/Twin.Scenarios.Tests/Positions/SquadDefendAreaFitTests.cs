using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// Found in the <c>st3-squad</c> replay while implementing backlog 0009 stage D3b (2026-12-06):
/// <list type="bullet">
/// <item>With the threat at an angle to a square area, places as wide as the area's whole extent across reach out of it
/// near the corners: every candidate was dropped and the leader had one place only. At each depth a place is as wide as
/// the area is there (at the place's middle depth), up to 30 m a member.</item>
/// <item>A leader holding a position just outside the area (0008's free margin lets a fighter hold up to 30 m outside)
/// took a new order for the same area as one for an area elsewhere: the whole squad bounded to its centre first. A
/// leader no farther outside than that margin is at the area.</item>
/// </list>
/// The ground is an open field; the reference squad has nine members.
/// </summary>
public class SquadDefendAreaFitTests
{
    private static readonly SquadSpec Reference = SpecSquad.Reference();
    private static readonly Vec2 Centre = new(300, 300);
    private static readonly DefenceArea Square = DefenceArea.Rectangle(Centre - new Vec2(150, 150), Centre + new Vec2(150, 150));

    private static ScenarioRun Ordered(Vec2 at, Vec2 threat, TimeSpan time)
    {
        var sim = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 600, heightMeters: 600).Build())
            .WithSquad(Reference, at)
            .Build();
        sim.Order("rj", new DefendArea(Square, new ObservationSector(threat, 60)));
        return sim.RunFor(time);
    }

    [Fact]
    public void FT1_with_the_threat_at_an_angle_each_depth_has_places_as_wide_as_the_area_there()
    {
        // The square turned 45° to the threat: 424 m across at its middle depth, room for three places of 270 m; 100 m
        // across at 162 m to the front and to the back, room for one place each, as wide as the square is there.
        var threat = new Vec2(1, 1);
        var sim = Ordered(new Vec2(290, 300), threat, TimeSpan.FromSeconds(15));

        var assigned = sim.Events.OfType<SquadDefenceAssigned>().First();
        Assert.NotNull(assigned.Place);
        var places = (assigned.Alternatives ?? []).Select(a => a.Place).Append(assigned.Place).ToList();
        Assert.Equal(5, places.Count);
        Assert.All(places, place =>
        {
            var depth = (place.BackMeters + place.FrontMeters) / 2;
            var across = 2 * ((150 * Math.Sqrt(2)) - Math.Abs(depth)); // the square's width across at that depth
            var expected = Math.Min(270, across);
            Assert.InRange(place.ToMeters - place.FromMeters, expected - 2, expected + 0.01);
        });
    }

    [Fact]
    public void FT2_a_leader_just_outside_the_area_places_the_squad_from_where_it_stands()
    {
        // The squad stands 10 m south of the square, inside the margin a fighter may hold outside its area.
        var sim = Ordered(new Vec2(290, 140), new Vec2(0, 1), TimeSpan.FromSeconds(15));

        var assigned = Assert.Single(sim.Events.OfType<SquadDefenceAssigned>());
        Assert.True(assigned.Time <= 5, $"the squad was placed at {assigned.Time} s, not as soon as the places were estimated");
        Assert.DoesNotContain(sim.Events, e => e is AdvanceEnded);
    }
}
