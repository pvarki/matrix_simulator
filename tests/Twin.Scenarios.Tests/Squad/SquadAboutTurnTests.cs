using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// An about turn: when the squad leader is ordered back against the way it walked, the formation re-forms in the new
/// direction of travel. From the first step of the new order until the leader arrives, every member's slot is its
/// formation offset from the leader in the new direction (AT1): a file's rear lies behind the leader, no two slots
/// coincide and no slot jumps.
/// <para>
/// Open flat ground 400 m × 400 m. The reference squad stands in a row from rj at (150, 60); rj is ordered north to
/// (150, 260). Once rj is past y = 200 and 20 s more have passed, it is ordered back: to where it started (an about turn
/// on its own trail) or to (190, 60), beside its trail (a turn of about 166°).
/// </para>
/// </summary>
public class SquadAboutTurnTests
{
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);
    private const double Tolerance = 1;

    private static readonly Vec2 Start = new(150, 60);
    private static readonly Vec2 North = new(150, 260);
    private static readonly Vec2 BesideTheTrail = new(190, 60);

    private static IEnumerable<string> Members => SpecSquad.Reference().Members.Select(m => m.UnitId).Where(id => id != "rj");

    private static FormationSlot Nominal(SquadFormation formation, string unitId) =>
        FormationSlots.For(formation, SpecSquad.Reference().Definition, SpecSquad.IntervalMeters).Single(s => s.UnitId == unitId);

    private static Vec2 Slot(ScenarioRun sim, string unitId) =>
        sim.Simulation.SlotOf(unitId) ?? throw new ScenarioAssertionException($"{unitId} has no slot at t={sim.TimeSeconds:0.##} s");

    // The squad on its way north, 20 s after rj passed y = 200: far enough for the whole formation to be on the move.
    private static ScenarioRun OnTheWayNorth(SquadFormation formation)
    {
        var sim = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 400).Build())
            .WithSquad(SpecSquad.Reference() with { Formation = formation }, Start)
            .Build();
        return sim.Order("rj", new MoveTo(North))
            .RunUntil(s => s.Unit("rj").Position.Y > 200, TenMinutes, "rj past y = 200")
            .RunFor(TimeSpan.FromSeconds(20));
    }

    /// <summary>
    /// Orders rj to <paramref name="destination"/> and runs until it arrives. Returns the slot that lay farthest from its
    /// formation offset from rj in the new direction of travel, on any step from the first one of the new order, how long
    /// after the order that was, and how long after the order a slot was last more than the tolerance off.
    /// </summary>
    private static (string UnitId, double Meters, double SecondsAfterTheOrder, double LastOffAfterSeconds) TurnAndMeasure(
        ScenarioRun sim, SquadFormation formation, Vec2 destination)
    {
        var orderedAt = sim.TimeSeconds;
        var travel = destination - sim.Unit("rj").Position.Xy;
        var worst = (UnitId: string.Empty, Meters: 0.0, SecondsAfterTheOrder: 0.0, LastOffAfterSeconds: 0.0);
        sim.Order("rj", new MoveTo(destination));
        sim.RunUntil(s =>
        {
            var leader = s.Unit("rj").Position.Xy;
            foreach (var id in Members)
            {
                var expected = SquadMovementAssertions.OnStraightRoute(leader, travel, Nominal(formation, id));
                var off = Slot(s, id).DistanceTo(expected);
                if (off > Tolerance)
                {
                    worst.LastOffAfterSeconds = s.TimeSeconds - orderedAt;
                }

                if (off > worst.Meters)
                {
                    worst = (id, off, s.TimeSeconds - orderedAt, worst.LastOffAfterSeconds);
                }
            }

            return s.Events.OfType<Arrived>().Any(e => e.AgentId == "rj" && e.Time > orderedAt);
        }, TenMinutes, "rj arrives");
        return worst;
    }

    [Theory]
    [InlineData(SquadFormation.File)]
    [InlineData(SquadFormation.Wedge)]
    public void After_an_about_turn_on_its_own_trail_each_slot_is_its_offset_from_the_leader_in_the_new_direction(SquadFormation formation)
    {
        var sim = OnTheWayNorth(formation);

        var worst = TurnAndMeasure(sim, formation, Start);

        Assert.True(worst.Meters <= Tolerance,
            $"{worst.UnitId}'s slot lay {worst.Meters:0.#} m from its {formation} offset from rj heading back, {worst.SecondsAfterTheOrder:0.##} s " +
            $"after the order; slots were off by more than {Tolerance} m until {worst.LastOffAfterSeconds:0.##} s after it");
    }

    [Theory]
    [InlineData(SquadFormation.File)]
    [InlineData(SquadFormation.Wedge)]
    public void After_turning_back_beside_its_trail_each_slot_is_its_offset_from_the_leader_in_the_new_direction(SquadFormation formation)
    {
        var sim = OnTheWayNorth(formation);

        var worst = TurnAndMeasure(sim, formation, BesideTheTrail);

        Assert.True(worst.Meters <= Tolerance,
            $"{worst.UnitId}'s slot lay {worst.Meters:0.#} m from its {formation} offset from rj heading back, {worst.SecondsAfterTheOrder:0.##} s " +
            $"after the order; slots were off by more than {Tolerance} m until {worst.LastOffAfterSeconds:0.##} s after it");
    }
}
