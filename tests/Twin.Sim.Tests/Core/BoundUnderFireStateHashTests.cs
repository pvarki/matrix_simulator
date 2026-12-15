using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Sim.Units;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees the state of backlog 0006 A4, a bound under fire: when the bound was commanded,
/// that it is under fire, who rushes, the teams that cannot bound and the squad's report (BF1, BF3, BF4), and each
/// member's rush: its stage, since when, and where it ends (BF2). Kept apart from
/// <see cref="ConcealedBoundStateHashTests"/>, as its pattern.
/// </summary>
public class BoundUnderFireStateHashTests
{
    private static readonly Vec2 Start = new(20, 20);
    private static readonly Vec2 Objective = new(20, 180);

    /// <summary>Each case: an arrangement applied before the first hash, then the mutation applied before the second.</summary>
    private static readonly SortedDictionary<string, (Action<ScenarioRun> Arrange, Action<ScenarioRun> Mutate)> Cases =
        new(StringComparer.Ordinal)
        {
            ["Advance.BoundAt"] = (s => s.Squad("r1").Advance = Advance(), s => s.Squad("r1").Advance!.BoundAt = 5),
            ["Advance.BoundUnderFire"] = (s => s.Squad("r1").Advance = Advance(), s => s.Squad("r1").Advance!.BoundUnderFire = true),
            ["Advance.Rusher"] = (s => s.Squad("r1").Advance = Advance(), s => s.Squad("r1").Advance!.Rusher = "k2"),
            ["Advance.CannotBound a team"] = (
                s => s.Squad("r1").Advance = Advance(), s => s.Squad("r1").Advance!.CannotBound["point"] = 5),
            ["Advance.CannotBound since"] = (
                s => (s.Squad("r1").Advance = Advance()).CannotBound["point"] = 5,
                s => s.Squad("r1").Advance!.CannotBound["point"] = 6),
            ["Advance.CannotMoveReported"] = (
                s => s.Squad("r1").Advance = Advance(), s => s.Squad("r1").Advance!.CannotMoveReported = true),
            ["Unit.RushStage"] = (_ => { }, s => s.Unit("k2").RushStage = RushStage.Running),
            ["Unit.RushSince"] = (_ => { }, s => s.Unit("k2").RushSince = 5),
            ["Unit.RushStop"] = (_ => { }, s => s.Unit("k2").RushStop = 2),
        };

    /// <summary>Names of the mutation cases, for the theory.</summary>
    public static TheoryData<string> CaseNames => [.. Cases.Keys];

    /// <summary>An advance to the objective; every other field at its starting value.</summary>
    private static SquadAdvance Advance() => new(Objective, Start, ["point", "command", "support"], corridor: null);

    private static ScenarioRun SquadSim() => Scenario.ForSquad()
        .WithTerrain(TestTerrain.Flat(200))
        .WithSquad(SpecSquad.Reference(), Start)
        .Build();

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Changing_any_piece_of_bound_under_fire_state_changes_the_hash(string name)
    {
        var (arrange, mutate) = Cases[name];
        var sim = SquadSim();
        arrange(sim);
        var before = sim.Simulation.ComputeStateHash();

        mutate(sim);

        Assert.NotEqual(before, sim.Simulation.ComputeStateHash());
    }
}
