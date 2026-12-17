using Twin.Sim.Events;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The optional fields that stage D3 of backlog 0009 added to <see cref="SquadDefenceAssigned"/> (the place, its estimate
/// and the other places): a v1 line written before them reads with all three null and writes back unchanged (ADR 0014,
/// rule 5).
/// </summary>
public class EventLogSquadDefenceTests
{
    private const string Older =
        "{\"v\":1,\"type\":\"SquadDefenceAssigned\",\"time\":110,\"agent\":\"blue2\",\"squad\":\"s1\",\"centre\":[10,20]," +
        "\"threat\":[1,0,90],\"slices\":[{\"team\":\"a\",\"from\":0,\"to\":15,\"sector\":[1,0,60]}]}\n";

    [Fact]
    public void An_older_assignment_without_a_place_reads_with_no_place_estimate_or_alternatives()
    {
        var assigned = Assert.IsType<SquadDefenceAssigned>(Assert.Single(EventLog.FromJsonLines(Older)));

        Assert.Null(assigned.Place);
        Assert.Null(assigned.Estimate);
        Assert.Null(assigned.Alternatives);
        Assert.Equal("a", Assert.Single(assigned.Slices).Team);
    }

    [Fact]
    public void An_older_assignment_writes_back_byte_identically()
    {
        Assert.Equal(Older, EventLog.ToJsonLines(EventLog.FromJsonLines(Older)));
    }
}
