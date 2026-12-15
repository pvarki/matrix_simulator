using Twin.Sim.Events;
using Twin.Sim.Squads;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The open line (backlog 0011 O1) survives the JSON-lines event log, so a replay (and the Godot client) shows a squad
/// that starts in or changes to it. The log version stays 1: a new enum member is an addition (backlog 0011 T2, proposed
/// as an amendment to ADR 0014 rule 2).
/// </summary>
public class OpenLineEventLogTests
{
    [Fact]
    public void A_squad_formed_in_the_open_line_and_a_change_to_it_round_trip_through_the_event_log()
    {
        SimEvent[] log =
        [
            new SquadFormed(0, "rj", "r1", ["command", "point", "support"], ["rj", "pj", "vj"], SquadFormation.OpenLine),
            new FormationChanged(12, "rj", "r1", SquadFormation.OpenLine),
        ];

        var back = EventLog.FromJsonLines(EventLog.ToJsonLines(log));

        Assert.Equal(SquadFormation.OpenLine, Assert.IsType<SquadFormed>(back[0]).Formation);
        Assert.Equal(log[1], back[1]);
    }

    [Fact]
    public void A_replay_shows_the_squad_in_the_open_line_after_the_change()
    {
        SimEvent[] log =
        [
            new SquadFormed(0, "rj", "r1", ["command", "point", "support"], ["rj", "pj", "vj"], SquadFormation.File),
            new FormationChanged(12, "rj", "r1", SquadFormation.OpenLine),
        ];

        var squad = Assert.Single(EventReplay.SnapshotAt(log, 20).Squads);

        Assert.Equal(SquadFormation.OpenLine, squad.Formation);
    }
}
