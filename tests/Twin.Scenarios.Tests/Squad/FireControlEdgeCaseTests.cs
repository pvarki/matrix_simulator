using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Edge cases of fire control found in review (backlog 0004 S5b): a member fires back at its own attacker outside its
/// fire area, and after a squad cease fire; a cease fire calls off a distribution already due; a leader that holds fire
/// does not distribute fire on its own; and a team with everyone out of action gets no share of the front. The layout is
/// <see cref="FireControlTests"/>'s: the squad in a row facing north from rj at (100, 61), red-left and red-right 100 m
/// north, here with red-attacker due east of the row's end at (190, 61), firing a rifle that never hits at t1, the
/// easternmost member, once it is ordered to: t1 then has no squad mate in its own fire sector toward it, and red-attacker
/// none of its own side in its sector toward t1.
/// </summary>
public class FireControlEdgeCaseTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    private static readonly Vec2 RedRight = new(140, 161);
    private static readonly string[] PointTeam = ["pj", "k1", "k2"];
    private static readonly string[] CommandTeam = ["rj", "j1", "j2"];
    private static readonly string[] AllThreeRed = ["red-left", "red-right", "red-attacker"];

    private static ScenarioRun Squad(
        bool redRight = true, RulesOfEngagement rules = RulesOfEngagement.ReturnFire, bool redAttacker = true,
        bool redRightHits = false)
    {
        var scenario = Scenario.ForSquadSpotting()
            .WithTerrain(TestMap.Create(widthMeters: 200, heightMeters: 200).Build())
            .WithSquad(SpecSquad.Reference(), new Vec2(100, 61), rules: rules, weapons: NeverHits)
            .WithFighter("red-left", new Vec2(60, 161), Side.Red, RulesOfEngagement.HoldFire);
        if (redAttacker)
        {
            scenario.WithFighter("red-attacker", new Vec2(190, 61), Side.Red, RulesOfEngagement.HoldFire,
                SpecSuppression.NeverHits(SpecShooting.Rifle), experience: Experience.SpecialForces);
        }

        if (redRight)
        {
            scenario.WithFighter("red-right", RedRight, Side.Red, RulesOfEngagement.HoldFire,
                experience: redRightHits ? Experience.SpecialForces : Experience.Regular);
        }

        var sim = scenario.Build();
        return redAttacker ? sim.Order("red-attacker", new Watch(new Vec2(-1, 0))) : sim;
    }

    private static bool IsFireCommand(CommandIssued e) =>
        e.AgentId == "rj" && e.Command.StartsWith(SpecSquad.DirectSquadFireCommand, StringComparison.Ordinal);

    private static ScenarioRun Distributed(ScenarioRun sim) =>
        sim.RunUntil(s => s.Unit("t1").FireArea is not null, TwoMinutes, "t1 has its fire area").RunFor(TimeSpan.FromSeconds(10));

    // red-attacker fires a few shots at the member and stops, so the member's suppression wears off and it returns fire.
    private static ScenarioRun Attacked(ScenarioRun sim, string id)
    {
        sim.RunUntilKnows("red-attacker", id, TwoMinutes);
        sim.Order("red-attacker", new FireAt(id)).RunFor(TimeSpan.FromSeconds(5));
        return sim.Order("red-attacker", new CeaseFire()).RunFor(TimeSpan.FromSeconds(60));
    }

    [Fact]
    public void A_member_fires_back_at_its_own_attacker_outside_its_fire_area()
    {
        var sim = Attacked(Distributed(Squad()), "t1");

        Assert.False(sim.Unit("t1").FireArea!.Covers(sim.Unit("red-attacker").Position.Xy - sim.Unit("t1").Position.Xy),
            "precondition: red-attacker is outside t1's fire area");
        Assert.Contains(sim.Events.OfType<ShotFired>(), e => e.AgentId == "t1" && e.TargetId == "red-attacker");
    }

    [Fact]
    public void After_a_squad_cease_fire_a_member_still_fires_back_at_its_own_attacker()
    {
        // t1 watches east, so rj learns of red-attacker before the cease fire: no new enemy afterwards brings a new
        // distribution, and t1 stays under the cease fire while it is attacked.
        var sim = Squad().Order("t1", new Watch(new Vec2(1, 0)));
        sim.RunUntil(s => AllThreeRed.All(e => s.Simulation.KnowsOf("rj", e)),
            TwoMinutes, "rj knows of all three");
        sim.RunFor(TimeSpan.FromSeconds(20)); // rj's fire distribution reaches everyone
        var ceaseFire = sim.Command("rj", new SquadCeaseFire());
        sim.RunFor(TimeSpan.FromSeconds(20)); // the cease fire reaches everyone

        Attacked(sim, "t1");

        Assert.True(sim.ReceivedBy("t1", ceaseFire)?.Time < sim.ShotsBy("red-attacker")[0].Time,
            "precondition: t1 is under the cease fire when red-attacker opens fire");
        Assert.DoesNotContain(sim.Events.OfType<CommandIssued>(), e => IsFireCommand(e) && e.Time > ceaseFire.Time);
        Assert.Contains(sim.Events.OfType<ShotFired>(), e => e.AgentId == "t1" && e.TargetId == "red-attacker" && e.Time > ceaseFire.Time);
    }

    [Fact]
    public void A_leader_that_holds_fire_does_not_distribute_fire_on_its_own()
    {
        var sim = Squad(rules: RulesOfEngagement.HoldFire);
        sim.RunUntil(s => s.Simulation.KnowsOf("rj", "red-left") && s.Simulation.KnowsOf("rj", "red-right"), TwoMinutes, "rj knows of both");
        sim.RunFor(TimeSpan.FromSeconds(20)); // well past rj's reaction time

        Assert.DoesNotContain(sim.Events.OfType<CommandIssued>(), IsFireCommand);
        Assert.Null(sim.Squad("r1").Front);
        Assert.All(SpecSquad.Reference().Members, m => Assert.Null(sim.Unit(m.UnitId).FireArea));
    }

    [Fact]
    public void A_team_with_everyone_out_of_action_gets_no_share_of_the_front()
    {
        // red-right puts the point team out of action; the front still spans red-left and red-right. With two teams left,
        // the command team's share (the right half, widened) takes in red-right, which in three shares lies only in the
        // point team's. The share is the team's: seen from its leader rj. A member at the team's flank, close to red-right,
        // may see it just outside the share (backlog 0024: the squad now closes in farther).
        var sim = Squad(redAttacker: false, redRightHits: true).Order("red-right", new Watch(new Vec2(0, -1)));
        foreach (var id in PointTeam)
        {
            sim.RunUntilKnows("red-right", id, TwoMinutes);
            sim.RunUntilOutOfAction(id, "red-right", TimeSpan.FromMinutes(5));
        }

        sim.RunUntil(s => s.Simulation.KnowsOf("rj", "red-left") && s.Simulation.KnowsOf("rj", "red-right"), TwoMinutes, "rj knows of both");
        sim.Command("rj", new DirectSquadFire());
        sim.RunFor(TimeSpan.FromSeconds(30)); // the slowest member acts after 3 s, or 3 × that suppressed

        var leader = sim.Unit("rj").Position.Xy;
        Assert.All(CommandTeam, id =>
        {
            var unit = sim.Unit(id);
            Assert.NotEqual(Health.OutOfAction, unit.Health);
            Assert.NotNull(unit.FireArea);
            Assert.True(unit.FireArea.Covers(RedRight - leader), $"{id}'s fire area takes in red-right, seen from rj");
        });
    }

    [Fact]
    public void A_squad_cease_fire_calls_off_a_distribution_already_due()
    {
        // Only red-left in front, so rj learns of no other enemy that would bring a new distribution.
        var sim = Squad(redRight: false);
        sim.RunUntil(s => s.Simulation.KnowsOf("rj", "red-left"), TwoMinutes, "rj knows of red-left");

        sim.Order("rj", new SquadCeaseFire()).RunFor(TimeSpan.FromSeconds(5));

        Assert.DoesNotContain(sim.Events.OfType<CommandIssued>(),
            e => e.AgentId == "rj" && e.Command.StartsWith(SpecSquad.DirectSquadFireCommand, StringComparison.Ordinal) &&
                e.Time > sim.Events.OfType<CommandIssued>().Last(c => c.Command.StartsWith(nameof(SquadCeaseFire), StringComparison.Ordinal)).Time);
    }
}
