using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// A fighter improving its position in calm time stands up for a long move (backlog 0008, decided 2026-12-03): when the
/// way to the better spot is at least <see cref="StandUpMeters"/>, it walks upright, which is faster, and crouches again
/// on arrival. Improving happens only while it knows of no enemy, so it is never upright in sight of one by this rule.
/// The ground is DefendPositionImprovementTests DI1's: open field, the area a 20 m circle at (200, 100), the threat east,
/// a forest from y = 135 northward with its east edge at x = 225.
/// </summary>
public class DefendPositionCalmMoveTests
{
    /// <summary>A calm move at least this long is walked upright (<b>[PROPOSAL]</b>).</summary>
    private const double StandUpMeters = 10;

    [Fact]
    public void DC1_a_long_calm_move_is_walked_upright_and_the_fighter_crouches_on_arrival()
    {
        var world = TestMap.Create(widthMeters: 500, heightMeters: 300)
            .Fill(TerrainClass.Forest, fromX: 150, fromY: 135, toX: 225, toY: 300).Build();
        var sim = Scenario.ForCombat().WithTerrain(world)
            .WithFighter("blue", new Vec2(160, 100), Side.Blue, RulesOfEngagement.HoldFire)
            .Build();
        sim.Order("blue", new DefendPosition(DefenceArea.Circle(new Vec2(200, 100), radiusMeters: 20), new ObservationSector(new Vec2(1, 0), 40)));

        // Step until the first long improvement move, then watch the walk.
        PositionImproved? move = null;
        sim.RunUntil(
            s => (move = s.Events.OfType<PositionImproved>().FirstOrDefault(e => e.From.DistanceTo(e.To) >= StandUpMeters)) is not null,
            TimeSpan.FromMinutes(3), "blue makes a long improvement move");
        var postures = new List<Posture>();
        sim.RunUntil(
            s =>
            {
                if (s.Unit("blue").Activity == UnitActivity.Moving)
                {
                    postures.Add(s.Unit("blue").Posture);
                }

                return s.Unit("blue").IsIdle && s.Unit("blue").Position.Xy.DistanceTo(move!.To) < 0.01 &&
                       s.Unit("blue").Posture == Posture.Crouching;
            },
            TimeSpan.FromMinutes(3), "blue arrives and crouches");

        Assert.NotEmpty(postures);
        Assert.All(postures, p => Assert.Equal(Posture.Standing, p));
    }
}
