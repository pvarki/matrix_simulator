namespace Twin.Sim.Decisions.Planning;

/// <summary>
/// A totally ordered, forward-decomposing HTN planner (backlog 0023; ADR 0020 sections 2 and 3). Tasks are decomposed
/// depth first and left to right, methods in written order, candidates by score and then id; an operator's effects
/// apply to the planning state at once, and the first complete plan wins. Deterministic: no clock, no random numbers,
/// no hash-order iteration. The whole search is one call.
/// </summary>
public static class Planner
{
    /// <summary>Plans <paramref name="root"/> from <paramref name="state"/>, which is left unchanged.</summary>
    /// <typeparam name="TStep">What a plan step holds.</typeparam>
    /// <exception cref="PlanningDomainException">The library has a fault the search ran into.</exception>
    public static PlanResult<TStep> Plan<TStep>(PlanningDomain<TStep> domain, PlanningState state, PlanTask root, SearchLimits limits)
    {
        ArgumentNullException.ThrowIfNull(domain);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(limits);
        return new Search<TStep>(domain, new PlanningState(state.Facts), limits).Run(root);
    }

    /// <summary>
    /// One search. Each task is solved with a continuation, "the rest of the plan": a task that can be done calls it,
    /// and if the rest fails the task undoes what it did and tries its next alternative. That gives backtracking to
    /// the latest choice with an alternative left.
    /// </summary>
    private sealed class Search<TStep>(PlanningDomain<TStep> domain, PlanningState state, SearchLimits limits)
    {
        private readonly List<PlanStep<TStep>> _steps = [];
        private readonly List<MethodRejection> _rejections = [];
        private int _nodes;
        private PlanFailure _stopped = PlanFailure.None; // a limit was reached: the whole search ends

        public PlanResult<TStep> Run(PlanTask root)
        {
            var top = new List<Node>();
            if (Solve(root, [], depth: 0, top, out _, rest: () => true))
            {
                return new PlanResult<TStep>(PlanFailure.None, [.. _steps], top[0].ToPlanNode(), _nodes, _rejections);
            }

            var failure = _stopped == PlanFailure.None ? PlanFailure.NoPlan : _stopped;
            return new PlanResult<TStep>(failure, [], null, _nodes, _rejections);
        }

        /// <summary>
        /// Plans one task and then the rest. False if no way of doing the task lets the rest succeed;
        /// <paramref name="refusal"/> is then the operator's reason if the task is primitive and was refused.
        /// </summary>
        private bool Solve(PlanTask task, IReadOnlyList<StepCondition> conditions, int depth, List<Node> siblings, out string? refusal, Func<bool> rest)
        {
            refusal = null;
            if (domain.OperatorFor(task.Name) is { } op)
            {
                return Apply(op, task, conditions, siblings, out refusal, rest);
            }

            var methods = domain.MethodsFor(task.Name);
            if (methods.Count == 0)
            {
                throw new PlanningDomainException($"Task '{task}' has no operator and no method.");
            }

            foreach (var method in methods)
            {
                var outcome = method.Expand(state, task);
                if (outcome.Rejection is { } reason)
                {
                    _rejections.Add(new MethodRejection(task, method.Name, string.Empty, reason));
                    continue;
                }

                if (outcome.Options.Count == 0)
                {
                    _rejections.Add(new MethodRejection(task, method.Name, string.Empty, "no candidates"));
                    continue;
                }

                var candidates = outcome.Options.OrderByDescending(c => c.Score).ThenBy(c => c.Id, StringComparer.Ordinal).ToList();
                foreach (var candidate in candidates)
                {
                    if (Decompose(task, method, candidate, conditions, depth, siblings, rest))
                    {
                        return true;
                    }

                    if (_stopped != PlanFailure.None)
                    {
                        return false;
                    }
                }
            }

            return false;
        }

        /// <summary>A primitive task: one step, its effects applied, then the rest; all undone if the rest fails.</summary>
        private bool Apply(Operator<TStep> op, PlanTask task, IReadOnlyList<StepCondition> conditions, List<Node> siblings, out string? refusal, Func<bool> rest)
        {
            refusal = op.Refuses?.Invoke(state, task);
            if (refusal is not null)
            {
                return false;
            }

            var undo = new List<Effect>();
            foreach (var effect in op.Effects?.Invoke(task) ?? [])
            {
                if (effect.Adds ? state.Add(effect.Fact) : state.Remove(effect.Fact))
                {
                    undo.Add(effect);
                }
            }

            var number = _steps.Count + 1;
            _steps.Add(new PlanStep<TStep>(number, task, op.Step(task), conditions));
            siblings.Add(new Node(task, string.Empty, string.Empty, number));
            if (rest())
            {
                return true;
            }

            siblings.RemoveAt(siblings.Count - 1);
            _steps.RemoveAt(_steps.Count - 1);
            for (var i = undo.Count - 1; i >= 0; i--)
            {
                _ = undo[i].Adds ? state.Remove(undo[i].Fact) : state.Add(undo[i].Fact);
            }

            return false;
        }

        /// <summary>A compound task by one candidate of one method: its subtasks left to right, then the rest.</summary>
        private bool Decompose(
            PlanTask task, Method method, Candidate candidate, IReadOnlyList<StepCondition> conditions, int depth, List<Node> siblings, Func<bool> rest)
        {
            if (depth >= limits.MaxDepth)
            {
                _stopped = PlanFailure.DepthLimit;
                return false;
            }

            if (_nodes >= limits.MaxNodes)
            {
                _stopped = PlanFailure.NodeLimit;
                return false;
            }

            _nodes++;
            var subtasks = candidate.Subtasks;
            CheckConditions(task, method, subtasks);
            var node = new Node(task, method.Name, candidate.Id, step: 0);
            siblings.Add(node);
            var steps = new (int First, int Last)[subtasks.Count]; // the plan steps each finished subtask became
            var planned = false; // every subtask was planned at least once
            string? failure = null; // the latest subtask that had no plan

            bool From(int i)
            {
                if (i == subtasks.Count)
                {
                    planned = true;
                    return rest();
                }

                var subtask = subtasks[i];
                var first = _steps.Count + 1;
                var reached = false;
                var solved = Solve(subtask.Task, [.. conditions, .. Resolve(subtask, steps)], depth + 1, node.Children, out var refusal, () =>
                {
                    reached = true;
                    steps[i] = (first, _steps.Count);
                    return From(i + 1);
                });
                if (!solved && !reached && _stopped == PlanFailure.None)
                {
                    failure = refusal is null ? $"no plan for {subtask.Task}" : $"{subtask.Task}: {refusal}";
                }

                return solved;
            }

            if (From(0))
            {
                return true;
            }

            siblings.RemoveAt(siblings.Count - 1);
            if (!planned && _stopped == PlanFailure.None)
            {
                _rejections.Add(new MethodRejection(task, method.Name, candidate.Id, failure ?? "no plan"));
            }

            return false;
        }

        /// <summary>A subtask's conditions as conditions on plan steps: the method's subtask numbers become step numbers.</summary>
        private static IEnumerable<StepCondition> Resolve(Subtask subtask, (int First, int Last)[] steps)
        {
            foreach (var condition in subtask.Conditions)
            {
                switch (condition.Kind)
                {
                    case ConditionKind.Holds:
                        yield return StepCondition.Holds(condition.Fact!);
                        break;
                    case ConditionKind.Active:
                        yield return StepCondition.Active(steps[condition.Subtask].First);
                        break;
                    default:
                        // Done for a subtask means every step under it is done.
                        for (var step = steps[condition.Subtask].First; step <= steps[condition.Subtask].Last; step++)
                        {
                            yield return StepCondition.Done(step);
                        }

                        break;
                }
            }
        }

        /// <summary>Throws if a start condition names its own or a later subtask, or "active" names a compound one.</summary>
        private void CheckConditions(PlanTask task, Method method, IReadOnlyList<Subtask> subtasks)
        {
            for (var i = 0; i < subtasks.Count; i++)
            {
                foreach (var condition in subtasks[i].Conditions)
                {
                    if (condition.Kind == ConditionKind.Holds)
                    {
                        continue;
                    }

                    if (condition.Subtask < 0 || condition.Subtask >= i)
                    {
                        throw new PlanningDomainException(
                            $"Method '{method.Name}' for '{task}': subtask {i} may wait only for an earlier subtask, not for subtask {condition.Subtask}.");
                    }

                    if (condition.Kind == ConditionKind.Active && domain.OperatorFor(subtasks[condition.Subtask].Task.Name) is null)
                    {
                        throw new PlanningDomainException(
                            $"Method '{method.Name}' for '{task}': 'active' may name only a primitive subtask, and subtask {condition.Subtask} is not one.");
                    }
                }
            }
        }

        /// <summary>A task of the decomposition tree while it is built; children come and go as the search backtracks.</summary>
        private sealed class Node(PlanTask task, string method, string candidate, int step)
        {
            public List<Node> Children { get; } = [];

            public PlanNode ToPlanNode() => new(task, method, candidate, step, [.. Children.Select(c => c.ToPlanNode())]);
        }
    }
}
