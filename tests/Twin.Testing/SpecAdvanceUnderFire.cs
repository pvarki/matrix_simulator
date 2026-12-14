using Twin.Sim.Combat;
using Twin.Sim.Geometry;

namespace Twin.Testing;

/// <summary>
/// The values and measures of backlog 0006 part A4, a bound under fire (BF1–BF4): a team under fire goes on by short
/// rushes, one member at a time. Tests record each member's position and posture tick by tick and cut the record into
/// rushes.
/// </summary>
public static partial class SpecAdvance
{
    /// <summary>A rush lasts at least this long, unless it ends at the member's spot, in seconds (A4, BF2).</summary>
    public const double RushMinSeconds = 3;

    /// <summary>A rush lasts at most this long, in seconds (A4, BF2).</summary>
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

    /// <summary>Where a member was and how it lay after a tick, at simulated time <see cref="Time"/>.</summary>
    public sealed record Sample(double Time, Vec2 Position, Posture Posture);

    /// <summary>
    /// A stretch of ticks in which a member moved: from where it stood at <see cref="Start"/> to where it stopped at
    /// <see cref="End"/>.
    /// </summary>
    public sealed record Rush(string UnitId, double Start, double End, Vec2 From, Vec2 To)
    {
        /// <summary>How long the member moved, in seconds.</summary>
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
                samples[id].Add(new Sample(run.TimeSeconds, unit.Position.Xy, unit.Posture));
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
    /// The member's rushes in a record from <see cref="Record"/>: each stretch of ticks in which it moved faster than
    /// <see cref="CrawlMaxMps"/>, that began at or after <paramref name="fromSeconds"/> (a stretch already under way then
    /// is left out). A walk counts too: the tests tell a rush from a walk by its length and speed.
    /// </summary>
    public static IReadOnlyList<Rush> Rushes(IReadOnlyList<Sample> samples, string unitId, double fromSeconds = 0)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var rushes = new List<Rush>();
        int? start = null;
        for (var i = 1; i <= samples.Count; i++)
        {
            var moved = i < samples.Count && Moved(samples[i - 1], samples[i]);
            if (moved && start is null)
            {
                start = i - 1;
            }
            else if (!moved && start is { } s)
            {
                if (samples[s].Time >= fromSeconds - 1e-9)
                {
                    rushes.Add(new Rush(unitId, samples[s].Time, samples[i - 1].Time, samples[s].Position, samples[i - 1].Position));
                }

                start = null;
            }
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
}
