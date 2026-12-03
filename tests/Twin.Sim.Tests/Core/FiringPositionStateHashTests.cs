using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees the firing position state of backlog 0005 (PR 24 review): each member's route to
/// a firing position and how far along it is, whether it holds the position, since when it cannot fire and what it last
/// reported, and each team's pending decisions and last move. Follows <see cref="FireControlStateHashTests"/>.
/// </summary>
public class FiringPositionStateHashTests
{
    private static readonly Vec2 Start = new(20, 20);
    private static readonly FireArea East = new(new Vec2(1, 0), 90);
    private static readonly FireArea North = new(new Vec2(0, 1), 90);

    /// <summary>Each case: an arrangement applied before the first hash, then the mutation applied before the second.</summary>
    private static readonly SortedDictionary<string, (Action<ScenarioRun> Arrange, Action<ScenarioRun> Mutate)> Cases =
        new(StringComparer.Ordinal)
        {
            ["Unit.FiringRoute null to set"] = (_ => { }, s => s.Unit("k1").FiringRoute = [Start, new Vec2(30, 30)]),
            ["Unit.FiringRoute a point"] = (
                s => s.Unit("k1").FiringRoute = [Start, new Vec2(30, 30)],
                s => s.Unit("k1").FiringRoute = [Start, new Vec2(30, 31)]),
            ["Unit.FiringRouteNext"] = (_ => { }, s => s.Unit("k1").FiringRouteNext = 1),
            ["Unit.HoldsFiringPosition"] = (_ => { }, s => s.Unit("k1").HoldsFiringPosition = !s.Unit("k1").HoldsFiringPosition),
            ["Unit.CannotFireSince"] = (_ => { }, s => s.Unit("k1").CannotFireSince = 5),
            ["Unit.ReportedCannotFire null to set"] = (_ => { }, s => s.Unit("k1").ReportedCannotFire = (1, null)),
            ["Unit.ReportedCannotFire enemies"] = (
                s => s.Unit("k1").ReportedCannotFire = (1, East),
                s => s.Unit("k1").ReportedCannotFire = (2, East)),
            ["Unit.ReportedCannotFire area"] = (
                s => s.Unit("k1").ReportedCannotFire = (1, East),
                s => s.Unit("k1").ReportedCannotFire = (1, North)),
            ["Squad.TeamFiring an entry"] = (_ => { }, s => s.Squad("r1").TeamFiring[SpecSquad.PointTeam] = new TeamFiringState()),
            ["Squad.TeamFiring.DecideAt"] = (Team, s => Point(s).DecideAt = 5),
            ["Squad.TeamFiring.AnswerAt"] = (Team, s => Point(s).AnswerAt = 5),
            ["Squad.TeamFiring.MoveAt"] = (Team, s => Point(s).MoveAt = 5),
            ["Squad.TeamFiring.SquadLeaderSearchAt"] = (Team, s => Point(s).SquadLeaderSearchAt = 5),
            ["Squad.TeamFiring.Move"] = (Team, s => Point(s).Move = Move(new Vec2(30, 30))),
            ["Squad.TeamFiring.Move a spot"] = (
                s => s.Squad("r1").TeamFiring[SpecSquad.PointTeam] = new TeamFiringState { Move = Move(new Vec2(30, 30)) },
                s => Point(s).Move = Move(new Vec2(30, 31))),
            ["Squad.TeamFiring.Exhausted"] = (Team, s => Point(s).Exhausted = true),
        };

    /// <summary>Names of the mutation cases, for the theory.</summary>
    public static TheoryData<string> CaseNames => [.. Cases.Keys];

    private static void Team(ScenarioRun s) => s.Squad("r1").TeamFiring[SpecSquad.PointTeam] = new TeamFiringState();

    private static TeamFiringState Point(ScenarioRun s) => s.Squad("r1").TeamFiring[SpecSquad.PointTeam];

    private static MoveTeamToFiringPosition Move(Vec2 k1Spot) => new(
        SpecSquad.PointTeam, new SortedDictionary<string, Vec2>(StringComparer.Ordinal) { ["k1"] = k1Spot });

    private static ScenarioRun SquadSim() => Scenario.ForSquad()
        .WithTerrain(TestTerrain.Flat(200))
        .WithSquad(SpecSquad.Reference(), Start)
        .Build();

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Changing_any_piece_of_firing_position_state_changes_the_hash(string name)
    {
        var (arrange, mutate) = Cases[name];
        var sim = SquadSim();
        arrange(sim);
        var before = sim.Simulation.ComputeStateHash();

        mutate(sim);

        Assert.NotEqual(before, sim.Simulation.ComputeStateHash());
    }
}
