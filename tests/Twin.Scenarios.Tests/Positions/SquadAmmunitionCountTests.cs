using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// How a defending squad's ammunition is counted (backlog 0023, decided 2026-12-19): the rounds its members in action have
/// left over the rounds their weapons carry full, all added up. Not the average of the members' shares, not the lowest
/// share, and not counting members out of action. And "at or below a fifth": exactly a fifth already withdraws.
/// <para>
/// The ground is that of <see cref="SquadAmmunitionWithdrawalTests"/>: an open, flat field; the reference squad, its
/// machine gunner <c>kk</c> with the <see cref="SpecSuppression.MachineGun"/> (500 rounds) and the rest with rifles (150),
/// defends a 50 m circle around (200, 300) against a threat to the north. Three red fighters holding fire lie prone behind
/// a mound at y = 720 while the squad prepares, then stand up, at least 350 m from every member: beyond the last retreat
/// limit, so the points alone never make the squad withdraw. The squad holds fire.
/// </para>
/// </summary>
public class SquadAmmunitionCountTests
{
    private const double RadiusMeters = 50;
    private const int RedCount = 3;
    private const string Gunner = "kk";
    private const string Shooter = "red-shooter";

    /// <summary>The red shooter that puts the gunner out of action arrives this far north of it.</summary>
    private const double ShooterOffMeters = 25;

    private static readonly SquadSpec Reference = SpecSquad.Reference();
    private static readonly IReadOnlyList<string> Members = Reference.Members.Select(m => m.UnitId).ToList();
    private static readonly IReadOnlyList<string> Reds = Enumerable.Range(1, RedCount).Select(i => $"red-{i:000}").ToList();
    private static readonly Vec2 Centre = new(200, 300);

    private static readonly TimeSpan Preparation = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan Spotting = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Watching = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan DecidesWithin = TimeSpan.FromSeconds(10);

    /// <summary>Two real hits from 25 m with the rifle (0002) come well within this.</summary>
    private static readonly TimeSpan ShootingDown = TimeSpan.FromMinutes(3);

    private static WeaponProfile WeaponOf(SquadMemberSpec member) => member.UnitId == Gunner ? SpecSuppression.MachineGun : SpecShooting.Rifle;

    /// <summary>
    /// The squad, its members' rounds set by <paramref name="ammunition"/> and <paramref name="rounds"/> as in
    /// <see cref="Scenario.WithSquad"/>, ordered to defend with the reds prone behind the mound, run until it is prepared.
    /// </summary>
    private static ScenarioRun Prepared(double ammunition = 1, Func<SquadMemberSpec, int?>? rounds = null)
    {
        var map = TestMap.Create(widthMeters: 400, heightMeters: 760).WithMound(fromX: 150, fromY: 720, toX: 250, toY: 722, height: 0.8);
        var sim = Scenario.ForSquad()
            .WithSquadDoctrine(SpecDefenceFight.FightingDoctrine)
            .WithTerrain(map.Build())
            .WithSquad(Reference, new(188, 300), weapons: WeaponOf, ammunition: ammunition, rounds: rounds)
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

    /// <summary>Every red fighter stands up; runs until the leader knows of all of them. Checks they stand beyond 300 m.</summary>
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
    /// The machine gunner full, every rifle empty: 500 / 1700 ≈ 0.29 of the squad's rounds, above a fifth, while the
    /// average share (1/9) and the lowest (0) are below it. The reds stand up and the squad is watched (<c>Until</c>). Then
    /// a red shooter arrives 25 m from the gunner and puts it out of action (<c>Down</c>): the members still in action have
    /// no rounds, and the run goes on until the leader decides.
    /// </summary>
    private static readonly Lazy<(ScenarioRun Sim, double Until, double Down, SquadWithdrawalDecided Decided)> Uneven = new(() =>
    {
        var sim = Prepared(rounds: m => m.UnitId == Gunner ? null : 0);
        StandUp(sim);
        sim.RunFor(Watching);
        var until = sim.TimeSeconds;
        Assert.Empty(SpecWithdrawal.Decisions(sim)); // the total, above a fifth, holds; checked first so the next step means something
        sim.AddFighter(Shooter, sim.Unit(Gunner).Position.Xy + new Vec2(0, ShooterOffMeters), Side.Red, RulesOfEngagement.HoldFire);
        var down = sim.RunUntilOutOfAction(Gunner, Shooter, ShootingDown);
        var decided = sim.RunUntilLogged<SquadWithdrawalDecided>(DecidesWithin, "the leader decides to withdraw, out of ammunition");
        return (sim, until, down, decided);
    });

    /// <summary>
    /// 0023 ammunition: the squad's rounds are added up: a full machine gun keeps a squad of empty rifles above a fifth, so
    /// it does not withdraw.
    /// </summary>
    [Fact]
    public void A_full_machine_gun_keeps_a_squad_of_empty_rifles_from_withdrawing()
    {
        var run = Uneven.Value;

        Assert.Equal(0, run.Sim.Unit("j1").RoundsLeft);
        Assert.DoesNotContain(SpecWithdrawal.Decisions(run.Sim), e => e.Time <= run.Until);
    }

    /// <summary>
    /// 0023 ammunition: the rounds of a member out of action do not count: once the gunner is down the squad has none left,
    /// and withdraws.
    /// </summary>
    [Fact]
    public void The_rounds_of_a_member_out_of_action_do_not_count()
    {
        var run = Uneven.Value;

        Assert.Equal(WithdrawalReason.LowAmmunition, run.Decided.Reason);
        Assert.True(run.Decided.Time >= run.Down, $"the leader decided at t={run.Decided.Time:0.#} s, before the gunner fell at t={run.Down:0.#} s");
        Assert.Equal(0.0, run.Decided.Ammunition, 1e-12);
    }

    /// <summary>
    /// 0023 ammunition: exactly a fifth of the rounds, where the contact drill stops firing on its own (0006), already
    /// withdraws.
    /// </summary>
    [Fact]
    public void A_squad_at_exactly_a_fifth_of_its_rounds_withdraws()
    {
        var sim = Prepared(ammunition: 0.2);
        Assert.All(Reference.Members, m => Assert.Equal(WeaponOf(m).Rounds / 5, sim.Unit(m.UnitId).RoundsLeft));

        StandUp(sim);
        var decided = sim.RunUntilLogged<SquadWithdrawalDecided>(DecidesWithin, "the leader decides to withdraw, out of ammunition");

        Assert.Equal(WithdrawalReason.LowAmmunition, decided.Reason);
        Assert.Equal(0.2, decided.Ammunition, 1e-12);
    }
}
