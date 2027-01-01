# 0026. The platoon leader on the planner (estimate, monitor, planning step)

**Status:** reviewed on PR #126; the situation estimate is built, without terrain (2026-12-30), the rest is not.
The rest of ADR 0020 step 3: the frame in which the platoon leader decides. Builds on the planner engine (backlog 0023,
merged in #120) and on two items built in part: the leader's picture (0024: its types, nothing fills them yet) and its
orders (0025: the trip over the net, not the wait for a drill). The attack methods themselves, and JJ's movement, are
Oskari's and Roope's (pm#111).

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
   `stage(s1, done)`, `ammo(s1, red)`, `strong(E1)`, `weak(E1)`, `covered-route(right)`. Decided in 0024: it belongs
   here, because only the methods know which facts they need.
3. **The terrain service.** Firing positions, routes and cover for the methods, sorted by score and then id. The
   planner does no geometry (ADR 0020 section 2).
4. **The execution monitor.** Gives a step to the order path (0025) when its start conditions hold, ties the squads'
   reports to steps by order id (0024), and watches each squad's silence and the plan's assumptions. A broken
   assumption ends the plan, as a failed step does. It addresses a step to the squad's `SquadId`, never to
   `SquadReport.LeaderId`: that is the leader last reported, and can name one who has fallen (0024).
   A step whose order is the squad's `LastNotTaken` (refused, lapsed or cancelled, 0024) fails with that reason.
5. **The drill rule** (ADR 0020 open point 9), used, not built, here. The monitor gives an order when the step's start
   conditions hold, whatever the squad is doing: it reads only belief, and `ILeaderView` has no drill stage. The order
   waits at the squad until the drill is at `ReturningFire`; that mechanism is backlog 0025's. An order that lapses
   there comes back with its id and reason, and the monitor fails the step.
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
  squad fires only at an enemy it sees (0025), so "firing" might never hold. Tighten it to "in position
  and firing" when support by fire has its item.
- A step whose order is not taken up, or whose squad does not answer in time, fails. Without replanning (step 4) the plan ends there, and
  the log says why.
- An assumption of the plan that breaks ends the plan the same way.
- An order given while the squad is in a drill under fire takes effect only at `ReturningFire`. One that lapses reaches
  the platoon leader with its id and reason, and its step fails.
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
- **A broken assumption ends the plan the same way** until step 4 (2026-12-29, Hugo, PR #126).
- **An order waits for a drill at the squad, not in the monitor** (2026-12-29, Hugo's proposal on PR #126; decided in
  0025 and ADR 0020 open point 9). The first version holds every planner order, also those P2 lets through. The squad
  does not report that an order waits: the answer limit is enough for the monitor.
- **`PlanChosen` lists no undone choices:** candidates dropped by backtracking are not logged (settles the 0023 note).
- **Several spec PRs, one item.** Each part is specified against hand-made input, in this order: the situation estimate
  from a hand-made `ILeaderView`; the monitor from a hand-built plan and a scripted squad; then the planning system and
  `PlanChosen` on top. The estimate can start before 0024 and 0025 are built.
- **ADR 0017 open point 8 is decided by the development team** (2026-12-19, PR #133): the platoon leader's orders stand
  over the squad leader's own ideas.
- **A step fails on what the squad reports, and on a clock only when it is silent** (2026-12-30, Hugo). No step gets a
  limit worked out from its route: that would be a guess. All times are **[PROPOSAL]** until measured with relaying (0027).
  - *Not taken up* (`LastNotTaken`), `Interrupted` or `CannotMove`: the step fails at once.
  - *`Halted` or `HoldsLevel`:* the order still stands, so the step goes on and the steps after it wait. In step 4 this is
    a trigger to plan again.
  - *The answer limit, 210 s:* how long the platoon leader waits for a sign from a squad it has sent something to. With no
    `Starting` in that time after an order, the step fails.
  - *Silence, 15 min:* with nothing heard from a squad whose step is under way (`ReportedAt`), the platoon leader asks for
    its situation (0024). Any report starts the 15 min again. With none within the answer limit, the step fails with the
    reason "no contact".
- **The wait at the squad is always shorter than the answer limit** (2026-12-30, Hugo): the limit is worked out as the
  wait (0025, 120 s) + 90 s for a relayed order, a relayed report and the queue. So an order lapses at the squad before its
  step fails, unless the net holds it up for longer than that.
- **"No contact" is not "destroyed"** (2026-12-30, Hugo). The platoon leader knows only that it cannot reach the squad, which may
  still be carrying out its order. Until step 4 the plan ends. In step 4 the new plan gives the squad no task, but still
  counts with it on the map (last known position and order), so that no one fires or moves into it. A report from the squad
  makes it available again.
- **The situation estimate's facts** (2026-12-30, Hugo; spec in `SituationEstimateTests`):
  - What the platoon leader does not know gives no fact. So `strong(E1)` and `weak(E1)` are separate facts: with
    neither, the strength is not known. `weak` means not too strong for the squad that made the estimate.
  - When squads disagree about an enemy, the latest estimate (`EnemyAt`) counts; at the same time, `strong` does.
  - A halt is `stage(s1, halted)`, with no fact of its own.
  - `covered-route` comes with the terrain service, not in the first spec PR.
  - `squad(s1)` is there for every squad, also one that has not reported.

## For the spec
- Code under `src/Twin.Sim/Decisions/` does not use the names `Unit`, `Squad`, `Simulation` or `EventLog` (0023,
  "For later items"): the ADR 0019 check looks for them.
- `stage(s1, done)` does not say which order is done: it stays until the squad reports `Starting` on the next one. So the
  monitor reads a step's "done" and "active" from `OrderId` and `LastEnded` (0024), not from the fact.

## Open questions
- **A start condition on a fact that never comes true.** No squad is silent, so nothing above ends the wait. To be settled
  when a method first uses such a condition; the stand-in does not.
- **An order that waits at one squad when the plan ends for another reason** still takes effect, as an order already given
  does (above). An `Attack` could then start without its support. Accepted until step 4.
- **A squad that always answers "halted"** keeps the plan waiting until step 4. The log shows it.
