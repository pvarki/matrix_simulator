# 0023. HTN engine (the planner alone)

**Status:** implemented on `feature/0023-htn-engine` (2026-12-17), not merged. Step 2 of
[ADR 0020](../adr/0020-hybrid-decision-model.md) section 6 (the ADR is in PR #108, still Proposed). Part "HTN engine" of
ticket [#110](https://github.com/pvarki/markdown-projectmatrix-pm/issues/110). Independent of the refusal result
(`TryIssue`), which is built separately.

## Story
As a developer adding a planning leader, I have a small planner I can trust on its own: I give it a planning state, a
task and a method library, and it gives back the same plan every time, or says why there is none.

## Scope
In: the planning state, tasks, operators, methods, the search with backtracking, the node and depth limits, start
conditions on steps, and the result (steps, decomposition tree, node count, rejected methods).

Not in (each its own backlog item):
- the execution monitor, giving orders, refusals, the drill rule;
- the platoon, the leader interface, the leader's picture (ADR 0020 Q6), the terrain service;
- `PlanChosen` in the event log, the plan in the state hash, replanning;
- real methods and doctrine values.

## Model
All of it lives in `Twin.Sim.Decisions.Planning` and uses nothing else of `Twin.Sim`.

- **State.** A `PlanningState` is a set of facts (`PlanFact`, for example `at(s2, line)`), read in a fixed order. Code
  outside `Twin.Sim` cannot change it, and the planner works on its own copy.
- **Task.** A `PlanTask` is a name and arguments: `attack(E)`.
- **Operator** (a primitive task). Gives one plan step. It may refuse with a reason, and it names the facts it adds and
  removes. The effects apply at once, so a later task sees them.
- **Method** (a compound task). Methods for a task are tried in the order they are written. A method either rejects
  with a reason or gives candidates: each a list of subtasks with an id and a score. Candidates are tried by score,
  highest first, then by id, whatever order the method gives them in. A method that gives no candidates is listed as
  rejected ("no candidates").
- **Search.** From the root, depth first, left to right. If a subtask has no plan, the search undoes the effects and
  goes back to the latest choice that has another alternative. The first complete plan wins. The whole search is one
  call (ADR 0020 section 3).
- **Limits.** One node is one candidate taken for decomposition. A search that needs more than `MaxNodes`, or nests
  methods deeper than `MaxDepth`, fails. A limit never changes the plan: the result is the plan or a failure.
- **Start conditions.** A method may say when a subtask may start: an earlier subtask of the same method is done or
  active, or a fact holds. The engine turns these into step numbers. A condition on a compound subtask goes to every
  step under it. "Done" for a compound subtask means all its steps are done. The engine does not evaluate facts; it
  passes them on.
- **Result.** Steps numbered from 1, the decomposition tree, the node count, and the rejected methods with reasons.
  On failure: no steps, and which kind (`NoPlan`, `NodeLimit`, `DepthLimit`).
- **Library faults throw** `PlanningDomainException`: a task with no operator or method, a task with both, two
  operators for one task, a start condition that names its own or a later subtask, "active" on a compound subtask.

## Decisions (developer, 2026-12-17)
1. **The limit is a safety limit.** The search runs in one tick (ADR 0020 Q7). The engine takes the limits as
   parameters; this item pins no value. Ticket #110's criterion "budgets 1, 10 and unlimited give the same plan" is
   replaced by criterion 7 below.
2. **Namespace `Twin.Sim.Decisions.Planning`**, as the ADR says, with an architecture test that is stricter than the
   belief boundary: the engine names no other `Twin.Sim` type. Method libraries go beside it later, not inside it.
3. **A step is generic** (`PlanStep<TStep>`). The engine does not know orders. The leader that uses it chooses what a
   step holds.
4. **Methods state the start conditions.** Parallel steps and "wait at the line" are doctrine, and only the method
   knows them.
5. **No time limit on a step yet.** The monitor's item decides what the limit means and where its value comes from.

## Acceptance criteria
1. A primitive task gives one step. Its effects (facts added and removed) are seen by later tasks.
2. A compound task is decomposed left to right, and steps are numbered from 1 in that order.
3. Methods are tried in written order. A method that rejects is skipped and listed with its reason.
4. Candidates are tried by score, highest first, then by id.
5. When a later subtask has no plan, earlier effects are undone and the next alternative is tried, also an
   alternative of an earlier subtask.
6. With no plan the result is a failure (`NoPlan`) with no steps.
7. A search that needs N nodes gives the same plan and tree with a limit of N, a larger limit and no limit. With N−1
   it fails (`NodeLimit`).
8. A method that recurses without end fails at the depth limit (`DepthLimit`).
9. Start conditions follow the rules in Model; a bad reference throws.
10. The same input gives the same result twice, and the input state is unchanged after a search.
11. The result holds the decomposition tree, the node count and the rejected methods.
12. Library faults throw `PlanningDomainException`.
13. Architecture: the engine uses no type and no namespace of `Twin.Sim` outside its own.

## Tests
- `tests/Twin.Sim.Tests/Planning/PlannerTests.cs`: criteria 1–8, 10–12.
- `tests/Twin.Sim.Tests/Planning/StartConditionTests.cs`: criterion 9.
- `tests/Twin.Sim.Tests/Planning/PlanningStateTests.cs`: facts, tasks and the state's order.
- `tests/Twin.Architecture.Tests/PlanningBoundaryTests.cs`: criterion 13.
- After the review of the implementation: `tests/Twin.Sim.Tests/Planning/PlannerReviewTests.cs` (undo of effects, the
  tree and step numbers after the search went back, a limit with an alternative left, no candidates) and
  `tests/Twin.Architecture.Tests/PlanningRelativeNameTests.cs` (names written relative to `Twin.Sim`, and locals).

## Implementation notes
- Five files in `src/Twin.Sim/Decisions/Planning/`. Nothing calls the engine yet.
- The search solves each task with "the rest of the plan" as a continuation; a task whose rest fails undoes its
  effects and tries its next alternative. The undo log is each step's own list of effects that changed the state.
- `Operator` is a keyword in Visual Basic, so the type carries a `SuppressMessage` for CA1716 with a justification
  (ADR 0006), as `Orders/Order.cs` does.
- **A limit ends the whole search.** When a search reaches the node or depth limit, it stops there: no later
  candidate or method is tried, even if one would have given a plan within the limit. That follows from decision 1.
  The limit is a safety limit, not a way to steer the search.

## For later items
- **Plan length and the stack.** The search recurses once per step and per node of the plan it is building, so a very
  long plan can overflow the stack, and the depth limit does not prevent that. The item that sets the limit values
  must measure the longest safe plan.
- **Who may change a state.** `PlanningState.Add` and `Remove` are internal, so a method library in `Twin.Sim` could
  change the planner's working copy from `Expand` or `Refuses`. Add a check when the first library arrives.
- **Limit values.** Proposal for the platoon leader's doctrine record: 10 000 nodes, depth 32 **[PROPOSAL]**, not
  measured. Its scenario tests should check that a real search stays far below the limit (for example under 10 %).
- **Limits of 0 or less.** `SearchLimits` takes any value. With `MaxNodes` or `MaxDepth` at 0 or below, every
  compound root fails at the limit and a primitive root still plans. The item that sets the limit values should
  refuse such values or say what they mean.
- **A refused root gives no reason.** If the root task is primitive and its operator refuses, the result is `NoPlan`
  with no rejections, so the reason is lost. Deeper down, the reason is in the rejection of the candidate that held
  the task. Decide with the first caller whether the result should carry the root's refusal.
- **Effects that depend on the state.** `Effects` gets the task but not the state (`Refuses` gets both), so an
  operator cannot add or remove facts by what holds. Pass the state in when a method library needs it.
- **Cost of the architecture tests.** Criterion 13 is checked by about 420 lines in two files: two reflection checks
  (members, local variables) and two scans of the source text. Reflection does not see a name used only inside a
  method body, which is why the scans exist. When these tests next need changing, check first whether the reflection check and one scan of usings and
  namespace names would be enough.
- **Step time limits** (ADR 0020 section 2): from when the clock runs, and whether the value is one for all steps, one
  per kind of task, or worked out from the route. For the monitor's item.
- **Rejections of a choice that was undone.** A candidate that planned, and was dropped only because a later subtask
  failed, is not listed. Decide with `PlanChosen` whether a replay needs it.
- **Naming in method libraries.** The belief boundary test refuses the words `Unit`, `Squad`, `Simulation` and
  `EventLog` in code under `src/Twin.Sim/Decisions/`. Use `SquadId`, `squad`.
- **"Active" for a compound subtask** is refused for now. Add a meaning when a method needs one.
