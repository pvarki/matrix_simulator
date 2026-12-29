using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Scenarios.Tests.Positions;

/// <summary>
/// Backlog 0014 with backlog 0013, found in the review of PR #73 (2026-12-08): a squad preparing its defence looks for its
/// exchange and backup positions on their own merits. The pits at its remembered primary spots count for nothing in
/// those searches, the members' and the leader's, and are not among the pits looked at (<b>[PROPOSAL]</b>, confirmed in
/// the test review). Otherwise the primary pits, which deepen while the squad prepares, would draw the exchange positions
/// back onto the primary ones: a pit dug for an hour adds 0.3 to a score, more than most spots differ by.
/// <para>
/// The runs stop once the right exchange positions are remembered. The backup band lies 100 to 200 m behind the primary
/// line, out of reach of the primary pits, so the backup step would show nothing more.
/// </para>
/// <para>
/// The ground is <see cref="SquadDefenceBackupTests"/>' open field: flat and open, 400 by 500 m. The reference squad
/// stands in a row along x from (150, 380), the area is a 50 m circle around (162, 380), the threat is to the north, 60°
/// wide, and the squad runs with <see cref="SpecDefence.PreparingDoctrine"/>. Nobody digs, as in every test that does not
/// ask for it. The same preparation runs twice: in one of the runs, a pit dug for two hours is placed at every primary
/// spot as soon as the leader tells the squad to remember them.
/// </para>
/// </summary>
public class DefencePreparationPitTests
{
    private static readonly Vec2 SquadAt = new(150, 380);
    private static readonly DefenceArea Area = DefenceArea.Circle(new Vec2(162, 380), 50);
    private static readonly ObservationSector Threat = new(new Vec2(0, 1), 60);
    private static readonly TimeSpan Preparation = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan PitDug = TimeSpan.FromHours(2);

    private static readonly PositionKind[] Exchanges = [PositionKind.LeftExchange, PositionKind.RightExchange];

    /// <summary>
    /// The preparation up to the right exchange positions, without pits and with a pit at every primary spot. Shared by
    /// every fact that only reads them.
    /// </summary>
    private static readonly SharedRun Bare = Prepare(pits: false);
    private static readonly SharedRun WithPits = Prepare(pits: true);

    private const string PrimaryRemembered = "the squad remembers its primary positions";
    private const string RightExchangeRemembered = "the squad remembers its right exchange positions";

    private static SharedRun Prepare(bool pits) => SharedRun.Start(PrimaryRemembered, () =>
    {
        var sim = Scenario.ForSquad()
            .WithSquadDoctrine(SpecDefence.PreparingDoctrine)
            .WithTerrain(TestMap.Create(widthMeters: 400, heightMeters: 500).Build())
            .WithSquad(SpecSquad.Reference(), SquadAt)
            .Build()
            .Order("rj", new DefendArea(Area, Threat));

        var primary = sim.RunUntilLogged<SquadPositionsRemembered>(Preparation, PrimaryRemembered);
        Assert.Equal(PositionKind.Primary, primary.Kind);
        if (pits)
        {
            foreach (var member in primary.Members)
            {
                sim.Simulation.AddPit(member.Spot, PitDug.TotalSeconds);
            }
        }

        return sim;
    })
    .Stage(RightExchangeRemembered, sim => sim.RunUntilLogged<SquadPositionsRemembered>(
        e => e.Kind == PositionKind.RightExchange, Preparation, RightExchangeRemembered));

    private static List<(string AgentId, Vec2 Spot)> Spots(ScenarioRun sim, PositionKind kind) =>
        [.. sim.Events.OfType<SquadPositionsRemembered>().Where(e => e.Kind == kind).SelectMany(e => e.Members).Select(m => (m.AgentId, m.Spot))];

    private static string Describe(List<(string AgentId, Vec2 Spot)> spots) =>
        spots.Count == 0 ? "none" : string.Join(", ", spots.Select(s => $"{s.AgentId} {s.Spot}"));

    [Fact]
    public void Pits_at_the_primary_spots_do_not_draw_the_exchange_positions()
    {
        var (bare, withPits) = (Bare.Require(), WithPits.Require());

        Assert.Equal(SpecSquad.Reference().Members.Count, withPits.Pits.Count); // the ground: a pit at every primary spot
        foreach (var kind in Exchanges)
        {
            var without = Spots(bare, kind);
            var with = Spots(withPits, kind);
            Assert.True(without.Count > 0, $"the ground: the squad remembered no {kind} positions");
            Assert.True(without.SequenceEqual(with), $"{kind}: without the pits {Describe(without)}; with them {Describe(with)}");
        }
    }

    [Fact]
    public void The_preparation_spends_nothing_on_the_pits_at_the_primary_spots()
    {
        // The same events, so the same spots looked at, the same sight lines spent and the same scores, pit terms included.
        var (bare, withPits) = (Bare.Require(), WithPits.Require());

        Assert.Equal(EventLog.ToJsonLines(bare.Events), EventLog.ToJsonLines(withPits.Events));
    }
}
