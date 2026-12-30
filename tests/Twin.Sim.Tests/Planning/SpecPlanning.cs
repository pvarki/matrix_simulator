using System.Text;
using Twin.Sim.Decisions.Planning;

namespace Twin.Sim.Tests.Planning;

/// <summary>
/// Shared vocabulary of the HTN engine's tests (backlog 0023): short builders, and one small "attack" library that the
/// limit, tree and determinism tests share. A plan step here is a string, the task's text, so a test reads as a list
/// of names. Squads are s1, s2 and s3.
/// </summary>
internal static class SpecPlanning
{
    /// <summary>The root task of <see cref="AttackDomain"/>.</summary>
    public static readonly PlanTask Attack = PlanTask.Of("attack", "E");

    /// <summary>An operator with no precondition and no effect; its step is the task's text.</summary>
    public static Operator<string> Op(string task) => new(task, t => t.ToString());

    /// <summary>An operator that adds one fact, <c>fact(first argument of the task)</c>.</summary>
    public static Operator<string> OpAdding(string task, string fact) =>
        new(task, t => t.ToString()) { Effects = t => [Effect.Add(PlanFact.Of(fact, t.Arguments[0]))] };

    /// <summary>A method with one candidate, the same whatever the state.</summary>
    public static Method Always(string task, string name, params Subtask[] subtasks) =>
        new(task, name, (_, _) => MethodOutcome.Subtasks(subtasks));

    public static Subtask Sub(string name, params string[] arguments) => Subtask.Of(PlanTask.Of(name, arguments));

    public static PlanningState State(params PlanFact[] facts) => new(facts);

    public static PlanningDomain<string> Domain(Operator<string>[] operators, params Method[] methods) => new(operators, methods);

    public static PlanResult<string> Plan(PlanningDomain<string> domain, PlanningState state, PlanTask root) =>
        Planner.Plan(domain, state, root, SearchLimits.Unlimited);

    public static string[] Actions(PlanResult<string> result) => result.Steps.Select(s => s.Action).ToArray();

    /// <summary>
    /// "Attack E" with three methods in this order: flank left, flank right, frontal. A flank needs a covered route on
    /// its side. With <see cref="CoveredRouteOnTheRight"/> the search takes 4 nodes: flank left (1), which fails
    /// because the left has no covered route; flank right (2); its flank (3); its assault (4). Frontal is never tried.
    /// The plan is support(s1), move(s2, right), fire(s3), close(s3).
    /// </summary>
    public static PlanningDomain<string> AttackDomain() => Domain(
        [OpAdding("support", "supporting"), OpAdding("move", "moved"), Op("fire"), Op("close")],
        Always("attack", "flank-left", Sub("support", "s1"), Sub("flank", "s2", "left"), Sub("assault", "s3")),
        Always("attack", "flank-right", Sub("support", "s1"), Sub("flank", "s2", "right"), Sub("assault", "s3")),
        Always("attack", "frontal", Sub("support", "s1"), Sub("assault", "s2")),
        new Method("flank", "covered", (state, task) =>
        {
            var side = task.Arguments[1];
            return state.Has(PlanFact.Of("covered-route", side))
                ? MethodOutcome.Subtasks(Sub("move", task.Arguments[0], side))
                : MethodOutcome.Rejected($"no covered route on the {side}");
        }),
        new Method("assault", "fire-and-close", (_, task) =>
            MethodOutcome.Subtasks(Sub("fire", task.Arguments[0]), Sub("close", task.Arguments[0]))));

    /// <summary>The state the attack library's 4-node search starts from.</summary>
    public static PlanningState CoveredRouteOnTheRight() => State(PlanFact.Of("covered-route", "right"));

    /// <summary>
    /// The decomposition tree as text, one task per line, two spaces per level: a compound task with its method in
    /// brackets, a primitive task with its step number.
    /// </summary>
    public static string Render(PlanNode root)
    {
        var text = new StringBuilder();
        Append(root, 0);
        return text.ToString().TrimEnd();

        void Append(PlanNode node, int level)
        {
            var mark = node.Step > 0 ? $"#{node.Step}" : $"[{node.Method}]";
            text.Append(' ', 2 * level).Append(node.Task).Append(' ').Append(mark).Append('\n');
            foreach (var child in node.Children)
            {
                Append(child, level + 1);
            }
        }
    }
}
