using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// An enemy the leader knows only from fire it received is not news to the squad until it is reported (backlog 0015 B3,
/// SP10). A squad mate's spot report is such a report: the leader learns of the enemy and halts the squad, as when it had
/// no contact of it (review of PR #93). The leader holds fire, so it runs no drill that would report the enemy itself.
/// <para>
/// Open ground 80 m × 70 m. A squad of six stands in a row from rj, the leader, at (20, 20) to k3 at (35, 20), everyone
/// holding fire and watching south. Red stands at (25, 50), 30 m north. A wall 1.2 m high (x 0–26, y 38–42), 8–12 m from
/// red, hides red from rj in any posture, while red, standing, sees rj over it; k3 sees red past the wall's east end.
/// Observation on, with the belief values of <see cref="SpecBelief"/>.
/// </para>
/// </summary>
public class ReportOfAnEnemyKnownFromFireTests
{
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);

    [Fact]
    public void A_squad_mates_report_of_an_enemy_the_leader_knows_only_from_fire_halts_the_squad()
    {
        var red = new Vec2(25, 50);
        var south = new Vec2(0, -1);
        var squad = new SquadSpec("r1", [SpecSquad.CommandTeam, SpecSquad.PointTeam],
        [
            SpecSquad.Member("rj", SquadRole.SquadLeader, SpecSquad.CommandTeam, SpecSquad.Experienced),
            SpecSquad.Member("j1", SquadRole.Rifleman, SpecSquad.CommandTeam, SpecSquad.Experienced),
            SpecSquad.Member("pj", SquadRole.TeamLeader, SpecSquad.PointTeam, SpecSquad.Experienced),
            SpecSquad.Member("k1", SquadRole.Rifleman, SpecSquad.PointTeam, SpecSquad.Experienced),
            SpecSquad.Member("k2", SquadRole.Rifleman, SpecSquad.PointTeam, SpecSquad.Experienced),
            SpecSquad.Member("k3", SquadRole.Rifleman, SpecSquad.PointTeam, SpecSquad.Experienced),
        ]);
        var world = TestMap.Create(widthMeters: 80, heightMeters: 70)
            .WithMound(fromX: 0, fromY: 39, toX: 25, toY: 41, height: 1.2).Build();
        var sim = Scenario.ForSquadSpotting().WithTerrain(world)
            .WithSquad(squad, new Vec2(20, 20))
            .WithFighter("red", red, Side.Red, RulesOfEngagement.HoldFire, SpecSuppression.NeverHits(SpecShooting.Rifle))
            .Build();
        foreach (var member in squad.Members)
        {
            sim.Order(member.UnitId, new Watch(south));
        }

        // Red spots rj over the wall and fires once: rj knows red only from that fire.
        sim.Order("red", new Watch(new Vec2(20, 20) - red));
        sim.RunUntil(s => SpecTracking.Contact(s, "red", "rj")?.Source == ContactSource.Observed, OneMinute, "red sees rj");
        sim.Order("red", new FireAt("rj"));
        sim.RunUntilNextShot("red");
        sim.Order("red", new CeaseFire());
        Assert.Equal(ContactSource.FiredUpon, SpecTracking.Contact(sim, "rj", "red")?.Source);
        Assert.DoesNotContain(sim.Events.OfType<SquadHalted>(), e => e.EnemyId == "red");

        // k3 turns, spots red and reports it within rj's hearing: the squad halts for red.
        sim.Order("k3", new Watch(red - new Vec2(35, 20)));
        sim.RunUntil(s => s.Events.OfType<SquadHalted>().Any(e => e.SquadId == "r1" && e.EnemyId == "red"), OneMinute,
            "the squad halts for red");
        Assert.Contains(sim.Events.OfType<SpotReported>(), e => e.AgentId == "k3" && e.EnemyId == "red");
    }
}
