using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// The posture of a fighter that holds a defensive position (backlog 0007), a question from review: it crouches on
/// arrival; when fire forces it prone and the fire stops, does it return to crouching?
/// </summary>
public class DefendPositionPostureTests
{
    private static readonly ObservationSector East = new(new Vec2(1, 0), 40);
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    [Fact]
    public void DP_posture_a_fighter_pressed_prone_in_its_position_crouches_again_when_the_fire_stops()
    {
        var start = new Vec2(100, 50);
        var rifle = SpecSuppression.NeverHits(SpecShooting.Rifle);
        var sim = Scenario.ForCombat()
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 100).Build())
            .WithFighter("blue", start, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", start + new Vec2(100, 0), Side.Red, RulesOfEngagement.HoldFire, rifle)
            .Build();
        sim.Order("blue", new DefendPosition(DefenceArea.Circle(start, radiusMeters: 1), East));
        sim.RunUntil(s => s.Unit("blue").IsIdle && s.Unit("blue").Posture == Posture.Crouching, Timeout, "blue occupies its position");

        sim.Order("red", new FireAt("blue"));
        sim.RunUntil(s => s.Unit("blue").Posture == Posture.Prone, Timeout, "fire presses blue prone");
        sim.Order("red", new CeaseFire());

        sim.RunUntil(s => s.Unit("blue").Posture == Posture.Crouching, Timeout, "blue crouches again after the fire stops");
        sim.Unit("blue").Should().BeAt(start);
    }
}
