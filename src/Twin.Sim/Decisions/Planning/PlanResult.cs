namespace Twin.Sim.Decisions.Planning;

/// <summary>
/// The safety limits of one search (backlog 0023; ADR 0020 section 3). A search that reaches a limit fails; a limit
/// never changes which plan is found.
/// </summary>
/// <param name="MaxNodes">The most candidates a search may take for decomposition.</param>
/// <param name="MaxDepth">The most methods that may be nested inside each other.</param>
public sealed record SearchLimits(int MaxNodes, int MaxDepth)
{
    /// <summary>
    /// No limits. For tests and tools only: a method that recurses without end then overflows the stack, which ends the
    /// process.
    /// </summary>
    public static SearchLimits Unlimited { get; } = new(int.MaxValue, int.MaxValue);
}

/// <summary>Why a search gave no plan.</summary>
public enum PlanFailure
{
    /// <summary>The search gave a plan.</summary>
    None,

    /// <summary>No method applies: the library has no way to do the task in this state.</summary>
    NoPlan,

    /// <summary>The search needed more nodes than <see cref="SearchLimits.MaxNodes"/>.</summary>
    NodeLimit,

    /// <summary>Methods were nested deeper than <see cref="SearchLimits.MaxDepth"/>.</summary>
    DepthLimit,
}

/// <summary>
/// When a plan step may start (backlog 0023; ADR 0020 section 2). It names earlier steps by number, counted from 1.
/// Whoever carries the plan out evaluates it; the planner only writes it.
/// </summary>
public sealed record StepCondition
{
    private StepCondition(ConditionKind kind, int step, PlanFact? fact)
    {
        Kind = kind;
        Step = step;
        Fact = fact;
    }

    /// <summary>The kind of condition.</summary>
    public ConditionKind Kind { get; }

    /// <summary>The number of the earlier step it names; unused for <see cref="ConditionKind.Holds"/>.</summary>
    public int Step { get; }

    /// <summary>The fact of a <see cref="ConditionKind.Holds"/> condition; null otherwise.</summary>
    public PlanFact? Fact { get; }

    /// <summary>The earlier step is finished.</summary>
    public static StepCondition Done(int step) => new(ConditionKind.Done, step, null);

    /// <summary>The earlier step has started.</summary>
    public static StepCondition Active(int step) => new(ConditionKind.Active, step, null);

    /// <summary>The fact holds.</summary>
    public static StepCondition Holds(PlanFact fact)
    {
        ArgumentNullException.ThrowIfNull(fact);
        return new StepCondition(ConditionKind.Holds, 0, fact);
    }
}

/// <summary>One step of a plan.</summary>
/// <typeparam name="TStep">What a plan step holds.</typeparam>
/// <param name="Number">The step's number, from 1 in the order the steps were planned.</param>
/// <param name="Task">The primitive task the step came from.</param>
/// <param name="Action">What to do, as the task's operator gave it.</param>
/// <param name="StartWhen">All of these must hold before the step starts; empty for at once.</param>
public sealed record PlanStep<TStep>(int Number, PlanTask Task, TStep Action, IReadOnlyList<StepCondition> StartWhen);

/// <summary>One task in a plan's decomposition tree.</summary>
/// <param name="Task">The task.</param>
/// <param name="Method">The method that decomposed it; empty for a primitive task.</param>
/// <param name="Candidate">The id of the method's candidate that was taken; empty for a primitive task.</param>
/// <param name="Step">The number of the plan step a primitive task became; 0 for a compound task.</param>
/// <param name="Children">The subtasks, in order; empty for a primitive task.</param>
public sealed record PlanNode(PlanTask Task, string Method, string Candidate, int Step, IReadOnlyList<PlanNode> Children);

/// <summary>A method, or one candidate of it, that the search could not use, and why.</summary>
/// <param name="Task">The task it was tried for.</param>
/// <param name="Method">The method's name.</param>
/// <param name="Candidate">The candidate's id; empty when the method itself rejected the task.</param>
/// <param name="Reason">The method's own reason, or which subtask had no plan.</param>
public sealed record MethodRejection(PlanTask Task, string Method, string Candidate, string Reason);

/// <summary>What a search gives back: a plan, or the kind of failure, and how the search went.</summary>
/// <typeparam name="TStep">What a plan step holds.</typeparam>
public sealed class PlanResult<TStep>
{
    internal PlanResult(
        PlanFailure failure, IReadOnlyList<PlanStep<TStep>> steps, PlanNode? tree, int nodes, IReadOnlyList<MethodRejection> rejections)
    {
        Failure = failure;
        Steps = steps;
        Tree = tree;
        Nodes = nodes;
        Rejections = rejections;
    }

    /// <summary>True if the search gave a plan.</summary>
    public bool Succeeded => Failure == PlanFailure.None;

    /// <summary>Why there is no plan; <see cref="PlanFailure.None"/> if there is one.</summary>
    public PlanFailure Failure { get; }

    /// <summary>The plan's steps in order; empty without a plan.</summary>
    public IReadOnlyList<PlanStep<TStep>> Steps { get; }

    /// <summary>How the root task was decomposed into the steps; null without a plan.</summary>
    public PlanNode? Tree { get; }

    /// <summary>How many candidates the search took for decomposition, those it gave up included.</summary>
    public int Nodes { get; }

    /// <summary>
    /// The methods and candidates the search could not use, in the order it met them: a log, so one that is met again
    /// after the search went back is listed again. A candidate that planned and was dropped only because a later task
    /// failed is not listed.
    /// </summary>
    public IReadOnlyList<MethodRejection> Rejections { get; }
}
