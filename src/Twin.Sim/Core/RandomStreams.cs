using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Twin.Sim;

/// <summary>
/// Seeds of the keyed random streams (ADR 0018). A stream's seed is
/// <c>Mix(Mix(runSeed ^ Fnv1a64(Utf8(entityId))) ^ (ulong)purpose)</c>, where <c>Mix</c> is one SplitMix64 step, as in
/// <see cref="DeterministicRandom"/>. The formula is stable across processes and machines, unlike
/// <c>string.GetHashCode()</c>, and pinned by tests: changing it changes every seeded result.
/// </summary>
public static class RandomStreams
{
    /// <summary>The entity id of the world stream, which only <see cref="RandomPurpose.World"/> uses.</summary>
    internal const string WorldEntity = "";

    private const ulong FnvOffset = 0xCBF29CE484222325UL;
    private const ulong FnvPrime = 0x100000001B3UL;

    /// <summary>The seed of the stream keyed by <paramref name="entityId"/> and <paramref name="purpose"/>.</summary>
    public static ulong Seed(ulong runSeed, string entityId, RandomPurpose purpose)
    {
        ArgumentNullException.ThrowIfNull(entityId);
        return Mix(Mix(runSeed ^ Fnv1a64(entityId)) ^ (ulong)purpose);
    }

    /// <summary>
    /// A new stream for the key, at its start. The simulation holds one per key (<see cref="Simulation.RandomFor(string,
    /// RandomPurpose)"/>) and is the only simulation code that calls this; tests use it to rebuild a stream's draws.
    /// </summary>
    [SuppressMessage("ApiDesign", "RS0030:Do not use banned APIs", Justification = "The one place the simulation makes a generator (ADR 0018).")]
    public static DeterministicRandom Create(ulong runSeed, string entityId, RandomPurpose purpose) =>
        new DeterministicRandom(Seed(runSeed, entityId, purpose));

    private static ulong Fnv1a64(string text)
    {
        var hash = FnvOffset;
        foreach (var b in Encoding.UTF8.GetBytes(text))
        {
            unchecked
            {
                hash ^= b;
                hash *= FnvPrime;
            }
        }

        return hash;
    }

    /// <summary>One SplitMix64 step from <paramref name="state"/>: the first value a <see cref="DeterministicRandom"/> with
    /// that seed would give.</summary>
    private static ulong Mix(ulong state)
    {
        unchecked
        {
            var z = state + 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }
}
