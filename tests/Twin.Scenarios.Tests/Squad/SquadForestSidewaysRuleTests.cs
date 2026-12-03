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
/// The sideways rule of backlog 0004 (decided with the product owner 2026-11-19; PR 24 review): no member's slot is put
/// outside the forest sideways, permit or not. Without a permit the forest edge already stops a member
/// (<see cref="SquadForestPermitEdgeCaseTests.A_member_does_not_leave_the_forest_sideways_and_does_not_ask"/> guards
/// that), so the rule only shows once the squad holds a forest-edge permit, which covers every crossing for the rest of
/// the order. Here the squad keeps its wedge throughout: it leaves the first forest forward on a permit and walks into a
/// band of forest with bog on both sides; the wedge's arms would reach the bog, and the permit would cover them.
/// </summary>
public class SquadForestSidewaysRuleTests
{
    private static readonly TimeSpan HalfAnHour = TimeSpan.FromMinutes(30);
    private const double BandStartX = 130;

    [Fact]
    public void A_wedge_holding_the_squads_permit_narrows_to_a_forest_band_instead_of_leaving_it_sideways()
    {
        // Forest west of x = 100, open land to x = 130, then a band of forest 40 m wide (y 80–120) with bog on both
        // sides. The wedge's arms reach 4 wedge steps (28 m) to each side of rj at y = 101, beyond the band.
        var world = TestMap.Create(widthMeters: 500, heightMeters: 200, fill: TerrainClass.Bog)
            .Fill(TerrainClass.Forest, 0, 0, 100, 200)
            .Fill(TerrainClass.Open, 100, 0, BandStartX, 200)
            .Fill(TerrainClass.Forest, BandStartX, 80, 500, 120).Build();
        var start = new Vec2(40, 101);
        var b = new Vec2(450, 101);
        var corridor = new Corridor([start, b], 120, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: []);
        var sim = Scenario.ForSquad()
            .WithTerrain(world)
            .WithSquad(SpecSquad.Reference() with { Formation = SquadFormation.Wedge }, start)
            .WithLeader(LeaderAnswer.Grant, after: TimeSpan.FromSeconds(20), permitRadiusMeters: 10)
            .WithPermissionRules(threshold: SpecV01.PermissionThreshold, timeout: TimeSpan.FromSeconds(60))
            .Build()
            .Order("rj", new MoveThroughCorridor(corridor));

        // A member coming off the open land may reach the bog beside the band without ever being in the band; that is not
        // leaving the forest. Once a member has been in the band, every point outside it is bog: being there means it left
        // the band sideways.
        bool InBand(Vec2 p) => p.X >= BandStartX && ((IWorldQuery)world).ClassAt(p.X, p.Y) == TerrainClass.Forest;
        var entered = new SortedSet<string>(StringComparer.Ordinal);
        var outside = new SortedSet<string>(StringComparer.Ordinal);
        sim.RunUntil(s =>
        {
            foreach (var member in SpecSquad.Reference().Members)
            {
                var at = s.Unit(member.UnitId).Position.Xy;
                if (InBand(at))
                {
                    entered.Add(member.UnitId);
                }
                else if (entered.Contains(member.UnitId) && at.X >= BandStartX)
                {
                    outside.Add($"{member.UnitId} at {at}");
                }
            }

            return s.Unit("rj").Position.Xy.DistanceTo(b) < 0.5;
        }, HalfAnHour, "rj at B");
        sim.RunFor(TimeSpan.FromMinutes(2)); // the members close up on rj

        Assert.Contains(sim.Squad("r1").Permits, p => p.BoundaryId == HardBoundary.ForestEdgeId); // precondition: the permit
        Assert.True(outside.Count == 0, "no member should leave the band sideways: " + string.Join("; ", outside.Take(5)));
        Assert.All(SpecSquad.Reference().Members, m => Assert.True(InBand(sim.Unit(m.UnitId).Position.Xy),
            $"{m.UnitId} should end in the band, but is at {sim.Unit(m.UnitId).Position.Xy}"));
    }
}
