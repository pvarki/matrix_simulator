using Twin.Sim.Events;
using Twin.Sim.Squads;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The two events backlog 0023 appends to the v1 log (ADR 0014; 0023 criterion 20): <see cref="SquadSectorsAssigned"/>,
/// the sector a defending squad leader gives each team, and <see cref="SquadWithdrawalDecided"/>, its decision to withdraw
/// to the backup positions with the points behind it. Both round-trip, and the golden log has one line of each (lines 79
/// and 80: blue2 puts team a on the right flank and team b in front, then withdraws, outnumbered: 7.5 attack points within
/// 80 m against 3 defence points, where the limit is 2.4).
/// <para>
/// The log's form (spec decision): the squad is <c>"squad"</c>, as in the other squad events. <see cref="SquadSectorsAssigned"/>
/// writes <c>"teams":[{"team","sector"}]</c> in the order the leader listed them, the sector by name. <see cref="SquadWithdrawalDecided"/>
/// writes <c>"reason"</c> by name, then <c>"attackPoints"</c>, <c>"defencePoints"</c>, <c>"distance"</c> (in metres, without
/// the suffix, as <c>"radius"</c>) and <c>"limit"</c>.
/// </para>
/// </summary>
public class EventLogDefenceFightTests
{
    private const string SectorsLine =
        "{\"v\":1,\"type\":\"SquadSectorsAssigned\",\"time\":129,\"agent\":\"blue2\",\"squad\":\"s1\"," +
        "\"teams\":[{\"team\":\"a\",\"sector\":\"Right\"},{\"team\":\"b\",\"sector\":\"Front\"}]}\n";

    private const string WithdrawalLine =
        "{\"v\":1,\"type\":\"SquadWithdrawalDecided\",\"time\":130,\"agent\":\"blue2\",\"squad\":\"s1\",\"reason\":\"Outnumbered\"," +
        "\"attackPoints\":7.5,\"defencePoints\":3,\"distance\":80,\"limit\":2.4}\n";

    private static readonly TeamSector[] Teams = [new("a", DefenceSector.Right), new("b", DefenceSector.Front)];

    private static string GoldenV1 => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Core", "Data", "event-log-v1.jsonl"));

    /// <summary>0023 criterion 20: the assigned sectors are written team by team, in order, each sector by name.</summary>
    [Fact]
    public void Assigned_sectors_write_each_team_with_its_sector_in_order()
    {
        var assigned = new SquadSectorsAssigned(129, "blue2", "s1", Teams);

        Assert.Equal(SectorsLine, EventLog.ToJsonLines([assigned]));
    }

    /// <summary>0023 criterion 20: a line of assigned sectors reads back with every team and its sector, and writes back unchanged.</summary>
    [Fact]
    public void Assigned_sectors_read_back_with_each_team_and_its_sector()
    {
        var events = EventLog.FromJsonLines(SectorsLine);

        var assigned = Assert.IsType<SquadSectorsAssigned>(Assert.Single(events));
        Assert.Equal((129.0, "blue2", "s1"), (assigned.Time, assigned.AgentId, assigned.SquadId));
        Assert.Equal(Teams, assigned.Teams);
        Assert.Equal(SectorsLine, EventLog.ToJsonLines(events));
    }

    /// <summary>0023 criterion 20: a withdrawal decision is written with its reason and the points behind it.</summary>
    [Fact]
    public void A_withdrawal_decision_writes_its_reason_and_points()
    {
        var decided = new SquadWithdrawalDecided(130, "blue2", "s1", WithdrawalReason.Outnumbered, 7.5, 3, 80, 2.4);

        Assert.Equal(WithdrawalLine, EventLog.ToJsonLines([decided]));
    }

    /// <summary>0023 criterion 20: a line of a withdrawal decision reads back with its reason and points, and writes back unchanged.</summary>
    [Fact]
    public void A_withdrawal_decision_reads_back_with_its_reason_and_points()
    {
        var events = EventLog.FromJsonLines(WithdrawalLine);

        var decided = Assert.IsType<SquadWithdrawalDecided>(Assert.Single(events));
        Assert.Equal(new SquadWithdrawalDecided(130, "blue2", "s1", WithdrawalReason.Outnumbered, 7.5, 3, 80, 2.4), decided);
        Assert.Equal(WithdrawalLine, EventLog.ToJsonLines(events));
    }

    /// <summary>0023 criterion 20: an ordered withdrawal, with points that are not whole numbers, survives a round trip.</summary>
    [Fact]
    public void An_ordered_withdrawal_survives_a_round_trip_through_the_log()
    {
        var decided = new SquadWithdrawalDecided(131.25, "blue2", "s1", WithdrawalReason.Ordered, 1.0 / 3, 12.125, 0, 1.5);

        var read = EventLog.FromJsonLines(EventLog.ToJsonLines([decided]));

        Assert.Equal(decided, Assert.Single(read));
    }

    /// <summary>0023 criterion 20: the golden v1 log has one sector assignment (line 78), and it reads back.</summary>
    [Fact]
    public void The_golden_v1_log_holds_one_sector_assignment_which_reads_back()
    {
        var assigned = Assert.Single(EventLog.FromJsonLines(GoldenV1).OfType<SquadSectorsAssigned>());

        Assert.Equal((129.0, "blue2", "s1"), (assigned.Time, assigned.AgentId, assigned.SquadId));
        Assert.Equal(Teams, assigned.Teams);
    }

    /// <summary>
    /// 0023 criterion 20: the golden v1 log's first withdrawal decision (line 80), outnumbered, reads back. (Line 81, out of
    /// ammunition, is <c>EventLogAmmunitionTests</c>'.)
    /// </summary>
    [Fact]
    public void The_golden_v1_log_holds_the_outnumbered_withdrawal_decision_which_reads_back()
    {
        var decided = EventLog.FromJsonLines(GoldenV1).OfType<SquadWithdrawalDecided>().First();

        Assert.Equal(new SquadWithdrawalDecided(130, "blue2", "s1", WithdrawalReason.Outnumbered, 7.5, 3, 80, 2.4), decided);
    }
}
