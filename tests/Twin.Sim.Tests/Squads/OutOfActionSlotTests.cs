using Twin.Sim.Combat;
using Twin.Sim.Corridors;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Squads;

/// <summary>
/// A member out of action keeps its slot whatever formation the rest of the squad is in (review of PR 71). It never acts
/// on a change of formation, so after the squad has changed it is the only one left in the old formation. That must not
/// shape the squad's smoothing span (<see cref="OpenLineSmoothingSpanTests"/>), but it must not take its slot away
/// either: <see cref="Simulation.SlotOf"/> gives every following member's slot. The member is set out of action directly:
/// a squad with a casualty halts today (SM9).
/// </summary>
public class OutOfActionSlotTests
{
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);

    [Fact]
    public void A_member_out_of_action_keeps_its_slot_after_the_rest_of_the_squad_changes_formation()
    {
        var start = new Vec2(60, 100);
        var sim = Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 200).Build())
            .WithSquad(SpecSquad.Reference() with { Formation = SquadFormation.OpenLine }, start)
            .Build();
        sim.Unit("k2").Health = Health.OutOfAction;
        sim.Command("rj", new SetSquadFormation(SquadFormation.Wedge));
        sim.RunUntil(
            s => SpecSquad.Reference().Members.Where(m => m.UnitId != "k2")
                .All(m => s.Squad("r1").FormationOf(m.UnitId) == SquadFormation.Wedge),
            TenMinutes, "every able member has acted on the change to a wedge");
        Assert.Equal(SquadFormation.OpenLine, sim.Squad("r1").FormationOf("k2")); // precondition: k2 never acted on it

        sim.Order("rj", new MoveThroughCorridor(
            new Corridor([start, new Vec2(340, 100)], Width: 100, SpecV01.SoftMargin, SpecV01.SoftPenalty, HardBoundaries: []))).Step();

        Assert.True(sim.Simulation.SlotOf("k2") is not null, "k2, out of action and still in the open line, has no slot");
    }
}
