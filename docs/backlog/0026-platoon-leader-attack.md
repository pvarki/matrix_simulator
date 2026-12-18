# 0026. The platoon leader on the planner (estimate, monitor, planning step)

**Status:** draft, 2026-12-17. The rest of ADR 0020 step 3: the frame in which the platoon leader decides. Builds on
the planner engine (backlog 0023, merged in #120) and on two drafts not built yet: the leader's picture (0024,
PR #121) and its orders (0025, PR #123). The attack methods themselves, and JJ's movement, are Oskari's and Roope's
(pm#111).

## Story
As a developer writing the platoon's attack methods (pm#111), I have a platoon leader that runs them: it builds the
facts they read, plans in its own system, gives the plan's orders one step at a time, watches that they are carried
out, and logs why it chose what it chose.

## What this item builds
1. **A stand-in method library** for the tests: a small `attack(E)` (support, then move, then assault) that exercises
   the frame. The real methods, which and how each is fought (Isku, Haka, Salpa), are pm#111. It is the first method
   library, so it settles three notes from 0023 ("For later items"):
   - **Who may change a state.** A check that a method library cannot change the planner's working copy
     (`PlanningState.Add` and `Remove`) from `Expand` or `Refuses`.
   - **A refused root gives no reason.** The result carries the root's refusal, so `PlanChosen` can log it like any
     other failed precondition.
   - **Effects that depend on the state.** The stand-in needs none: its effects are fixed facts. The state is passed
     to `Effects` when a pm#111 method needs it.
2. **The situation estimate.** Turns `ILeaderView` (0024) and terrain into the facts the methods read:
   `stage(s1, done)`, `halted(s1)`, `ammo(s1, red)`, `strong(E1)`, `covered-route(right)`. Decided in 0024: it belongs
   here, because only the methods know which facts they need.
3. **The terrain service.** Firing positions, routes and cover for the methods, sorted by score and then id. The
   planner does no geometry (ADR 0020 section 2).
4. **The execution monitor.** Gives a step to the order path (0025) when its start conditions hold, ties the squads'
   reports to steps by order id (0024), and watches each step's time limit and the plan's assumptions.
5. **The drill rule** (ADR 0020 open point 9). The monitor gives no order to a squad while a drill under fire is before
   `ReturningFire`; the wait has a time limit.
6. **The planning step as a system,** after perception, with its place in the ADR 0013 table and `SystemOrderTests`.
   The planning delay is a doctrine value. The plan, its tree and the monitor's progress are in the state hash.
7. **`PlanChosen` in the event log:** chosen and rejected methods, failed preconditions, node count (ADR 0014: a new
   event type, one golden line).
8. **The limit values** (ADR 0020 Q2). Proposal from 0023: 10 000 nodes, depth 32, measured on this mission; a real
   search should stay under 10 % of the limit. Check the stack on the longest plan. `SearchLimits` refuses values of
   0 or less (0023, "For later items").
9. **A second look at the leader interface** (PR #110, step 1) now that a real leader uses it. Needs #110 merged
   first.

## Acceptance criteria (sketch)
- The facts built from a hand-made `ILeaderView` and terrain are the ones expected, in a fixed order.
- The supporting squad is in position before the moving squad leaves cover (a start condition), and the assault
  starts only when the moving squad reports it is at the line. "In position", not "firing": with today's orders a
  squad fires only at an enemy it sees (0025), so "firing" could wait out the time limit. Tighten it to "in position
  and firing" when support by fire has its item.
- A step that does not start or finish in its time limit fails. Without replanning (step 4) the plan ends there, and
  the log says why.
- No order reaches a squad in a drill before `ReturningFire`.
- The same scenario and seed give the same `PlanChosen` sequence.
- Scenario tests assert the outcome and the `PlanChosen` sequence, not single ticks.

## Out of scope
- The attack methods and their doctrine (Isku, Haka, Salpa; *Jääkärijoukkueen ja -ryhmän käsikirja* 2018, pp. 86–90,
  117–129): pm#111.
- Replanning and local repair (step 4); more missions (step 5); the squad leader on the planner (ADR 0020 Q3).
- What JJ may order and how an order travels (0025); reports and the picture (0024); radio range and runners (pm#113).
- JJ moving with the platoon (pm#111).

## Decisions (developer, 2026-12-17)
- **One item.** The terrain service and the monitor stay in it.
- **The methods are pm#111's** (Oskari, Roope). This item gives them the frame and tests it with a stand-in.
- **A failed step ends the plan** until step 4: the log says why, JJ waits, and the squads carry on by their own rules.
  A squad that already has an order from the plan keeps it (ADR 0020 section 1: the plan gives today's orders
  through the order path, and with no new plan, no new order replaces them).
- **`PlanChosen` lists no undone choices:** candidates dropped by backtracking are not logged (settles the 0023 note).
- **Several spec PRs, one item.** Each part is specified against hand-made input, in this order: the situation estimate
  from a hand-made `ILeaderView`; the monitor from a hand-built plan and a scripted squad; then the planning system and
  `PlanChosen` on top. The estimate can start before 0024 and 0025 are built.
- **ADR 0017 open point 8 is confirmed by the developer:** the platoon leader's orders stand over the squad leader's
  own ideas. The product owner still has to confirm it before ADR 0017 and 0020 are accepted.

## Open questions
- **Step time limit.** From when it runs, and one value for all steps, one per kind of task, or worked out from the
  route (left open in 0023, "For later items").
