using System.Text;

namespace Twin.Sim;

/// <summary>
/// Seeds of the keyed random streams (ADR 0018). A stream's seed is
/// <c>Mix(Mix(runSeed ^ Fnv1a64(Utf8(entityId))) ^ (ulong)purpose)</c>, where <c>Mix</c> is one SplitMix64 step, as in
/// <see cref="DeterministicRandom"/>. The formula is stable across processes and machines, unlike
/// <see cref="string.GetHashCode()"/>, and pinned by tests: changing it changes every seeded result.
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
    /// RandomPurpose)"/>); tests use this to rebuild a stream's draws.
    /// </summary>
    public static DeterministicRandom Create(ulong runSeed, string entityId, RandomPurpose purpose) =>
        new DeterministicRandom(Seed(runSeed, entityId, purpose)); // determinism-ok: the only place a generator is made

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

    private static ulong Mix(ulong state) => new DeterministicRandom(state).NextUInt64(); // determinism-ok: one SplitMix64 step
}
