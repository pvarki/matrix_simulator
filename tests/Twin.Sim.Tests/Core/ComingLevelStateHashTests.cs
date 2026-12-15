using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees the state of backlog 0006 A2g's coming level (CL1, CL2): that the squad leader has
/// looked, the orders under way and each field of them, and the members that have acted on them. Kept apart from
/// <see cref="BoundUnderFireStateHashTests"/>, as its pattern.
/// </summary>
public class ComingLevelStateHashTests
{
    private static readonly Vec2 Start = new(20, 20);
    private static readonly Vec2 Objective = new(20, 180);
    private static readonly Vec2 North = new(0, 1);
    private static readonly ComeLevel Order = new("command", new Vec2(10, 40), North, 30, 10, new Vec2(-1, 0), Front: false);

    /// <summary>Each case: an arrangement applied before the first hash, then the mutation applied before the second.</summary>
    private static readonly SortedDictionary<string, (Action<ScenarioRun> Arrange, Action<ScenarioRun> Mutate)> Cases =
        new(StringComparer.Ordinal)
        {
            ["Advance.LevelChecked"] = (s => s.Squad("r1").Advance = Advance(), s => s.Squad("r1").Advance!.LevelChecked = true),
            ["Advance.Levels an order"] = (s => s.Squad("r1").Advance = Advance(), s => s.Squad("r1").Advance!.Levels.Add(Order)),
            ["Advance.LevelTaken"] = (s => s.Squad("r1").Advance = Advance(), s => s.Squad("r1").Advance!.LevelTaken.Add("rj")),
            ["ComeLevel.Team"] = (Arrange(Order), Replace(Order with { Team = "support" })),
            ["ComeLevel.Point"] = (Arrange(Order), Replace(Order with { Point = new Vec2(11, 40) })),
            ["ComeLevel.Facing"] = (Arrange(Order), Replace(Order with { Facing = new Vec2(1, 0) })),
            ["ComeLevel.WidthMeters"] = (Arrange(Order), Replace(Order with { WidthMeters = 20 })),
            ["ComeLevel.DepthMeters"] = (Arrange(Order), Replace(Order with { DepthMeters = 5 })),
            ["ComeLevel.Outward"] = (Arrange(Order), Replace(Order with { Outward = new Vec2(1, 0) })),
            ["ComeLevel.Front"] = (Arrange(Order), Replace(Order with { Front = true })),
        };

    /// <summary>Names of the mutation cases, for the theory.</summary>
    public static TheoryData<string> CaseNames => [.. Cases.Keys];

    /// <summary>An advance to the objective; every other field at its starting value.</summary>
    private static SquadAdvance Advance() => new(Objective, Start, ["point", "command", "support"], corridor: null);

    private static Action<ScenarioRun> Arrange(ComeLevel order) => s => (s.Squad("r1").Advance = Advance()).Levels.Add(order);

    private static Action<ScenarioRun> Replace(ComeLevel order) => s => s.Squad("r1").Advance!.Levels[0] = order;

    private static ScenarioRun SquadSim() => Scenario.ForSquad()
        .WithTerrain(TestTerrain.Flat(200))
        .WithSquad(SpecSquad.Reference(), Start)
        .Build();

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Changing_any_piece_of_coming_level_state_changes_the_hash(string name)
    {
        var (arrange, mutate) = Cases[name];
        var sim = SquadSim();
        arrange(sim);
        var before = sim.Simulation.ComputeStateHash();

        mutate(sim);

        Assert.NotEqual(before, sim.Simulation.ComputeStateHash());
    }
}
