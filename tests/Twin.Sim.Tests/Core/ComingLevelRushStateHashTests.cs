using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees who rushes in each team coming level by rushes (backlog 0006 A2g, CL5): the team
/// and the member; and whether the squad leader has ordered a bound yet (CL4). Kept apart from
/// <see cref="ComingLevelStateHashTests"/>, as its pattern.
/// </summary>
public class ComingLevelRushStateHashTests
{
    private static readonly Vec2 Start = new(20, 20);
    private static readonly Vec2 Objective = new(20, 180);

    /// <summary>Each case: an arrangement applied before the first hash, then the mutation applied before the second.</summary>
    private static readonly SortedDictionary<string, (Action<ScenarioRun> Arrange, Action<ScenarioRun> Mutate)> Cases =
        new(StringComparer.Ordinal)
        {
            ["Advance.LevelRushers a rusher"] = (s => s.Squad("r1").Advance = Advance(), s => s.Squad("r1").Advance!.LevelRushers["command"] = "j1"),
            ["Advance.LevelRushers the member"] = (Rushing("command", "j1"), s => s.Squad("r1").Advance!.LevelRushers["command"] = "j2"),
            ["Advance.LevelRushers the team"] = (Rushing("command", "j1"), Rushing("support", "j1")),
            ["Advance.Bounded"] = (s => s.Squad("r1").Advance = Advance(), s => s.Squad("r1").Advance!.Bounded = true),
        };

    /// <summary>Names of the mutation cases, for the theory.</summary>
    public static TheoryData<string> CaseNames => [.. Cases.Keys];

    /// <summary>An advance to the objective; every other field at its starting value.</summary>
    private static SquadAdvance Advance() => new(Objective, Start, ["point", "command", "support"], corridor: null);

    private static Action<ScenarioRun> Rushing(string team, string member) => s => (s.Squad("r1").Advance = Advance()).LevelRushers[team] = member;

    private static ScenarioRun SquadSim() => Scenario.ForSquad()
        .WithTerrain(TestTerrain.Flat(200))
        .WithSquad(SpecSquad.Reference(), Start)
        .Build();

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Changing_who_rushes_coming_level_or_whether_a_bound_was_ordered_changes_the_hash(string name)
    {
        var (arrange, mutate) = Cases[name];
        var sim = SquadSim();
        arrange(sim);
        var before = sim.Simulation.ComputeStateHash();

        mutate(sim);

        Assert.NotEqual(before, sim.Simulation.ComputeStateHash());
    }
}
