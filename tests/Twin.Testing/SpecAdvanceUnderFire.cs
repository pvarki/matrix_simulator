using Twin.Sim.Combat;
using Twin.Sim.Geometry;
using Twin.Sim.Units;

namespace Twin.Testing;

/// <summary>
/// The values and measures of backlog 0006 part A4, a bound under fire (BF1–BF4): a team under fire goes on by short
/// rushes, one member at a time. Tests record each member's position, posture and activity tick by tick and cut the
/// record into rushes.
/// </summary>
public static partial class SpecAdvance
{
    /// <summary>
    /// A rush lasts at least this long, from getting up to lying prone again, unless it ends at the member's spot, in
    /// seconds (A4, BF2).
    /// </summary>
    public const double RushMinSeconds = 3;

    /// <summary>A rush lasts at most this long, from getting up to lying prone again, in seconds (A4, BF2).</summary>
    public const double RushMaxSeconds = 5;

    /// <summary>A rush runs at this times the member's walking speed on the ground it crosses (A4, BF2).</summary>
    public const double RushSpeedFactor = 2.5;

    /// <summary>With nowhere to bound, the squad leader looks again after this, in seconds (AD5; the simulation's default).</summary>
    public const double RetrySeconds = 5;

    /// <summary>
    /// A member slower than this in a tick crawled or stood still: it did not walk or rush, in metres per second. Crawling
    /// on open ground is 0.13 m/s (prone, 0.1 × 1.3 m/s), walking crouched 0.65 m/s and a rush about 3.3 m/s.
    /// </summary>
    public const double CrawlMaxMps = 0.3;

    /// <summary>
    /// Where a member was, how it lay and whether it was changing its posture after a tick, at simulated time
    /// <see cref="Time"/>.
    /// </summary>
    public sealed record Sample(double Time, Vec2 Position, Posture Posture, bool ChangingPosture);

    /// <summary>
    /// A rush: from the last tick the member lay still (it then gets up) to the first tick it lies still again, with at
    /// least one tick in between in which it moved faster than <see cref="CrawlMaxMps"/>.
    /// </summary>
    /// <param name="UnitId">The member.</param>
    /// <param name="Start">The last time it lay still before getting up, in seconds.</param>
    /// <param name="End">The first time it lay still again; the end of the record if it never did, in seconds.</param>
    /// <param name="From">Where it lay at <paramref name="Start"/>.</param>
    /// <param name="To">Where it was at <paramref name="End"/>.</param>
    /// <param name="RunSeconds">How long it moved faster than <see cref="CrawlMaxMps"/>, in seconds.</param>
    /// <param name="RunEnd">The last time it moved faster than <see cref="CrawlMaxMps"/>, in seconds.</param>
    /// <param name="TopMps">Its speed in its fastest tick, in metres per second: a tick it ran from end to end.</param>
    /// <param name="EndsProne">False if the record ended before the member lay still again.</param>
    public sealed record Rush(
        string UnitId, double Start, double End, Vec2 From, Vec2 To, double RunSeconds, double RunEnd, double TopMps,
        bool EndsProne)
    {
        /// <summary>How long the rush lasted, from getting up to lying still again, in seconds.</summary>
        public double Seconds => End - Start;

        /// <summary>How far it got, in a straight line, in metres.</summary>
        public double Meters => From.DistanceTo(To);
    }

    /// <summary>
    /// Runs until <paramref name="condition"/> holds (failing with a diagnostic after <paramref name="timeout"/>) and
    /// records each of <paramref name="unitIds"/> before the first tick and after every tick.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<Sample>> Record(
        ScenarioRun sim, IReadOnlyList<string> unitIds, Func<ScenarioRun, bool> condition, TimeSpan timeout, string description)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(unitIds);
        ArgumentNullException.ThrowIfNull(condition);
        var samples = unitIds.ToDictionary(id => id, _ => new List<Sample>(), StringComparer.Ordinal);
        void Take(ScenarioRun run)
        {
            foreach (var id in unitIds)
            {
                var unit = run.Unit(id);
                samples[id].Add(new Sample(
                    run.TimeSeconds, unit.Position.Xy, unit.Posture, unit.Activity == UnitActivity.ChangingPosture));
            }
        }

        Take(sim);
        sim.RunUntil(run =>
        {
            Take(run);
            return condition(run);
        }, timeout, description);
        return samples.ToDictionary(p => p.Key, p => (IReadOnlyList<Sample>)p.Value, StringComparer.Ordinal);
    }

    /// <summary>
    /// The member's rushes in a record from <see cref="Record"/> that began at or after <paramref name="fromSeconds"/>.
    /// A member lies still in a tick when it ends the tick prone, not changing its posture, and moved no faster than
    /// crawling. A rush is a stretch of ticks between two in which it lay still, with at least one tick faster than
    /// <see cref="CrawlMaxMps"/>. Ticks before the member first lay still are left out (it was already up). A walk counts
    /// too: the tests tell a rush from a walk by its length and speed.
    /// </summary>
    public static IReadOnlyList<Rush> Rushes(IReadOnlyList<Sample> samples, string unitId, double fromSeconds = 0)
    {
        ArgumentNullException.ThrowIfNull(samples);
        bool Still(int i) => i == 0
            ? samples[0].Posture == Posture.Prone && !samples[0].ChangingPosture
            : LiesStill(samples[i - 1], samples[i]);

        var rushes = new List<Rush>();
        var first = 0;
        while (first < samples.Count && !Still(first))
        {
            first++;
        }

        for (var start = first; start + 1 < samples.Count; start++)
        {
            if (Still(start + 1))
            {
                continue;
            }

            var end = start + 1;
            var running = 0.0;
            var runEnd = 0.0;
            var top = 0.0;
            for (; end < samples.Count && !Still(end); end++)
            {
                if (Moved(samples[end - 1], samples[end]))
                {
                    var dt = samples[end].Time - samples[end - 1].Time;
                    running += dt;
                    runEnd = samples[end].Time;
                    top = Math.Max(top, samples[end].Position.DistanceTo(samples[end - 1].Position) / dt);
                }
            }

            var endsProne = end < samples.Count;
            end = Math.Min(end, samples.Count - 1);
            if (running > 0 && samples[start].Time >= fromSeconds - 1e-9)
            {
                rushes.Add(new Rush(
                    unitId, samples[start].Time, samples[end].Time, samples[start].Position, samples[end].Position,
                    running, runEnd, top, endsProne));
            }

            start = end - 1; // the loop's start++ lands on end, where the member lies still again
        }

        return rushes;
    }

    /// <summary>
    /// The members that moved faster than <see cref="CrawlMaxMps"/> in the tick that ended at sample index
    /// <paramref name="index"/> of a record from <see cref="Record"/>.
    /// </summary>
    public static IReadOnlyList<string> MovingAt(IReadOnlyDictionary<string, IReadOnlyList<Sample>> record, int index)
    {
        ArgumentNullException.ThrowIfNull(record);
        return [.. record
            .Where(p => index > 0 && index < p.Value.Count && Moved(p.Value[index - 1], p.Value[index]))
            .Select(p => p.Key).Order(StringComparer.Ordinal)];
    }

    private static bool Moved(Sample before, Sample after) =>
        after.Time > before.Time && after.Position.DistanceTo(before.Position) / (after.Time - before.Time) > CrawlMaxMps;

    private static bool LiesStill(Sample before, Sample after) =>
        after.Posture == Posture.Prone && !after.ChangingPosture && !Moved(before, after);
}
