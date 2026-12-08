using Twin.Sim.Events;
using Twin.Sim.Squads;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The kind of position that backlog 0013 added to <see cref="SquadDefenceAssigned"/> and <see cref="SquadDefenceReady"/>:
/// a v1 line written before it reads as a placement for the primary positions and writes back unchanged (ADR 0014,
/// rule 5); the kind is written only when it is not <see cref="PositionKind.Primary"/> (rule 2). Stage E2 adds
/// <see cref="SquadDefencePrepared"/>, which lists the kinds the squad remembered in the order it remembered them.
/// </summary>
public class EventLogDefencePreparationTests
{
    private const string OlderAssigned =
        "{\"v\":1,\"type\":\"SquadDefenceAssigned\",\"time\":110,\"agent\":\"blue2\",\"squad\":\"s1\",\"centre\":[10,20]," +
        "\"threat\":[1,0,90],\"slices\":[{\"team\":\"a\",\"from\":0,\"to\":15,\"sector\":[1,0,60]}]}\n";

    private const string OlderReady =
        "{\"v\":1,\"type\":\"SquadDefenceReady\",\"time\":111,\"agent\":\"blue2\",\"squad\":\"s1\",\"place\":[-15,15,-20,20]," +
        "\"score\":{\"combined\":0.25,\"sight\":0.5,\"total\":0.5},\"members\":[{\"agent\":\"blue2\",\"score\":0.25,\"sight\":0.5,\"weight\":3}]," +
        "\"goodEnough\":false}\n";

    [Fact]
    public void An_older_assignment_reads_as_one_for_the_primary_positions()
    {
        var assigned = Assert.IsType<SquadDefenceAssigned>(Assert.Single(EventLog.FromJsonLines(OlderAssigned)));

        Assert.Equal(PositionKind.Primary, assigned.Kind);
    }

    [Fact]
    public void An_older_report_reads_as_one_on_the_primary_positions()
    {
        var ready = Assert.IsType<SquadDefenceReady>(Assert.Single(EventLog.FromJsonLines(OlderReady)));

        Assert.Equal(PositionKind.Primary, ready.Kind);
    }

    [Fact]
    public void Placements_for_the_primary_positions_write_back_byte_identically()
    {
        Assert.Equal(OlderAssigned + OlderReady, EventLog.ToJsonLines(EventLog.FromJsonLines(OlderAssigned + OlderReady)));
    }

    [Fact]
    public void An_exchange_placement_writes_its_kind_last()
    {
        var assigned = Assert.IsType<SquadDefenceAssigned>(Assert.Single(EventLog.FromJsonLines(OlderAssigned))) with
        {
            Kind = PositionKind.RightExchange,
        };

        var line = EventLog.ToJsonLines([assigned]);

        Assert.EndsWith(",\"kind\":\"RightExchange\"}\n", line, StringComparison.Ordinal);
    }

    [Fact]
    public void A_prepared_squad_writes_the_kinds_it_remembered_in_that_order()
    {
        var prepared = new SquadDefencePrepared(117, "blue2", "s1", [PositionKind.Primary, PositionKind.LeftExchange, PositionKind.Backup]);

        var line = EventLog.ToJsonLines([prepared]);

        Assert.Equal(
            "{\"v\":1,\"type\":\"SquadDefencePrepared\",\"time\":117,\"agent\":\"blue2\",\"squad\":\"s1\"," +
            "\"kinds\":[\"Primary\",\"LeftExchange\",\"Backup\"]}\n",
            line);
    }

    [Fact]
    public void A_prepared_squad_reads_back_with_its_kinds_in_order()
    {
        const string Line =
            "{\"v\":1,\"type\":\"SquadDefencePrepared\",\"time\":117,\"agent\":\"blue2\",\"squad\":\"s1\"," +
            "\"kinds\":[\"Primary\",\"RightExchange\",\"Backup\"]}\n";

        var prepared = Assert.IsType<SquadDefencePrepared>(Assert.Single(EventLog.FromJsonLines(Line)));

        Assert.Equal((117.0, "blue2", "s1"), (prepared.Time, prepared.AgentId, prepared.SquadId));
        Assert.Equal([PositionKind.Primary, PositionKind.RightExchange, PositionKind.Backup], prepared.Kinds);
    }
}
