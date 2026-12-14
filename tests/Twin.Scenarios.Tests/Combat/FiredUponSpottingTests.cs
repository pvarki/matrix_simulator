using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Combat;

/// <summary>
/// Fired-upon contacts of an enemy the agent has already spotted (backlog 0015 B3, review of PR #93): forgetting one lets
/// the agent spot the enemy again, and seeing the enemy's muzzle flash places it where it is, not where the fire's guess put
/// it. Observation on, with the belief values of <see cref="SpecBelief"/>. Blue holds fire, so it runs no drill.
/// </summary>
public class FiredUponSpottingTests
{
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The ground of <see cref="FiredUponContactTests"/>: a wall along x = 88–90 hides red at (91, 21) from blue at (41, 21),
    /// while red, standing, sees blue over it. Red starts west of the wall at (80, 21), in blue's sight.
    /// </summary>
    [Fact]
    public void An_enemy_whose_fired_upon_contact_is_forgotten_is_spotted_again_when_it_comes_into_sight()
    {
        var blue = new Vec2(41, 21);
        var open = new Vec2(80, 21);
        var hidden = new Vec2(91, 21);
        var world = TestMap.Create(widthMeters: 120, heightMeters: 100)
            .WithMound(fromX: 87, fromY: 10, toX: 89, toY: 80, height: 1.2).Build();
        var sim = Scenario.ForCombat().WithCombatRules(SpecBelief.Rules).WithTerrain(world)
            .WithFighter("blue", blue, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", open, Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .Build()
            .Order("blue", new Watch(hidden - blue))
            .Order("red", new Watch(blue - open));
        sim.RunUntil(s => s.Events.OfType<EnemySpotted>().Any(e => e.AgentId == "blue"), OneMinute, "blue spots red");

        // Red goes behind the wall, out of blue's sight, and fires once from there.
        sim.Order("red", new MoveTo(hidden));
        sim.RunUntil(s => s.Unit("red").Position.Xy.DistanceTo(hidden) < 0.1, OneMinute, "red reaches the wall");
        sim.Order("red", new Watch(blue - hidden));
        sim.RunUntil(s => SpecTracking.Contact(s, "red", "blue")?.Source == ContactSource.Observed, OneMinute, "red sees blue");
        sim.Order("red", new FireAt("blue"));
        sim.RunUntilNextShot("red");
        sim.Order("red", new CeaseFire());
        Assert.Equal(ContactSource.FiredUpon, SpecTracking.Contact(sim, "blue", "red")?.Source);

        sim.RunUntil(s => SpecTracking.Contact(s, "blue", "red") is null, TimeSpan.FromMinutes(5), "blue forgets red");
        var forgotten = sim.TimeSeconds;

        // Red walks back into the open: blue must spot it again.
        sim.Order("red", new MoveTo(open));
        sim.RunUntil(s => s.Events.OfType<EnemySpotted>().Any(e => e.AgentId == "blue" && e.Time > forgotten), OneMinute,
            "blue spots red again");
        Assert.Equal(ContactSource.Observed, SpecTracking.Contact(sim, "blue", "red")?.Source);
    }

    /// <summary>
    /// The forest of <see cref="SoundAndFlashTests"/>: 90 m of forest (x 20–110) between red at (11, 21) and blue at
    /// (131, 21), so blue sees red only by its muzzle flash. Red fires at bravo, in the open just east of it at (17, 21);
    /// the rounds fly on through the forest past blue, which is fired upon too. Red fires one shot at a time, more than its
    /// flash time apart, so between shots blue has lost sight of it.
    /// </summary>
    [Fact]
    public void A_muzzle_flash_places_an_enemy_known_from_fire_where_it_is()
    {
        var red = new Vec2(11, 21);
        var blue = new Vec2(131, 21);
        var world = TestMap.Create(widthMeters: 200, heightMeters: 40)
            .Fill(TerrainClass.Forest, fromX: 20, fromY: 0, toX: 110, toY: 40).Build();
        var sim = Scenario.ForCombat().WithCombatRules(SpecBelief.Rules).WithTerrain(world)
            .WithFighter("red", red, Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithFighter("bravo", new Vec2(17, 21), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("blue", blue, Side.Blue, RulesOfEngagement.HoldFire)
            .Build()
            .Order("blue", new Watch(red - blue))
            .Order("red", new Watch(new Vec2(1, 0)));
        sim.RunUntil(s => SpecTracking.Contact(s, "red", "bravo")?.Source == ContactSource.Observed, OneMinute, "red sees bravo");

        // The first shot: blue spots red by its flash; then it loses sight of it.
        sim.Order("red", new FireAt("bravo"));
        sim.RunUntilNextShot("red");
        sim.Order("red", new CeaseFire());
        sim.RunUntil(s => SpecTracking.Contact(s, "blue", "red")?.Source == ContactSource.Observed, TimeSpan.FromSeconds(2),
            "blue sees red's flash");
        sim.RunFor(TimeSpan.FromSeconds(5));
        Assert.Equal(ContactSource.LastSeen, SpecTracking.Contact(sim, "blue", "red")?.Source);

        // The second shot: fire gives blue a guess with an error, and the flash shows red where it is.
        sim.Order("red", new FireAt("bravo"));
        var shot = sim.RunUntilNextShot("red");
        sim.Order("red", new CeaseFire());
        Assert.Contains(sim.Events.OfType<FiredUpon>(), e => e.AgentId == "blue" && e.EnemyId == "red" && e.Time >= shot.Time);
        sim.RunUntil(s => s.Events.OfType<EnemyTracked>().Any(e => e.AgentId == "blue" && e.EnemyId == "red" && e.Time >= shot.Time),
            TimeSpan.FromSeconds(2), "blue sees red's flash again");

        var contact = SpecTracking.Contact(sim, "blue", "red");
        Assert.NotNull(contact);
        Assert.Equal(ContactSource.Observed, contact.Source);
        Assert.True(contact.Position.DistanceTo(red) <= 1e-6, $"blue should place red at {red}, not at {contact.Position}");
    }
}
