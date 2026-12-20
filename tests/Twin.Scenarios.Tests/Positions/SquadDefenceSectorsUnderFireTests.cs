using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;
using Field = Twin.Testing.SpecDefenceUnderFire;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// A prepared defending squad's leader puts a team on the right flank (backlog 0023, criteria 5 and 6) while its members
/// are in the contact drill, or while a member is detached by a direct order. Two gaps found in the review of 0023's
/// implementation, the same as <see cref="SquadDefenceUnderFireTests"/>' for the withdrawal:
/// <list type="bullet">
/// <item>Members in the contact drill: the leader commands a sector move once, so the command must answer the drill, as a
/// bound's command does (0006). Today such members stay where the drill left them.</item>
/// <item>A member detached by a direct order no longer follows the squad's commands (0009, 0013), so a sector move must
/// not move it.</item>
/// </list>
/// <para>
/// The ground is <see cref="SpecDefenceUnderFire"/>'s field. For the drill, the shooters in front fire on the squad
/// until every member is in the drill; the leader keeps every team on the front for them. Then the three reds of the right
/// flank stand up, and the leader sends a team (or the whole squad) to its right exchange positions. The shooters cease
/// fire once it has, so that their fire does not keep the members down.
/// </para>
/// </summary>
public class SquadDefenceSectorsUnderFireTests
{
    /// <summary>The member a direct order detaches: a rifleman of the point team.</summary>
    private const string Detached = "k1";

    /// <summary>A member detached from the squad moves less than this if the sector move leaves it alone.</summary>
    private const double StayedMeters = 1;

    /// <summary>The leader sees the right group stand up and commands within this.</summary>
    private static readonly TimeSpan Commanding = Field.Spotting + Field.OrderTakesEffect;

    /// <summary>
    /// A sector move: the assignment that put a team on the right, the members of the teams on the right, and those of them
    /// in the contact drill and away from their right exchange spots when the leader assigned it.
    /// </summary>
    private sealed record SectorMove(
        ScenarioRun Sim, SquadSectorsAssigned Assigned, IReadOnlyList<string> OnTheRight, IReadOnlyList<string> InDrillAtAssignment,
        IReadOnlyList<string> AwayAtAssignment);

    /// <summary>
    /// The right group stands up; runs until the leader logs an assignment with a team on the right flank (at most
    /// <see cref="Commanding"/>), and returns it with the members of the teams it put there.
    /// </summary>
    private static (SquadSectorsAssigned Assigned, List<string> OnTheRight) RightGroupStandsUp(ScenarioRun sim)
    {
        var from = sim.TimeSeconds;
        foreach (var id in Field.RightGroup)
        {
            sim.Order(id, new SetPosture(Posture.Standing));
        }

        var assigned = sim.RunUntilLogged<SquadSectorsAssigned>(
            e => e.Time >= from && e.Teams.Any(t => t.Sector == DefenceSector.Right), Commanding,
            "the leader puts a team on the right flank");
        var onTheRight = assigned.Teams.Where(t => t.Sector == DefenceSector.Right).SelectMany(t => Field.TeamMembers(t.Team)).ToList();
        return (assigned, onTheRight);
    }

    /// <summary>
    /// In the drill: the prepared squad fired on from in front until every member is in the drill; the right group stands
    /// up and the leader puts a team on the right; the shooters cease fire. Run until every member of the teams on the right
    /// stands in its right exchange spot or <see cref="SpecDefenceUnderFire.ToExchange"/> has passed.
    /// </summary>
    private static readonly Lazy<SectorMove> InTheDrill = new(() =>
    {
        var sim = Field.Prepared(shooters: true, rightGroup: true);
        Field.StandUp(sim, Field.Shooters);
        Field.OpenFire(sim);
        var (assigned, onTheRight) = RightGroupStandsUp(sim);
        var inDrill = onTheRight.Where(id => Field.InDrill(sim, id)).ToList();
        var away = SpecWithdrawal.AwayFromRemembered(sim, onTheRight, PositionKind.RightExchange);
        Field.CeaseFire(sim);
        SpecWithdrawal.RunToRemembered(sim, onTheRight, PositionKind.RightExchange, Field.ToExchange);
        return new SectorMove(sim, assigned, onTheRight, inDrill, away);
    });

    /// <summary>
    /// A member detached: the prepared squad, only the right group on the field; a direct order (<see cref="Stop"/>)
    /// detaches <see cref="Detached"/>, and the right group stands up. Run until every member that follows the squad, of
    /// the teams on the right, stands in its right exchange spot or <see cref="SpecDefenceUnderFire.ToExchange"/> has
    /// passed. Returns the move and where the detached member stood when the right group stood up.
    /// </summary>
    private static readonly Lazy<(SectorMove Move, Vec2 DetachedAt)> DetachedMember = new(() =>
    {
        var sim = Field.Prepared(rightGroup: true);
        sim.Order(Detached, new Stop());
        sim.Step();
        Assert.False(sim.Squad(Field.Squad.Id).IsFollowing(Detached), $"the ground: {Detached} still follows the squad after a direct order");
        var at = sim.Unit(Detached).Position.Xy;
        var (assigned, onTheRight) = RightGroupStandsUp(sim);
        var away = SpecWithdrawal.AwayFromRemembered(sim, onTheRight, PositionKind.RightExchange);
        SpecWithdrawal.RunToRemembered(sim, [.. onTheRight.Where(id => id != Detached)], PositionKind.RightExchange, Field.ToExchange);
        return (new SectorMove(sim, assigned, onTheRight, [], away), at);
    });

    /// <summary>
    /// 0023 (criteria 5 and 6), gap found in the implementation review: members in the contact drill, of a team the leader
    /// puts on the right flank, still go to their right exchange spots.
    /// </summary>
    [Fact]
    public void Members_in_the_contact_drill_reach_their_exchange_spots_when_the_leader_puts_their_team_on_a_flank()
    {
        var move = InTheDrill.Value;

        Assert.Equal(move.OnTheRight, move.InDrillAtAssignment); // the ground: every one of them was in the drill
        Assert.NotEmpty(move.AwayAtAssignment); // the ground: there was a walk to make
        Assert.Empty(SpecWithdrawal.AwayFromRemembered(move.Sim, move.OnTheRight, PositionKind.RightExchange));
    }

    /// <summary>
    /// 0023 (criterion 5), gap found in the implementation review: a member a direct order has detached from the squad is
    /// not moved when the leader puts its team on a flank.
    /// </summary>
    [Fact]
    public void A_member_detached_by_a_direct_order_is_not_moved_when_the_leader_puts_its_team_on_a_flank()
    {
        var (move, at) = DetachedMember.Value;
        var sim = move.Sim;

        Assert.Contains(Detached, move.OnTheRight); // the ground: its team was put on the right
        var spot = sim.Unit(Detached).RememberedPositions[PositionKind.RightExchange].Spot;
        Assert.True(at.DistanceTo(spot) > 10 * StayedMeters, $"the ground: {Detached} stood {at.DistanceTo(spot):0.#} m from its right exchange spot");
        var now = sim.Unit(Detached).Position.Xy;
        Assert.True(now.DistanceTo(at) <= StayedMeters,
            $"{Detached}, detached, moved {now.DistanceTo(at):0.#} m from {at} to {now} (its right exchange spot {spot}) at t={sim.TimeSeconds:0.#} s");
    }
}
