using Twin.Sim.Command;
using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees the state of backlog 0006 A2g's first part: the member a fighter follows in its
/// team's file (EW2), a bound's concealed route (each member's way and the file), and the advance's request to bound into
/// the enemy's sight and its answer (EW5). Kept apart from <see cref="BreakContactStateHashTests"/>, as its pattern.
/// </summary>
public class ConcealedBoundStateHashTests
{
    private static readonly Vec2 Start = new(20, 20);
    private static readonly Vec2 Objective = new(20, 180);
    private static readonly Vec2 Middle = new(20, 60);

    private static readonly SortedDictionary<string, Vec2> Spots = new(StringComparer.Ordinal)
    {
        ["a"] = new Vec2(15, 60),
        ["b"] = new Vec2(25, 60),
    };

    /// <summary>Each case: an arrangement applied before the first hash, then the mutation applied before the second.</summary>
    private static readonly SortedDictionary<string, (Action<ScenarioRun> Arrange, Action<ScenarioRun> Mutate)> Cases =
        new(StringComparer.Ordinal)
        {
            ["Unit.FileAhead"] = (_ => { }, s => s.Unit("j1").FileAhead = "j2"),
            ["Advance.ExposedAskedAt"] = (s => s.Squad("r1").Advance = Advance(), s => s.Squad("r1").Advance!.ExposedAskedAt = 5),
            ["Advance.ExposedAnswer"] = (
                s => s.Squad("r1").Advance = Advance(), s => s.Squad("r1").Advance!.ExposedAnswer = LeaderAnswer.Deny),
            ["Advance.ExposedAnswer grant or deny"] = (
                s => (s.Squad("r1").Advance = Advance()).ExposedAnswer = LeaderAnswer.Grant,
                s => s.Squad("r1").Advance!.ExposedAnswer = LeaderAnswer.Deny),
            ["BoundToPosition.Route null to set"] = (
                s => (s.Squad("r1").Advance = Advance()).Bound = Bound(route: null),
                s => s.Squad("r1").Advance!.Bound = Bound(Route())),
            ["BoundToPosition.Route a way"] = (
                s => (s.Squad("r1").Advance = Advance()).Bound = Bound(Route()),
                s => s.Squad("r1").Advance!.Bound = Bound(Route(bend: new Vec2(10, 45)))),
            ["BoundToPosition.Route file"] = (
                s => (s.Squad("r1").Advance = Advance()).Bound = Bound(Route()),
                s => s.Squad("r1").Advance!.Bound = Bound(Route(file: ["b", "a"]))),
        };

    /// <summary>Names of the mutation cases, for the theory.</summary>
    public static TheoryData<string> CaseNames => [.. Cases.Keys];

    /// <summary>An advance to the objective; every other field at its starting value.</summary>
    private static SquadAdvance Advance() => new(Objective, Start, ["fire", "point"], corridor: null);

    /// <summary>The point team's bound to <see cref="Middle"/>, by <paramref name="route"/> if given.</summary>
    private static BoundToPosition Bound(TeamRoute? route) => new("point", Middle, Spots, Route: route);

    /// <summary>A route for members a and b by way of <paramref name="bend"/>, a first unless <paramref name="file"/> says otherwise.</summary>
    private static TeamRoute Route(Vec2? bend = null, IReadOnlyList<string>? file = null)
    {
        var turn = bend ?? new Vec2(5, 40);
        return new TeamRoute(
            new SortedDictionary<string, IReadOnlyList<Vec2>>(StringComparer.Ordinal)
            {
                ["a"] = [turn, Spots["a"]],
                ["b"] = [turn, Spots["b"]],
            },
            file ?? ["a", "b"]);
    }

    private static ScenarioRun SquadSim() => Scenario.ForSquad()
        .WithTerrain(TestTerrain.Flat(200))
        .WithSquad(SpecSquad.Reference(), Start)
        .Build();

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Changing_any_piece_of_concealed_bound_state_changes_the_hash(string name)
    {
        var (arrange, mutate) = Cases[name];
        var sim = SquadSim();
        arrange(sim);
        var before = sim.Simulation.ComputeStateHash();

        mutate(sim);

        Assert.NotEqual(before, sim.Simulation.ComputeStateHash());
    }
}
