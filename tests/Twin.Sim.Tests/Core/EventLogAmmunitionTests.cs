using Twin.Sim.Events;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// What backlog 0023's ammunition adds to <see cref="SquadWithdrawalDecided"/> in the v1 log (ADR 0014): the reason
/// <c>"LowAmmunition"</c> by name, and the optional <c>"ammunition"</c>, the squad's share of its rounds left, written
/// after <c>"limit"</c> only when the squad is short (below 1). A line without it reads as full, so older logs and logs of
/// squads with full ammunition stay byte-identical.
/// </summary>
public class EventLogAmmunitionTests
{
    private const string ShortLine =
        "{\"v\":1,\"type\":\"SquadWithdrawalDecided\",\"time\":131,\"agent\":\"blue2\",\"squad\":\"s1\",\"reason\":\"LowAmmunition\"," +
        "\"attackPoints\":1.2,\"defencePoints\":0,\"distance\":350,\"limit\":0,\"ammunition\":0.1}\n";

    private const string FullLine =
        "{\"v\":1,\"type\":\"SquadWithdrawalDecided\",\"time\":131,\"agent\":\"blue2\",\"squad\":\"s1\",\"reason\":\"Ordered\"," +
        "\"attackPoints\":1.2,\"defencePoints\":4,\"distance\":350,\"limit\":0}\n";

    private static readonly SquadWithdrawalDecided Short = new(131, "blue2", "s1", WithdrawalReason.LowAmmunition, 1.2, 0, 350, 0, 0.1);
    private static readonly SquadWithdrawalDecided Full = new(131, "blue2", "s1", WithdrawalReason.Ordered, 1.2, 4, 350, 0, 1);

    /// <summary>0023 ammunition: a squad short of ammunition writes its reason by name and its share after the limit.</summary>
    [Fact]
    public void A_withdrawal_short_of_ammunition_writes_the_reason_and_the_share()
    {
        Assert.Equal(ShortLine, EventLog.ToJsonLines([Short]));
    }

    /// <summary>0023 ammunition: a squad with full ammunition writes no share.</summary>
    [Fact]
    public void A_withdrawal_with_full_ammunition_writes_no_share()
    {
        Assert.Equal(FullLine, EventLog.ToJsonLines([Full]));
    }

    /// <summary>0023 ammunition: the line short of ammunition reads back as written.</summary>
    [Fact]
    public void A_withdrawal_short_of_ammunition_reads_back()
    {
        Assert.Equal(Short, Assert.Single(EventLog.FromJsonLines(ShortLine)));
    }

    /// <summary>0023 ammunition: the golden v1 log's last line (81) is the withdrawal out of ammunition, and it reads back.</summary>
    [Fact]
    public void The_golden_v1_log_holds_the_withdrawal_out_of_ammunition_which_reads_back()
    {
        var golden = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Core", "Data", "event-log-v1.jsonl"));

        Assert.EndsWith(ShortLine, golden, StringComparison.Ordinal);
        Assert.Equal(Short, EventLog.FromJsonLines(golden)[^1]);
    }

    /// <summary>0023 ammunition: a line without the share, as older logs have, reads as full ammunition.</summary>
    [Fact]
    public void A_withdrawal_line_without_the_share_reads_as_full_ammunition()
    {
        var read = Assert.IsType<SquadWithdrawalDecided>(Assert.Single(EventLog.FromJsonLines(FullLine)));

        Assert.Equal(1.0, read.Ammunition);
        Assert.Equal(Full, read);
    }
}
