using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Systems;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Sim.Tests.Combat;

/// <summary>
/// Backlog 0014, stage P1, edge cases found in review: <see cref="DiggingSystem"/> run once on its own, so each reason
/// not to dig is tested alone (the scenario tests in <c>DiggingTests</c> see them only together, in a fight). Also which
/// pit a soldier is in, and who is named when a pit is dug in.
/// </summary>
public class DiggingSystemTests
{
    private const double Dt = 0.5;

    private static readonly Vec2 Here = new(50, 50);

    private static Scenario Field() => Scenario.Create().WithTerrain(TestTerrain.Flat(100)).WithDigging();

    private static ScenarioRun Alone() => Field().WithFighter("a", Here, Side.Blue, RulesOfEngagement.HoldFire).Build();

    /// <summary>Runs the digging system once, for one tick of <see cref="Dt"/>, at the simulation's current time (0).</summary>
    private static void Dig(ScenarioRun sim) => new DiggingSystem().Update(sim.Simulation, Dt);

    /// <summary>Each reason not to dig, set on its own on an otherwise idle soldier.</summary>
    private static readonly SortedDictionary<string, Action<Unit>> Busy = new(StringComparer.Ordinal)
    {
        ["changing posture"] = u => u.Activity = UnitActivity.ChangingPosture,
        ["fired 29.5 s ago"] = u => u.LastShotAt = -29.5,
        ["in the contact drill"] = u => u.Drill = new ContactDrill(0, null, Posture.Standing),
        ["moving"] = u => u.Velocity = new Vec3(1, 0, 0),
        ["out of action"] = u => u.Health = Health.OutOfAction,
        // FireSystem pins a soldier it hits; its activity shows it only from the next tick's CombatStatusSystem.
        ["pinned, its activity still idle"] = u => u.Health = Health.Pinned,
        ["suppressed"] = u => u.IsSuppressed = true,
    };

    /// <summary>Names of the cases, for the theory.</summary>
    public static TheoryData<string> BusyNames => [.. Busy.Keys];

    [Fact]
    public void An_idle_soldier_digs_one_tick_into_a_new_pit_where_it_stands()
    {
        var sim = Alone();

        Dig(sim);

        var pit = Assert.Single(sim.Pits);
        Assert.Equal(Here, pit.Centre);
        Assert.Equal(Dt, pit.DugSeconds, 12);
    }

    [Theory]
    [MemberData(nameof(BusyNames))]
    public void A_soldier_does_not_dig_while(string busy)
    {
        var sim = Alone();
        Busy[busy](sim.Unit("a"));

        Dig(sim);

        Assert.Empty(sim.Pits);
    }

    [Fact]
    public void A_soldier_that_fired_digs_again_30_s_after_its_shot()
    {
        var sim = Alone();
        sim.Unit("a").LastShotAt = -SpecDigging.QuietAfterShotSeconds;

        Dig(sim);

        Assert.Single(sim.Pits);
    }

    [Fact]
    public void A_unit_without_a_weapon_does_not_dig()
    {
        var sim = Field().WithUnit("u", Here).Build();

        Dig(sim);

        Assert.Empty(sim.Pits);
    }

    // Which pit a soldier is in: the nearest within the pit radius; of two equally near, the older.

    [Fact]
    public void A_soldier_is_in_the_nearest_pit()
    {
        var sim = Alone();
        sim.Simulation.AddPit(Here + new Vec2(0.6, 0), 0);
        var nearer = sim.Simulation.AddPit(Here - new Vec2(0.4, 0), 0);

        Assert.Same(nearer, sim.PitOf("a"));
    }

    [Fact]
    public void Of_two_pits_equally_near_a_soldier_is_in_the_older_and_deepens_only_it()
    {
        var sim = Alone();
        var older = sim.Simulation.AddPit(Here + new Vec2(0.5, 0), 0);
        var newer = sim.Simulation.AddPit(Here - new Vec2(0.5, 0), 0);

        Dig(sim);

        Assert.Same(older, sim.PitOf("a"));
        Assert.Equal(Dt, older.DugSeconds, 12);
        Assert.Equal(0, newer.DugSeconds);
        Assert.Equal(2, sim.Pits.Count);
    }

    [Theory]
    [InlineData(SpecDigging.PitRadiusMeters, true)]
    [InlineData(SpecDigging.PitRadiusMeters + 0.01, false)]
    public void A_soldier_is_in_a_pit_up_to_the_pit_radius_from_its_centre(double distance, bool inIt)
    {
        var sim = Alone();
        var pit = sim.Simulation.AddPit(Here + new Vec2(distance, 0), 0);

        Assert.Equal(inIt ? pit : null, sim.PitOf("a"));
    }

    [Fact]
    public void A_pit_dug_in_names_the_first_of_its_diggers_in_id_order_once()
    {
        // Half a tick's digging short of 50%: one tick gets the pit there. b is placed first, a comes first by id.
        var dug = Math.Floor(SpecDigging.DugInSeconds / Dt) * Dt;
        Assert.True(SpecDigging.Protection(dug) < SpecDigging.MarkerProtection, "the ground: the pit is dug in already");
        Assert.True(SpecDigging.Protection(dug + Dt) >= SpecDigging.MarkerProtection, "the ground: one tick does not get it there");
        var sim = Field()
            .WithFighter("b", Here + new Vec2(0.3, 0), Side.Blue, RulesOfEngagement.HoldFire)
            .WithFighter("a", Here - new Vec2(0.3, 0), Side.Blue, RulesOfEngagement.HoldFire)
            .WithPit(Here, TimeSpan.FromSeconds(dug))
            .Build();

        Dig(sim);
        Dig(sim);

        var logged = Assert.Single(sim.Events.OfType<PitDug>());
        Assert.Equal("a", logged.AgentId);
        Assert.Equal("pit-1", logged.PitId);
        Assert.Equal(Here, logged.Position);
        Assert.Equal(dug + (2 * Dt), Assert.Single(sim.Pits).DugSeconds, 9);
    }
}
