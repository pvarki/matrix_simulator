using Twin.Sim.Events;
using Twin.Sim.Geometry;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The <see cref="RunStarted"/> line in the v1 event log (backlog 0022): a new event type, so no version bump (ADR 0014,
/// rule 2). It belongs to no agent, so its <c>agent</c> is empty. Its seed is a decimal string, exact in any reader. Replay skips it, and a log written before it existed
/// still reads and replays as before.
/// </summary>
public class RunStartedEventLogTests
{
    private const string Line =
        "{\"v\":1,\"type\":\"RunStarted\",\"time\":0,\"agent\":\"\",\"seed\":\"7\",\"tickRateHz\":2," +
        "\"terrain\":\"00112233445566ff\",\"scenario\":\"st1-ambush\",\"variant\":\"Grant\",\"engineVersion\":\"1.0.0\"," +
        "\"commit\":\"0123abc-dirty\"}\n";

    private static readonly RunStarted Run = new(0, 7, 2, "00112233445566ff", "st1-ambush", "Grant", "1.0.0", "0123abc-dirty");

    [Fact]
    public void RunStarted_writes_one_line_with_the_run_fields_in_a_fixed_order()
    {
        Assert.Equal(Line, EventLog.ToJsonLines([Run]));
    }

    [Fact]
    public void A_RunStarted_line_reads_back_as_the_same_event()
    {
        Assert.Equal(Run, Assert.Single(EventLog.FromJsonLines(Line)));
    }

    [Fact]
    public void The_largest_seed_reads_back_exactly()
    {
        var run = Run with { Seed = ulong.MaxValue };

        var read = Assert.IsType<RunStarted>(Assert.Single(EventLog.FromJsonLines(EventLog.ToJsonLines([run]))));

        Assert.Equal(ulong.MaxValue, read.Seed);
    }

    /// <summary>
    /// The seed is written as a decimal string (backlog 0022, criterion 9): a JSON number above 2^53 loses precision in
    /// JavaScript, so a web client would read a different seed than the run used.
    /// </summary>
    [Fact]
    public void The_seed_is_written_as_a_decimal_string_so_readers_without_64_bit_integers_get_it_exactly()
    {
        var run = Run with { Seed = ulong.MaxValue };

        var line = EventLog.ToJsonLines([run]);

        Assert.Contains("\"seed\":\"18446744073709551615\"", line, StringComparison.Ordinal);
    }

    [Fact]
    public void Replay_skips_RunStarted()
    {
        var placed = new AgentPlaced(0, "alpha", new Vec3(1, 2, 0));

        var withRun = EventReplay.SnapshotAt([Run, placed], 0);
        var withoutRun = EventReplay.SnapshotAt([placed], 0);

        Assert.Equal(withoutRun.Agents, withRun.Agents);
    }

    [Fact]
    public void A_log_written_before_RunStarted_existed_still_reads_and_replays()
    {
        const string older = "{\"v\":1,\"type\":\"AgentPlaced\",\"time\":0,\"agent\":\"alpha\",\"position\":[1,2,0]}\n";

        var events = EventLog.FromJsonLines(older);

        Assert.Empty(events.OfType<RunStarted>());
        Assert.Equal(new Vec3(1, 2, 0), EventReplay.SnapshotAt(events, 0).Agents.Single().Position);
    }
}
