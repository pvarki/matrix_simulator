using Twin.Sim.Decisions.Planning;
using Twin.Sim.Events;
using Twin.Sim.Orders;

namespace Twin.Testing;

/// <summary>
/// A platoon leader that carries out a given plan of platoon orders (backlog 0025, criterion 5): it sends each step's order
/// over its radio as soon as the step's start conditions hold, in step order. It decides nothing itself.
/// <para>
/// It is a test tool, not the execution monitor of backlog 0026: it reads the true state of the squads. A step is active
/// once its order has arrived at the squad, and done when the squad has then settled
/// (<see cref="SquadMovementAssertions.SquadSettled"/>). That fits movement orders without contact, one at a time for each
/// squad: an order that waits for a drill, or that a later step replaces, can look done too early. A refused or lapsed
/// order fails the run. A condition on a fact is not supported.
/// </para>
/// </summary>
public sealed class ScriptedPlanLeader
{
    private readonly ScenarioRun _sim;
    private readonly string _leaderId;
    private readonly IReadOnlyList<PlanStep<PlatoonOrder>> _steps;

    // By step number: the id of the step's order, the tick the leader saw that it had arrived, and the steps that are done.
    private readonly SortedDictionary<int, int> _orderIds = [];
    private readonly SortedDictionary<int, long> _arrivedAt = [];
    private readonly SortedSet<int> _done = [];

    /// <summary>A leader with a radio, and the plan it is to carry out in <paramref name="sim"/>.</summary>
    public ScriptedPlanLeader(ScenarioRun sim, string leaderId, IReadOnlyList<PlanStep<PlatoonOrder>> steps)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(steps);
        _sim = sim;
        _leaderId = leaderId;
        _steps = steps;
    }

    /// <summary>Runs until the order of step <paramref name="number"/> has been sent; fails with a diagnostic after <paramref name="timeout"/>.</summary>
    public ScenarioRun RunUntilSent(int number, TimeSpan timeout) =>
        Run(() => _orderIds.ContainsKey(number), timeout, $"step {number} sent");

    /// <summary>Runs until every step is done; fails with a diagnostic after <paramref name="timeout"/>.</summary>
    public ScenarioRun RunUntilPlanDone(TimeSpan timeout) =>
        Run(() => _done.Count == _steps.Count, timeout, "every step of the plan done");

    private ScenarioRun Run(Func<bool> condition, TimeSpan timeout, string description) =>
        _sim.RunUntil(
            _ =>
            {
                Act();
                return condition();
            },
            timeout,
            description);

    // Once a tick: notes what has arrived and what is done, then sends the orders that may go.
    private void Act()
    {
        if (_sim.Events.OfType<PlatoonOrderRefused>().FirstOrDefault(e => _orderIds.ContainsValue(e.OrderId)) is { } refused)
        {
            throw new ScenarioAssertionException(
                $"Expected {refused.SquadId} to take every order of the plan, but it refused order {refused.OrderId} at " +
                $"t={refused.Time:0.##} s: {refused.Reason}.{Environment.NewLine}{_sim.Describe()}");
        }

        if (_sim.Events.OfType<PlatoonOrderLapsed>().FirstOrDefault(e => _orderIds.ContainsValue(e.OrderId)) is { } lapsed)
        {
            throw new ScenarioAssertionException(
                $"Expected {lapsed.SquadId} to carry out every order of the plan, but order {lapsed.OrderId} lapsed at " +
                $"t={lapsed.Time:0.##} s: {lapsed.Reason}.{Environment.NewLine}{_sim.Describe()}");
        }

        var tick = _sim.Simulation.Tick;
        foreach (var step in _steps)
        {
            if (_orderIds.TryGetValue(step.Number, out var orderId) && !_arrivedAt.ContainsKey(step.Number) &&
                _sim.Events.OfType<PlatoonOrderArrived>().Any(e => e.OrderId == orderId))
            {
                _arrivedAt[step.Number] = tick;
            }

            // An order takes effect on the tick after it arrives; until then the squad still looks settled.
            if (_arrivedAt.TryGetValue(step.Number, out var arrived) && tick > arrived && _sim.SquadSettled(step.Action.SquadId))
            {
                _done.Add(step.Number);
            }
        }

        foreach (var step in _steps.Where(s => !_orderIds.ContainsKey(s.Number) && s.StartWhen.All(Holds)).ToList())
        {
            _orderIds[step.Number] = _sim.SendOrder(_leaderId, step.Action.SquadId, step.Action.Order);
        }
    }

    private bool Holds(StepCondition condition) => condition.Kind switch
    {
        ConditionKind.Active => _arrivedAt.ContainsKey(condition.Step),
        ConditionKind.Done => _done.Contains(condition.Step),
        ConditionKind.Holds or _ => throw new NotSupportedException($"A scripted plan leader cannot tell whether {condition.Fact} holds."),
    };
}
