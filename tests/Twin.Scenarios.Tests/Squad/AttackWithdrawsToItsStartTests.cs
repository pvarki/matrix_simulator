using Twin.Sim.Combat;
using Twin.Sim.Command;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.World;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Backlog 0029 part 3, BO4 (decided 2026-12-30): a squad that breaks off its attack goes back, every member in action, to
/// where the attack started, also once it is out of contact, and does not strike again on its way.
/// <para>
/// Open ground 240 m × 400 m with a 3 m bank along y = 101 and a 6 m one along y = 285. The reference squad starts behind
/// the first, so it learns of the enemy only on its way north. Red fighters stand on y = 261 and hold fire, except to put
/// three members out of action; behind the second bank they are out of sight. The squad's rounds neither hit nor suppress.
/// </para>
/// </summary>
public class AttackWithdrawsToItsStartTests
{
    private const double BankInFrontOfTheStart = 101;
    private const double RedLine = 261;
    private const double BehindTheRedBank = 315;

    private static readonly Vec2 Start = new(100, 61);
    private static readonly string[] AllReds = ["red-a", "red-b", "red-c", "red-d"];

    private static double Banks(Vec2 p) =>
        Math.Max(0, Math.Max(3 - (0.3 * Math.Abs(p.Y - BankInFrontOfTheStart)), 6 - (0.3 * Math.Abs(p.Y - 285))));

    private static WeaponProfile Harmless(SquadMemberSpec member) =>
        SpecCoverFire.Harmless(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);

    private static IEnumerable<string> Reds(ScenarioRun sim) => AllReds.Where(id => sim.Simulation.Units.Any(u => u.Id == id));

    /// <summary>The squad at <paramref name="start"/> has the order to attack north, against <paramref name="reds"/> red fighters.</summary>
    private static ScenarioRun Attacking(TestMap map, Vec2 start, int reds)
    {
        var scenario = Scenario.ForSquadSpotting()
            .WithSquadDoctrine(SpecAdvance.Doctrine)
            .WithLeader(LeaderAnswer.Grant, TimeSpan.FromSeconds(1), permitRadiusMeters: 25)
            .WithTerrain(map.Build())
            .WithSquad(SpecSquad.Reference(), start, rules: RulesOfEngagement.ReturnFire, weapons: Harmless);
        for (var i = 0; i < reds; i++)
        {
            scenario.WithFighter(AllReds[i], new Vec2(70 + (20 * i), RedLine), Side.Red, RulesOfEngagement.HoldFire,
                SpecDefenceFire.AlwaysHits(SpecShooting.Rifle));
        }

        var sim = scenario.Build().Order("rj", new Attack(new Vec2(100, 340)));
        foreach (var red in Reds(sim))
        {
            sim.Order(red, new Watch(new Vec2(0, -1)));
        }

        return sim;
    }

    /// <summary>A third of the squad falls, and it breaks off its attack.</summary>
    private static ScenarioRun LoseAThird(ScenarioRun sim)
    {
        foreach (var member in new[] { "k1", "k2", "t1" })
        {
            sim.RunUntilOutOfAction(member, "red-b", TimeSpan.FromMinutes(2));
        }

        return sim.RunUntil(
            s => s.Events.OfType<CommandIssued>().Any(c => c.Command.StartsWith(nameof(BreakContact), StringComparison.Ordinal)),
            TimeSpan.FromSeconds(30), "the squad breaks contact");
    }

    /// <summary>The squad has attacked past y = 140, lost a third of its members there and is breaking off its attack.</summary>
    private static ScenarioRun BreakingOff(int reds = 4, bool waterAtTheStart = false)
    {
        var map = TestMap.Create(widthMeters: 240, heightMeters: 400).WithHeights(Banks);
        if (waterAtTheStart)
        {
            map.Fill(TerrainClass.Water, fromX: 40, fromY: Start.Y - 16, toX: 160, toY: Start.Y - 4);
        }

        var sim = Attacking(map, Start, reds);
        sim.RunUntil(s => s.Unit("rj").Position.Y > 140, TimeSpan.FromMinutes(20), "the leader is past y = 140");
        return LoseAThird(sim);
    }

    /// <summary>...and the enemy has gone out of its sight, so the squad is out of contact, still short of its start.</summary>
    private static ScenarioRun OutOfContactOnTheWay(int reds = 4, bool waterAtTheStart = false)
    {
        var sim = BreakingOff(reds, waterAtTheStart);
        RedsGoTo(sim, BehindTheRedBank);
        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(e => e.Reason == AdvanceEndReason.ContactBroken),
            TimeSpan.FromMinutes(5), "out of contact");
        Assert.NotEmpty(NotBack(sim)); // precondition: contact is lost before the squad is back
        return sim;
    }

    /// <summary>The enemy comes back in sight of the open ground, and a member has spotted it.</summary>
    private static void EnemyComesInSightAgain(ScenarioRun sim)
    {
        var from = sim.TimeSeconds;
        RedsGoTo(sim, RedLine + 20); // on the bank's near slope
        sim.RunUntil(s => s.Events.OfType<EnemySpotted>().Any(e => e.Time > from && AllReds.Contains(e.EnemyId)),
            TimeSpan.FromMinutes(3), "a member spots the enemy again");
    }

    private static void RedsGoTo(ScenarioRun sim, double y)
    {
        foreach (var red in Reds(sim))
        {
            sim.Order(red, new MoveTo(new Vec2(sim.Unit(red).Position.X, y)));
        }
    }

    /// <summary>
    /// The members in action that are not back: a member still in front of the bank the attack started behind, or the leader
    /// farther from its start than the objective radius (0006 AD7).
    /// </summary>
    private static List<string> NotBack(ScenarioRun sim) =>
        sim.Squad("r1").Members.Select(m => sim.Unit(m.UnitId))
            .Where(u => u.Health != Health.OutOfAction && (u.Position.Y > BankInFrontOfTheStart ||
                (u.Id == "rj" && u.Position.Xy.DistanceTo(Start) > SpecAdvance.ObjectiveRadiusMeters)))
            .Select(u => $"{u.Id} at {u.Position.Xy}").ToList();

    [Fact]
    public void BO4_every_member_goes_back_to_the_start_when_the_enemy_is_soon_out_of_sight()
    {
        var sim = OutOfContactOnTheWay();

        sim.RunFor(TimeSpan.FromMinutes(5));

        Assert.Empty(NotBack(sim));
    }

    [Fact]
    public void BO4_every_member_goes_back_to_the_start_when_the_enemy_stays_in_sight()
    {
        var sim = BreakingOff();

        sim.RunFor(TimeSpan.FromMinutes(25));

        Assert.Empty(NotBack(sim));
    }

    /// <summary>Four red fighters are a strong enemy, three a weak one, which a squad may strike on its own (0006 AW1).</summary>
    [Theory]
    [InlineData(4)]
    [InlineData(3)]
    public void BO4_the_squad_goes_on_back_when_the_enemy_comes_in_sight_again_on_the_way(int reds)
    {
        var sim = OutOfContactOnTheWay(reds);
        EnemyComesInSightAgain(sim);

        sim.RunFor(TimeSpan.FromMinutes(25));

        Assert.Empty(NotBack(sim));
    }

    [Fact]
    public void In_contact_again_on_the_way_back_only_the_bounding_team_moves()
    {
        var sim = OutOfContactOnTheWay();
        EnemyComesInSightAgain(sim);
        var from = sim.TimeSeconds;
        sim.RunUntil(s => SpecAdvance.Bounds(s).Any(b => b.Time >= from), TimeSpan.FromMinutes(1), "the leader orders a bound");
        var bounding = SpecAdvance.Bounds(sim)[^1].Team;

        var others = sim.Squad("r1").Members.Where(m => m.Team != bounding).Select(m => m.UnitId)
            .Where(id => sim.Unit(id).Health != Health.OutOfAction).ToList();
        sim.RunFor(TimeSpan.FromSeconds(2)); // to stop
        var moving = sim.Sample(TimeSpan.FromSeconds(10), s => others.Count(id => s.Unit(id).Velocity.Length > 0.01)).Max(x => x.Value);

        Assert.Equal(0, moving);
    }

    [Fact]
    public void A_member_whose_place_at_the_start_is_in_water_goes_back_too_and_the_withdrawal_ends()
    {
        var sim = OutOfContactOnTheWay(waterAtTheStart: true);
        var from = sim.TimeSeconds;

        sim.RunFor(TimeSpan.FromMinutes(5));

        Assert.Empty(NotBack(sim));
        Assert.Contains(sim.Events.OfType<Arrived>(), e => e.Time > from && e.AgentId == "rj"); // logged once every member is in place
    }

    [Fact]
    public void With_the_map_edge_behind_it_a_squad_that_breaks_off_does_not_go_toward_the_enemy()
    {
        var start = new Vec2(100, 4);
        var sim = Attacking(TestMap.Create(widthMeters: 240, heightMeters: 400), start, reds: 4);
        LoseAThird(sim); // from the first moment, before the squad has got anywhere
        Assert.True(sim.Unit("rj").Position.Y < 10, "precondition: the leader has the map edge behind it");
        var members = sim.Squad("r1").Members.Select(m => m.UnitId).Where(id => sim.Unit(id).Health != Health.OutOfAction).ToList();
        var nearest = members.Max(id => sim.Unit(id).Position.Y);

        sim.RunFor(TimeSpan.FromMinutes(10));

        Assert.True(members.Max(id => sim.Unit(id).Position.Y) <= nearest + 2, "a member has gone toward the enemy");
    }
}
