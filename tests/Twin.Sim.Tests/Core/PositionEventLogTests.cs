using Twin.Sim.Events;
using Twin.Sim.Geometry;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The defensive position events of backlog 0007 survive the JSON-lines event log: <see cref="PositionNotFound"/> with
/// each reason, and the optional effort fields of <see cref="PositionChosen"/> (spots looked at, sight lines cast). A
/// line written before those fields existed reads them as not recorded (ADR 0014 rule 2).
/// </summary>
public class PositionEventLogTests
{
    private static readonly PositionScore Score = new(Cover: 1, FieldOfFire: 0.5, Elevation: 0, Cost: 0.25, Total: 0.575);

    [Fact]
    public void Position_not_found_round_trips_with_each_reason()
    {
        SimEvent[] log =
        [
            new PositionNotFound(3, "blue", PositionNotFoundReason.NoFieldOfFire),
            new PositionNotFound(4, "blue", PositionNotFoundReason.NoReachablePoint),
        ];

        Assert.Equal(log, EventLog.FromJsonLines(EventLog.ToJsonLines(log)));
    }

    [Fact]
    public void Position_chosen_round_trips_with_its_effort()
    {
        var chosen = new PositionChosen(5, "blue", new Vec2(10, 20), Score, [], NoCoverAvailable: false, SpotsLooked: 40, SightLines: 1180);

        var back = Assert.IsType<PositionChosen>(Assert.Single(EventLog.FromJsonLines(EventLog.ToJsonLines([chosen]))));

        Assert.Equal(40, back.SpotsLooked);
        Assert.Equal(1180, back.SightLines);
        Assert.Equal(chosen.Position, back.Position);
    }

    [Fact]
    public void A_position_chosen_line_without_effort_fields_reads_them_as_not_recorded()
    {
        var line = "{\"v\":1,\"type\":\"PositionChosen\",\"time\":5,\"agent\":\"blue\",\"position\":[10,20]," +
                   "\"score\":{\"cover\":1,\"fieldOfFire\":0.5,\"elevation\":0,\"cost\":0.25,\"total\":0.575}," +
                   "\"alternatives\":[],\"noCover\":false}\n";

        var chosen = Assert.IsType<PositionChosen>(Assert.Single(EventLog.FromJsonLines(line)));

        Assert.Null(chosen.SpotsLooked);
        Assert.Null(chosen.SightLines);
        Assert.Equal(line, EventLog.ToJsonLines([chosen]));
    }
}
