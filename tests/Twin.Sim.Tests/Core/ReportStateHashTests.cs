using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees the state of backlog 0015 B4 (report error): when the news a unit heard was first
/// said, what a unit said of an enemy and where it believed the enemy then, a pending report's radius and news time, and the kind of a
/// report, a sighting or a guess from fire, both on its way and as a unit heard it (review of PR #104, 2026-12-19).
/// Kept apart from <see cref="ContactStateHashTests"/>, as its pattern.
/// </summary>
public class ReportStateHashTests
{
    private static readonly Vec2 Believed = new(100, 150);
    private static readonly Vec2 Said = new(104, 143);

    private static readonly Squad.SpotReport Report = new("j1", "red", Said, Due: 5, IsRelay: false, Radius: 18, NewsAt: 3);

    /// <summary>Each case: an arrangement applied before the first hash, then the mutation applied before the second.</summary>
    private static readonly SortedDictionary<string, (Action<ScenarioRun> Arrange, Action<ScenarioRun> Mutate)> Cases =
        new(StringComparer.Ordinal)
        {
            ["Unit.HeardNewsAt added"] = (_ => { }, s => s.Unit("j1").HeardNewsAt["red"] = 3),
            ["Unit.HeardNewsAt time"] = (s => s.Unit("j1").HeardNewsAt["red"] = 3, s => s.Unit("j1").HeardNewsAt["red"] = 4),
            ["Unit.SaidAt added"] = (_ => { }, s => s.Unit("j1").SaidAt["red"] = (Believed, Said)),
            ["Unit.SaidAt around"] = (
                s => s.Unit("j1").SaidAt["red"] = (Believed, Said),
                s => s.Unit("j1").SaidAt["red"] = (Believed + new Vec2(1, 0), Said)),
            ["Unit.SaidAt said"] = (
                s => s.Unit("j1").SaidAt["red"] = (Believed, Said),
                s => s.Unit("j1").SaidAt["red"] = (Believed, Said + new Vec2(1, 0))),
            ["SpotReport.Radius"] = (s => Pending(s, Report), s => Pending(s, Report with { Radius = 19 })),
            ["SpotReport.NewsAt"] = (s => Pending(s, Report), s => Pending(s, Report with { NewsAt = 4 })),
            ["SpotReport.Kind"] = (s => Pending(s, Report), s => Pending(s, Report with { Kind = Belief.ReportKind.Guess })),
            // Added as a sighting, the first kind: a hash that wrote only the kind's number would miss it.
            ["Unit.HeardKind added"] = (_ => { }, s => s.Unit("j1").HeardKind["red"] = Belief.ReportKind.Sighting),
            ["Unit.HeardKind kind"] = (
                s => s.Unit("j1").HeardKind["red"] = Belief.ReportKind.Sighting,
                s => s.Unit("j1").HeardKind["red"] = Belief.ReportKind.Guess),
        };

    /// <summary>Names of the mutation cases, for the theory.</summary>
    public static TheoryData<string> CaseNames => [.. Cases.Keys];

    /// <summary>Makes <paramref name="report"/> the squad's only pending report.</summary>
    private static void Pending(ScenarioRun sim, Squad.SpotReport report)
    {
        var reports = sim.Squad("r1").PendingReports;
        reports.Clear();
        reports.Add(report);
    }

    private static ScenarioRun SquadSim() => Scenario.ForSquad()
        .WithTerrain(TestTerrain.Flat(200))
        .WithSquad(SpecSquad.Reference(), new Vec2(20, 20))
        .Build();

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Changing_any_part_of_the_report_state_changes_the_hash(string name)
    {
        var (arrange, mutate) = Cases[name];
        var sim = SquadSim();
        arrange(sim);
        var before = sim.Simulation.ComputeStateHash();

        mutate(sim);

        Assert.NotEqual(before, sim.Simulation.ComputeStateHash());
    }
}
