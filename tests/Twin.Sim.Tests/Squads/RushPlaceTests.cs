using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Systems;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Sim.Tests.Squads;

/// <summary>
/// Where a rush of a bound under fire ends (backlog 0006 A4, BF2a): on the member's way, within 1–3 s of running (a rush
/// of 3–5 s less getting up and lying down), or 2 m to either side; scored by 0005's cover, concealment and height against
/// the enemies it knows of, where it believes them to be.
/// <para>
/// The layout: open flat ground 200 m × 200 m. The member lies at (150, 100) with its way due west to (100, 100), so its
/// rush places lie 3.25–9.75 m along it (running at 2.5 × 1.3 m/s). Mounds 3 m high rise 5–9 m west of the places and
/// 5–11 m off the way: one north of it, one south. They do not reach the places: every place lies on level ground.
/// </para>
/// </summary>
public class RushPlaceTests
{
    private static readonly Vec2 Start = new(150, 100);
    private static readonly Vec2 End = new(100, 100);

    /// <summary>An enemy north-west: the north mound hides the places north of the way from it.</summary>
    private static readonly Vec2 NorthWest = new(20, 140);

    /// <summary>An enemy south-west: the south mound hides the places south of the way from it.</summary>
    private static readonly Vec2 SouthWest = new(20, 60);

    /// <summary>An enemy south, in sight of the places past the mounds.</summary>
    private static readonly Vec2 South = new(150, 20);

    private static (Simulation Simulation, IWorldQuery World, Units.Unit Unit) Layout(params (string Id, Vec2 TrulyAt)[] enemies)
    {
        var map = TestMap.Create(widthMeters: 200, heightMeters: 200)
            .WithMound(131, 105, 135, 111, 3)
            .WithMound(131, 89, 135, 95, 3);
        var scenario = Scenario.ForSquadSpotting().WithTerrain(map.Build())
            .WithFighter("b1", Start, Side.Blue, RulesOfEngagement.HoldFire);
        foreach (var (id, at) in enemies)
        {
            scenario.WithFighter(id, at, Side.Red, RulesOfEngagement.HoldFire);
        }

        var simulation = scenario.Build().Simulation;
        return (simulation, (IWorldQuery)simulation.Terrain, simulation.GetUnit("b1"));
    }

    /// <summary>The member believes <paramref name="enemyId"/> at <paramref name="at"/>: a contact reported to it, exact.</summary>
    private static void Believe(Units.Unit unit, string enemyId, Vec2 at) =>
        unit.Belief.SetContact(new Contact(enemyId, at, 0, ContactSource.Reported, 0));

    private static bool HiddenFrom(Simulation simulation, IWorldQuery world, Vec2 enemy, Vec2 place)
    {
        var rules = simulation.Config.Combat;
        var eye = enemy.WithZ(world.GroundHeight(enemy.X, enemy.Y) + rules.Standing.EyeHeight);
        var aim = place.WithZ(world.GroundHeight(place.X, place.Y) + rules.Prone.AimHeight);
        return !LineOfSight.Between(world, eye, aim, rules).IsVisible(rules);
    }

    [Fact]
    public void The_place_is_taken_from_where_the_member_believes_the_enemy_is_not_where_it_is()
    {
        // red-1 is believed north-west but lies south-west; red-2 is south, as believed.
        var (simulation, world, unit) = Layout(("red-1", SouthWest), ("red-2", South));
        Believe(unit, "red-1", NorthWest);
        Believe(unit, "red-2", South);

        var (route, stop) = BoundRushes.Plan(simulation, world, unit, [Start, End]);

        var place = route[stop];
        Assert.True(HiddenFrom(simulation, world, NorthWest, place), $"the rush place {place} is in sight of where red-1 is believed");
        Assert.True(place.Y > Start.Y, $"the rush place {place} lies south of the way, behind the mound that hides it from red-1's true place");
    }

    [Fact]
    public void A_place_from_which_the_member_sees_a_known_enemy_wins_over_one_that_hides_it_from_every_enemy()
    {
        // Only red-1 is known, north-west: the places the north mound hides see no enemy, so they do not count.
        var (simulation, world, unit) = Layout(("red-1", NorthWest));
        Believe(unit, "red-1", NorthWest);

        var (route, stop) = BoundRushes.Plan(simulation, world, unit, [Start, End]);

        Assert.False(HiddenFrom(simulation, world, NorthWest, route[stop]), $"the rush place {route[stop]} cannot cover the next rush");
    }

    [Fact]
    public void With_no_enemy_known_the_rush_goes_as_far_as_it_may()
    {
        var (simulation, world, unit) = Layout();
        var rules = simulation.Config;
        var running = rules.SquadDoctrine.Advance.RushMaxSeconds - (2 * rules.Combat.PostureChangeSeconds);
        var reach = running * rules.SquadDoctrine.Advance.RushSpeedFactor * unit.Profile!.SegmentSpeed(world, Start, End);

        var (route, stop) = BoundRushes.Plan(simulation, world, unit, [Start, End]);

        Assert.Equal(Start.X - reach, route[stop].X, precision: 6);
        Assert.Equal(Start.Y, route[stop].Y, precision: 6);
        Assert.Equal(End, route[^1]);
    }

    [Fact]
    public void When_its_spot_is_within_reach_the_rush_goes_there()
    {
        var (simulation, world, unit) = Layout(("red-1", South));
        Believe(unit, "red-1", South);
        var spot = new Vec2(145, 100);

        var (route, stop) = BoundRushes.Plan(simulation, world, unit, [Start, spot]);

        Assert.Equal([Start, spot], route);
        Assert.Equal(1, stop);
    }
}
