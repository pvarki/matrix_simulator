using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// With observation off a squad's decisions read its contacts (ADR 0019 "Observation off", from the review of #91).
/// Seeing an enemy is no new contact, so nothing halts or strikes on it; but a move ordered while enemies are in sight is
/// a move ordered in contact (backlog 0006 AW16b), and against a weak enemy on the route the leader strikes.
/// <para>
/// Open flat ground 240 m × 320 m. The reference squad stands in a row from rj at (100, 41) facing north, returning fire
/// with weapons that never hit. Two red fighters, holding fire, stand 140 m north at (90, 181) and (110, 181).
/// </para>
/// </summary>
public class ObservationOffDecisionTests
{
    [Fact]
    public void A_move_ordered_with_enemies_in_sight_strikes_a_weak_enemy_on_the_route()
    {
        var sim = Scenario.ForSquad()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 320).Build())
            .WithSquad(SpecSquad.Reference(), new Vec2(100, 41), rules: RulesOfEngagement.ReturnFire,
                weapons: m => SpecSuppression.NeverHits(m.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle))
            .WithFighter("red-a", new Vec2(90, 181), Side.Red, RulesOfEngagement.HoldFire)
            .WithFighter("red-b", new Vec2(110, 181), Side.Red, RulesOfEngagement.HoldFire)
            .Build();

        sim.RunFor(TimeSpan.FromSeconds(30));
        Assert.True(sim.Simulation.KnowsOf("rj", "red-a"), "the layout: rj sees the red fighters");
        Assert.DoesNotContain(sim.Events.OfType<CommandIssued>(), IsStrike);

        sim.Order("rj", new MoveTo(new Vec2(100, 281))); // through the red positions
        sim.RunUntil(s => s.Events.OfType<CommandIssued>().Any(IsStrike), TimeSpan.FromMinutes(1), "rj strikes");
    }

    private static bool IsStrike(CommandIssued e) =>
        e.AgentId == "rj" && e.Command.StartsWith(nameof(TakeObjective), StringComparison.Ordinal);
}
