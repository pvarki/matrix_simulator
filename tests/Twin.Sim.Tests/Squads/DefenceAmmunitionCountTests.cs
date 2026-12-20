using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Sim.Tests.Squads;

/// <summary>
/// How a defending squad's ammunition is counted (backlog 0023, decided 2026-12-19): the rounds its members in action have
/// left over the rounds their weapons carry full, all added up. Not the average of the members' shares, not the lowest
/// share, and not counting members out of action. And "at or below a fifth": exactly a fifth already withdraws.
/// <para>
/// These tests set members' rounds and health directly (internal to the simulation), which a scenario cannot. The ground is
/// that of <c>SquadAmmunitionWithdrawalTests</c>: an open, flat field; the reference squad defends a 50 m circle around
/// (200, 300) against a threat to the north; three red fighters holding fire lie prone behind a mound at y = 720 while the
/// squad prepares and then stand up, at least 350 m from every member (beyond the last retreat limit, so the points alone
/// never make the squad withdraw). No one shoots.
/// </para>
/// </summary>
public class DefenceAmmunitionCountTests
{
    private const double RadiusMeters = 50;
    private const int RedCount = 3;
    private const string Gunner = "kk";

    private static readonly SquadSpec Reference = SpecSquad.Reference();
    private static readonly IReadOnlyList<string> Members = Reference.Members.Select(m => m.UnitId).ToList();
    private static readonly IReadOnlyList<string> Reds = Enumerable.Range(1, RedCount).Select(i => $"red-{i:000}").ToList();
    private static readonly Vec2 Centre = new(200, 300);

    private static readonly TimeSpan Preparation = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan Spotting = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Watching = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan DecidesWithin = TimeSpan.FromSeconds(10);

    // ---- The arithmetic ----

    /// <summary>
    /// 0023 ammunition: a full machine gun (500 rounds) and eight empty rifles (150 each) make 500 / 1700 of the squad's
    /// rounds, not the average of the shares (1/9).
    /// </summary>
    [Fact]
    public void The_squads_ammunition_adds_up_rounds_not_shares()
    {
        (int, int)[] members = [(500, 500), .. Enumerable.Repeat((0, 150), 8)];

        Assert.Equal(500.0 / 1700, DefenceFightPoints.SquadAmmunition(members), 1e-12);
    }

    /// <summary>0023 ammunition: a squad whose members carry no rounds at all counts as full: nothing to run out of.</summary>
    [Fact]
    public void A_squad_that_carries_no_rounds_counts_as_full()
    {
        Assert.Equal(1.0, DefenceFightPoints.SquadAmmunition([]));
        Assert.Equal(1.0, DefenceFightPoints.SquadAmmunition([(0, 0)]));
    }

    // ---- In a squad ----

    private static ScenarioRun Prepared(double ammunition)
    {
        var map = TestMap.Create(widthMeters: 400, heightMeters: 760).WithMound(fromX: 150, fromY: 720, toX: 250, toY: 722, height: 0.8);
        var sim = Scenario.ForSquad()
            .WithSquadDoctrine(SpecDefenceFight.FightingDoctrine)
            .WithTerrain(map.Build())
            .WithSquad(Reference, new(188, 300), weapons: m => m.UnitId == Gunner ? SpecSuppression.MachineGun : SpecShooting.Rifle, ammunition: ammunition)
            .WithFireLine("red", new(200, 730), new(0, -1), RedCount, 1.5, Side.Red, RulesOfEngagement.HoldFire)
            .Build();
        foreach (var id in Reds)
        {
            sim.Order(id, new SetPosture(Posture.Prone));
        }

        sim.Order("rj", new DefendArea(DefenceArea.Circle(Centre, RadiusMeters), new ObservationSector(new(0, 1), 60)));
        sim.RunUntilLogged<SquadDefencePrepared>(Preparation, "the squad prepared");
        Assert.DoesNotContain(Reds, id => sim.Simulation.KnowsOf("rj", id));
        return sim;
    }

    private static void StandUp(ScenarioRun sim)
    {
        foreach (var id in Reds)
        {
            sim.Order(id, new SetPosture(Posture.Standing));
        }

        sim.RunUntil(s => Reds.All(id => s.Simulation.KnowsOf("rj", id)), Spotting, "the leader knows of every red fighter");
        var nearest = SpecWithdrawal.NearestMeters(Members.Select(id => sim.Unit(id).Position.Xy), Reds.Select(id => sim.Unit(id).Position.Xy));
        Assert.True(nearest > 300, $"the ground: the nearest red fighter stood {nearest:0.#} m from the squad");
    }

    /// <summary>
    /// The machine gunner full, every rifle empty: 500 / 1700 ≈ 0.29 of the squad's rounds, above a fifth; the average
    /// share (1/9) is below it. The reds stand up and the squad is watched (<c>Until</c>). Then the gunner falls out of
    /// action: the members in action have no rounds left, and the run goes on until the leader decides.
    /// </summary>
    private static readonly Lazy<(ScenarioRun Sim, double Until, SquadWithdrawalDecided Decided)> Uneven = new(() =>
    {
        var sim = Prepared(ammunition: 1);
        foreach (var id in Members.Where(id => id != Gunner))
        {
            sim.Simulation.GetUnit(id).RoundsLeft = 0;
        }

        StandUp(sim);
        sim.RunFor(Watching);
        var until = sim.TimeSeconds;
        Assert.Empty(SpecWithdrawal.Decisions(sim)); // the total, above a fifth, holds; checked first so the next step means something
        sim.Simulation.GetUnit(Gunner).Health = Health.OutOfAction;
        var decided = sim.RunUntilLogged<SquadWithdrawalDecided>(DecidesWithin, "the leader decides to withdraw, out of ammunition");
        return (sim, until, decided);
    });

    /// <summary>0023 ammunition: a full machine gun keeps a squad of empty rifles above a fifth: it does not withdraw.</summary>
    [Fact]
    public void A_full_machine_gun_keeps_a_squad_of_empty_rifles_from_withdrawing()
    {
        var run = Uneven.Value;

        Assert.DoesNotContain(SpecWithdrawal.Decisions(run.Sim), e => e.Time <= run.Until);
    }

    /// <summary>0023 ammunition: the rounds of a member out of action do not count: with the gunner down the squad withdraws.</summary>
    [Fact]
    public void The_rounds_of_a_member_out_of_action_do_not_count()
    {
        var decided = Uneven.Value.Decided;

        Assert.Equal(WithdrawalReason.LowAmmunition, decided.Reason);
        Assert.Equal(0.0, decided.Ammunition, 1e-12);
    }

    /// <summary>
    /// 0023 ammunition: exactly a fifth of the rounds, where the contact drill stops firing on its own (0006), already
    /// withdraws.
    /// </summary>
    [Fact]
    public void A_squad_at_exactly_a_fifth_of_its_rounds_withdraws()
    {
        var sim = Prepared(ammunition: 0.2);
        Assert.All(Members, id => Assert.Equal(sim.Simulation.GetUnit(id).Combatant!.Weapon.Rounds / 5, sim.Simulation.GetUnit(id).RoundsLeft));

        StandUp(sim);
        var decided = sim.RunUntilLogged<SquadWithdrawalDecided>(DecidesWithin, "the leader decides to withdraw, out of ammunition");

        Assert.Equal(WithdrawalReason.LowAmmunition, decided.Reason);
        Assert.Equal(0.2, decided.Ammunition, 1e-12);
    }
}
