using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Testing;

namespace Twin.Sim.Tests.Core;

/// <summary>
/// Keyed random streams (backlog 0015 R1, ADR 0018). A stream is keyed by an entity id and a <see cref="RandomPurpose"/>,
/// seeded from the run seed by a stable formula, and held by the simulation:
/// <c>seed = Mix(Mix(runSeed ^ Fnv1a64(Utf8(entityId))) ^ (ulong)purpose)</c>, where <c>Mix</c> is one SplitMix64 step
/// (as in <see cref="DeterministicRandom"/>) and the world stream has the empty entity id. The stream is a
/// <see cref="DeterministicRandom"/> with that seed.
/// </summary>
public class RandomStreamTests
{
    private static ScenarioRun Fight(ulong seed) => Scenario.ForCombat()
        .WithSeed(seed)
        .WithTerrain(TestMap.Create(widthMeters: 200, heightMeters: 40).Build())
        .WithFighter("blue", new Vec2(21, 21), Side.Blue, RulesOfEngagement.HoldFire)
        .WithFighter("red", new Vec2(171, 21), Side.Red, RulesOfEngagement.HoldFire)
        .Build();

    [Theory]
    [InlineData(1UL, "red", RandomPurpose.Fire, 0xD0FE719EA7BE404CUL)]
    [InlineData(1UL, "blue", RandomPurpose.Fire, 0x24A264FF478B3B36UL)]
    [InlineData(1UL, "red", RandomPurpose.FiredUponError, 0xA8A468C31F922C19UL)]
    [InlineData(2UL, "red", RandomPurpose.Fire, 0x8D590CDBAD223266UL)]
    [InlineData(1UL, "pää", RandomPurpose.Fire, 0x1B88333C195E862FUL)] // the id is hashed as UTF-8
    public void R1_3_a_known_key_gives_a_known_first_value(ulong runSeed, string entityId, RandomPurpose purpose, ulong first)
    {
        // Pins the formula itself: if this changes, every seeded result and saved replay changes (ADR 0018).
        // Values computed independently from the formula above.
        Assert.Equal(first, RandomStreams.Create(runSeed, entityId, purpose).NextUInt64());
    }

    [Fact]
    public void R1_3_the_world_stream_gives_a_known_first_value()
    {
        Assert.Equal(0x40846D3A96DC020DUL, Fight(seed: 1).Simulation.RandomFor(RandomPurpose.World).NextUInt64());
    }

    [Fact]
    public void R1_3_purposes_keep_their_numbers()
    {
        // The number is part of the seed: renumbering a purpose would change every draw keyed by it.
        Assert.Equal(0, (int)RandomPurpose.World);
        Assert.Equal(1, (int)RandomPurpose.Fire);
        Assert.Equal(2, (int)RandomPurpose.FiredUponError);
        Assert.Equal(3, (int)RandomPurpose.ReportError);
    }

    [Fact]
    public void R1_3_the_simulation_holds_one_stream_per_key_that_continues_from_draw_to_draw()
    {
        var sim = Fight(seed: 7).Simulation;
        var expected = RandomStreams.Create(7, "red", RandomPurpose.Fire);

        Assert.Equal(expected.NextUInt64(), sim.RandomFor("red", RandomPurpose.Fire).NextUInt64());
        Assert.Equal(expected.NextUInt64(), sim.RandomFor("red", RandomPurpose.Fire).NextUInt64());
    }

    [Fact]
    public void R1_4_drawing_for_one_purpose_does_not_change_another_purpose_of_the_same_agent()
    {
        var sim = Fight(seed: 1).Simulation;
        for (var i = 0; i < 50; i++)
        {
            sim.RandomFor("red", RandomPurpose.Fire).NextUInt64();
        }

        Assert.Equal(
            RandomStreams.Create(1, "red", RandomPurpose.FiredUponError).NextUInt64(),
            sim.RandomFor("red", RandomPurpose.FiredUponError).NextUInt64());
    }

    [Fact]
    public void R1_4_drawing_for_one_agent_does_not_change_another_agents_stream()
    {
        var sim = Fight(seed: 1).Simulation;
        for (var i = 0; i < 50; i++)
        {
            sim.RandomFor("blue", RandomPurpose.Fire).NextUInt64();
        }

        Assert.Equal(
            RandomStreams.Create(1, "red", RandomPurpose.Fire).NextUInt64(),
            sim.RandomFor("red", RandomPurpose.Fire).NextUInt64());
    }

    [Fact]
    public void R1_4_the_world_purpose_belongs_to_the_world_stream_only()
    {
        // A key is (entity, purpose); only the world draws with World, so no entity id can clash with it.
        var sim = Fight(seed: 1).Simulation;

        Assert.Throws<ArgumentException>(() => sim.RandomFor("red", RandomPurpose.World));
        Assert.Throws<ArgumentException>(() => sim.RandomFor(RandomPurpose.Fire));
    }

    [Fact]
    public void R1_6_the_state_hash_sees_a_draw_from_a_stream()
    {
        var sim = Fight(seed: 1).Simulation;
        sim.RandomFor("red", RandomPurpose.Fire);
        var before = sim.ComputeStateHash();

        sim.RandomFor("red", RandomPurpose.Fire).NextUInt64();

        Assert.NotEqual(before, sim.ComputeStateHash());
    }
}
