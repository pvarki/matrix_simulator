using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// The defensive position search works within a fixed effort (backlog 0007, decided 2026-12-03). Scoring every
/// reachable point of the area took 7.7 to 49 s on the real st1 map (criterion 8). Instead the fighter looks the way a
/// soldier does: a few likely spots, checked properly, and the best one it finds wins, not necessarily the best point
/// of the whole area. The effort is counted in sight lines cast, never in wall-clock time, so the choice stays
/// deterministic (ADR 0005). <see cref="PositionChosen"/> records how many spots the fighter looked at and how many
/// sight lines it cast.
/// <para>
/// The large area here is 300 x 300 m, the largest the order accepts, with a bank 0.6 m high running north-south
/// across it. Behind the bank, on the side away from the threat, a fighter lying prone is hidden from a standing
/// attacker 100 or 150 m off and, crouching, still sees over it. Everywhere else the ground is flat and open: a good
/// position exists, but only in a strip of the area.
/// </para>
/// </summary>
public class DefendPositionEffortTests
{
    /// <summary>The most sight lines one choice may cast (<b>[PROPOSAL]</b>, about 50 ms on st1).</summary>
    private const int MaxSightLines = 1500;

    private static readonly CombatRules Rules = SpecShooting.Rules;
    private static readonly Vec2 East = new(1, 0);
    private static readonly ObservationSector Threat = new(East, 40);
    private static readonly Vec2 Start = new(100, 200);
    private static readonly DefenceArea LargeArea = DefenceArea.Rectangle(new Vec2(150, 50), new Vec2(450, 350));

    private static RasterWorld WithBank() => TestMap.Create(widthMeters: 800, heightMeters: 400)
        .WithMound(fromX: 380, fromY: 50, toX: 382, toY: 350, height: 0.6).Build();

    private static Vec3 Ground(RasterWorld world, Vec2 p, double above) => p.WithZ(world.GroundHeight(p.X, p.Y) + above);

    private static PositionChosen Choose(RasterWorld world)
    {
        var sim = Scenario.ForCombat().WithTerrain(world)
            .WithFighter("blue", Start, Side.Blue, RulesOfEngagement.HoldFire)
            .Build();
        sim.Order("blue", new DefendPosition(LargeArea, Threat));
        sim.Step();
        return sim.Events.OfType<PositionChosen>().Single();
    }

    [Fact]
    public void DF1_choosing_a_position_in_the_largest_area_casts_no_more_than_the_effort_cap()
    {
        var chosen = Choose(WithBank());

        Assert.NotNull(chosen.SightLines);
        Assert.InRange(chosen.SightLines!.Value, 1, MaxSightLines);
    }

    [Fact]
    public void DF2_the_position_chosen_event_says_how_many_spots_were_looked_at()
    {
        var chosen = Choose(WithBank());

        Assert.NotNull(chosen.SpotsLooked);
        Assert.True(chosen.SpotsLooked > 1, $"blue looked at {chosen.SpotsLooked} spots");
    }

    [Fact]
    public void DF3_within_the_effort_cap_the_fighter_still_finds_the_cover_behind_the_bank()
    {
        var world = WithBank();
        var position = Choose(world).Position;

        Assert.True(LargeArea.Contains(position), $"{position} is outside the area");
        foreach (var distance in new[] { 100.0, 150.0 })
        {
            var attacker = position + (East * distance);
            Assert.False(
                LineOfSight.Between(world, Ground(world, attacker, SpecShooting.Standing.EyeHeight),
                    Ground(world, position, SpecShooting.Prone.AimHeight), Rules).IsVisible(Rules),
                $"an attacker at {attacker} sees blue prone at {position}");
            Assert.True(
                LineOfSight.Between(world, Ground(world, position, SpecShooting.Crouching.EyeHeight),
                    Ground(world, attacker, SpecShooting.Standing.AimHeight), Rules).IsVisible(Rules),
                $"blue crouching at {position} cannot see {attacker}");
        }
    }

    [Fact]
    public void DF4_the_same_order_on_the_same_map_gives_the_same_choice_and_effort()
    {
        var first = Choose(WithBank());
        var second = Choose(WithBank());

        Assert.Equal(first.Position, second.Position);
        Assert.Equal(first.Score, second.Score);
        Assert.Equal(first.SpotsLooked, second.SpotsLooked);
        Assert.Equal(first.SightLines, second.SightLines);
        Assert.True(first.Alternatives.SequenceEqual(second.Alternatives));
    }
}
