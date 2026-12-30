using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees the state of backlog 0029 part 1: when a soldier's last shot was due and the wait it
/// left. Follows <see cref="DiggingStateHashTests"/>.
/// </summary>
public class FireDensityStateHashTests
{
    private static readonly SortedDictionary<string, Action<ScenarioRun>> Mutations = new(StringComparer.Ordinal)
    {
        ["Unit.LastShotDue"] = s => s.Unit("a").LastShotDue = 5,
        ["Unit.LastShotInterval"] = s => s.Unit("a").LastShotInterval = 5,
    };

    /// <summary>Names of the mutation cases, for the theory.</summary>
    public static TheoryData<string> CaseNames => [.. Mutations.Keys];

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Changing_any_piece_of_fire_density_state_changes_the_hash(string name)
    {
        var sim = Scenario.Create().WithTerrain(TestTerrain.Flat(100))
            .WithFighter("a", new Vec2(50, 50), Side.Blue, RulesOfEngagement.HoldFire).Build();
        var before = sim.Simulation.ComputeStateHash();

        Mutations[name](sim);

        Assert.NotEqual(before, sim.Simulation.ComputeStateHash());
    }
}
