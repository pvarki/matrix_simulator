using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// A pit at a point of the search's lattice is one spot looked at, not two (backlog 0014, review of PR #73). The search
/// gives the pit its full score first, so the lattice does not look at that point again or count it a second time.
/// <para>
/// The ground of <see cref="DefendPositionPitTests"/>: open and flat, 400 by 100 m, the area x 201 to 241, y 30 to 70,
/// the threat east, blue starting at (160, 50). Without pits blue takes (202, 50), a point of its first lattice. A pit
/// there makes that spot better still, so the search halves its lattice round the same spot as before.
/// </para>
/// </summary>
public class PitSpotsLookedTests
{
    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);
    private static readonly DefenceArea Area = DefenceArea.Rectangle(new Vec2(201, 30), new Vec2(241, 70));
    private static readonly Vec2 Start = new(160, 50);

    private static PositionChosen Chosen(params Vec2[] pits)
    {
        var scenario = Scenario.ForCombat().WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 100).Build())
            .WithFighter("blue", Start, Side.Blue, RulesOfEngagement.HoldFire);
        foreach (var at in pits)
        {
            scenario.WithPit(at, TimeSpan.FromHours(1));
        }

        var sim = scenario.Build();
        sim.Order("blue", new DefendPosition(Area, East));
        sim.RunUntil(s => s.Events.OfType<PositionChosen>().Any(), TimeSpan.FromMinutes(5), "blue chooses its position");
        return sim.Events.OfType<PositionChosen>().Single();
    }

    [Fact]
    public void A_pit_at_a_point_of_the_lattice_counts_once_among_the_spots_looked_at()
    {
        var bare = Chosen();
        Assert.Equal(new Vec2(202, 50), bare.Position);

        var withPit = Chosen(bare.Position);

        Assert.Equal(bare.Position, withPit.Position);
        Assert.NotNull(bare.SpotsLooked);
        Assert.Equal(bare.SpotsLooked, withPit.SpotsLooked);
    }
}
