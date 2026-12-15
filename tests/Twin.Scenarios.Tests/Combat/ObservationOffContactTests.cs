using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Contacts with observation off (backlog 0015 B2.4, ADR 0019 "Observation off"): every enemy a fighter sees now is an
/// observed contact, and an enemy it no longer sees is no contact (review decision, 2026-12-10), so the contacts and
/// <c>KnowsOf</c> agree.
/// <para>
/// Open ground 100 m × 20 m with a 1.5 m ridge at x 48–52 that hides a standing fighter on one side from one on the other
/// (as in <see cref="SightLineTests"/>). Blue stands at (21, 11), red at (41, 11), both west of the ridge, holding fire.
/// </para>
/// </summary>
public class ObservationOffContactTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromMinutes(2);

    private static ScenarioRun Pair()
    {
        var world = TestMap.Create(widthMeters: 100, heightMeters: 20).WithRidge(fromX: 48, toX: 52, height: 1.5).Build();
        return Scenario.ForCombat().WithTerrain(world)
            .WithFighter("blue", new Vec2(21, 11), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", new Vec2(41, 11), Side.Red, RulesOfEngagement.HoldFire)
            .Build();
    }

    [Fact]
    public void An_enemy_in_sight_is_an_observed_contact_and_one_out_of_sight_is_none()
    {
        var sim = Pair();
        sim.Step();
        Assert.True(sim.Simulation.CanSee("blue", "red"), "the layout: both are west of the ridge");

        var contact = SpecTracking.Contact(sim, "blue", "red");
        Assert.NotNull(contact);
        Assert.Equal(ContactSource.Observed, contact.Source);
        Assert.True(contact.Position.DistanceTo(sim.Unit("red").Position.Xy) <= SpecTracking.TrackStepMeters + 1e-6,
            $"blue should believe red within {SpecTracking.TrackStepMeters} m of {sim.Unit("red").Position.Xy}, not at {contact.Position}");
        Assert.Equal(sim.TimeSeconds, contact.TimeSeconds);
        Assert.Equal(0, contact.Radius);
        Assert.True(sim.Simulation.KnowsOf("blue", "red"));

        var hidden = new Vec2(81, 11);
        sim.Order("red", new MoveTo(hidden)).RunUntil(s => s.Unit("red").IsIdle, Generous, "red behind the ridge");
        sim.Step();

        Assert.False(sim.Simulation.CanSee("blue", "red"), "the ridge is between them");
        Assert.Null(SpecTracking.Contact(sim, "blue", "red"));
        Assert.False(sim.Simulation.KnowsOf("blue", "red"));
    }
}
