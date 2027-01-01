using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Sim.Squads;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.PlatoonOrders;

/// <summary>
/// An order that comes to the squad late does not override a newer one (backlog 0025; Hugo, PR #130). Order ids grow in the
/// order the platoon leader gives the orders, so a squad ignores a mission order or a <see cref="ResumeMovement"/> that is
/// older than the last one it has taken.
/// <para>
/// An enemy jammer keeps squad s1 from hearing the platoon leader jj; squad s2, between them, hears jj and is near enough to
/// s1 to be heard through the jamming. jj sends s1 an order that only s2 hears. The jammer is then shot, s1 hears jj's next
/// order directly, and only after it s2's relay of the first one (0027). Nobody else fires unless a test says so.
/// </para>
/// </summary>
public class PlatoonOrderAgeTests
{
    private const string Leader = "s1-rj";
    private static readonly Vec2 JjAt = new(21, 101);
    private static readonly Vec2 RelayAt = new(141, 101);
    private static readonly Vec2 LeaderAt = new(221, 101);
    private static readonly Vec2 JammerAt = new(521, 101);

    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan HalfAMinute = TimeSpan.FromSeconds(30);

    private static readonly MoveTo Move = new(new Vec2(261, 201));
    private static readonly MoveTo OffTheMap = new(new Vec2(101, 9000));
    private static readonly Attack Assault = new(new Vec2(221, 201));
    private static readonly SetSquadPosture Crouch = new(Posture.Crouching);

    private static readonly SortedDictionary<string, Order> Orders = new(StringComparer.Ordinal)
    {
        [nameof(Attack)] = Assault,
        [nameof(MoveTo)] = Move,
        [nameof(Stop)] = new Stop(),
    };

    private static SquadSpec Pair(string id) => new(id, ["command", "support"],
    [
        SpecSquad.Member($"{id}-rj", SquadRole.SquadLeader, "command", SpecSquad.Experienced),
        SpecSquad.Member($"{id}-vj", SquadRole.SecondInCommand, "support", SpecSquad.Experienced),
    ]);

    /// <summary>The start: s1 cannot hear jj. With <paramref name="gun"/>, a machine gun that never hits stands 85 m from its leader.</summary>
    private static ScenarioRun Jammed(bool gun = false)
    {
        static double SignalAtTheLeader(Vec2 from) =>
            SpecRadio.FlatSignalToJammingDb(from.DistanceTo(LeaderAt), JammerAt.DistanceTo(LeaderAt));
        Assert.True(SignalAtTheLeader(JjAt) < SpecRadio.JammingMarginDb - 3, "precondition: s1 does not hear jj through the jamming.");
        Assert.True(SignalAtTheLeader(RelayAt) > SpecRadio.JammingMarginDb + 3, "precondition: s1 hears s2 through the jamming.");

        var rifle = SpecSuppression.NeverHits(SpecShooting.Rifle);
        var scenario = Scenario.ForSquad()
            .WithSquadDoctrine(SpecPlatoonOrders.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 600, heightMeters: 300)
                .Fill(TerrainClass.Building, fromX: LeaderAt.X - 9, fromY: LeaderAt.Y - 6, toX: LeaderAt.X - 5, toY: LeaderAt.Y - 4)
                .Fill(TerrainClass.Building, fromX: 401, fromY: 1, toX: 405, toY: 299) // s1 does not see the jammer
                .Build())
            .WithFighter("jj", JjAt, Side.Blue, RulesOfEngagement.HoldFire)
            .WithSquadPlaced(Pair("s1"), m => m.UnitId == Leader ? LeaderAt : LeaderAt + new Vec2(40, 0),
                rules: RulesOfEngagement.ReturnFire, weapon: rifle)
            .WithSquad(Pair("s2"), RelayAt, weapon: rifle)
            .WithFighter("jammer", JammerAt, Side.Red, RulesOfEngagement.HoldFire)
            .WithFighter("marksman", JammerAt + new Vec2(0, 50), Side.Blue, RulesOfEngagement.HoldFire,
                SpecShooting.Rifle with { HitProbabilityAtZero = 1, HitFalloffMeters = 10_000 })
            .WithRadio("jj").WithRadio(Leader).WithRadio("s2-rj")
            .WithJammer("jammer");
        if (gun)
        {
            scenario.WithFighter("gun", LeaderAt + new Vec2(-30, -80), Side.Red, RulesOfEngagement.HoldFire,
                SpecSuppression.NeverHits(SpecSuppression.MachineGun));
        }

        return scenario.Build().Step();
    }

    /// <summary>
    /// jj gives s1 <paramref name="older"/>, which s1 misses, and then gives <paramref name="newerTo"/>
    /// <paramref name="newer"/>. Runs until both have arrived, the newer first.
    /// </summary>
    private static PlatoonOrderArrived OlderArrivesLast(ScenarioRun sim, Order older, Order newer, string newerTo = "s1")
    {
        var olderId = sim.SendOrder("jj", "s1", older);
        sim.RunUntilLogged<TransmissionMissed>(e => e.AgentId == Leader && e.Reason == MissReason.Jammed, TwoMinutes, "s1 misses the order");
        var newerId = sim.SendOrder("jj", newerTo, newer);
        sim.RunUntilOutOfAction("jammer", "marksman", SpecRadio.Order);

        var first = sim.RunUntilOrderArrives(newerId, TwoMinutes);
        var last = sim.RunUntilOrderArrives(olderId, TwoMinutes);
        Assert.True(first.Time < last.Time, "the newer order should arrive first");
        return last;
    }

    /// <summary>
    /// The squad commands with which <paramref name="order"/> took effect: its leader gives it to the squad. An attack with no
    /// known enemy is a move in formation to the objective, and is commanded as one.
    /// </summary>
    private static List<CommandIssued> TookEffect(ScenarioRun sim, Order order)
    {
        var asMove = order is Attack attack ? new MoveTo(attack.Objective).ToString() : null;
        return sim.Events.OfType<CommandIssued>()
            .Where(e => e.SquadId == "s1" && (e.Command == order.ToString() || e.Command == asMove)).ToList();
    }

    [Fact]
    public void An_attack_relayed_after_a_newer_stop_is_not_carried_out()
    {
        var sim = Jammed();

        OlderArrivesLast(sim, Assault, new Stop());
        sim.RunFor(HalfAMinute);

        Assert.Empty(TookEffect(sim, Assault));
        Assert.Equal(LeaderAt, sim.Unit(Leader).Position.Xy);
    }

    [Theory]
    [InlineData(nameof(Attack), nameof(MoveTo))]
    [InlineData(nameof(MoveTo), nameof(Attack))]
    [InlineData(nameof(MoveTo), nameof(Stop))]
    public void An_older_mission_order_that_arrives_last_does_not_override_the_newer_one(string older, string newer)
    {
        var sim = Jammed();

        OlderArrivesLast(sim, Orders[older], Orders[newer]);
        sim.RunFor(HalfAMinute);

        Assert.Empty(TookEffect(sim, Orders[older]));
    }

    /// <summary>A stop gives no squad command; what shows is that the squad goes on.</summary>
    [Fact]
    public void An_older_stop_that_arrives_last_does_not_stop_the_squad()
    {
        var sim = Jammed();

        OlderArrivesLast(sim, new Stop(), Move);
        sim.RunFor(TimeSpan.FromSeconds(5));

        Assert.Equal(Move, sim.Unit(Leader).CurrentOrder);
    }

    /// <summary><see cref="ResumeMovement"/> ends an attack, so an old one must not reach a squad with a newer mission.</summary>
    [Fact]
    public void An_older_resume_movement_that_arrives_last_does_not_end_the_attack()
    {
        var sim = Jammed();

        OlderArrivesLast(sim, new ResumeMovement(), Assault);
        sim.RunFor(TimeSpan.FromSeconds(5));

        Assert.Single(TookEffect(sim, Assault));
        Assert.Empty(sim.Events.OfType<AdvanceEnded>());
    }

    [Fact]
    public void An_attack_relayed_after_a_newer_resume_movement_is_not_carried_out()
    {
        var sim = Jammed();

        OlderArrivesLast(sim, Assault, new ResumeMovement());
        sim.RunFor(HalfAMinute);

        Assert.Empty(TookEffect(sim, Assault));
    }

    /// <summary>The newer order still waits for the drill when the older one arrives: it is not replaced.</summary>
    [Fact]
    public void An_older_attack_does_not_replace_a_newer_order_that_waits_for_the_drill()
    {
        var sim = Jammed(gun: true);
        sim.Order("gun", new FireAt(Leader))
            .RunUntil(s => s.Unit(Leader).DrillStage == ContactDrillStage.MovingToCover, TwoMinutes, "s1-rj on its way to cover");

        OlderArrivesLast(sim, Assault, Move);
        Assert.Equal(ContactDrillStage.MovingToCover, sim.Unit(Leader).DrillStage);
        Assert.Empty(TookEffect(sim, Move));
        sim.Order("gun", new CeaseFire());
        sim.RunUntil(s => s.Unit(Leader).DrillStage is ContactDrillStage.ReturningFire or ContactDrillStage.None, TwoMinutes, "the drill is over");
        sim.RunFor(TimeSpan.FromSeconds(5));

        Assert.NotEmpty(TookEffect(sim, Move));
        Assert.Empty(TookEffect(sim, Assault));
    }

    /// <summary>As with an order that a newer one replaces: the platoon leader itself gave the newer one.</summary>
    [Fact]
    public void An_ignored_order_is_logged_as_arrived_and_neither_refused_nor_lapsed()
    {
        var sim = Jammed();

        var ignored = OlderArrivesLast(sim, Assault, new Stop());
        sim.RunFor(SpecPlatoonOrders.WaitLimit + HalfAMinute);

        Assert.Equal((Leader, "jj", nameof(Attack)), (ignored.AgentId, ignored.SenderId, ignored.Order));
        Assert.Empty(TookEffect(sim, Assault));
        Assert.Empty(sim.Events.OfType<PlatoonOrderRefused>());
        Assert.Empty(sim.Events.OfType<PlatoonOrderLapsed>());
    }

    // ---- What does not make an order too old ----

    [Fact]
    public void A_newer_squad_posture_does_not_make_an_older_attack_too_old()
    {
        var sim = Jammed();

        OlderArrivesLast(sim, Assault, Crouch);
        sim.Step();

        Assert.Single(TookEffect(sim, Assault));
    }

    [Fact]
    public void An_older_squad_posture_is_still_taken_after_a_newer_mission_order()
    {
        var sim = Jammed();

        OlderArrivesLast(sim, Crouch, Move);
        sim.Step();

        Assert.Single(TookEffect(sim, Crouch));
        Assert.Equal(Move, sim.Unit(Leader).CurrentOrder);
    }

    [Fact]
    public void A_newer_order_that_the_squad_refused_does_not_make_an_older_one_too_old()
    {
        var sim = Jammed();

        OlderArrivesLast(sim, Assault, OffTheMap);
        sim.Step();

        Assert.Single(sim.Events.OfType<PlatoonOrderRefused>());
        Assert.Single(TookEffect(sim, Assault));
    }

    [Fact]
    public void A_newer_order_to_another_squad_does_not_make_an_order_too_old()
    {
        var sim = Jammed();

        OlderArrivesLast(sim, Assault, new Stop(), newerTo: "s2");
        sim.Step();

        Assert.Single(TookEffect(sim, Assault));
    }
}
