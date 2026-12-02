using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// Cover from threats at different distances (backlog 0006, found with the st3-defend demo): a position hidden from
/// attackers 100 m and 150 m off may be in plain view of one 250 m off on higher ground. The threat sector is judged at
/// 50, 100, 150, 200, 250 and 300 m, so the fighter does not take such a trap when a position hidden at every
/// distance is in the area.
/// <para>
/// The ground: a 0.5 m rise runs north–south at x = 300 and a 3 m plateau starts at x = 480, east of the area. A prone
/// fighter close behind the rise is hidden from everyone. One farther behind it is hidden from attackers on the flat,
/// but not from one standing on the plateau, whose sight line comes down more steeply. The test checks that both kinds of
/// point exist in the area before it checks the choice, so it fails with that message, not a puzzling one, if the
/// terrain is changed.
/// </para>
/// </summary>
public class DefendPositionDistanceTests
{
    private static readonly CombatRules Rules = SpecShooting.Rules;
    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);
    private static readonly DefenceArea Area = DefenceArea.Rectangle(new Vec2(270, 30), new Vec2(299, 70));
    private static readonly Vec2 AreaCentre = new(284.5, 50);
    private static readonly double[] Distances = [50, 100, 150, 200, 250, 300];

    private static RasterWorld World() => TestMap.Create(widthMeters: 700, heightMeters: 100)
        .WithMound(fromX: 300, fromY: 0, toX: 302, toY: 100, height: 0.5)
        .WithMound(fromX: 480, fromY: 0, toX: 700, toY: 100, height: 3)
        .Build();

    private static Vec3 Ground(RasterWorld world, Vec2 p, double above) => p.WithZ(world.GroundHeight(p.X, p.Y) + above);

    private static bool ExposedProneAt(RasterWorld world, Vec2 point, double distance) => LineOfSight.Between(world,
        Ground(world, AreaCentre + new Vec2(distance, 0), SpecShooting.Standing.EyeHeight),
        Ground(world, point, SpecShooting.Prone.AimHeight), Rules).IsVisible(Rules);

    private static bool SeesCrouching(RasterWorld world, Vec2 point, double distance) => LineOfSight.Between(world,
        Ground(world, point, SpecShooting.Crouching.EyeHeight),
        Ground(world, AreaCentre + new Vec2(distance, 0), SpecShooting.Standing.AimHeight), Rules).IsVisible(Rules);

    private static IEnumerable<Vec2> AreaPoints()
    {
        for (var x = 270.0; x <= 299; x += 1)
        {
            for (var y = 30.0; y <= 70; y += 2)
            {
                yield return new Vec2(x, y);
            }
        }
    }

    [Fact]
    public void DD1_prefers_a_position_hidden_from_every_distance_over_one_hidden_only_from_the_near_ones()
    {
        var world = World();
        var hiddenEverywhere = AreaPoints().Where(p => Distances.All(d => !ExposedProneAt(world, p, d))).ToList();
        var trapped = AreaPoints()
            .Where(p => !ExposedProneAt(world, p, 100) && !ExposedProneAt(world, p, 150) && Distances.Any(d => ExposedProneAt(world, p, d)))
            .ToList();
        Assert.NotEmpty(hiddenEverywhere); // precondition: the area holds a position hidden from every distance
        Assert.NotEmpty(trapped);          // precondition: and one that is hidden at 100 m and 150 m only

        var sim = Scenario.ForCombat().WithTerrain(world)
            .WithFighter("blue", new Vec2(200, 50), Side.Blue, RulesOfEngagement.HoldFire).Build();
        sim.Order("blue", new DefendPosition(Area, East));
        sim.RunUntil(s => s.Events.OfType<PositionChosen>().Any() && s.Unit("blue").IsIdle && s.Unit("blue").Posture == Posture.Crouching,
            TimeSpan.FromMinutes(5), "blue occupies its position");

        var position = sim.Unit("blue").Position.Xy;
        foreach (var distance in Distances)
        {
            Assert.False(ExposedProneAt(world, position, distance), $"an attacker {distance} m off sees blue prone at {position}");
        }

        // Field of fire: the plateau's near edge hides a target standing on it from a crouching eye, so only the targets
        // on the flat (up to 200 m) must be seen.
        foreach (var distance in Distances.Where(d => d <= 200))
        {
            Assert.True(SeesCrouching(world, position, distance), $"blue crouching at {position} cannot see a target {distance} m off");
        }
    }
}
