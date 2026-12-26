namespace Twin.Acceptance.Tests.Performance;

/// <summary>
/// The tests that measure time against a budget. They run one after another, never beside each other, so one does not
/// slow another down. This only orders them within this assembly: the other test assemblies may still run at the same
/// time.
/// </summary>
/// <remarks>
/// Each timed test has one limit per build configuration (<c>#if DEBUG</c>): Debug code is several times slower than
/// Release, so one limit would be far too loose in one of them. Each limit is about 10× the fastest of 3 runs measured
/// in that configuration on a fast developer machine, rounded to two digits. 10× covers a CI runner or Windows laptop
/// 2–3× slower with room to spare, while a slowdown of an order of magnitude still fails before the problems compound.
/// <para>
/// They, and the timed tests outside this collection (C8, C9 and C17), time the test thread's CPU time
/// (<see cref="ThreadCpuTime"/>), not the wall clock (#139). <c>dotnet test</c>
/// runs the four test assemblies at once, which keeps every core of a 4-core CI runner busy: there a tick's wall time
/// was 3–9× its CPU time, and on Windows a thread can wait seconds for a core, so the wall-clock limits failed at
/// random. The simulation is single-threaded and does no I/O, so its CPU time is its whole cost.
/// </para>
/// </remarks>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TimedTests
{
    /// <summary>The collection's name, for <c>[Collection(TimedTests.Name)]</c>.</summary>
    public const string Name = "Timed";
}
