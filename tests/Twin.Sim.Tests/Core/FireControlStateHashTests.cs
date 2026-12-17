using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees the fire control state of backlog 0004 S5b: each member's fire area and cease
/// fire, the squad's front, when its leader distributes fire next, and a fire distribution still on its way to members.
/// Kept apart from <see cref="StateHashTests"/>, whose file was locked when S5b met the per-type hashing.
/// </summary>
public class FireControlStateHashTests
{
    private static readonly Vec2 Start = new(20, 20);
    private static readonly FireArea East = new(new Vec2(1, 0), 90);
    private static readonly FireArea North = new(new Vec2(0, 1), 90);

    /// <summary>Each case: an arrangement applied before the first hash, then the mutation applied before the second.</summary>
    private static readonly SortedDictionary<string, (Action<ScenarioRun> Arrange, Action<ScenarioRun> Mutate)> Cases =
        new(StringComparer.Ordinal)
        {
            ["Unit.FireArea null to set"] = (_ => { }, s => s.Unit("j1").FireArea = East),
            ["Unit.FireArea centre"] = (s => s.Unit("j1").FireArea = East, s => s.Unit("j1").FireArea = North),
            ["Unit.FireArea width"] = (s => s.Unit("j1").FireArea = East, s => s.Unit("j1").FireArea = East with { WidthDegrees = 60 }),
            ["Unit.CeasedFire"] = (_ => { }, s => s.Unit("j1").CeasedFire = !s.Unit("j1").CeasedFire),
            ["Squad.Front null to set"] = (_ => { }, s => s.Squad("r1").Front = East),
            ["Squad.Front width"] = (s => s.Squad("r1").Front = East, s => s.Squad("r1").Front = East with { WidthDegrees = 120 }),
            ["Squad.FireCommandDue"] = (_ => { }, s => s.Squad("r1").FireCommandDue = 5),
            ["Delivery of a fire distribution: front"] = (
                s => s.Squad("r1").Deliveries.Add(Delivery(East, North)),
                s => s.Squad("r1").Deliveries[0] = Delivery(North, North)),
            ["Delivery of a fire distribution: a member's area"] = (
                s => s.Squad("r1").Deliveries.Add(Delivery(East, North)),
                s => s.Squad("r1").Deliveries[0] = Delivery(East, East)),
        };

    /// <summary>Names of the mutation cases, for the theory.</summary>
    public static TheoryData<string> CaseNames => [.. Cases.Keys];

    private static Squad.Delivery Delivery(FireArea front, FireArea j1Area) => new(
        "j1", 1, new SquadFireDistribution(front, new SortedDictionary<string, FireArea>(StringComparer.Ordinal) { ["j1"] = j1Area }),
        3, ["j2"]);

    private static ScenarioRun SquadSim() => Scenario.ForSquad()
        .WithTerrain(TestTerrain.Flat(200))
        .WithSquad(SpecSquad.Reference(), Start)
        .Build();

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Changing_any_piece_of_fire_control_state_changes_the_hash(string name)
    {
        var (arrange, mutate) = Cases[name];
        var sim = SquadSim();
        arrange(sim);
        var before = sim.Simulation.ComputeStateHash();

        mutate(sim);

        Assert.NotEqual(before, sim.Simulation.ComputeStateHash());
    }
}
