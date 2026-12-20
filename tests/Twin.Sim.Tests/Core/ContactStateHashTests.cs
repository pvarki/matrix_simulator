using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees an agent's contacts (backlog 0015 B2, ADR 0019 "Where the code goes"): adding one,
/// and changing its position, time, source, radius or posture. Written through <c>AgentBelief.SetContact</c>, the internal write that
/// perception uses. Kept apart from <see cref="BreakContactStateHashTests"/>, as its pattern.
/// </summary>
public class ContactStateHashTests
{
    private static readonly Contact Seen = new("red", new Vec2(100, 150), 5, ContactSource.Observed, 0);

    /// <summary>Each case: an arrangement applied before the first hash, then the mutation applied before the second.</summary>
    private static readonly SortedDictionary<string, (Action<ScenarioRun> Arrange, Action<ScenarioRun> Mutate)> Cases =
        new(StringComparer.Ordinal)
        {
            ["added"] = (_ => { }, s => Set(s, Seen)),
            ["position"] = (s => Set(s, Seen), s => Set(s, Seen with { Position = new Vec2(101, 150) })),
            ["time"] = (s => Set(s, Seen), s => Set(s, Seen with { TimeSeconds = 6 })),
            ["source"] = (s => Set(s, Seen), s => Set(s, Seen with { Source = ContactSource.LastSeen })),
            ["radius"] = (s => Set(s, Seen), s => Set(s, Seen with { Radius = 1 })),
            // Only the posture changes: the time is not refreshed, so nothing else in the contact moves (backlog 0015, task 6).
            ["posture"] = (s => Set(s, Seen with { Posture = Posture.Standing }), s => Set(s, Seen with { Posture = Posture.Prone })),
            // Unknown against Standing (the first posture): a hash that wrote unknown as 0 would miss this one.
            ["posture-standing"] = (s => Set(s, Seen), s => Set(s, Seen with { Posture = Posture.Standing })),
            ["posture-known"] = (s => Set(s, Seen), s => Set(s, Seen with { Posture = Posture.Prone })),
        };

    /// <summary>Names of the mutation cases, for the theory.</summary>
    public static TheoryData<string> CaseNames => [.. Cases.Keys];

    private static void Set(ScenarioRun sim, Contact contact) => sim.Unit("j1").Belief.SetContact(contact);

    private static ScenarioRun SquadSim() => Scenario.ForSquad()
        .WithTerrain(TestTerrain.Flat(200))
        .WithSquad(SpecSquad.Reference(), new Vec2(20, 20))
        .Build();

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Changing_any_part_of_a_contact_changes_the_hash(string name)
    {
        var (arrange, mutate) = Cases[name];
        var sim = SquadSim();
        arrange(sim);
        var before = sim.Simulation.ComputeStateHash();

        mutate(sim);

        Assert.NotEqual(before, sim.Simulation.ComputeStateHash());
    }
}
