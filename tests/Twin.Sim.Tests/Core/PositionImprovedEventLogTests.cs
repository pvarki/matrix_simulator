using Twin.Sim.Events;
using Twin.Sim.Geometry;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The events of backlog 0008 survive the JSON-lines event log: <see cref="PositionImproved"/>, and the score terms
/// <see cref="PositionScore.Concealment"/>, <see cref="PositionScore.ForestEdge"/> and
/// <see cref="PositionScore.OutsideArea"/>. The new terms are written only when not 0, so a score written before they
/// existed reads them as 0 and writes back the same (ADR 0014 rule 2).
/// </summary>
public class PositionImprovedEventLogTests
{
    [Fact]
    public void Position_improved_round_trips_with_the_forest_and_area_terms()
    {
        var before = new PositionScore(Cover: 0, FieldOfFire: 1, Elevation: 0, Cost: 0.1, Total: 0.39);
        var after = new PositionScore(Cover: 0.5, FieldOfFire: 1, Elevation: 0.25, Cost: 0.2, Total: 0.84,
            Concealment: 1, ForestEdge: 1, OutsideArea: 0.25);
        var improved = new PositionImproved(7, "blue", new Vec2(10, 20), new Vec2(30, 45), before, after, Threshold: 0.75);

        var back = Assert.IsType<PositionImproved>(Assert.Single(EventLog.FromJsonLines(EventLog.ToJsonLines([improved]))));

        Assert.Equal(improved, back);
    }

    [Fact]
    public void A_score_without_the_new_terms_reads_them_as_zero_and_writes_back_the_same()
    {
        var line = "{\"v\":1,\"type\":\"PositionChosen\",\"time\":5,\"agent\":\"blue\",\"position\":[10,20]," +
                   "\"score\":{\"cover\":1,\"fieldOfFire\":0.5,\"elevation\":0,\"cost\":0.25,\"total\":0.575}," +
                   "\"alternatives\":[],\"noCover\":false}\n";

        var chosen = Assert.IsType<PositionChosen>(Assert.Single(EventLog.FromJsonLines(line)));

        Assert.Equal(0, chosen.Score.Concealment);
        Assert.Equal(0, chosen.Score.ForestEdge);
        Assert.Equal(0, chosen.Score.OutsideArea);
        Assert.Equal(line, EventLog.ToJsonLines([chosen]));
    }
}
