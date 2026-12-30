using Twin.Sim;
using Twin.Sim.Combat;
using Twin.Sim.Events;
using Twin.Sim.Geometry;
using Twin.Sim.Orders;
using Twin.Sim.Radio;
using Twin.Sim.Squads;
using Twin.Sim.Terrain;
using Twin.Sim.Units;

namespace Twin.Testing;

/// <summary>
/// A running scenario. Time advances only through <see cref="Step"/>, <see cref="RunFor"/>
/// and <see cref="RunUntil"/>, so every test is reproducible.
/// </summary>
public sealed class ScenarioRun
{
    private readonly SortedDictionary<string, List<Vec2>> _trails = new(StringComparer.Ordinal);

    internal ScenarioRun(Simulation simulation)
    {
        Simulation = simulation;
        RecordTrails();
    }

    /// <summary>The underlying simulation, for checks the kit does not cover yet.</summary>
    public Simulation Simulation { get; }

    /// <summary>The scenario's terrain.</summary>
    public ITerrain Terrain => Simulation.Terrain;

    /// <summary>Simulated seconds elapsed.</summary>
    public double TimeSeconds => Simulation.TimeSeconds;

    /// <summary>Every event the simulation has logged so far, in order (the event log).</summary>
    public IReadOnlyList<SimEvent> Events => Simulation.EventLog;

    /// <summary>
    /// A unit's horizontal position when the run was built and after every tick since: the route it actually took.
    /// </summary>
    public IReadOnlyList<Vec2> Trail(string unitId) =>
        _trails.TryGetValue(unitId, out var trail) ? trail : throw new KeyNotFoundException($"No unit with id '{unitId}'.");

    /// <summary>Looks up a unit.</summary>
    public Unit Unit(string id) => Simulation.GetUnit(id);

    /// <summary>Every shot <paramref name="shooterId"/> has fired so far, in order.</summary>
    public IReadOnlyList<ShotFired> ShotsBy(string shooterId) =>
        Events.OfType<ShotFired>().Where(e => e.AgentId == shooterId).ToList();

    /// <summary>Every pit on the map, dug or placed by the scenario (backlog 0014), in id order.</summary>
    public IReadOnlyList<Pit> Pits => Simulation.Pits;

    /// <summary>The pit <paramref name="unitId"/> stands in (backlog 0014), or null.</summary>
    public Pit? PitOf(string unitId) => Simulation.PitOf(unitId);

    /// <summary>
    /// Runs for <paramref name="duration"/> (rounded up to whole ticks) and reads <paramref name="read"/> after every tick:
    /// for checks that must hold on each tick, not only at the end.
    /// </summary>
    public IReadOnlyList<(double Time, T Value)> Sample<T>(TimeSpan duration, Func<ScenarioRun, T> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        var ticks = (int)Math.Ceiling(duration.TotalSeconds * Simulation.Config.TickRateHz);
        var samples = new List<(double Time, T Value)>(ticks);
        for (var i = 0; i < ticks; i++)
        {
            Step();
            samples.Add((TimeSeconds, read(this)));
        }

        return samples;
    }

    /// <summary>
    /// Runs until <paramref name="shooterId"/> fires again, within <paramref name="timeout"/> of simulated time (default one
    /// minute), and returns that shot.
    /// </summary>
    public ShotFired RunUntilNextShot(string shooterId, TimeSpan? timeout = null)
    {
        var before = ShotsBy(shooterId).Count;
        RunUntil(s => s.ShotsBy(shooterId).Count > before, timeout ?? TimeSpan.FromMinutes(1), shooterId + " fires");
        return ShotsBy(shooterId)[^1];
    }

    /// <summary>
    /// Where a unit was (horizontally) after the tick at simulated time <paramref name="timeSeconds"/>, from its trail.
    /// Time 0 is the position when the run was built.
    /// </summary>
    public Vec2 PositionAt(string unitId, double timeSeconds)
    {
        var trail = Trail(unitId);
        var index = (int)Math.Round(timeSeconds * Simulation.Config.TickRateHz);
        if (index < 0 || index >= trail.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(timeSeconds), $"No position of '{unitId}' recorded at t={timeSeconds} s.");
        }

        return trail[index];
    }

    /// <summary>Issues an order; it takes effect on the next tick.</summary>
    public ScenarioRun Order(string unitId, Order order)
    {
        Simulation.Issue(unitId, order);
        return this;
    }

    /// <summary>
    /// Sends a message over <paramref name="senderId"/>'s radio (backlog 0027) and returns it. Fails with a diagnostic if
    /// the net refuses it; use <see cref="Sim.Simulation.TryTransmit"/> to test a refusal.
    /// </summary>
    public RadioMessage Transmit(string senderId, MessageKind kind, object payload)
    {
        var result = Simulation.TryTransmit(senderId, kind, payload);
        return result.Message
            ?? throw new ScenarioAssertionException(
                $"Expected the net to accept a {kind} from '{senderId}' at t={TimeSeconds} s, but it refused: " +
                $"{result.Refusal}.{Environment.NewLine}{Describe()}");
    }

    /// <summary>
    /// Sends a platoon leader's order to a squad over <paramref name="senderId"/>'s radio (backlog 0025) and returns its
    /// id. Fails with a diagnostic if it is not sent; use <see cref="Sim.Simulation.TrySendOrder"/> to test that.
    /// </summary>
    public int SendOrder(string senderId, string squadId, Order order)
    {
        var result = Simulation.TrySendOrder(senderId, new PlatoonOrder(squadId, order));
        return result.OrderId
            ?? throw new ScenarioAssertionException(
                $"Expected '{senderId}' to send {order} to squad '{squadId}' at t={TimeSeconds} s, but it was not sent: " +
                $"{result.Rejection?.Text ?? result.Refusal?.Text}.{Environment.NewLine}{Describe()}");
    }

    /// <summary>
    /// Runs until order <paramref name="orderId"/> reaches its squad (backlog 0025), within <paramref name="timeout"/>, and
    /// returns its arrival. The order takes effect on the next tick.
    /// </summary>
    public PlatoonOrderArrived RunUntilOrderArrives(int orderId, TimeSpan timeout) =>
        RunUntilLogged<PlatoonOrderArrived>(e => e.OrderId == orderId, timeout, $"order {orderId} arrives");

    /// <summary>
    /// What squad leaders have reported about platoon orders to <paramref name="unitId"/> over the net (backlog 0024), in the
    /// order its radio received it.
    /// </summary>
    public IReadOnlyList<OrderReport> OrderReportsTo(string unitId) =>
        [.. Simulation.MessagesReceivedBy(unitId).Select(m => m.Payload).OfType<OrderReport>()];

    /// <summary>The logged receipts of message <paramref name="messageId"/>, in the order they were logged.</summary>
    public IReadOnlyList<TransmissionReceived> ReceiptsOf(int messageId) =>
        Events.OfType<TransmissionReceived>().Where(e => e.MessageId == messageId).ToList();

    /// <summary>When message <paramref name="messageId"/> went on the air; fails with a diagnostic if it has not.</summary>
    public double StartOf(int messageId) =>
        Events.OfType<TransmissionStarted>().FirstOrDefault(e => e.MessageId == messageId)?.Time
            ?? throw new ScenarioAssertionException(
                $"Expected message {messageId} to have gone on the air by t={TimeSeconds} s, but it has not.");

    /// <summary>Runs until message <paramref name="messageId"/> has ended, delivered or cut, within <paramref name="timeout"/>.</summary>
    public ScenarioRun RunUntilOffTheAir(int messageId, TimeSpan timeout) =>
        RunUntil(
            s => s.Events.Any(e => (e is TransmissionEnded ended && ended.MessageId == messageId)
                || (e is TransmissionCut cut && cut.MessageId == messageId)),
            timeout,
            $"message {messageId} off the air");

    /// <summary>The logged misses of message <paramref name="messageId"/> (task 2), in the order they were logged.</summary>
    public IReadOnlyList<TransmissionMissed> MissesOf(int messageId) =>
        Events.OfType<TransmissionMissed>().Where(e => e.MessageId == messageId).ToList();

    /// <summary>
    /// The relays of message <paramref name="messageId"/> (task 2): each relayed message, in the order they were queued.
    /// </summary>
    public IReadOnlyList<TransmissionRelayed> RelaysOf(int messageId) =>
        Events.OfType<TransmissionRelayed>().Where(e => e.RelayOfId == messageId).ToList();

    /// <summary>
    /// When <paramref name="listenerId"/> first got message <paramref name="messageId"/>, straight or through a relay of
    /// it; fails with a diagnostic if it has not.
    /// </summary>
    public double ArrivalAt(string listenerId, int messageId)
    {
        var ids = RelaysOf(messageId).Select(r => r.MessageId).Prepend(messageId).ToHashSet();
        return Events.OfType<TransmissionReceived>().FirstOrDefault(e => e.AgentId == listenerId && ids.Contains(e.MessageId))?.Time
            ?? throw new ScenarioAssertionException(
                $"Expected '{listenerId}' to have got message {messageId} by t={TimeSeconds} s, straight or relayed, " +
                $"but it has not.{Environment.NewLine}{Describe()}");
    }

    /// <summary>Runs exactly <paramref name="ticks"/> ticks.</summary>
    public ScenarioRun Step(int ticks = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ticks);
        for (var i = 0; i < ticks; i++)
        {
            Simulation.Step();
            RecordTrails();
        }

        return this;
    }

    /// <summary>Runs for a span of simulated time (rounded up to whole ticks).</summary>
    public ScenarioRun RunFor(TimeSpan duration) =>
        Step((int)Math.Ceiling(duration.TotalSeconds * Simulation.Config.TickRateHz));

    /// <summary>
    /// Runs until <paramref name="condition"/> holds, checking after every tick.
    /// Fails with a diagnostic message if simulated <paramref name="timeout"/> passes first,
    /// so a broken behaviour never hangs the test suite.
    /// </summary>
    public ScenarioRun RunUntil(Func<ScenarioRun, bool> condition, TimeSpan timeout, string? description = null)
    {
        ArgumentNullException.ThrowIfNull(condition);
        var maxTicks = (long)Math.Ceiling(timeout.TotalSeconds * Simulation.Config.TickRateHz);
        for (long i = 0; i < maxTicks; i++)
        {
            Simulation.Step();
            RecordTrails();
            if (condition(this))
            {
                return this;
            }
        }

        throw new ScenarioAssertionException(
            $"Condition {(description is null ? string.Empty : $"'{description}' ")}was not met within {timeout.TotalSeconds:0.##} s " +
            $"of simulated time (tick {Simulation.Tick}).{Environment.NewLine}{Describe()}");
    }

    /// <summary>
    /// Runs until a shot hits <paramref name="targetId"/> (a <see cref="ShotFired"/> with <c>Hit</c> true), checking after
    /// every tick, and returns that shot. Fails with a diagnostic if no hit comes within simulated <paramref name="timeout"/>.
    /// </summary>
    public ShotFired RunUntilHit(string targetId, TimeSpan timeout)
    {
        RunUntil(s => s.Events.OfType<ShotFired>().Any(e => e.TargetId == targetId && e.Hit), timeout, $"{targetId} hit");
        return Events.OfType<ShotFired>().First(e => e.TargetId == targetId && e.Hit);
    }

    /// <summary>
    /// Runs until an event of type <typeparamref name="T"/> has been logged, checking after every tick only the events
    /// logged since the last check (cheap in long runs), and returns the first such event. Fails with a diagnostic if
    /// none is logged within simulated <paramref name="timeout"/>.
    /// </summary>
    public T RunUntilLogged<T>(TimeSpan timeout, string? description = null)
        where T : SimEvent =>
        RunUntilLogged<T>(_ => true, timeout, description);

    /// <summary>
    /// As <see cref="RunUntilLogged{T}(TimeSpan, string?)"/>, for the first event of type <typeparamref name="T"/> that
    /// <paramref name="match"/> accepts: the first <c>SquadPositionsRemembered</c> of a kind, for example.
    /// </summary>
    public T RunUntilLogged<T>(Func<T, bool> match, TimeSpan timeout, string? description = null)
        where T : SimEvent
    {
        ArgumentNullException.ThrowIfNull(match);
        T? found = null;
        var seen = 0;
        RunUntil(
            s =>
            {
                for (; found is null && seen < s.Events.Count; seen++)
                {
                    found = s.Events[seen] is T e && match(e) ? e : null;
                }

                return found is not null;
            },
            timeout,
            description ?? $"{typeof(T).Name} logged");
        return found!;
    }

    /// <summary>Looks up a squad (backlog 0004).</summary>
    public Squad Squad(string id) => Simulation.GetSquad(id);

    /// <summary>
    /// Gives a squad order to <paramref name="leaderId"/> and runs the one tick on which it takes effect, so the leader
    /// commands the squad. Returns the <see cref="CommandIssued"/> event that tick logged; fails if there is none.
    /// </summary>
    public CommandIssued Command(string leaderId, Order order)
    {
        var before = Events.Count;
        Order(leaderId, order).Step();
        return Events.Skip(before).OfType<CommandIssued>().SingleOrDefault(e => e.AgentId == leaderId)
            ?? throw new ScenarioAssertionException(
                $"Expected '{leaderId}' to command its squad on the tick after {order}, but it logged no CommandIssued." +
                $"{Environment.NewLine}{Describe()}");
    }

    /// <summary>
    /// Orders <paramref name="shooterId"/> to fire at <paramref name="targetId"/> until the target is out of action (two
    /// real hits, as in backlog 0002), then orders it to cease fire. Returns the simulated time at which the target went
    /// out of action. Fails with a diagnostic if that does not happen within <paramref name="timeout"/>.
    /// </summary>
    public double RunUntilOutOfAction(string targetId, string shooterId, TimeSpan timeout)
    {
        Order(shooterId, new FireAt(targetId));
        RunUntil(s => s.Unit(targetId).Health == Health.OutOfAction, timeout, $"{targetId} out of action");
        Order(shooterId, new CeaseFire());
        return Events.OfType<HealthChanged>().Last(e => e.AgentId == targetId && e.Health == Health.OutOfAction).Time;
    }

    /// <summary>The moment <paramref name="agentId"/> acted on <paramref name="command"/>, or null if it has not.</summary>
    public CommandReceived? ReceivedBy(string agentId, CommandIssued command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return Events.OfType<CommandReceived>().FirstOrDefault(e => e.AgentId == agentId && e.CommandId == command.CommandId);
    }

    private void RecordTrails()
    {
        foreach (var unit in Simulation.Units)
        {
            if (!_trails.TryGetValue(unit.Id, out var trail))
            {
                trail = [];
                _trails.Add(unit.Id, trail);
            }

            trail.Add(unit.Position.Xy);
        }
    }

    /// <summary>Every unit's state as text. Included in failure messages.</summary>
    public string Describe() =>
        string.Join(Environment.NewLine, Simulation.Units.Select(UnitAssertions.DescribeUnit));
}
