using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees the state of backlog 0014: when a soldier last fired, which pits there are and how
/// long each has been dug. Follows <see cref="FiringPositionStateHashTests"/>.
/// </summary>
public class DiggingStateHashTests
{
    private static readonly Vec2 Here = new(50, 50);

    /// <summary>Each case: an arrangement applied before the first hash, then the mutation applied before the second.</summary>
    private static readonly SortedDictionary<string, (Action<ScenarioRun> Arrange, Action<ScenarioRun> Mutate)> Cases =
        new(StringComparer.Ordinal)
        {
            ["Unit.LastShotAt"] = (_ => { }, s => s.Unit("a").LastShotAt = 5),
            ["Simulation a pit"] = (_ => { }, s => s.Simulation.AddPit(Here, 0)),
            ["Pit.DugSeconds"] = (
                s => s.Simulation.AddPit(Here, 0),
                s => s.Pits[0].Dig(1, s.Simulation.Config.Digging)),
        };

    /// <summary>Names of the mutation cases, for the theory.</summary>
    public static TheoryData<string> CaseNames => [.. Cases.Keys];

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Changing_any_piece_of_digging_state_changes_the_hash(string name)
    {
        var (arrange, mutate) = Cases[name];
        var sim = Scenario.Create().WithTerrain(TestTerrain.Flat(100))
            .WithFighter("a", Here, Side.Blue, RulesOfEngagement.HoldFire).Build();
        arrange(sim);
        var before = sim.Simulation.ComputeStateHash();

        mutate(sim);

        Assert.NotEqual(before, sim.Simulation.ComputeStateHash());
    }
}
