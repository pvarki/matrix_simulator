using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Backlog 0029 part 2 (AM4–AM6): in a lull a member short of rounds gets some from the team mates beside it, the living and
/// the fallen, but never across weapons.
/// <para>
/// The reference squad stands in a row, 3 m apart, on flat open ground and holds fire. It has 8 riflemen (150 rounds each)
/// and the machine gunner kk (500). Nobody fires unless a test says so.
/// </para>
/// </summary>
public class AmmunitionSharingTests
{
    private const string Gunner = "kk";

    private static readonly Vec2 Leader = new(100, 41);
    private static readonly TimeSpan ThreeMinutes = TimeSpan.FromMinutes(3);
    private static readonly string[] Riflemen = ["rj", "j1", "j2", "pj", "k1", "k2", "vj", "t1"];

    private static WeaponProfile WeaponOf(SquadMemberSpec member) =>
        member.UnitId == Gunner ? SpecSuppression.MachineGun : SpecShooting.Rifle;

    private static Scenario Squad() =>
        Scenario.ForSquad()
            .WithTerrain(TestMap.Create(widthMeters: 240, heightMeters: 320).Build())
            .WithSquad(SpecSquad.Reference(), Leader, weapons: WeaponOf);

    private static int Rounds(ScenarioRun sim, params string[] ids) => ids.Sum(id => sim.Unit(id).RoundsLeft);

    [Fact]
    public void AM4_a_member_without_rounds_gets_some_from_the_team_mates_beside_it()
    {
        var sim = Squad().WithRoundsLeft("k1", 0).Build();
        var before = Rounds(sim, Riflemen);

        sim.RunFor(ThreeMinutes);

        // At least a fifth of a full load, the share at which a soldier is short of rounds.
        Assert.True(sim.Unit("k1").RoundsLeft >= SpecShooting.Rifle.Rounds / 5, $"k1 has {sim.Unit("k1").RoundsLeft} rounds");
        Assert.Equal(before, Rounds(sim, Riflemen));
    }

    [Fact]
    public void AM5_the_machine_gunner_gets_no_rifle_rounds()
    {
        var sim = Squad().WithRoundsLeft(Gunner, 0).Build();

        sim.RunFor(ThreeMinutes);

        Assert.Equal(0, sim.Unit(Gunner).RoundsLeft);
        Assert.All(Riflemen, id => Assert.Equal(SpecShooting.Rifle.Rounds, sim.Unit(id).RoundsLeft));
    }

    [Fact]
    public void AM6_members_short_of_rounds_take_those_of_a_fallen_team_mate_beside_them()
    {
        // Only k2 has rounds. A red fighter 100 m north puts it out of action within seconds and then ceases fire.
        var scenario = Squad().WithFighter(
            "red", new Vec2(115, 141), Side.Red, RulesOfEngagement.HoldFire, SpecDefenceFire.AlwaysHits(SpecShooting.Rifle));
        foreach (var id in Riflemen.Where(id => id != "k2"))
        {
            scenario.WithRoundsLeft(id, 0);
        }

        var sim = scenario.Build();
        sim.RunUntilOutOfAction("k2", "red", TimeSpan.FromMinutes(1));
        var others = Riflemen.Where(id => id != "k2").ToArray();
        Assert.True(sim.Unit("k2").RoundsLeft > 0, "precondition: k2 falls with rounds left");
        var total = Rounds(sim, Riflemen);

        sim.RunFor(ThreeMinutes);

        Assert.Equal(0, sim.Unit("k2").RoundsLeft);
        Assert.Equal(total, Rounds(sim, others));
    }
}
