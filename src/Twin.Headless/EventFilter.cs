using System.Globalization;
using Twin.Sim.Events;

namespace Twin.Headless;

/// <summary>Lists the events of a log by type, agent and enemy (backlog 0015, "Replay tools", RT8).</summary>
public static class EventFilter
{
    /// <summary>
    /// The events of <paramref name="events"/> that match every filter given, in the order of the log. Each filter is
    /// optional (null). <paramref name="type"/> is an event's type name, whatever the case. <paramref name="enemyId"/>
    /// matches events that carry an <c>EnemyId</c>, such as <see cref="EnemySpotted"/> and <see cref="FiredUpon"/>.
    /// </summary>
    public static IReadOnlyList<SimEvent> Select(IEnumerable<SimEvent> events, string? type, string? agentId, string? enemyId)
    {
        ArgumentNullException.ThrowIfNull(events);
        return [.. events.Where(e =>
            (type is null || string.Equals(e.GetType().Name, type, StringComparison.OrdinalIgnoreCase)) &&
            (agentId is null || string.Equals(e.AgentId, agentId, StringComparison.Ordinal)) &&
            (enemyId is null || string.Equals(EnemyOf(e), enemyId, StringComparison.Ordinal)))];
    }

    /// <summary>
    /// One line for a listing: the time, then the event as its record prints itself. Numbers use a dot on every machine,
    /// the culture of the machine does not matter.
    /// </summary>
    public static string Format(SimEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            return string.Create(CultureInfo.InvariantCulture, $"t={e.Time,7:0.00} s  {e}");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>True if <paramref name="name"/> is the name of an event type, whatever the case.</summary>
    public static bool IsEventType(string name) =>
        !string.IsNullOrEmpty(name) && EventTypes.Contains(name);

    private static readonly HashSet<string> EventTypes = new(
        typeof(SimEvent).Assembly.GetTypes().Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(SimEvent))).Select(t => t.Name),
        StringComparer.OrdinalIgnoreCase);

    private static string? EnemyOf(SimEvent e) => e.GetType().GetProperty("EnemyId")?.GetValue(e) as string;
}
