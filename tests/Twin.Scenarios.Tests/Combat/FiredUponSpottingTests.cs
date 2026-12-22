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
    /// while red, standing, sees blue over it. Red starts in the open at (41, 80), 59 m north of blue and 77 m from its
    /// place behind the wall: more than twice the radius of a guess from there (about 25 m), so the fire cannot have
    /// come from where blue last saw red, and the guess replaces that sighting (backlog 0015 B4.14).
    /// </summary>
    [Fact]
    public void An_enemy_whose_fired_upon_contact_is_forgotten_is_spotted_again_when_it_comes_into_sight()
    {
        var blue = new Vec2(41, 21);
        var north = new Vec2(41, 80);
        var open = new Vec2(80, 21);
        var hidden = new Vec2(91, 21);
        var world = TestMap.Create(widthMeters: 120, heightMeters: 100)
            .WithMound(fromX: 87, fromY: 10, toX: 89, toY: 80, height: 1.2).Build();
        var sim = Scenario.ForCombat().WithCombatRules(SpecBelief.Rules).WithTerrain(world)
            .WithFighter("blue", blue, Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("red", north, Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .Build()
            .Order("blue", new Watch(north - blue))
            .Order("red", new Watch(blue - north));
        sim.RunUntil(s => s.Events.OfType<EnemySpotted>().Any(e => e.AgentId == "blue"), OneMinute, "blue spots red");

        // Blue turns away, so it last saw red in the north. Red goes behind the wall unseen, and fires once from there.
        sim.Order("blue", new Watch(new Vec2(-1, 0)));
        sim.RunUntil(s => SpecTracking.Contact(s, "blue", "red")?.Source == ContactSource.LastSeen, OneMinute, "blue loses sight of red");
        sim.Order("red", new MoveTo(hidden));
        sim.RunUntil(s => s.Unit("red").Position.Xy.DistanceTo(hidden) < 0.1, OneMinute, "red reaches the wall");
        Assert.Equal(north, SpecTracking.Contact(sim, "blue", "red")?.Position);
        sim.Order("blue", new Watch(hidden - blue));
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
    /// The forest of <see cref="SoundAndFlashTests"/>: 90 m of forest (x 20–110, y 0–40) between red's place at (11, 21)
    /// and blue at (131, 21), so blue sees red there only by its muzzle flash. Blue first spots red in the open north of
    /// the forest, at (11, 121), and turns away; red walks to its place unseen, 100 m from where blue last saw it: more
    /// than twice the radius of a guess from there (about 30 m), so the fire cannot have come from where blue last saw
    /// red (backlog 0015 B4.14). Red fires at bravo, in the open just east of it at (17, 21); the rounds fly on through
    /// the forest past blue, which is fired upon too.
    /// </summary>
    [Fact]
    public void A_muzzle_flash_places_an_enemy_known_from_fire_where_it_is()
    {
        var start = new Vec2(11, 121);
        var red = new Vec2(11, 21);
        var blue = new Vec2(131, 21);
        var world = TestMap.Create(widthMeters: 200, heightMeters: 140)
            .Fill(TerrainClass.Forest, fromX: 20, fromY: 0, toX: 110, toY: 40).Build();
        var sim = Scenario.ForCombat().WithCombatRules(SpecBelief.Rules).WithTerrain(world)
            .WithFighter("red", start, Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .WithFighter("bravo", new Vec2(17, 21), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("blue", blue, Side.Blue, RulesOfEngagement.HoldFire)
            .Build()
            .Order("blue", new Watch(start - blue));
        sim.RunUntil(s => SpecTracking.Contact(s, "blue", "red")?.Source == ContactSource.Observed, OneMinute, "blue spots red in the open");

        // Blue turns away, so it last saw red in the north; red walks to its place behind the forest unseen.
        sim.Order("blue", new Watch(new Vec2(1, 0)));
        sim.RunUntil(s => SpecTracking.Contact(s, "blue", "red")?.Source == ContactSource.LastSeen, OneMinute, "blue loses sight of red");
        sim.Order("red", new MoveTo(red));
        sim.RunUntil(s => s.Unit("red").Position.Xy.DistanceTo(red) < 0.1, TimeSpan.FromMinutes(3), "red reaches its place");
        sim.Order("red", new Watch(new Vec2(1, 0)));
        sim.Order("blue", new Watch(red - blue));
        sim.RunUntil(s => SpecTracking.Contact(s, "red", "bravo")?.Source == ContactSource.Observed, OneMinute, "red sees bravo");
        sim.RunFor(TimeSpan.FromSeconds(5));
        var lastSeen = SpecTracking.Contact(sim, "blue", "red");
        Assert.Equal(ContactSource.LastSeen, lastSeen?.Source);
        Assert.Equal(start, lastSeen?.Position);

        // The shot: fire gives blue a guess with an error, and the flash shows red where it is.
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
