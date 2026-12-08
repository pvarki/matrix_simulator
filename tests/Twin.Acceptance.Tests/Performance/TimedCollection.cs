using System.Diagnostics.CodeAnalysis;

namespace Twin.Acceptance.Tests.Performance;

/// <summary>
/// The tests that measure wall-clock time against a budget. They run one after another, never beside each other, so
/// one does not slow another down. This only orders them within this assembly: the other test assemblies may still run
/// at the same time.
/// </summary>
/// <remarks>
/// Each timed test has one limit per build configuration (<c>#if DEBUG</c>): Debug code is several times slower than
/// Release, so one limit would be far too loose in one of them. Each limit is about 10× the fastest of 3 runs measured
/// in that configuration on a fast developer machine, rounded to two digits. 10× covers a CI runner or Windows laptop
/// 2–3× slower, plus other tests running in parallel, with room to spare, while a slowdown of an order of magnitude
/// still fails before the problems compound.
/// </remarks>
[CollectionDefinition(Name, DisableParallelization = true)]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
    Justification = "An xUnit collection definition, named by xUnit's convention; it is not a collection type")]
public sealed class TimedCollection
{
    /// <summary>The collection's name, for <c>[Collection(TimedCollection.Name)]</c>.</summary>
    public const string Name = "Timed";
}
