using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// Pits in the choice of a defensive position (backlog 0014, stage P2). A spot with a pit scores
/// <see cref="SpecDigging.ScoreWeight"/> × the pit's term more: its protection as a share of the most a pit gives
/// (<see cref="SpecDigging.PitTerm"/>), 0.75 for a pit dug for an hour. The term counts in the first choice (0007) and in
/// the calm improvement (0008) alike. A fighter does not find pits by chance: its search looks at the deepest pits in the
/// ground it searches as spots of their own, and the walk ends at the pit's centre.
/// <para>
/// The ground: open and flat, 400 by 100 m. The area is the rectangle x 201 to 241, y 30 to 70; the threat east. blue
/// starts at (160, 50), so the points of its search grid (2 m, from where it stands) have even coordinates, and on this
/// ground every spot is alike but for the walk there: without pits it takes (202, 50), the spot nearest it. A pit at odd
/// coordinates lies √2 m from the nearest grid point, outside the pit's 1 m radius: only a search that looks at pits finds
/// it. Nobody digs (the kit's default): the pits are placed.
/// </para>
/// </summary>
public class DefendPositionPitTests
{
    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);
    private static readonly DefenceArea Area = DefenceArea.Rectangle(new Vec2(201, 30), new Vec2(241, 70));
    private static readonly Vec2 Start = new(160, 50);
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Calm = TimeSpan.FromMinutes(3);

    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan QuarterHour = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan AnHour = TimeSpan.FromHours(1);
    private static readonly TimeSpan TwoHours = TimeSpan.FromHours(2);

    /// <summary>Five metres north of the area, off the grid of a fighter at (202, 50) and 28 m from it: in reach of its calm improvement.</summary>
    private static readonly Vec2 NorthOfArea = new(215, 75);

    private static RasterWorld Flat() => TestMap.Create(widthMeters: 400, heightMeters: 100).Build();

    private static double PitTerm(TimeSpan dug) => SpecDigging.PitTerm(dug.TotalSeconds);

    /// <summary>blue, with the pits placed, is ordered to defend the area and occupies its first position.</summary>
    private static ScenarioRun Defend(params (Vec2 At, TimeSpan Dug)[] pits)
    {
        var scenario = Scenario.ForCombat().WithTerrain(Flat())
            .WithFighter("blue", Start, Side.Blue, RulesOfEngagement.HoldFire);
        foreach (var (at, dug) in pits)
        {
            scenario.WithPit(at, dug);
        }

        var sim = scenario.Build();
        sim.Order("blue", new DefendPosition(Area, East));
        sim.RunUntil(
            s => s.Events.OfType<PositionChosen>().Any() && s.Unit("blue").IsIdle && s.Unit("blue").Posture == Posture.Crouching,
            Timeout, "blue occupies its position");
        return sim;
    }

    private static PositionChosen Chosen(ScenarioRun sim) => sim.Events.OfType<PositionChosen>().Single();

    private static List<PositionImproved> Improvements(ScenarioRun sim) => [.. sim.Events.OfType<PositionImproved>()];

    private static void InPit(ScenarioRun sim, string pitId, Vec2 centre)
    {
        Assert.Equal(pitId, sim.PitOf("blue")?.Id);
        var at = sim.Unit("blue").Position.Xy;
        Assert.True(at.DistanceTo(centre) <= 0.01, $"blue at {at} is not at the centre of its pit {centre}");
    }

    /// <summary>The first choice without pits: (202, 50), the spot nearest blue.</summary>
    private static readonly SharedRun Bare = SharedRun.Start("blue occupies its first position without pits", () => Defend());

    // Criterion 9: a pit adds to the score of its spot, the more the deeper it is.

    [Fact]
    public void DPP1_a_pit_adds_its_weight_times_its_term_to_the_score_of_its_spot()
    {
        var bare = Chosen(Bare.Require());

        var inPit = Chosen(Defend((bare.Position, AnHour)));

        Assert.Equal(0, bare.Score.Pit);
        Assert.Equal(bare.Position, inPit.Position);
        Assert.Equal(PitTerm(AnHour), inPit.Score.Pit, 12); // 0.675 of 0.9
        Assert.Equal(bare.Score.Total + (SpecDigging.ScoreWeight * PitTerm(AnHour)), inPit.Score.Total, 9);
        Assert.Equal(bare.Score with { Total = 0 }, inPit.Score with { Total = 0, Pit = 0 }); // every other term as before
    }

    [Fact]
    public void DPP2_where_every_spot_is_alike_the_fighter_chooses_a_deep_pit_off_its_search_grid_and_stands_in_it()
    {
        var pit = new Vec2(231, 61);
        Assert.True(Chosen(Bare.Require()).Position.DistanceTo(pit) > 20, "the ground: blue would stand near the pit anyway");

        var sim = Defend((pit, AnHour));

        var chosen = Chosen(sim);
        Assert.True(chosen.Position.DistanceTo(pit) <= 1e-9, $"blue chose {chosen.Position}, not the pit at {pit}");
        Assert.Equal(PitTerm(AnHour), chosen.Score.Pit, 12);
        InPit(sim, "pit-1", pit);
    }

    [Fact]
    public void DPP3_of_two_pits_the_fighter_chooses_the_deeper_one_though_it_lies_farther()
    {
        var shallow = new Vec2(211, 51);
        var deep = new Vec2(237, 41);

        var sim = Defend((shallow, TenMinutes), (deep, TwoHours));

        Assert.Equal(PitTerm(TwoHours), Chosen(sim).Score.Pit, 12);
        InPit(sim, "pit-2", deep);
    }

    [Fact]
    public void DPP4_among_more_pits_than_the_search_looks_at_the_fighter_still_finds_the_deepest()
    {
        // Eight shallow pits near blue, more than the five the search looks at, and the deep one made last, farthest off.
        Vec2[] shallow = [new(205, 33), new(205, 39), new(205, 45), new(205, 51), new(205, 57), new(205, 63), new(211, 37), new(211, 47)];
        var deep = new Vec2(237, 61);

        var sim = Defend([.. shallow.Select(at => (at, FiveMinutes)), (deep, TwoHours)]);

        Assert.Equal(PitTerm(TwoHours), Chosen(sim).Score.Pit, 12);
        InPit(sim, "pit-9", deep);
    }

    /// <summary>
    /// A pit dug for a quarter of an hour 5 m north of the area (it adds 0.4 × 0.29, about 0.12), and blue's calm time
    /// after its first position; with <paramref name="ownPit"/>, blue's first spot, (202, 50), has a pit dug for an hour.
    /// </summary>
    private static ScenarioRun NearAShallowPit(bool ownPit)
    {
        (Vec2, TimeSpan)[] pits = ownPit ? [(NorthOfArea, QuarterHour), (Chosen(Bare.Require()).Position, AnHour)] : [(NorthOfArea, QuarterHour)];
        var sim = Defend(pits);
        sim.RunFor(Calm);
        return sim;
    }

    private const string FirstPositionInTheOpen = "blue occupies its first position, a shallow pit north of the area";

    /// <summary><see cref="NearAShallowPit"/> without blue's own pit, in two stages: its first position, then its calm time.</summary>
    private static readonly SharedRun InTheOpen = SharedRun.Start(FirstPositionInTheOpen, () => Defend((NorthOfArea, QuarterHour)))
        .Stage("blue's calm time after its first position", sim => sim.RunFor(Calm));

    [Fact]
    public void DPP5_a_pit_outside_the_area_does_not_draw_the_first_choice()
    {
        var chosen = Chosen(InTheOpen.Require(FirstPositionInTheOpen));

        Assert.Equal(Chosen(Bare.Require()).Position, chosen.Position);
        Assert.Equal(0, chosen.Score.Pit);
    }

    [Fact]
    public void DPP5_in_calm_time_a_fighter_in_the_open_moves_into_a_pit_in_reach()
    {
        var sim = InTheOpen.Require();

        var improved = Improvements(sim);
        Assert.NotEmpty(improved);
        Assert.True(improved[^1].To.DistanceTo(NorthOfArea) <= 1e-9, $"blue's last move went to {improved[^1].To}, not the pit");
        Assert.Equal(PitTerm(QuarterHour), improved[^1].After.Pit, 12);
        InPit(sim, "pit-1", NorthOfArea);
    }

    // Criterion 10: a fighter in a pit is less inclined to move.

    [Fact]
    public void DPP6_a_fighter_in_a_deep_pit_stays_in_it_in_calm_time_where_one_in_the_open_moves()
    {
        var sim = NearAShallowPit(ownPit: true);

        Assert.NotEmpty(Improvements(InTheOpen.Require())); // the same spot without its pit: blue moves (DPP5)
        Assert.Empty(Improvements(sim));
        InPit(sim, "pit-2", Chosen(Bare.Require()).Position);
    }
}
