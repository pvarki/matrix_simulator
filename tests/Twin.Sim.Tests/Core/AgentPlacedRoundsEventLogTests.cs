using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// <see cref="AgentPlaced"/> carries the rounds a fighter has when it is placed (2026-12-20), so a replay can show the
/// share of rounds each has left. An optional field added at the end (ADR 0014): no version bump, written only when set,
/// and a log written before it existed reads as before, with no rounds.
/// </summary>
public class AgentPlacedRoundsEventLogTests
{
    private const string Line =
        "{\"v\":1,\"type\":\"AgentPlaced\",\"time\":0,\"agent\":\"blue\",\"position\":[1,2,0],\"side\":\"Blue\",\"rounds\":150}\n";

    private static readonly AgentPlaced Placed = new(0, "blue", new Vec3(1, 2, 0), Side.Blue, 150);

    [Fact]
    public void AgentPlaced_writes_its_rounds_after_the_side()
    {
        Assert.Equal(Line, EventLog.ToJsonLines([Placed]));
    }

    [Fact]
    public void An_AgentPlaced_line_with_rounds_reads_back_as_the_same_event()
    {
        Assert.Equal(Placed, Assert.Single(EventLog.FromJsonLines(Line)));
    }

    [Fact]
    public void An_agent_without_rounds_writes_none()
    {
        var line = EventLog.ToJsonLines([Placed with { Side = null, Rounds = null }]);

        Assert.DoesNotContain("rounds", line, StringComparison.Ordinal);
    }

    [Fact]
    public void A_log_written_before_rounds_existed_reads_with_no_rounds()
    {
        const string older = "{\"v\":1,\"type\":\"AgentPlaced\",\"time\":0,\"agent\":\"blue\",\"position\":[1,2,0],\"side\":\"Blue\"}\n";

        var placed = Assert.IsType<AgentPlaced>(Assert.Single(EventLog.FromJsonLines(older)));

        Assert.Null(placed.Rounds);
    }
}
