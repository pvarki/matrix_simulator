using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Backlog 0006 part A2e, edge cases found in implementation review: every enemy of the contact goes out of action while the
/// squad breaks contact.
/// <para>
/// BC5's layout (see <see cref="BreakContactTests"/>): open flat ground 320 m × 500 m, the reference squad reconnoitring
/// north from rj at (100, 141), four red fighters from (170, 261), the first firing on the squad with a weapon that never
/// hits. Four blue fighters stand in a column from (60, 300), north-west of the red ones and behind red-a's watch, watching
/// them and holding fire until ordered to fire at them (the squad lies well off their line of fire).
/// </para>
/// </summary>
public class BreakContactEdgeCaseTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly string[] Reds = ["red-a", "red-b", "red-c", "red-d"];

    private static WeaponProfile NeverHits(SquadMemberSpec member) =>
        SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    private static ScenarioRun BreakingContactOnItsOwn()
    {
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 320, heightMeters: 500).Build())
            .WithSquad(SpecSquad.Reference(), new Vec2(100, 141), rules: RulesOfEngagement.ReturnFire, weapons: NeverHits);
        for (var i = 0; i < Reds.Length; i++)
        {
            scenario.WithFighter(Reds[i], new Vec2(170 + (i * 10), 261), Side.Red,
                i == 0 ? RulesOfEngagement.FreeFire : RulesOfEngagement.HoldFire, weapon: SpecSuppression.NeverHits(SpecShooting.Rifle));
            scenario.WithFighter($"blue-{i}", new Vec2(60, 300 + (i * 10)), Side.Blue, RulesOfEngagement.HoldFire);
        }

        var sim = scenario.Build().Order("rj", new Reconnoitre(new Vec2(100, 481))).Order("red-a", new Watch(new Vec2(0, -1)));
        for (var i = 0; i < Reds.Length; i++)
        {
            sim.Order($"blue-{i}", new Watch(new Vec2(1, -0.35)));
        }

        sim.RunUntil(s => s.Events.OfType<CommandIssued>().Any(e => e.AgentId == "rj" &&
                e.Command.StartsWith(nameof(BreakContact), StringComparison.Ordinal)),
            TimeSpan.FromMinutes(3), "rj breaks contact on its own");
        return sim;
    }

    [Fact]
    public void A_squad_breaking_contact_on_its_own_whose_enemy_is_all_put_out_of_action_breaks_contact_and_holds_where_it_is()
    {
        var sim = BreakingContactOnItsOwn();
        for (var i = 0; i < Reds.Length; i++)
        {
            sim.Order($"blue-{i}", new FireAt(Reds[i]));
        }

        sim.RunUntil(s => Reds.All(r => s.Unit(r).Health == Health.OutOfAction), TimeSpan.FromMinutes(5), "every red fighter out of action");
        var downAt = sim.TimeSeconds;

        // Out of contact once no member has been in sight of an enemy in action, nor under fire, for 60 s (BC3).
        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(e => e.Reason == AdvanceEndReason.ContactBroken),
            TimeSpan.FromSeconds(SpecBreakContact.OutOfContactSeconds + 5), "the squad breaks contact");
        Assert.True(sim.Events.OfType<AdvanceEnded>().Single(e => e.Reason == AdvanceEndReason.ContactBroken).Time <=
            downAt + SpecBreakContact.OutOfContactSeconds + 1);

        // With no rally point it holds where it is and waits for the platoon leader (BC5): no march to its far point.
        var at = sim.Unit("rj").Position.Xy;
        sim.RunFor(TwoMinutes);
        Assert.True(sim.Unit("rj").Position.Xy.DistanceTo(at) <= 1,
            $"rj moved {sim.Unit("rj").Position.Xy.DistanceTo(at):0.#} m after breaking contact");
    }
}
