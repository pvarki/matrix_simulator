using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// A squad in its defensive positions ordered to defend another area (backlog 0009, found in the <c>st3-forest</c> demo,
/// 2026-12-06). Its members crouch in their positions. Knowing of no enemy, the squad leaves them upright and walks to
/// the new area in formation, as a member walks to its position upright (stage D3). Crouching, it crept: in forest
/// it took 13 minutes for 150 m, the leader waiting for the squad to close up again and again.
/// The ground is an open field; the reference squad has nine members.
/// </summary>
public class SquadDefendAreaMoveOnTests
{
    private static readonly SquadSpec Reference = SpecSquad.Reference();
    private static readonly ObservationSector North = new(new Vec2(0, 1), 60);
    private static readonly DefenceArea First = DefenceArea.Rectangle(new Vec2(150, 140), new Vec2(250, 160));
    private static readonly DefenceArea Second = DefenceArea.Rectangle(new Vec2(300, 290), new Vec2(400, 310));

    /// <summary>The squad settled in <see cref="First"/>, then ordered to defend <see cref="Second"/>, 200 m off.</summary>
    private static ScenarioRun OrderedOn()
    {
        var sim = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 500, heightMeters: 500).Build())
            .WithSquad(Reference, new Vec2(150, 150))
            .Build();
        sim.Order("rj", new DefendArea(First, North));
        sim.RunUntil(s => s.Events.OfType<SquadDefenceReady>().Any() &&
            Reference.Members.All(m => s.Unit(m.UnitId).Posture == Posture.Crouching && s.Unit(m.UnitId).IsIdle),
            TimeSpan.FromMinutes(5), "the squad settled and crouching in its positions");
        sim.Order("rj", new DefendArea(Second, North));
        return sim;
    }

    [Fact]
    public void MO1_knowing_of_no_enemy_the_squad_leaves_its_positions_upright()
    {
        var sim = OrderedOn().RunFor(TimeSpan.FromSeconds(15));

        Assert.All(Reference.Members, m => Assert.Equal(Posture.Standing, sim.Unit(m.UnitId).Posture));
    }

    [Fact]
    public void MO2_the_squad_reaches_the_new_area_and_is_placed_there_at_walking_pace()
    {
        // About 210 m to the area's centre. Upright, the squad walks at about 1.2 m/s, the leader slowed for it to keep up,
        // and is placed there after about four and a half minutes; crouching, it took over eight.
        var sim = OrderedOn();
        var ordered = sim.TimeSeconds;

        sim.RunUntil(s => s.Events.OfType<SquadDefenceAssigned>().Count() >= 2, TimeSpan.FromMinutes(5));

        var assigned = sim.Events.OfType<SquadDefenceAssigned>().Last();
        Assert.True(assigned.Time > ordered);
    }
}
