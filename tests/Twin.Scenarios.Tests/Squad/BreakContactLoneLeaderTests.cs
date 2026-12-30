using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Backlog 0006 AD2 while breaking contact (A2e), a bug seen on 2026-12-09 in a scripted run on <c>scenarios/st1</c>: after
/// losses the acting squad leader, the last member of its team, was the only one left to bound. Unable to move under
/// fire, it ordered the same bound to its own team every tick (0.5 s) for as long as the run lasted, and never moved.
/// A member unable to move (pinned, heavily suppressed) does not hold the next bound up (AD2); a team with no member
/// able to move cannot bound at all, so the leader does not order that bound again and again. Once it can move, the
/// bounds go on.
/// <para>
/// The layout is <see cref="BreakContactTests"/>': open ground 240 m × 400 m with a 3 m bank along y = 101, the rally
/// point (100, 41) behind it, out of the red fighters' sight. The squad is two: rj (squad leader, the command team) at
/// (100, 161) and vj (second-in-command, the support team) 3 m east, returning fire with weapons that never hit. Four red
/// fighters (a strong enemy) stand 160 m north on y = 321, at x 70, 90, 110 and 130, watching south and holding fire
/// until ordered: red-mg's machine gun never hits, red-b's rifle does. Once rj knows of every red fighter, red-b puts vj
/// out of action, so rj is the squad's only member in action; red-mg then fires at rj until it is heavily suppressed, and
/// keeps firing. Then rj is ordered to break contact to the rally point.
/// </para>
/// </summary>
public class BreakContactLoneLeaderTests
{
    private static readonly TimeSpan HalfAMinute = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);
    private static readonly Vec2 Leader = new(100, 161);
    private static readonly Vec2 RallyPoint = new(100, 41);
    private static readonly string[] Reds = ["red-mg", "red-b", "red-c", "red-d"];

    /// <summary>The bank: 3 m high at y = 101, falling 0.3 m per metre to either side.</summary>
    private static double Bank(Vec2 p) => Math.Max(0, 3 - (0.3 * Math.Abs(p.Y - 101)));

    /// <summary>
    /// True while a regular soldier is suppressed beyond the light level (0003: at twice its threshold or more), or
    /// heavily: it does not move at all, not even crawling. Under red-mg's bursts rj goes in and out of heavy suppression
    /// (from five times its threshold), but stays above the light level.
    /// </summary>
    private static bool UnableToMove(Unit unit) => unit.IsSuppressed &&
        unit.SuppressionPressure >= SpecSuppression.Rules.LightFactor * SpecSuppression.Regular.SuppressionThreshold;

    private static SquadSpec TwoMembers() => new("r1", [SpecSquad.CommandTeam, SpecSquad.SupportTeam],
    [
        SpecSquad.Member("rj", SquadRole.SquadLeader, SpecSquad.CommandTeam, SpecSquad.Experienced),
        SpecSquad.Member("vj", SquadRole.SecondInCommand, SpecSquad.SupportTeam, SpecSquad.Experienced),
    ]);

    /// <summary>
    /// The layout with vj out of action and rj heavily suppressed, alone, when it is ordered to break contact. Returns the
    /// time of the order.
    /// </summary>
    private static (ScenarioRun Sim, double OrderedAt) BreakingContactAloneUnderHeavyFire()
    {
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 400).WithHeights(Bank).Build())
            .WithSquad(TwoMembers(), Leader, rules: RulesOfEngagement.ReturnFire, weapon: SpecSuppression.NeverHits(SpecShooting.Rifle));
        for (var i = 0; i < Reds.Length; i++)
        {
            scenario.WithFighter(Reds[i], new Vec2(70 + (i * 20), 321), Side.Red, RulesOfEngagement.HoldFire,
                Reds[i] == "red-mg" ? SpecSuppression.NeverHits(SpecSuppression.MachineGun) : SpecShooting.Rifle);
        }

        var sim = scenario.Build();
        foreach (var red in Reds)
        {
            sim.Order(red, new Watch(new Vec2(0, -1)));
        }

        sim.RunUntil(s => Reds.All(r => s.Simulation.KnowsOf("rj", r)), TwoMinutes, "rj knows of every red fighter");
        sim.RunUntilOutOfAction("vj", "red-b", FiveMinutes);
        sim.Order("red-mg", new FireAt("rj")).RunUntil(s => s.Unit("rj").IsHeavilySuppressed, OneMinute, "rj heavily suppressed");
        var orderedAt = sim.TimeSeconds;
        sim.Order("rj", new BreakContact(RallyPoint));
        return (sim, orderedAt);
    }

    [Fact]
    public void AD2_a_squad_leader_left_alone_and_heavily_suppressed_does_not_order_its_bound_over_and_over()
    {
        var (sim, orderedAt) = BreakingContactAloneUnderHeavyFire();

        var unableToMoveThroughout = true;
        sim.RunUntil(s =>
        {
            unableToMoveThroughout &= UnableToMove(s.Unit("rj"));
            return s.TimeSeconds >= orderedAt + HalfAMinute.TotalSeconds;
        }, OneMinute, "half a minute after the order");

        Assert.True(unableToMoveThroughout, "precondition: rj is suppressed beyond crawling, unable to move, the whole half minute");
        var bounds = SpecAdvance.Bounds(sim).Where(b => b.Time >= orderedAt).ToList();
        Assert.True(bounds.Count <= 1,
            $"rj, unable to move, ordered {bounds.Count} bounds in half a minute: " +
            string.Join(", ", bounds.Take(5).Select(b => $"{b.Command.Command} at {b.Time:0.0} s")) + (bounds.Count > 5 ? ", ..." : ""));
    }

    [Fact]
    public void AD2_once_the_lone_squad_leader_can_move_again_it_bounds_on_toward_the_rally_point()
    {
        var (sim, _) = BreakingContactAloneUnderHeavyFire();
        sim.RunFor(HalfAMinute);
        var at = sim.Unit("rj").Position.Xy;

        sim.Order("red-mg", new CeaseFire());

        sim.RunUntil(s => at.Y - s.Unit("rj").Position.Y >= SpecAdvance.BoundMinAheadMeters, TwoMinutes,
            $"rj bounds on at least {SpecAdvance.BoundMinAheadMeters} m toward the rally point from {at}");
    }
}
