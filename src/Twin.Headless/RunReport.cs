using System.Globalization;
using System.Text;
using Twin.Sim.Belief;
using Twin.Sim.Combat;
using Twin.Sim.Events;

namespace Twin.Headless;

/// <summary>
/// How far off one agent's belief about one enemy was from the truth, for one source of the belief (backlog 0015,
/// "Replay tools", RT5 and RT6). The radius is the radius at the contact's last refresh: the log does not carry the growth rate.
/// </summary>
/// <param name="AgentId">The agent that held the belief.</param>
/// <param name="EnemyId">The enemy it was about.</param>
/// <param name="Source">Where the belief came from.</param>
/// <param name="Samples">How many samples the numbers rest on.</param>
/// <param name="MeanMeters">The mean distance in meters between the believed and the true position.</param>
/// <param name="MaxMeters">The largest such distance.</param>
/// <param name="InsideRadiusShare">
/// The share of the samples with a radius in which the true position lay within it; null if no sample had a radius, as
/// with an observed contact.
/// </param>
public sealed record BeliefError(
    string AgentId, string EnemyId, ContactSource Source, int Samples, double MeanMeters, double MaxMeters, double? InsideRadiusShare);

/// <summary>
/// A summary of a run, taken from its event log alone (backlog 0015, "Replay tools"): shots, who is out of action, moves
/// to cover and to a firing position, time in each stage of the drill under fire, and how far off beliefs were from the
/// truth. A pure function of the log.
/// </summary>
public sealed class RunReport
{
    private readonly Dictionary<Side, (int OutOfAction, int Total)> _sides;
    private readonly Dictionary<(string Agent, ContactDrillStage Stage), int> _moves;
    private readonly Dictionary<(string Agent, ContactDrillStage Stage), double> _seconds;

    private RunReport(
        double endSeconds, int shots, double stepSeconds, Dictionary<Side, (int OutOfAction, int Total)> sides,
        Dictionary<(string Agent, ContactDrillStage Stage), int> moves, Dictionary<(string Agent, ContactDrillStage Stage), double> seconds,
        IReadOnlyList<BeliefError> beliefErrors)
    {
        EndSeconds = endSeconds;
        Shots = shots;
        StepSeconds = stepSeconds;
        _sides = sides;
        _moves = moves;
        _seconds = seconds;
        BeliefErrors = beliefErrors;
    }

    /// <summary>The time of the last event, in simulated seconds.</summary>
    public double EndSeconds { get; }

    /// <summary>The number of shot events.</summary>
    public int Shots { get; }

    /// <summary>How often beliefs were compared with the truth, in simulated seconds.</summary>
    public double StepSeconds { get; }

    /// <summary>
    /// One entry per agent, enemy and source of belief, ordered by agent, enemy and source. A sample is taken at every whole
    /// step of <see cref="StepSeconds"/> while the agent holds a contact of the enemy and the enemy is not out of action.
    /// </summary>
    public IReadOnlyList<BeliefError> BeliefErrors { get; }

    /// <summary>Sums up <paramref name="events"/>, sampling beliefs every <paramref name="stepSeconds"/> of simulated time.</summary>
    public static RunReport From(IReadOnlyList<SimEvent> events, double stepSeconds = 1.0)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(stepSeconds, 0);
        var end = events.Count == 0 ? 0.0 : events.Max(e => e.Time);

        var atEnd = EventReplay.SnapshotAt(events, end);
        var sides = atEnd.Agents.Where(a => a.Side is not null).GroupBy(a => a.Side!.Value)
            .ToDictionary(g => g.Key, g => (g.Count(a => a.Health == Health.OutOfAction), g.Count()));

        var moves = new Dictionary<(string, ContactDrillStage), int>();
        var seconds = new Dictionary<(string, ContactDrillStage), double>();
        foreach (var agent in events.OfType<ContactDrillStageChanged>().GroupBy(e => e.AgentId, StringComparer.Ordinal))
        {
            var changes = agent.ToList();
            for (var i = 0; i < changes.Count; i++)
            {
                var key = (agent.Key, changes[i].Stage);
                moves[key] = moves.GetValueOrDefault(key) + 1;
                var until = i + 1 < changes.Count ? changes[i + 1].Time : end;
                seconds[key] = seconds.GetValueOrDefault(key) + Math.Max(0, until - changes[i].Time);
            }
        }

        return new RunReport(
            end, events.OfType<ShotFired>().Count(), stepSeconds, sides, moves, seconds, SampleBeliefs(events, end, stepSeconds));
    }

    /// <summary>How many agents of <paramref name="side"/> were out of action at the end of the run.</summary>
    public int OutOfAction(Side side) => _sides.TryGetValue(side, out var counts) ? counts.OutOfAction : 0;

    /// <summary>How many times any agent changed into <paramref name="stage"/> of the drill under fire.</summary>
    public int Moves(ContactDrillStage stage) => _moves.Where(m => m.Key.Stage == stage).Sum(m => m.Value);

    /// <summary>How many times <paramref name="agentId"/> changed into <paramref name="stage"/> of the drill under fire.</summary>
    public int Moves(string agentId, ContactDrillStage stage) => _moves.GetValueOrDefault((agentId, stage));

    /// <summary>
    /// The time <paramref name="agentId"/> spent in <paramref name="stage"/>, summed over its visits: from each change into
    /// the stage to the agent's next change, or to the end of the run.
    /// </summary>
    public double SecondsIn(string agentId, ContactDrillStage stage) => _seconds.GetValueOrDefault((agentId, stage));

    /// <summary>The report as text. The same log gives the same text, whatever the culture.</summary>
    public string ToText()
    {
        var text = new StringBuilder();
        void Line(FormattableString line) => text.AppendLine(line.ToString(CultureInfo.InvariantCulture));

        Line($"Last event at {EndSeconds:0.0} s, {Shots} shots");
        foreach (var (side, counts) in _sides.OrderBy(s => s.Key))
        {
            Line($"Out of action, {side}: {counts.OutOfAction} of {counts.Total}");
        }

        foreach (var stage in new[] { ContactDrillStage.MovingToCover, ContactDrillStage.MovingToFiringPosition })
        {
            var perAgent = string.Join(", ", _moves.Where(m => m.Key.Stage == stage).OrderBy(m => m.Key.Agent, StringComparer.Ordinal)
                .Select(m => string.Create(CultureInfo.InvariantCulture, $"{m.Key.Agent} {m.Value}")));
            Line($"Changes into {stage}: {Moves(stage)}{(perAgent.Length > 0 ? $" ({perAgent})" : string.Empty)}");
        }

        if (_seconds.Count > 0)
        {
            Line($"Time in each drill stage, in seconds:");
            foreach (var ((agent, stage), value) in _seconds.OrderBy(s => s.Key.Agent, StringComparer.Ordinal).ThenBy(s => s.Key.Stage))
            {
                Line($"  {agent,-10} {stage,-24} {value,8:0.0}");
            }
        }

        if (BeliefErrors.Count > 0)
        {
            Line($"Belief against the truth, sampled every {StepSeconds:0.##} s (radius as at the last refresh):");
            foreach (var e in BeliefErrors)
            {
                var inside = e.InsideRadiusShare is { } share ? $"{share * 100:0} % inside the radius" : "no radius";
                Line($"  {e.AgentId} believes {e.EnemyId} ({e.Source}): {e.Samples} samples, mean {e.MeanMeters:0.0} m off, max {e.MaxMeters:0.0} m, {inside}");
            }
        }

        return text.ToString();
    }

    private static List<BeliefError> SampleBeliefs(IReadOnlyList<SimEvent> events, double end, double stepSeconds)
    {
        // Nothing to sample in a log with no contact in it.
        if (!events.Any(e => e is EnemySpotted or SpotReceived or FiredUpon))
        {
            return [];
        }

        var sums = new Dictionary<(string Agent, string Enemy, ContactSource Source), Sums>();
        var steps = (long)Math.Floor((end / stepSeconds) + EventReplay.TimeTolerance);
        for (long i = 0; i <= steps; i++)
        {
            var snapshot = EventReplay.SnapshotAt(events, i * stepSeconds);
            var truth = snapshot.Agents.Where(a => a.Health != Health.OutOfAction).ToDictionary(a => a.Id, a => a.Position.Xy, StringComparer.Ordinal);
            foreach (var contact in snapshot.KnownEnemies)
            {
                // An agent out of action believes nothing more, though its contacts stay in the snapshot.
                if (!truth.ContainsKey(contact.AgentId) || !truth.TryGetValue(contact.EnemyId, out var at))
                {
                    continue;
                }

                var key = (contact.AgentId, contact.EnemyId, contact.Source ?? ContactSource.Observed);
                if (!sums.TryGetValue(key, out var sum))
                {
                    sums[key] = sum = new Sums();
                }

                var distance = contact.Position.DistanceTo(at);
                sum.Samples++;
                sum.Total += distance;
                sum.Max = Math.Max(sum.Max, distance);
                if (contact.Radius is > 0 and var radius)
                {
                    sum.WithRadius++;
                    if (distance <= radius)
                    {
                        sum.Inside++;
                    }
                }
            }
        }

        return [.. sums.OrderBy(s => s.Key.Agent, StringComparer.Ordinal).ThenBy(s => s.Key.Enemy, StringComparer.Ordinal).ThenBy(s => s.Key.Source)
            .Select(s => new BeliefError(
                s.Key.Agent, s.Key.Enemy, s.Key.Source, s.Value.Samples, s.Value.Total / s.Value.Samples, s.Value.Max,
                s.Value.WithRadius > 0 ? (double)s.Value.Inside / s.Value.WithRadius : null))];
    }

    private sealed class Sums
    {
        public int Samples { get; set; }

        public double Total { get; set; }

        public double Max { get; set; }

        public int WithRadius { get; set; }

        public int Inside { get; set; }
    }
}
