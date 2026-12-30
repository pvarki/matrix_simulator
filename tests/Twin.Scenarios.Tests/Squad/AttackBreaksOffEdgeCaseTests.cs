using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Backlog 0029 part 3, edge cases found in review: leave that comes in the middle of a bound, the wait for it (0012 WT2:
/// the squad holds and fires), and no answer. The layout is <see cref="AttackBreaksOffTests"/>'.
/// </summary>
public class AttackBreaksOffEdgeCaseTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly string[] Reds = ["red-a", "red-b", "red-c", "red-d"];

    private static WeaponProfile Harmless(SquadMemberSpec member) =>
        SpecCoverFire.Harmless(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    /// <summary>
    /// An attacking squad that has lost two members and has just begun another bound when the third is fired on and falls.
    /// </summary>
    private static ScenarioRun ThirdMemberFallsOnABound(LeaderAnswer answer, TimeSpan after)
    {
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithLeader(answer, after, permitRadiusMeters: 25)
            .WithExposedBoundAnswer(LeaderAnswer.Grant, TimeSpan.FromSeconds(1))
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 400).WithHeights(p => Math.Max(0, 3 - (0.3 * Math.Abs(p.Y - 101)))).Build())
            .WithSquad(SpecSquad.Reference(), new Vec2(100, 161), rules: RulesOfEngagement.ReturnFire, weapons: Harmless);
        for (var i = 0; i < Reds.Length; i++)
        {
            scenario.WithFighter(Reds[i], new Vec2(70 + (20 * i), 321), Side.Red, RulesOfEngagement.HoldFire,
                SpecDefenceFire.AlwaysHits(SpecShooting.Rifle));
        }

        var sim = scenario.Build().Order("rj", new Attack(new Vec2(100, 340)));
        foreach (var red in Reds)
        {
            sim.Order(red, new Watch(new Vec2(0, -1)));
        }

        sim.RunUntil(s => SpecAdvance.Bounds(s).Count > 0, TimeSpan.FromMinutes(5), "the squad begins to bound");
        sim.RunUntilOutOfAction("k1", "red-b", TwoMinutes);
        sim.RunUntilOutOfAction("k2", "red-b", TwoMinutes);
        var bounds = SpecAdvance.Bounds(sim).Count;
        sim.RunUntil(s => SpecAdvance.Bounds(s).Count > bounds, TimeSpan.FromMinutes(5), "another bound");
        sim.RunUntilOutOfAction("t1", "red-b", TwoMinutes);
        return sim;
    }

    private static bool LeftTheAttack(ScenarioRun sim) =>
        sim.Events.OfType<CommandIssued>().Any(c => c.Command.StartsWith(nameof(BreakContact), StringComparison.Ordinal));

    [Fact]
    public void Leave_in_the_middle_of_a_bound_stops_the_bounding_team()
    {
        var sim = ThirdMemberFallsOnABound(LeaderAnswer.Grant, after: TimeSpan.FromSeconds(1));
        sim.RunUntil(LeftTheAttack, TimeSpan.FromSeconds(30), "the squad breaks contact");
        var members = sim.Squad("r1").Members.Select(m => m.UnitId).Where(id => sim.Unit(id).Health != Health.OutOfAction).ToList();
        var from = members.ToDictionary(id => id, id => sim.Unit(id).Position.Y);

        // Red is north. In the first minute nobody goes on toward it.
        var farthest = sim.Sample(TimeSpan.FromMinutes(1), s => members.Max(id => s.Unit(id).Position.Y - from[id])).Max(x => x.Value);

        Assert.True(farthest <= 2, $"a member went on {farthest:0.0} m toward the enemy");
    }

    [Fact]
    public void While_it_waits_for_the_answer_the_squad_begins_no_bound()
    {
        var sim = ThirdMemberFallsOnABound(LeaderAnswer.Grant, after: TimeSpan.FromSeconds(100));
        sim.RunFor(TimeSpan.FromSeconds(1));
        var bounds = SpecAdvance.Bounds(sim).Count;

        sim.RunFor(TimeSpan.FromSeconds(95));

        Assert.False(LeftTheAttack(sim), "the squad broke off before the answer");
        Assert.Equal(bounds, SpecAdvance.Bounds(sim).Count);
    }

    [Fact]
    public void Without_an_answer_the_squad_goes_on_with_its_attack()
    {
        var sim = ThirdMemberFallsOnABound(LeaderAnswer.NoAnswer, after: TimeSpan.Zero);
        var bounds = SpecAdvance.Bounds(sim).Count;

        sim.RunFor(TimeSpan.FromMinutes(10));

        Assert.False(LeftTheAttack(sim), "the squad broke off without leave");
        Assert.True(SpecAdvance.Bounds(sim).Count > bounds, "the squad should have bounded on");
    }
}
