using Twin.Sim.Events;
using Twin.Sim.Geometry;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// <see cref="PitDug"/> in the v1 event log (backlog 0014, ADR 0014): a soldier's pit reached half protection, from which
/// the replay marks it. Its line names the digger, the pit and the pit's centre.
/// </summary>
public class EventLogDiggingTests
{
    private const string Line = "{\"v\":1,\"type\":\"PitDug\",\"time\":118,\"agent\":\"blue2\",\"pit\":\"pit-1\",\"position\":[12,20]}\n";

    [Fact]
    public void A_pit_dug_in_reads_from_its_v1_line()
    {
        var dug = Assert.IsType<PitDug>(Assert.Single(EventLog.FromJsonLines(Line)));

        Assert.Equal(new PitDug(118, "blue2", "pit-1", new Vec2(12, 20)), dug);
    }

    [Fact]
    public void A_pit_dug_in_writes_its_v1_line()
    {
        Assert.Equal(Line, EventLog.ToJsonLines([new PitDug(118, "blue2", "pit-1", new Vec2(12, 20))]));
    }
}
