# 0026. The platoon leader attacks (`attack(E)` on the planner)

**Status:** draft, 2026-12-17. The rest of ADR 0020 step 3: the platoon leader decides. Builds on the planner engine
(backlog 0023, PR #120), the leader's picture (0024, PR #121) and its orders (0025, PR #123). JJ's movement is pm#111
(Oskari). May be split (see Q1).

## Story
As the platoon leader (JJ), given the mission "attack enemy E", I choose how: which squad supports by fire, which one
moves by which route, when the assault starts. I give the orders, watch that they are carried out, and a replay shows
why I chose that way.

## What this item builds
1. **The `attack(E)` methods.** A few ways to attack, in written order, for example left flank, right flank, frontal.
   Each binds who supports, who moves, and by which route. Thresholds are doctrine values marked **[PROPOSAL]**.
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
   search should stay under 10 % of the limit. Check the stack on the longest plan.
9. **A second look at the leader interface** (PR #110, step 1) now that a real leader uses it.

## Acceptance criteria (sketch)
- With a covered route on one side, the platoon chooses that flank; with none, frontal. One test per method where it
  is chosen and one where it is rejected for the right reason.
- The supporting squad is in position and firing before the moving squad leaves cover (a start condition), and the
  assault starts only when the moving squad reports it is at the line.
- A step that does not start or finish in its time limit fails. Without replanning (step 4) the plan ends there, and
  the log says why.
- No order reaches a squad in a drill before `ReturningFire`.
- The same scenario and seed give the same `PlanChosen` sequence.
- Scenario tests assert the outcome and the `PlanChosen` sequence, not single ticks.

## Doctrine
To be filled from *Jääkärijoukkueen ja -ryhmän käsikirja* (2018): the platoon's basic battle methods **Isku** (p. 86,
used when the first squad meets the enemy and reports it), **Haka** (p. 88) and **Salpa** (p. 90), and the attack from
the starting position (lähtöasema) to the objective (pp. 117–129). Our digest so far covers only reporting, not how
each method is fought.

## Out of scope
- Replanning and local repair (step 4); more missions (step 5); the squad leader on the planner (Q3).
- What JJ may order and how an order travels (0025); reports and the picture (0024); radio range and runners (pm#113).
- JJ moving with the platoon (pm#111).

## Open questions
- **Q1 Split.** One item, or the terrain service and the monitor as items of their own? The methods need both, so the
  methods would wait for them.
- **Q2 Methods.** Which methods first, and do they follow Isku, Haka and Salpa?
- **Q3 Step time limit.** From when it runs, and one value for all steps, one per kind of task, or worked out from the
  route (left open in 0023).
- **Q4 After a failure.** Until step 4 exists: the plan ends and JJ waits, or JJ plans again from the root once?
- **Q5 Undone choices in `PlanChosen`.** Does a replay need the candidates dropped by backtracking (left open in 0023)?
- **Q6 PO: ADR 0017 open point 8.** The platoon leader's orders stand over the squad leader's own ideas. ADR 0020
  depends on it; the PO still has to confirm it.
