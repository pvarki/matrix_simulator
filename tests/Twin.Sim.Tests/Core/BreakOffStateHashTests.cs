using Twin.Sim.Geometry;
using Twin.Sim.Squads;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// The state hash (docs/adr/0005) sees the state of backlog 0029 BO4: where an attack started and that the squad has broken it
/// off. Follows <see cref="BreakContactStateHashTests"/>.
/// </summary>
public class BreakOffStateHashTests
{
    private static readonly Vec2 Start = new(20, 20);

    private static long Hash(Vec2 startedAt, bool brokenOff)
    {
        var sim = Scenario.ForSquad().WithTerrain(TestTerrain.Flat(200)).WithSquad(SpecSquad.Reference(), Start).Build();
        sim.Squad("r1").Advance = new SquadAdvance(new Vec2(20, 120), Start, ["fire", "point"], corridor: null)
        {
            StartedAt = startedAt,
            BrokenOff = brokenOff,
        };
        return unchecked((long)sim.Simulation.ComputeStateHash());
    }

    [Fact]
    public void Where_the_attack_started_changes_the_hash() =>
        Assert.NotEqual(Hash(Start, brokenOff: false), Hash(new Vec2(40, 20), brokenOff: false));

    [Fact]
    public void Breaking_off_the_attack_changes_the_hash() =>
        Assert.NotEqual(Hash(Start, brokenOff: false), Hash(Start, brokenOff: true));
}
