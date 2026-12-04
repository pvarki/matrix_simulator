using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// A new contact after the contact was broken (backlog 0006 A2e2, BC4b, *to the point*): the squad leader judges whether
/// the enemy it now sees is the enemy it broke contact with, and if it judges so, uses what it knew of it (product owner,
/// 2026-12-04). It cannot tell one enemy fighter from another; it judges by where the enemy comes from: within
/// <see cref="SpecBreakContact.SameEnemyDegrees"/> of the bearing to that enemy's last known positions. Elsewhere, a new
/// enemy is judged only by what the leader knows of it, as in A2.
/// <para>
/// The layout is <see cref="BreakContactRefinedTests"/>' with two more banks, each hiding one more red fighter from the
/// squad from the start: one along y = 360 north of the four red fighters (red-e at (100, 390)), and one along x = 330
/// east of the squad's way back (red-f at (355, 41)), far enough that no bound ends on it; the map is 400 m wide. The squad breaks contact with the four, a strong enemy, to the rally
/// point (100, 41) behind the 3 m bank along y = 101, and stands there two minutes. Then one fighter it has never seen
/// comes to a crest in its sight: red-e from the north, the direction of the enemy it broke contact with, to (100, 101);
/// or red-f from the east to (330, 41). Alone, either would be a weak enemy. The squad's weapons never hit, and carry ten
/// times the rounds (see <see cref="BreakContactRefinedTests"/>).
/// </para>
/// </summary>
public class BreakContactSameEnemyTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan BreakingContact = TimeSpan.FromMinutes(30);
    private static readonly Vec2 Leader = new(100, 161);
    private static readonly Vec2 RallyPoint = new(100, 41);

    private static readonly (string Id, Vec2 At)[] StrongReds =
    [
        ("red-a", new Vec2(70, 321)), ("red-b", new Vec2(90, 321)), ("red-c", new Vec2(110, 321)), ("red-d", new Vec2(130, 321)),
    ];

    private static readonly (string Id, Vec2 At, Vec2 Crest) FromTheNorth = ("red-e", new Vec2(100, 390), new Vec2(100, 101));
    private static readonly (string Id, Vec2 At, Vec2 Crest) FromTheEast = ("red-f", new Vec2(355, 41), new Vec2(330, 41));

    /// <summary>The bank between the squad and the four red fighters, and the two banks hiding red-e and red-f.</summary>
    private static double Banks(Vec2 p) => Math.Max(
        Math.Max(Bank(p.Y - 101), Bank(p.Y - 360)),
        Bank(p.X - 330));

    private static double Bank(double offsetMeters) => Math.Max(0, 3 - (0.3 * Math.Abs(offsetMeters)));

    private static WeaponProfile NeverHitsWithPlentyOfRounds(SquadMemberSpec member)
    {
        var weapon = SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);
        return weapon with { Rounds = 10 * weapon.Rounds };
    }

    /// <summary>
    /// The squad in contact with the four red fighters, and <paramref name="newcomer"/> hidden behind its bank; breaks
    /// contact to the rally point, waits until the squad has stood there two minutes, then orders the newcomer to its crest.
    /// Returns the run and the time of that order.
    /// </summary>
    private static (ScenarioRun Sim, double ComesAt) NewcomerAfterBreakingContact((string Id, Vec2 At, Vec2 Crest) newcomer)
    {
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 400).WithHeights(Banks).Build())
            .WithSquad(SpecSquad.Reference(), Leader, rules: RulesOfEngagement.ReturnFire, weapons: NeverHitsWithPlentyOfRounds);
        foreach (var (id, at) in StrongReds)
        {
            scenario.WithFighter(id, at, Side.Red, RulesOfEngagement.HoldFire);
        }

        scenario.WithFighter(newcomer.Id, newcomer.At, Side.Red, RulesOfEngagement.HoldFire);
        var sim = scenario.Build();
        sim.RunUntil(s => StrongReds.All(r => s.Simulation.KnowsOf("rj", r.Id)), TwoMinutes, "rj knows of every red fighter");

        var orderedAt = sim.TimeSeconds;
        sim.Order("rj", new BreakContact(RallyPoint));
        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(e => e.Reason == AdvanceEndReason.ContactBroken && e.Time >= orderedAt),
            BreakingContact, "the squad breaks contact");
        var brokenAt = sim.Events.OfType<AdvanceEnded>().First(e => e.Reason == AdvanceEndReason.ContactBroken).Time;
        sim.RunUntil(s => s.Events.OfType<Arrived>().Any(e => e.AgentId == "rj" && e.Time >= brokenAt), FiveMinutes,
            "rj arrives at the rally point");
        sim.RunFor(TwoMinutes);

        var seen = sim.Events.OfType<SpotReported>().FirstOrDefault(e => e.EnemyId == newcomer.Id);
        Assert.False(seen is not null || sim.Simulation.KnowsOf("rj", newcomer.Id),
            $"the layout: nobody in the squad should have seen {newcomer.Id} before it comes; {seen?.AgentId} reported it at " +
            $"t={seen?.Time:0.#}, standing at {(seen is null ? "-" : sim.Events.OfType<AgentMoved>().LastOrDefault(e => e.AgentId == seen.AgentId && e.Time <= seen.Time)?.Position.ToString())}");
        var comesAt = sim.TimeSeconds;
        sim.Order(newcomer.Id, new MoveTo(newcomer.Crest));
        sim.RunUntil(s => s.Simulation.KnowsOf("rj", newcomer.Id), TenMinutes, $"rj learns of {newcomer.Id} on its crest");
        return (sim, comesAt);
    }

    private static int StrikesBy(ScenarioRun sim, double after) => sim.Events.OfType<CommandIssued>()
        .Count(e => e.AgentId == "rj" && e.Time > after && e.Command.StartsWith(nameof(TakeObjective), StringComparison.Ordinal));

    private static bool FiredAt(ScenarioRun sim, string enemyId, double after) => sim.Events.OfType<ShotFired>()
        .Any(e => e.Time > after && sim.Squad("r1").Contains(e.AgentId) && e.TargetId == enemyId);

    /// <summary>Degrees between the bearings from rj to <paramref name="point"/> and to the middle of the four red fighters.</summary>
    private static double OffTheBrokenContact(ScenarioRun sim, Vec2 point)
    {
        var rj = sim.Unit("rj").Position.Xy;
        var middle = new Vec2(StrongReds.Average(r => r.At.X), StrongReds.Average(r => r.At.Y));
        var a = (point - rj).Normalized();
        var b = (middle - rj).Normalized();
        return Math.Acos(Math.Clamp(a.Dot(b), -1, 1)) * 180 / Math.PI;
    }

    [Fact]
    public void BC4b_a_new_enemy_from_the_direction_of_the_enemy_the_squad_broke_contact_with_is_judged_that_enemy_and_not_struck()
    {
        var (sim, comesAt) = NewcomerAfterBreakingContact(FromTheNorth);
        Assert.True(OffTheBrokenContact(sim, FromTheNorth.Crest) < SpecBreakContact.SameEnemyDegrees,
            "the layout: red-e should come from the direction of the enemy the squad broke contact with");
        var bounds = SpecAdvance.Bounds(sim).Count;

        sim.RunFor(TwoMinutes);

        Assert.Equal(0, StrikesBy(sim, comesAt));
        Assert.Equal(bounds, SpecAdvance.Bounds(sim).Count);
        Assert.True(FiredAt(sim, FromTheNorth.Id, comesAt), "the squad should hold and fire at red-e");
    }

    [Fact]
    public void BC4b_a_weak_new_enemy_from_another_direction_is_judged_by_what_the_leader_knows_of_it_and_struck()
    {
        var (sim, comesAt) = NewcomerAfterBreakingContact(FromTheEast);
        Assert.True(OffTheBrokenContact(sim, FromTheEast.Crest) > SpecBreakContact.SameEnemyDegrees,
            "the layout: red-f should come from another direction than the enemy the squad broke contact with");

        sim.RunUntil(s => StrikesBy(s, comesAt) > 0, TwoMinutes, "rj strikes red-f, a weak enemy (A2)");
    }
}
