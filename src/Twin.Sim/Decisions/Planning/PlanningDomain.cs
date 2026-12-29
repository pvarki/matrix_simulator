namespace Twin.Sim.Decisions.Planning;

/// <summary>A change an operator makes to the planning state: one fact added or removed.</summary>
public sealed record Effect
{
    private Effect(PlanFact fact, bool adds)
    {
        Fact = fact;
        Adds = adds;
    }

    /// <summary>The fact added or removed.</summary>
    public PlanFact Fact { get; }

    /// <summary>True if the fact is added, false if it is removed.</summary>
    public bool Adds { get; }

    /// <summary>The fact holds after the step.</summary>
    public static Effect Add(PlanFact fact)
    {
        ArgumentNullException.ThrowIfNull(fact);
        return new Effect(fact, adds: true);
    }

    /// <summary>The fact no longer holds after the step.</summary>
    public static Effect Remove(PlanFact fact)
    {
        ArgumentNullException.ThrowIfNull(fact);
        return new Effect(fact, adds: false);
    }
}

/// <summary>
/// How a primitive task becomes one plan step (backlog 0023). The planner does not know what a step is: the caller
/// chooses <typeparamref name="TStep"/> (an order with its receiver, a name, ...).
/// </summary>
/// <typeparam name="TStep">What a plan step holds.</typeparam>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1716:Identifiers should not match keywords",
    Justification = "Operator is the HTN term for a primitive task's rule, and the name the spec tests of backlog 0023 use.")]
public sealed class Operator<TStep>
{
    /// <summary>An operator for the tasks named <paramref name="task"/>.</summary>
    /// <param name="task">The task name.</param>
    /// <param name="step">The step a task of that name becomes.</param>
    public Operator(string task, Func<PlanTask, TStep> step)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(step);
        Task = task;
        Step = step;
    }

    /// <summary>The name of the tasks this operator carries out.</summary>
    public string Task { get; }

    /// <summary>The step a task becomes.</summary>
    public Func<PlanTask, TStep> Step { get; }

    /// <summary>The precondition: the reason the task cannot be done in this state, or null if it can. None: always can.</summary>
    public Func<PlanningState, PlanTask, string?>? Refuses { get; init; }

    /// <summary>What the step is expected to change; applied to the planning state at once. None: nothing.</summary>
    public Func<PlanTask, IReadOnlyList<Effect>>? Effects { get; init; }
}

/// <summary>
/// One way to carry out a compound task (backlog 0023). Methods for the same task are tried in the order they were
/// given to the <see cref="PlanningDomain{TStep}"/>.
/// </summary>
public sealed class Method
{
    /// <summary>A method named <paramref name="name"/> for the tasks named <paramref name="task"/>.</summary>
    /// <param name="task">The task name.</param>
    /// <param name="name">The method's name, as plans and rejections show it.</param>
    /// <param name="expand">For a state and a task: a rejection, or the candidates to try.</param>
    public Method(string task, string name, Func<PlanningState, PlanTask, MethodOutcome> expand)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(expand);
        Task = task;
        Name = name;
        Expand = expand;
    }

    /// <summary>The name of the tasks this method decomposes.</summary>
    public string Task { get; }

    /// <summary>The method's name.</summary>
    public string Name { get; }

    /// <summary>For a state and a task: a rejection, or the candidates to try.</summary>
    public Func<PlanningState, PlanTask, MethodOutcome> Expand { get; }
}

/// <summary>What a method answers for one task in one state: it rejects, or it offers candidates.</summary>
public sealed class MethodOutcome
{
    private MethodOutcome(string? rejection, IReadOnlyList<Candidate> options)
    {
        Rejection = rejection;
        Options = options;
    }

    /// <summary>Why the method does not apply; null if it does.</summary>
    public string? Rejection { get; }

    /// <summary>The candidates, in the order the method gave them. The planner tries them by score, then id.</summary>
    public IReadOnlyList<Candidate> Options { get; }

    /// <summary>The method does not apply, for this reason (a failed precondition).</summary>
    public static MethodOutcome Rejected(string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        return new MethodOutcome(reason, []);
    }

    /// <summary>The method applies in one or more ways (which unit, which place): one candidate each.</summary>
    public static MethodOutcome Candidates(params Candidate[] candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        return new MethodOutcome(null, [.. candidates]);
    }

    /// <summary>The method applies in one way: one candidate with an empty id and score 0.</summary>
    public static MethodOutcome Subtasks(params Subtask[] subtasks)
    {
        ArgumentNullException.ThrowIfNull(subtasks);
        return new MethodOutcome(null, [new Candidate(string.Empty, 0, [.. subtasks])]);
    }
}

/// <summary>One way a method applies: its subtasks, in order.</summary>
/// <param name="Id">Names the candidate in plans and rejections, and breaks ties between equal scores.</param>
/// <param name="Score">Candidates with a higher score are tried first.</param>
/// <param name="Subtasks">The subtasks, planned left to right.</param>
public sealed record Candidate(string Id, double Score, IReadOnlyList<Subtask> Subtasks);

/// <summary>A task inside a method, with the conditions under which it may start.</summary>
public sealed class Subtask
{
    private Subtask(PlanTask task, IReadOnlyList<StartCondition> conditions)
    {
        Task = task;
        Conditions = conditions;
    }

    /// <summary>The task.</summary>
    public PlanTask Task { get; }

    /// <summary>When the task may start; empty for at once.</summary>
    public IReadOnlyList<StartCondition> Conditions { get; }

    /// <summary>A subtask that may start at once.</summary>
    public static Subtask Of(PlanTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return new Subtask(task, []);
    }

    /// <summary>The same subtask with these conditions added.</summary>
    public Subtask StartWhen(params StartCondition[] conditions)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        return new Subtask(Task, [.. Conditions, .. conditions]);
    }
}

/// <summary>The three kinds of start condition.</summary>
public enum ConditionKind
{
    /// <summary>An earlier subtask or step is finished.</summary>
    Done,

    /// <summary>An earlier subtask or step has started.</summary>
    Active,

    /// <summary>A fact holds, as far as the leader carrying out the plan believes.</summary>
    Holds,
}

/// <summary>
/// When a subtask may start, as its method states it (backlog 0023). A method names its own subtasks by their place
/// in its list, counted from 0, and only earlier ones.
/// </summary>
public sealed record StartCondition
{
    private StartCondition(ConditionKind kind, int subtask, PlanFact? fact)
    {
        Kind = kind;
        Subtask = subtask;
        Fact = fact;
    }

    /// <summary>The kind of condition.</summary>
    public ConditionKind Kind { get; }

    /// <summary>The place of the subtask it names in the method's list; unused for <see cref="ConditionKind.Holds"/>.</summary>
    public int Subtask { get; }

    /// <summary>The fact of a <see cref="ConditionKind.Holds"/> condition; null otherwise.</summary>
    public PlanFact? Fact { get; }

    /// <summary>The earlier subtask is finished: every step under it is done.</summary>
    public static StartCondition Done(int subtask) => new(ConditionKind.Done, subtask, null);

    /// <summary>The earlier subtask has started. Only for a primitive subtask.</summary>
    public static StartCondition Active(int subtask) => new(ConditionKind.Active, subtask, null);

    /// <summary>The fact holds. The planner does not evaluate it; it passes it on with the step.</summary>
    public static StartCondition Holds(PlanFact fact)
    {
        ArgumentNullException.ThrowIfNull(fact);
        return new StartCondition(ConditionKind.Holds, 0, fact);
    }
}

/// <summary>
/// A method library: the operators and methods a planner may use (backlog 0023). Methods for one task keep the order
/// they are given in.
/// </summary>
/// <typeparam name="TStep">What a plan step holds.</typeparam>
public sealed class PlanningDomain<TStep>
{
    private readonly SortedDictionary<string, Operator<TStep>> _operators = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<Method>> _methods = new(StringComparer.Ordinal);

    /// <summary>A library of these operators and methods.</summary>
    /// <exception cref="PlanningDomainException">Two operators share a task, or a task has both an operator and a method.</exception>
    public PlanningDomain(IEnumerable<Operator<TStep>> operators, IEnumerable<Method> methods)
    {
        ArgumentNullException.ThrowIfNull(operators);
        ArgumentNullException.ThrowIfNull(methods);

        foreach (var op in operators)
        {
            if (!_operators.TryAdd(op.Task, op))
            {
                throw new PlanningDomainException($"Task '{op.Task}' has two operators.");
            }
        }

        foreach (var method in methods)
        {
            if (_operators.ContainsKey(method.Task))
            {
                throw new PlanningDomainException($"Task '{method.Task}' has an operator and the method '{method.Name}'.");
            }

            if (!_methods.TryGetValue(method.Task, out var list))
            {
                _methods[method.Task] = list = [];
            }

            list.Add(method);
        }
    }

    /// <summary>The operator for a task name, or null if the task is not primitive.</summary>
    internal Operator<TStep>? OperatorFor(string task) => _operators.GetValueOrDefault(task);

    /// <summary>The methods for a task name, in written order; empty if it has none.</summary>
    internal IReadOnlyList<Method> MethodsFor(string task) => _methods.TryGetValue(task, out var list) ? list : [];
}

/// <summary>
/// A fault in a method library, found when it is built or used: a task nothing can plan, a start condition that does
/// not name an earlier subtask. A bug to fix, not a planning failure.
/// </summary>
public sealed class PlanningDomainException : Exception
{
    /// <summary>Creates the exception with no message.</summary>
    public PlanningDomainException()
    {
    }

    /// <summary>Creates the exception with a message that names the fault.</summary>
    public PlanningDomainException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and the exception that caused it.</summary>
    public PlanningDomainException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
