using Twin.Sim.Events;
using Twin.Sim.Geometry;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The pit term of a position score (backlog 0014, stage P2) survives the event log. Like the terms added in 0008 it is
/// written only when not 0, as <c>"pit"</c> after them, so a score written before it existed reads it as 0 and writes
/// back the same.
/// </summary>
public class PitScoreEventLogTests
{
    [Fact]
    public void A_score_with_a_pit_term_round_trips()
    {
        var score = new PositionScore(Cover: 0, FieldOfFire: 1, Elevation: 0, Cost: 0.1, Total: 0.69, Pit: 0.75);
        var chosen = new PositionChosen(5, "blue", new Vec2(10, 20), score, [], NoCoverAvailable: true);

        var back = Assert.IsType<PositionChosen>(Assert.Single(EventLog.FromJsonLines(EventLog.ToJsonLines([chosen]))));

        Assert.Equal(score, back.Score);
    }

    [Fact]
    public void A_score_with_a_pit_term_writes_it_last()
    {
        var score = new PositionScore(Cover: 0, FieldOfFire: 1, Elevation: 0, Cost: 0.1, Total: 0.69, Spacing: 0.25, Pit: 0.75);
        var chosen = new PositionChosen(5, "blue", new Vec2(10, 20), score, [], NoCoverAvailable: true);

        var line = EventLog.ToJsonLines([chosen]);

        Assert.Contains("\"score\":{\"cover\":0,\"fieldOfFire\":1,\"elevation\":0,\"cost\":0.1,\"total\":0.69,\"spacing\":0.25,\"pit\":0.75}", line, StringComparison.Ordinal);
    }

    [Fact]
    public void A_score_without_a_pit_term_reads_it_as_zero_and_writes_back_the_same()
    {
        var line = "{\"v\":1,\"type\":\"PositionChosen\",\"time\":5,\"agent\":\"blue\",\"position\":[10,20]," +
                   "\"score\":{\"cover\":1,\"fieldOfFire\":0.5,\"elevation\":0,\"cost\":0.25,\"total\":0.575}," +
                   "\"alternatives\":[],\"noCover\":false}\n";

        var chosen = Assert.IsType<PositionChosen>(Assert.Single(EventLog.FromJsonLines(line)));

        Assert.Equal(0, chosen.Score.Pit);
        Assert.Equal(line, EventLog.ToJsonLines([chosen]));
    }

    [Fact]
    public void A_calm_move_into_a_pit_keeps_the_pit_term_of_its_scores()
    {
        var before = new PositionScore(Cover: 0, FieldOfFire: 1, Elevation: 0, Cost: 0, Total: 0.2);
        var after = new PositionScore(Cover: 0, FieldOfFire: 1, Elevation: 0, Cost: 0.14, Total: 0.3144, Pit: 0.29);
        var improved = new PositionImproved(60, "blue", new Vec2(202, 50), new Vec2(215, 75), before, after, Threshold: 0.75);

        var back = Assert.IsType<PositionImproved>(Assert.Single(EventLog.FromJsonLines(EventLog.ToJsonLines([improved]))));

        Assert.Equal(improved, back);
    }
}
