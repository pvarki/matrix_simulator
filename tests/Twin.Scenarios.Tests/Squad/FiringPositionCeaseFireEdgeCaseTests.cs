using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Edge case of firing positions in contact found in the second review of PR 24 (backlog 0005): the squad's fight can
/// also end with a cease fire while it keeps moving, not only by moving on (<see cref="FiringPositionMoveOnEdgeCaseTests"/>).
/// A squad given a fire distribution on the move fights with its front set; once its leader ceases fire the squad is no
/// longer fighting, so a member on its way to a firing position, or holding one, must follow its squad again.
/// <para>
/// The layout is <see cref="FiringPositionTeamTests"/>' (FP7): the point team's rifles reach only 60 m.
/// </para>
/// </summary>
public class FiringPositionCeaseFireEdgeCaseTests
{
    private static readonly TimeSpan TwoMinutes = TimeSpan.FromMinutes(2);
    private static readonly Vec2 Leader = new(100, 61);
    private static readonly Vec2 Destination = new(100, 20);
    private static readonly string[] PointTeam = ["pj", "k1", "k2"];
    private static readonly string[] BothRed = ["red-left", "red-right"];

    private static WeaponProfile Weapons(SquadMemberSpec member)
    {
        var neverHits = SpecSuppression.NeverHits(member.UnitId == "kk" ? SpecSuppression.MachineGun : SpecShooting.Rifle);
        return PointTeam.Contains(member.UnitId) ? SpecFiringPositions.ShortRange(neverHits, 60) : neverHits;
    }

    [Fact]
    public void A_cease_fire_while_the_squad_moves_releases_members_from_their_firing_positions_and_the_squad_settles()
    {
        var sim = Scenario.ForSquadSpotting()
            .WithTerrain(TestMap.Create(widthMeters: 200, heightMeters: 200).Build())
            .WithSquad(SpecSquad.Reference(), Leader, rules: RulesOfEngagement.ReturnFire, weapons: Weapons)
            .WithFighter("red-left", new Vec2(60, 161), Side.Red, RulesOfEngagement.HoldFire)
            .WithFighter("red-right", new Vec2(140, 161), Side.Red, RulesOfEngagement.HoldFire)
            .Build();
        sim.RunUntil(s => BothRed.All(r => s.Simulation.KnowsOf("rj", r)), TwoMinutes,
            "rj knows of both red fighters");
        sim.Order("rj", new MoveTo(Destination)).RunFor(TimeSpan.FromSeconds(3));
        sim.Order("rj", new DirectSquadFire()); // the squad fights on the move: its front is set, it keeps moving
        sim.RunUntil(s => SpecSquad.Reference().Members.Any(m => s.Unit(m.UnitId).Activity == UnitActivity.MovingToFiringPosition),
            TwoMinutes, "precondition: a member moves to a firing position");

        sim.Order("rj", new SquadCeaseFire()); // the fight ends without moving on

        // In contact the move goes by bounds and ends holding at the destination (backlog 0006 AW15b, AW16b): the squad gets
        // there, and no member is left holding a firing position for good.
        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(e => e.SquadId == "r1" && e.Reason == AdvanceEndReason.ObjectiveHeld),
            TimeSpan.FromMinutes(10), "the move by bounds ends at the destination");
    }
}
