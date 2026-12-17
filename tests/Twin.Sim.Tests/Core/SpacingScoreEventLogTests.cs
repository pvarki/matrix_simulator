using Twin.Sim.Events;
using Twin.Sim.Geometry;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The spacing term of a position score (backlog 0008, 2026-12-04) survives the event log; like the other terms added
/// in 0008 it is written only when not 0, so a score written before it existed reads it as 0 and writes back the same.
/// </summary>
public class SpacingScoreEventLogTests
{
    [Fact]
    public void A_score_with_a_spacing_term_round_trips()
    {
        var score = new PositionScore(Cover: 1, FieldOfFire: 0.5, Elevation: 0, Cost: 0.25, Total: 0.5, Spacing: 0.25);
        var chosen = new PositionChosen(5, "blue", new Vec2(10, 20), score, [], NoCoverAvailable: false);

        var back = Assert.IsType<PositionChosen>(Assert.Single(EventLog.FromJsonLines(EventLog.ToJsonLines([chosen]))));

        Assert.Equal(score, back.Score);
    }

    [Fact]
    public void A_score_without_a_spacing_term_reads_it_as_zero()
    {
        var line = "{\"v\":1,\"type\":\"PositionChosen\",\"time\":5,\"agent\":\"blue\",\"position\":[10,20]," +
                   "\"score\":{\"cover\":1,\"fieldOfFire\":0.5,\"elevation\":0,\"cost\":0.25,\"total\":0.575}," +
                   "\"alternatives\":[],\"noCover\":false}\n";

        var chosen = Assert.IsType<PositionChosen>(Assert.Single(EventLog.FromJsonLines(line)));

        Assert.Equal(0, chosen.Score.Spacing);
        Assert.Equal(line, EventLog.ToJsonLines([chosen]));
    }
}
