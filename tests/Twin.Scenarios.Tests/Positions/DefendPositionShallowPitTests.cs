using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// Backlog 0014, stage P2, decided while implementing (2026-12-07): the search looks only at pits worth a look, those
/// that add at least <see cref="MinGain"/> to a score, the least gain that moves a calm fighter (0008). That is about
/// three and a half minutes of digging. It is a cut-off for the effort: every soldier standing idle starts a pit, and
/// looking at shallower ones would take effort from the rest of the search for little.
/// <para>
/// The ground is <see cref="DefendPositionPitTests"/>': open and flat, the area x 201 to 241, y 30 to 70, the threat
/// east, blue from (160, 50). Without pits blue takes (202, 50); the pit lies at (231, 61), off its search grid.
/// </para>
/// </summary>
public class DefendPositionShallowPitTests
{
    /// <summary>The least gain that moves a calm fighter (backlog 0008, <c>DefendPositionImprovement.MinGain</c>).</summary>
    private const double MinGain = 0.03;

    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);
    private static readonly DefenceArea Area = DefenceArea.Rectangle(new Vec2(201, 30), new Vec2(241, 70));
    private static readonly Vec2 Start = new(160, 50);
    private static readonly Vec2 PitAt = new(231, 61);

    private static double Points(TimeSpan dug) => SpecDigging.ScoreWeight * SpecDigging.PitTerm(dug.TotalSeconds);

    /// <summary>blue, with a pit dug for <paramref name="dug"/> at <see cref="PitAt"/> (none if null), chooses its position.</summary>
    private static PositionChosen Choose(TimeSpan? dug)
    {
        var scenario = Scenario.ForCombat().WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 100).Build())
            .WithFighter("blue", Start, Side.Blue, RulesOfEngagement.HoldFire);
        if (dug is { } time)
        {
            scenario.WithPit(PitAt, time);
        }

        var sim = scenario.Build();
        sim.Order("blue", new DefendPosition(Area, East));
        sim.RunUntil(s => s.Events.OfType<PositionChosen>().Any(), TimeSpan.FromSeconds(5), "blue chooses its position");
        return sim.Events.OfType<PositionChosen>().Single();
    }

    [Fact]
    public void A_pit_worth_less_than_the_least_gain_is_not_looked_at()
    {
        var threeMinutes = TimeSpan.FromMinutes(3);
        Assert.True(Points(threeMinutes) < MinGain, $"the ground: a pit dug for three minutes is worth {Points(threeMinutes):0.000}");

        var bare = Choose(null);
        var withPit = Choose(threeMinutes);

        Assert.Equal(bare.Position, withPit.Position);
        Assert.Equal(bare.Score, withPit.Score);
        Assert.Equal(bare.SightLines, withPit.SightLines); // no effort spent on it
    }

    [Fact]
    public void A_pit_worth_the_least_gain_is_looked_at_and_chosen()
    {
        var fiveMinutes = TimeSpan.FromMinutes(5);
        Assert.True(Points(fiveMinutes) >= MinGain, $"the ground: a pit dug for five minutes is worth {Points(fiveMinutes):0.000}");

        var chosen = Choose(fiveMinutes);

        Assert.True(chosen.Position.DistanceTo(PitAt) <= 1e-9, $"blue chose {chosen.Position}, not the pit at {PitAt}");
    }
}
