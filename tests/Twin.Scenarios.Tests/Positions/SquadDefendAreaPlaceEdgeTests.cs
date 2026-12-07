using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// The squad leader's choice of a place (backlog 0009, stage D3) for threat directions other than north and for a round
/// area (added after the review of D3). The places are bands across the threat direction, whatever it is; every member
/// chooses its position in the chosen place, inside the ordered area. The ground is an open field; the reference squad
/// (nine members) needs a place 270 m wide (30 m per member, stage D3b) and 100 m deep.
/// </summary>
public class SquadDefendAreaPlaceEdgeTests
{
    private static readonly SquadSpec Reference = SpecSquad.Reference();
    private static readonly Vec2 Centre = new(300, 300);

    private static ScenarioRun Ordered(DefenceArea area, Vec2 threat)
    {
        var sim = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 600, heightMeters: 600).Build())
            .WithSquad(Reference, new Vec2(290, 300))
            .Build();
        sim.Order("rj", new DefendArea(area, new ObservationSector(threat, 60)));
        return sim.RunFor(TimeSpan.FromSeconds(15));
    }

    private static void AssertEveryMemberChoseInThePlace(ScenarioRun sim, DefenceArea area, Vec2 threat)
    {
        var assigned = Assert.Single(sim.Events.OfType<SquadDefenceAssigned>());
        Assert.NotNull(assigned.Place);
        Assert.All(Reference.Members, m =>
        {
            var chosen = sim.Events.OfType<PositionChosen>().First(e => e.AgentId == m.UnitId).Position;
            var across = SpecDefence.Across(chosen, Centre, threat);
            var along = SpecDefence.Along(chosen, Centre, threat);
            Assert.True(area.Contains(chosen), $"{m.UnitId} chose {chosen}, outside the area");
            Assert.True(across >= assigned.Place.FromMeters - 0.01 && across <= assigned.Place.ToMeters + 0.01,
                $"{m.UnitId} chose {chosen}, {across:0.0} m across: outside the place {assigned.Place}");
            Assert.True(along >= assigned.Place.BackMeters - 0.01 && along <= assigned.Place.FrontMeters + 0.01,
                $"{m.UnitId} chose {chosen}, {along:0.0} m along: outside the place {assigned.Place}");
        });
    }

    [Fact]
    public void PE1_with_the_threat_to_the_east_the_places_lie_across_the_east_direction()
    {
        var area = DefenceArea.Rectangle(new Vec2(150, 150), new Vec2(450, 450));
        var east = new Vec2(1, 0);

        var sim = Ordered(area, east);

        var assigned = Assert.Single(sim.Events.OfType<SquadDefenceAssigned>());
        Assert.NotNull(assigned.Place);
        Assert.Equal(8, assigned.Alternatives?.Count);
        Assert.Equal(270, assigned.Place.ToMeters - assigned.Place.FromMeters, precision: 6);
        Assert.Equal(100, assigned.Place.FrontMeters - assigned.Place.BackMeters, precision: 6);
        AssertEveryMemberChoseInThePlace(sim, area, east);
    }

    [Fact]
    public void PE2_in_a_large_circle_with_the_threat_to_the_north_east_every_member_chooses_in_the_place_and_the_area()
    {
        var area = DefenceArea.Circle(Centre, radiusMeters: 150);
        var northEast = new Vec2(1, 1);

        var sim = Ordered(area, northEast);

        // Every candidate lies in the circle (stage D3b): its middle line at its middle depth, from the middle of the
        // leftmost member's share to that of the rightmost.
        var assigned = Assert.Single(sim.Events.OfType<SquadDefenceAssigned>());
        Assert.NotNull(assigned.Place);
        var forward = northEast.Normalized();
        var left = SpecDefence.Left(northEast);
        Assert.All((assigned.Alternatives ?? []).Select(a => a.Place).Append(assigned.Place), place =>
        {
            var share = (place.ToMeters - place.FromMeters) / Reference.Members.Count;
            var depth = (place.BackMeters + place.FrontMeters) / 2;
            foreach (var across in new[] { place.FromMeters + (share / 2), place.ToMeters - (share / 2) })
            {
                var point = Centre + (left * across) + (forward * depth);
                Assert.True(area.Contains(point), $"the place {place} reaches outside the circle at {point}");
            }
        });
        AssertEveryMemberChoseInThePlace(sim, area, northEast);
    }

    [Fact]
    public void PE3_on_an_open_field_the_leader_takes_the_place_nearest_to_where_it_stands_among_equals()
    {
        // The leader stands at (290, 300), 10 m left (west) of the centre: of nine places on flat open ground, the three
        // across the middle band are estimated alike and best; the one nearest the leader is the left one (its centre
        // 15 m left of the area's centre).
        var area = DefenceArea.Rectangle(new Vec2(150, 150), new Vec2(450, 450));
        var sim = Ordered(area, new Vec2(0, 1));

        var assigned = Assert.Single(sim.Events.OfType<SquadDefenceAssigned>());
        Assert.NotNull(assigned.Place);
        Assert.NotNull(assigned.Estimate);
        Assert.NotNull(assigned.Alternatives);
        Assert.All(assigned.Alternatives, other => Assert.True(other.Score.Total <= assigned.Estimate.Total));
        Assert.Equal(new DefencePlace(FromMeters: -120, ToMeters: 150, BackMeters: -50, FrontMeters: 50), assigned.Place);
    }
}
