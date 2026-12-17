using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees the state of backlog 0006 A2e and A2e2 (breaking contact): a member's last time
/// under fire, the squad's moving back and the enemy of the contact it broke, and the advance's contact time, intent,
/// way back, contact broken and rally point passed. Kept apart from <see cref="FireControlStateHashTests"/>, as its pattern.
/// </summary>
public class BreakContactStateHashTests
{
    private static readonly Vec2 Start = new(20, 20);
    private static readonly Vec2 RallyPoint = new(20, 120);

    private static readonly Squad.BrokenContact TwoFighters = new([new Vec2(100, 150), new Vec2(120, 150)], 2, false);

    /// <summary>Each case: an arrangement applied before the first hash, then the mutation applied before the second.</summary>
    private static readonly SortedDictionary<string, (Action<ScenarioRun> Arrange, Action<ScenarioRun> Mutate)> Cases =
        new(StringComparer.Ordinal)
        {
            ["Unit.UnderFireAt"] = (_ => { }, s => s.Unit("j1").UnderFireAt = 5),
            ["Squad.MovingBack"] = (_ => { }, s => s.Squad("r1").MovingBack = !s.Squad("r1").MovingBack),
            ["Squad.LastBrokenContact null to set"] = (_ => { }, s => s.Squad("r1").LastBrokenContact = TwoFighters),
            ["Squad.LastBrokenContact positions"] = (
                s => s.Squad("r1").LastBrokenContact = TwoFighters,
                s => s.Squad("r1").LastBrokenContact = TwoFighters with { Positions = [new Vec2(100, 150), new Vec2(140, 150)] }),
            ["Squad.LastBrokenContact fighters"] = (
                s => s.Squad("r1").LastBrokenContact = TwoFighters,
                s => s.Squad("r1").LastBrokenContact = TwoFighters with { Fighters = 3 }),
            ["Squad.LastBrokenContact heavy machine gun"] = (
                s => s.Squad("r1").LastBrokenContact = TwoFighters,
                s => s.Squad("r1").LastBrokenContact = TwoFighters with { HeavyMachineGun = true }),
            ["Advance.LastContactAt"] = (s => s.Squad("r1").Advance = Advance(), s => s.Squad("r1").Advance!.LastContactAt = 5),
            ["Advance.ContactBroken"] = (s => s.Squad("r1").Advance = Advance(), s => s.Squad("r1").Advance!.ContactBroken = true),
            ["Advance.BeyondRallyPoint"] = (
                s => s.Squad("r1").Advance = Advance(), s => s.Squad("r1").Advance!.RallyAt(RallyPoint + new Vec2(0, 50))),
            ["Advance.HoldWhenOutOfContact"] = (
                s => s.Squad("r1").Advance = Advance(),
                s => s.Squad("r1").Advance = Advance(holdWhenOutOfContact: true)),
            ["Advance.Back"] = (s => s.Squad("r1").Advance = Advance(), s => s.Squad("r1").Advance = Advance(back: true)),
            ["Advance.Intent"] = (
                s => s.Squad("r1").Advance = Advance(),
                s => s.Squad("r1").Advance = Advance(intent: BreakContactIntent.Entirely)),
        };

    /// <summary>Names of the mutation cases, for the theory.</summary>
    public static TheoryData<string> CaseNames => [.. Cases.Keys];

    /// <summary>An advance to the rally point; every other field at its starting value.</summary>
    private static SquadAdvance Advance(
        bool holdWhenOutOfContact = false, bool back = false, BreakContactIntent intent = BreakContactIntent.ToPoint) =>
        new(RallyPoint, Start, ["fire", "point"], corridor: null)
        {
            HoldWhenOutOfContact = holdWhenOutOfContact,
            Back = back,
            Intent = intent,
        };

    private static ScenarioRun SquadSim() => Scenario.ForSquad()
        .WithTerrain(TestTerrain.Flat(200))
        .WithSquad(SpecSquad.Reference(), Start)
        .Build();

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Changing_any_piece_of_break_contact_state_changes_the_hash(string name)
    {
        var (arrange, mutate) = Cases[name];
        var sim = SquadSim();
        arrange(sim);
        var before = sim.Simulation.ComputeStateHash();

        mutate(sim);

        Assert.NotEqual(before, sim.Simulation.ComputeStateHash());
    }
}
