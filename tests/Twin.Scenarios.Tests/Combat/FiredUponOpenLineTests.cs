using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Backlog 0015, task 6 item 3: the open line to a shooter is judged where the fighter stands when the shot arrives, not
/// from the posture the shot itself forces on it. A shot that suppresses its target and so puts it prone still gets the
/// open-line error (<see cref="SpecBelief.OpenLineErrorFactor"/>) when the line was open from the standing eye.
/// <para>
/// Open ground 120 m × 100 m with a low mound, 0.6 m high, on x = 43–45: it hides red, standing 50 m east of blue at
/// (41, 21), from blue's prone eye (0.3 m) but not from its standing eye (1.1 m). Blue faces away, so it does not
/// observe red: its contact is from the fire alone.
/// </para>
/// </summary>
public class FiredUponOpenLineTests
{
    private static readonly Vec2 Blue = new(41, 21);
    private static readonly Vec2 Red = new(91, 21);
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);

    /// <summary>The seeds of <see cref="SpecBelief.Seeds"/>, for the theories.</summary>
    public static TheoryData<ulong> Seeds => [.. SpecBelief.Seeds];

    /// <summary>
    /// Red watches blue until it has spotted it, then fires one burst at it. The weapon never hits, but its burst
    /// suppresses a regular soldier at 50 m (checked in the tests), so blue goes prone with the first shot.
    /// </summary>
    private static ScenarioRun FirstBurst(ulong seed, out RasterWorld world)
    {
        world = TestMap.Create(widthMeters: 120, heightMeters: 100)
            .WithMound(fromX: 43, fromY: 10, toX: 45, toY: 30, height: 0.6).Build();
        var sim = Scenario.ForCombat().WithCombatRules(SpecBelief.Rules).WithSeed(seed).WithTerrain(world)
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", Red, Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecSuppression.MachineGun))
            .Build()
            .Order("blue", new Watch(new Vec2(-1, 0)))
            .Order("red", new Watch(Blue - Red));
        sim.RunUntil(s => s.Simulation.KnowsOf("red", "blue"), OneMinute, "red spots blue");
        sim.Order("red", new FireAt("blue"));
        sim.RunUntil(s => s.ShotsBy("red").Any(), OneMinute, "red fires");
        return sim;
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void A_shot_that_forces_its_target_prone_still_gets_the_open_line_error_when_the_line_was_open_before_it(ulong seed)
    {
        var sim = FirstBurst(seed, out var world);

        // The layout: blue is prone because of this shot, and the line from its prone eye is blocked while the line
        // from its standing eye is open.
        Assert.Equal(Posture.Prone, sim.Unit("blue").Posture);
        var rules = SpecBelief.Rules;
        var standingEye = Blue.WithZ(world.GroundHeight(Blue.X, Blue.Y) + 1.1);
        Assert.True(LineOfSight.Between(world, standingEye, sim.Unit("red").AimPoint, rules).IsVisible(rules, muzzleFlash: true),
            "the layout: an open line from the standing eye");
        Assert.False(LineOfSight.Between(world, sim.Unit("blue").EyePosition, sim.Unit("red").AimPoint, rules).IsVisible(rules, muzzleFlash: true),
            "the layout: no open line from the prone eye");

        var contact = SpecTracking.Contact(sim, "blue", "red");
        Assert.NotNull(contact);
        Assert.Equal(ContactSource.FiredUpon, contact.Source);
        var range = Red.DistanceTo(Blue);
        var factor = SpecBelief.OpenLineErrorFactor;
        Assert.Equal(SpecBelief.FiredUponRadius(range, openLine: true), contact.Radius!.Value, 6);
        Assert.InRange(SpecBelief.BearingErrorDegrees(Blue, contact.Position, Red), 0, (factor * SpecBelief.FiredUponBearingErrorDegrees) + 1e-6);
        Assert.InRange(contact.Position.DistanceTo(Blue), range * (1 - (factor * SpecBelief.FiredUponRangeErrorFraction)) - 1e-6,
            range * (1 + (factor * SpecBelief.FiredUponRangeErrorFraction)) + 1e-6);
    }

    [Fact]
    public void A_shot_that_forces_its_target_prone_keeps_the_full_error_when_the_line_was_not_open_before_it()
    {
        // The guard against over-fixing: a wall 1.2 m high on x = 88-90 hides red, just east of it, from blue in any
        // posture while red sees blue over it. The line was never open, so the shot's error is the full one.
        var world = TestMap.Create(widthMeters: 120, heightMeters: 100)
            .WithMound(fromX: 87, fromY: 10, toX: 89, toY: 80, height: 1.2).Build();
        var sim = Scenario.ForCombat().WithCombatRules(SpecBelief.Rules).WithSeed(1).WithTerrain(world)
            .WithFighter("blue", Blue, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", Red, Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecSuppression.MachineGun))
            .Build()
            .Order("blue", new Watch(new Vec2(-1, 0)))
            .Order("red", new Watch(Blue - Red));
        sim.RunUntil(s => s.Simulation.KnowsOf("red", "blue"), OneMinute, "red spots blue");
        sim.Order("red", new FireAt("blue"));
        sim.RunUntil(s => s.ShotsBy("red").Any(), OneMinute, "red fires");

        Assert.Equal(Posture.Prone, sim.Unit("blue").Posture);
        var contact = SpecTracking.Contact(sim, "blue", "red");
        Assert.NotNull(contact);
        Assert.Equal(SpecBelief.FiredUponRadius(Red.DistanceTo(Blue)), contact.Radius!.Value, 6);
    }
}
