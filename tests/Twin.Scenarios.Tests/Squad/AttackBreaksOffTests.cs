using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Backlog 0029 part 3 (BO1–BO3): an attacking squad that has lost a third of its members asks its platoon leader to break
/// off, as in 0012, and on its leave breaks contact away from the enemy.
/// <para>
/// The layout is <see cref="BreakContactTests"/>': open ground 240 m × 400 m with a 3 m bank along y = 101. The reference
/// squad, 60 m north of the bank, attacks north. Four red fighters stand on y = 321 and hold fire, except when a test has
/// one of them put a member out of action. The squad's rounds neither hit nor suppress, so red stays in the fight.
/// </para>
/// </summary>
public class AttackBreaksOffTests
{
    private const double RedLine = 321;

    private static readonly Vec2 Leader = new(100, 161);
    private static readonly Vec2 Objective = new(100, 340);
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);
    private static readonly string[] Reds = ["red-a", "red-b", "red-c", "red-d"];

    private static double Bank(Vec2 p) => Math.Max(0, 3 - (0.3 * Math.Abs(p.Y - 101)));

    private static WeaponProfile Harmless(SquadMemberSpec member) =>
        SpecCoverFire.Harmless(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    /// <summary>The squad attacks and has begun to bound; its platoon leader answers requests with <paramref name="answer"/>.</summary>
    private static ScenarioRun Attacking(LeaderAnswer answer)
    {
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithLeader(answer, TimeSpan.FromSeconds(10), permitRadiusMeters: 25)
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 400).WithHeights(Bank).Build())
            .WithSquad(SpecSquad.Reference(), Leader, rules: RulesOfEngagement.ReturnFire, weapons: Harmless);
        for (var i = 0; i < Reds.Length; i++)
        {
            scenario.WithFighter(Reds[i], new Vec2(70 + (20 * i), RedLine), Side.Red, RulesOfEngagement.HoldFire,
                SpecDefenceFire.AlwaysHits(SpecShooting.Rifle));
        }

        var sim = scenario.Build().Order("rj", new Attack(Objective));
        foreach (var red in Reds)
        {
            sim.Order(red, new Watch(new Vec2(0, -1))); // toward the squad, so a red fighter spots whom it is to fire at
        }

        return sim.RunUntil(s => SpecAdvance.Bounds(s).Count > 0, TimeSpan.FromMinutes(5), "the squad begins to bound");
    }

    private static void PutOutOfAction(ScenarioRun sim, params string[] members)
    {
        foreach (var member in members)
        {
            sim.RunUntilOutOfAction(member, "red-b", TwoMinutes);
        }
    }

    private static bool BrokeContact(ScenarioRun sim) =>
        sim.Events.OfType<AdvanceEnded>().Any(e => e.Reason == AdvanceEndReason.ContactBroken);

    /// <summary>How far the members in action are from the red line on average, in meters.</summary>
    private static double FromTheEnemy(ScenarioRun sim) =>
        sim.Squad("r1").Members.Select(m => sim.Unit(m.UnitId)).Where(u => u.Health != Health.OutOfAction)
            .Average(u => RedLine - u.Position.Y);

    [Fact]
    public void BO1_an_attacking_squad_with_a_third_out_of_action_breaks_off_on_its_platoon_leaders_leave()
    {
        var sim = Attacking(LeaderAnswer.Grant);
        string[] fallen = ["k1", "k2", "t1"];
        Assert.True(fallen.Length >= SpecDefenceFire.BreakOffShare * sim.Squad("r1").Members.Count, "precondition: a third of the squad");
        PutOutOfAction(sim, fallen);
        var before = FromTheEnemy(sim);

        sim.RunUntil(BrokeContact, TimeSpan.FromMinutes(30), "the squad breaks off its attack");

        Assert.True(FromTheEnemy(sim) > before, $"{FromTheEnemy(sim):0} m from the enemy, {before:0} m when the third member fell");
    }

    [Fact]
    public void BO2_an_attacking_squad_with_one_member_out_of_action_goes_on()
    {
        var sim = Attacking(LeaderAnswer.Grant);
        PutOutOfAction(sim, "k1");
        var bounds = SpecAdvance.Bounds(sim).Count;

        sim.RunFor(TenMinutes);

        Assert.False(BrokeContact(sim), "the squad broke off after one loss");
        Assert.True(SpecAdvance.Bounds(sim).Count > bounds, "the squad should have bounded on");
    }

    [Fact]
    public void BO3_refused_leave_the_squad_goes_on_with_its_attack()
    {
        var sim = Attacking(LeaderAnswer.Deny);
        PutOutOfAction(sim, "k1", "k2", "t1");
        var bounds = SpecAdvance.Bounds(sim).Count;

        sim.RunFor(TenMinutes);

        Assert.False(BrokeContact(sim), "the squad broke off without leave");
        Assert.True(SpecAdvance.Bounds(sim).Count > bounds, "the squad should have bounded on");
    }
}
