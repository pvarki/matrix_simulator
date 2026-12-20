using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;
using Field = Twin.Testing.SpecDefenceAfterWithdrawal;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// After a withdrawal a squad defends from its backup positions (backlog 0023, criterion 17): every member in action takes
/// its remembered backup spot and holds it, observing its remembered sector there, as it would its primary position. It
/// prepares no new exchange or backup positions.
/// <para>
/// The ground is <see cref="SpecDefenceAfterWithdrawal"/>'s open field with no red fighter. The squad prepares its defence
/// (backlog 0013), and then its platoon leader orders the squad leader to withdraw (<see cref="Withdraw"/>): a certain
/// trigger that needs no enemy.
/// </para>
/// </summary>
public class SquadDefenceAfterWithdrawalTests
{
    /// <summary>How long the squad has to reach and hold its backup positions: a walk of up to some 250 m.</summary>
    private static readonly TimeSpan ToTheBackup = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How long the run goes on after the squad holds its backup positions: longer than the leader may wait for its
    /// members to settle before it tells them to remember their positions (backlog 0013), with time to spare.
    /// </summary>
    private static readonly TimeSpan Afterwards = TimeSpan.FromSeconds(SpecDefence.SettleWaitSeconds + 120);

    /// <summary>
    /// The prepared squad ordered to withdraw: the withdrawal the leader logged, and the run until every member in action
    /// held its backup spot and <see cref="Afterwards"/> more. Shared by every fact that only reads it.
    /// </summary>
    private static readonly Lazy<(ScenarioRun Sim, SquadWithdrawalDecided Withdrawal, double HeldAt)> Withdrawn = new(() =>
    {
        var sim = Field.Prepared(Field.Ordered());
        sim.Order(Field.Leader, new Withdraw());
        var withdrawal = sim.RunUntilLogged<SquadWithdrawalDecided>(TimeSpan.FromSeconds(10), "the leader decides to withdraw");
        sim.RunUntil(s => InAction(s).All(id => Field.Holds(s, id, PositionKind.Backup)), ToTheBackup, "every member in action holds its backup spot");
        var heldAt = sim.TimeSeconds;
        return (sim.RunFor(Afterwards), withdrawal, heldAt);
    });

    private static IEnumerable<string> InAction(ScenarioRun sim) =>
        Field.Members.Where(id => sim.Unit(id).Health != Health.OutOfAction);

    /// <summary>
    /// 0023 criterion 17: after the withdrawal every member in action stands in its remembered backup spot, idle and
    /// crouching, and observes the sector it remembered there; it still does so long after it got there.
    /// </summary>
    [Fact]
    public void AW1_after_a_withdrawal_every_member_in_action_holds_its_backup_spot_observing_its_backup_sector()
    {
        var (sim, _, heldAt) = Withdrawn.Value;

        Assert.True(sim.TimeSeconds >= heldAt + Afterwards.TotalSeconds - 1, $"the run ended {sim.TimeSeconds - heldAt:0.#} s after the squad held its backup spots");
        var members = InAction(sim).ToList();
        Assert.Equal(Field.Members, members); // nobody was hurt: nobody fired
        Assert.All(members, id =>
        {
            var unit = sim.Unit(id);
            var backup = unit.RememberedPositions[PositionKind.Backup];
            Assert.True(Field.Holds(sim, id, PositionKind.Backup),
                $"{id} at {unit.Position.Xy}, {unit.Position.Xy.DistanceTo(backup.Spot):0.#} m from its backup spot {backup.Spot}, " +
                $"{unit.Activity}, {unit.Posture}: it does not hold its backup spot");
            Assert.Equal(backup.Sector, Assert.Single(unit.ObservationSectors));
        });
    }

    /// <summary>
    /// 0023 criterion 17: after the withdrawal no new preparation starts: the leader never again tells the squad to remember
    /// its positions, places it for no exchange positions, and does not log the squad prepared again.
    /// </summary>
    [Fact]
    public void AW2_after_a_withdrawal_the_squad_prepares_no_new_positions()
    {
        var (sim, withdrawal, _) = Withdrawn.Value;

        Assert.DoesNotContain(sim.Events.OfType<CommandIssued>(),
            e => e.Time >= withdrawal.Time && e.Command == SpecDefence.RememberPositionsCommand);
        Assert.DoesNotContain(sim.Events.OfType<SquadPositionsRemembered>(), e => e.Time >= withdrawal.Time);
        Assert.DoesNotContain(sim.Events.OfType<SquadDefenceAssigned>(),
            e => e.Time >= withdrawal.Time && e.Kind is PositionKind.LeftExchange or PositionKind.RightExchange);
        Assert.Single(sim.Events.OfType<SquadDefencePrepared>());
    }
}
