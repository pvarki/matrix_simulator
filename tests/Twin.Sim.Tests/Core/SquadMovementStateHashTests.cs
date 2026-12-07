using Twin.Sim.Geometry;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees the squad movement state of backlog 0004 S2e: whether the squad leader's next move
/// is a moving off, S2a's regroup hold for a leader moved by another rule, and each member's last step toward its slot. Kept apart from <see cref="StateHashTests"/>, whose
/// file is locked.
/// </summary>
public class SquadMovementStateHashTests
{
    /// <summary>Each case: an arrangement applied before the first hash, then the mutation applied before the second.</summary>
    private static readonly SortedDictionary<string, (Action<ScenarioRun> Arrange, Action<ScenarioRun> Mutate)> Cases =
        new(StringComparer.Ordinal)
        {
            ["Squad.MovingOff"] = (_ => { }, s => s.Squad("r1").MovingOff = !s.Squad("r1").MovingOff),
            ["Squad.RegroupHeld"] = (_ => { }, s => s.Squad("r1").RegroupHeld = !s.Squad("r1").RegroupHeld),
            ["Unit.LastFollowStep reversed"] = (
                s => s.Unit("j1").LastFollowStep = new Vec2(1, 0),
                s => s.Unit("j1").LastFollowStep = new Vec2(-1, 0)),
            ["Unit.LastFollowStep zero to set"] = (_ => { }, s => s.Unit("j1").LastFollowStep = new Vec2(1, 0)),
            ["Unit.LastFollowStep direction"] = (
                s => s.Unit("j1").LastFollowStep = new Vec2(1, 0),
                s => s.Unit("j1").LastFollowStep = new Vec2(0, 1)),
        };

    /// <summary>Names of the mutation cases, for the theory.</summary>
    public static TheoryData<string> CaseNames => [.. Cases.Keys];

    private static ScenarioRun SquadSim() => Scenario.ForSquad()
        .WithTerrain(TestTerrain.Flat(200))
        .WithSquad(SpecSquad.Reference(), new Vec2(20, 20))
        .Build();

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Changing_any_piece_of_squad_movement_state_changes_the_hash(string name)
    {
        var (arrange, mutate) = Cases[name];
        var sim = SquadSim();
        arrange(sim);
        var before = sim.Simulation.ComputeStateHash();

        mutate(sim);

        Assert.NotEqual(before, sim.Simulation.ComputeStateHash());
    }
}
