using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Squad;

/// <summary>
/// Edge case of firing positions in contact found in the review of PR 24 (backlog 0005): a team move that is still on its
/// way when the squad moves on must be called off like a fire distribution, or its members stop at the firing position
/// and hold it, and the squad waits for them for good.
/// <para>
/// The layout is <see cref="FiringPositionTeamTests"/>' (FP7): the point team's rifles reach only 60 m, so its leader moves
/// the team without asking.
/// </para>
/// </summary>
public class FiringPositionMoveOnEdgeCaseTests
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
    public void A_team_move_still_on_its_way_when_the_squad_moves_on_is_called_off_and_the_squad_settles()
    {
        var sim = Scenario.ForSquadSpotting()
            .WithTerrain(TestMap.Create(widthMeters: 200, heightMeters: 200).Build())
            .WithSquad(SpecSquad.Reference(), Leader, rules: RulesOfEngagement.ReturnFire, weapons: Weapons)
            .WithFighter("red-left", new Vec2(60, 161), Side.Red, RulesOfEngagement.HoldFire)
            .WithFighter("red-right", new Vec2(140, 161), Side.Red, RulesOfEngagement.HoldFire)
            .Build()
            .Order("rj", new Defend(Leader)); // the squad holds, as in FP7, instead of striking (0006 AW9)
        sim.RunUntil(s => BothRed.All(r => s.Simulation.KnowsOf("rj", r)), TwoMinutes,
            "rj knows of both red fighters");
        sim.RunUntil(s => s.Events.OfType<CommandIssued>().Any(e => e.AgentId == "pj" &&
            e.Command.StartsWith(SpecFiringPositions.TeamMoveCommand, StringComparison.Ordinal)), TwoMinutes, "pj moves its team");

        sim.Order("rj", new MoveTo(Destination)); // the team move has not reached every member yet

        // In contact the move goes by bounds and ends holding at the destination (backlog 0006 AW15b, AW16b): the squad gets
        // there, and does not wait for good for the team move it called off.
        sim.RunUntil(s => s.Events.OfType<AdvanceEnded>().Any(e => e.SquadId == "r1" && e.Reason == AdvanceEndReason.ObjectiveHeld),
            TimeSpan.FromMinutes(10), "the move by bounds ends at the destination");
    }
}
