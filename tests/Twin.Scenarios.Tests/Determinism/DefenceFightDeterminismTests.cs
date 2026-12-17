using System.Text;
using Twin.Sim.Events;
using Twin.Sim.Orders;
using Twin.Testing;
using Field = Twin.Testing.SpecDefenceAfterWithdrawal;

namespace Twin.Scenarios.Tests.Determinism;

/// <summary>
/// Guards ADR 0005 for backlog 0023 (criterion 19): a squad that splits between two sectors and then withdraws gives the
/// same events and the same state hash every time.
/// <para>
/// The run, on <see cref="SpecDefenceAfterWithdrawal"/>'s open field: the squad prepares its defence (backlog 0013); then
/// the reds in front and on the right flank stand up together, the leader puts its teams on more than one sector, and a
/// minute later the platoon leader orders a withdrawal (<see cref="Withdraw"/>). The run ends two minutes after the leader
/// decides to withdraw, with the squad on its way to, or at, its backup positions.
/// </para>
/// </summary>
public class DefenceFightDeterminismTests
{
    private static ScenarioRun SplitAndWithdraw()
    {
        var sim = Field.Prepared(Field.Ordered(redOnTheRight: true, redInFront: true));
        Field.StandUp(sim, Field.FrontRed, Field.RightRed);
        sim.RunUntilLogged<SquadSectorsAssigned>(
            e => e.Teams.Select(t => t.Sector).Distinct().Count() > 1, TimeSpan.FromSeconds(30), "the leader splits the squad between sectors");
        sim.RunFor(TimeSpan.FromMinutes(1));
        sim.Order(Field.Leader, new Withdraw());
        sim.RunUntilLogged<SquadWithdrawalDecided>(TimeSpan.FromSeconds(10), "the leader decides to withdraw");
        return sim.RunFor(TimeSpan.FromMinutes(2));
    }

    /// <summary>0023 criterion 19: the same split and withdrawal, run twice, gives byte-identical logs and the same state hash.</summary>
    [Fact]
    public void DF1_the_same_split_and_withdrawal_gives_byte_identical_logs_and_the_same_state_hash()
    {
        var first = SplitAndWithdraw();
        var second = SplitAndWithdraw();

        var text = EventLog.ToJsonLines(first.Events);
        Assert.Contains(nameof(SquadSectorsAssigned), text, StringComparison.Ordinal);
        Assert.Contains(nameof(SquadWithdrawalDecided), text, StringComparison.Ordinal);
        Assert.Equal(Encoding.UTF8.GetBytes(text), Encoding.UTF8.GetBytes(EventLog.ToJsonLines(second.Events)));
        Assert.Equal(first.Simulation.ComputeStateHash(), second.Simulation.ComputeStateHash());
    }
}
