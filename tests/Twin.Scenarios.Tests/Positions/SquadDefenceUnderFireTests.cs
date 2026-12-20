using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;
using Field = Twin.Testing.SpecDefenceUnderFire;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// A prepared defending squad withdraws to its backup positions (backlog 0023, criteria 12, 15 and 17) when its members
/// are in the contact drill, and leaves out a member a direct order has detached from it. Two gaps found in the review of
/// 0023's implementation:
/// <list type="bullet">
/// <item>Members in the contact drill: a member fired on drops its position for the drill (backlog 0003), and the drill
/// ends only on an order or a command that answers it. The leader commands the withdrawal once, so the command must
/// answer the drill, as a bound's command does (0006); the leader's own decision takes it out of its own drill too.</item>
/// <item>A member detached by a direct order no longer follows the squad's commands (0009, 0013), so the withdrawal must
/// not move it.</item>
/// </list>
/// <para>
/// The ground is <see cref="SpecDefenceUnderFire"/>'s field: the prepared squad returning fire, the shooters in
/// front, and for the leader's own decision the walkers that outnumber it once walked in.
/// </para>
/// </summary>
public class SquadDefenceUnderFireTests
{
    /// <summary>The member a direct order detaches: a rifleman of the point team.</summary>
    private const string Detached = "k1";

    /// <summary>A member detached from the squad moves less than this if the withdrawal leaves it alone.</summary>
    private const double StayedMeters = 1;

    private static readonly IReadOnlyList<string> Members = Field.Members;

    /// <summary>A withdrawal: the decision, and the members that were in the contact drill when the leader decided.</summary>
    private sealed record Withdrawal(ScenarioRun Sim, SquadWithdrawalDecided Decided, IReadOnlyList<string> InDrillAtDecision);

    /// <summary>
    /// Ordered under fire: the prepared squad fired on until every member is in the drill; the platoon leader orders the
    /// withdrawal while the shooters still fire, and they cease fire once the leader has decided (fire that went on would
    /// keep the members it suppresses where they lie, which is not the gap). Run until every member stands in its backup
    /// spot or <see cref="SpecDefenceUnderFire.ToBackup"/> has passed.
    /// </summary>
    private static readonly Lazy<Withdrawal> OrderedUnderFire = new(() =>
    {
        var sim = Field.Prepared(shooters: true);
        Field.StandUp(sim, Field.Shooters);
        Field.OpenFire(sim);
        var inDrill = Members.Where(id => Field.InDrill(sim, id)).ToList();
        var from = sim.TimeSeconds;
        sim.Order(Field.Leader, new Withdraw());
        var decided = sim.RunUntilLogged<SquadWithdrawalDecided>(
            e => e.Time >= from, Field.OrderTakesEffect, "the leader decides to withdraw on the platoon leader's order");
        Field.CeaseFire(sim);
        SpecWithdrawal.RunToRemembered(sim, [.. Members], PositionKind.Backup, Field.ToBackup);
        return new Withdrawal(sim, decided, inDrill);
    });

    /// <summary>
    /// Outnumbered under fire: the prepared squad fired on by the shooters until every member is in the drill; then the
    /// shooters cease fire and the walkers walk in, and the leader decides on its own that the squad is outnumbered (as in
    /// <see cref="SquadWithdrawalTests"/>, criterion 12). Records who was still in the drill on the last tick before the
    /// decision. Run until every member stands in its backup spot or <see cref="SpecDefenceUnderFire.ToBackup"/> has passed.
    /// </summary>
    private static readonly Lazy<Withdrawal> OutnumberedUnderFire = new(() =>
    {
        var sim = Field.Prepared(shooters: true, walkers: true);
        Field.StandUp(sim, [.. Field.Shooters, .. Field.Walkers]);
        Field.OpenFire(sim);
        Assert.Empty(SpecWithdrawal.Decisions(sim)); // the ground: no withdrawal from the shooters, nor from the walkers beyond 300 m
        Field.CeaseFire(sim);
        Field.WalkIn(sim);

        var seen = sim.Events.Count;
        IReadOnlyList<string> inDrill = [];
        sim.RunUntil(
            s =>
            {
                var decided = s.Events.Skip(seen).OfType<SquadWithdrawalDecided>().Any();
                seen = s.Events.Count;
                if (!decided)
                {
                    inDrill = [.. Members.Where(id => Field.InDrill(s, id))];
                }

                return decided;
            },
            Field.WalkingIn, "the leader decides to withdraw from the reds walking in");
        var decision = SpecWithdrawal.Decisions(sim).Single();
        SpecWithdrawal.RunToRemembered(sim, [.. Members], PositionKind.Backup, Field.ToBackup);
        return new Withdrawal(sim, decision, inDrill);
    });

    /// <summary>
    /// A member detached: the prepared squad, no red force; a direct order (<see cref="Stop"/>) detaches
    /// <see cref="Detached"/>, and the platoon leader orders the withdrawal. Returns the run and where the detached member
    /// stood at the order.
    /// </summary>
    private static readonly Lazy<(ScenarioRun Sim, Vec2 DetachedAt)> DetachedMember = new(() =>
    {
        var sim = Field.Prepared();
        sim.Order(Detached, new Stop());
        sim.Step();
        Assert.False(sim.Squad(Field.Squad.Id).IsFollowing(Detached), $"the ground: {Detached} still follows the squad after a direct order");
        var at = sim.Unit(Detached).Position.Xy;
        var from = sim.TimeSeconds;
        sim.Order(Field.Leader, new Withdraw());
        sim.RunUntilLogged<SquadWithdrawalDecided>(
            e => e.Time >= from, Field.OrderTakesEffect, "the leader decides to withdraw on the platoon leader's order");
        SpecWithdrawal.RunToRemembered(sim, [.. Members.Where(id => id != Detached)], PositionKind.Backup, Field.ToBackup);
        return (sim, at);
    });

    /// <summary>
    /// 0023 (criteria 15 and 17), gap found in the implementation review: members fired on, who returned fire and are in
    /// the contact drill, still go to their backup spots on a platoon leader's withdraw order given under fire: every member
    /// in action, the leader too.
    /// </summary>
    [Fact]
    public void Members_in_the_contact_drill_reach_their_backup_spots_on_a_platoon_leaders_withdraw_order_under_fire()
    {
        var run = OrderedUnderFire.Value;

        Assert.Equal(Members, run.InDrillAtDecision); // the ground: every member was in the drill when ordered
        Assert.Equal(WithdrawalReason.Ordered, run.Decided.Reason);
        Assert.Empty(SpecWithdrawal.AwayFromRemembered(run.Sim, Members, PositionKind.Backup));
    }

    /// <summary>
    /// 0023 (criteria 12 and 17), gap found in the implementation review: members in the contact drill, the leader among
    /// them, still go to their backup spots when the leader decides on its own that the squad is outnumbered: every member
    /// in action.
    /// </summary>
    [Fact]
    public void Members_in_the_contact_drill_reach_their_backup_spots_when_the_leader_decides_the_squad_is_outnumbered()
    {
        var run = OutnumberedUnderFire.Value;

        Assert.Contains(Field.Leader, run.InDrillAtDecision); // the ground: the leader decided from the drill
        Assert.Equal(WithdrawalReason.Outnumbered, run.Decided.Reason);
        Assert.Empty(SpecWithdrawal.AwayFromRemembered(run.Sim, Members, PositionKind.Backup));
    }

    /// <summary>0023, gap found in the implementation review: a member a direct order has detached from the squad is not moved by the squad's withdrawal.</summary>
    [Fact]
    public void A_member_detached_by_a_direct_order_is_not_moved_by_the_withdrawal()
    {
        var (sim, at) = DetachedMember.Value;

        var backup = sim.Unit(Detached).RememberedPositions[PositionKind.Backup].Spot;
        Assert.True(at.DistanceTo(backup) > 10 * StayedMeters, $"the ground: {Detached} stood {at.DistanceTo(backup):0.#} m from its backup spot");
        var now = sim.Unit(Detached).Position.Xy;
        Assert.True(now.DistanceTo(at) <= StayedMeters,
            $"{Detached}, detached, moved {now.DistanceTo(at):0.#} m from {at} to {now} (its backup spot {backup}) at t={sim.TimeSeconds:0.#} s");
    }

    /// <summary>
    /// 0023, gap found in the implementation review: with a member detached, every member that still follows the squad goes
    /// to its backup spot. It passes today; it guards the fix for the detached member.
    /// </summary>
    [Fact]
    public void With_a_member_detached_the_members_that_follow_reach_their_backup_spots()
    {
        var (sim, _) = DetachedMember.Value;

        Assert.Empty(SpecWithdrawal.AwayFromRemembered(sim, Members.Where(id => id != Detached), PositionKind.Backup));
    }
}
