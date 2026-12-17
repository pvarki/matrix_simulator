# 0020. Decision model: reflex rules for fighters, an HTN planner for leaders

- Status: Proposed (until the team has reviewed it, and the product owner has confirmed the principle of
  [0017](0017-behaviour-model-and-interrupt-priority.md) section 2, its open point 8)
- Date: 2026-12-17
- Proposes an answer to the question that [0017](0017-behaviour-model-and-interrupt-priority.md) leaves open ("what
  decides behaviour in future") and its open points 1, 2, 9 and 10. Builds on [0019](0019-agents-decide-on-belief.md)
  (belief) and [0018](0018-keyed-random-streams.md) (random streams).

## Context
All behaviour today is hand-written, deterministic rules in ordered systems (ADR 0017, section 1). That has worked for
the fighter and the squad, one tested rule at a time. The next steps do not fit it well:
- **A second leader level.** A platoon leader turns a mission ("attack enemy E by 14:20") into orders for three squads,
  in an order that depends on terrain, time and what it believes of the enemy, and changes that plan when something
  goes wrong. Written as rules, every new mission and every new combination adds flags to the priority table
  (ADR 0017, Consequences: "priority is implicit").
- **Natural-language orders** need a target: words map to missions and orders, and something has to break a mission
  down into orders the simulation can run.
- **The squad leader's own decisions** are spread over several systems and act on the squad directly, not through
  validated orders (ADR 0017, open point 2).

ADR 0017 lists three ways forward: rules only, a hybrid (reflex rules plus a planner for leaders), or a planner for
everything. Its Alternatives section already explains why behaviour trees, state machines, a planner for everything and
a language model at run time were not chosen; this ADR does not repeat that. The input to this decision is a draft
architecture for a platoon-level planner written in the team (2026-12-14, not in this repository), and the published
work it builds on (see Sources).

## Decision

### 1. Hybrid: two kinds of decision maker
| Who | Decided by | Why |
|---|---|---|
| **The fighter** (every unit, leaders included): drill under fire, cover, target, watch direction, movement along a route | **Reflex rules**, as today: systems in the ADR 0013 order, numbers in doctrine records | Fast, local, step by step, and already pinned by scenario tests. Nothing here plans ahead. |
| **A leader** (platoon leader first; squad leader and higher levels later): turns a mission into orders for its subordinates and plans again when the situation changes | **A hierarchical task network (HTN) planner** | A mission is a hierarchy of tasks; doctrine is written as "to do X, do A then B, or C if ..."; an HTN method library holds that in a form the team can read and review (C# code first, Q1). |

The planner **gives orders through the existing order path**: `Simulation.Issue` and `OrderValidator`, the same as a
person or a scenario file. The simulation sees a planning leader as one more source of orders. No new kind of order
and no back door into unit or squad state.

The first planner is the **platoon leader**, a level that does not exist yet, so the first step changes no existing
behaviour. The squad leader's decisions stay the rules they are today; they count as one fixed plan, and move onto
the planner method by method, each with its own backlog item, only if a ticket asks for a squad behaviour the rules
cannot express well. The same engine serves every level, with a method library per level.

"No behaviour change" does not mean that the plan always wins. A halted squad still decides on its own after its
reaction time (P5). If the platoon leader's planning delay is longer, the squad acts first and the plan meets a squad
that is already acting; if it is shorter, the planned order calls off the squad's own decision (P6). Both are today's
rules, unchanged.

### 2. The planner
- **Engine.** A totally ordered, forward-decomposing HTN planner (SHOP style): tasks are decomposed left to right and
  each order's expected effect is applied to the planning state at once. Compound tasks have methods tried in the
  order they are written; each method yields bindings (which squad supports, which position, which route) in a fixed
  order. The first complete plan wins. Our own small engine, not a library (see Alternatives).
- **Input: belief only.** The planning state is built from the leader's `IAgentView` (ADR 0019) and terrain queries on
  the issued map. A situation estimate (mission, enemy, terrain, own troops, time) turns these into named objects and
  facts. The planner itself does no geometry: positions, routes and cover come from a terrain service, sorted by score
  and then id.
- **Output: a plan.** A list of today's orders, each for one unit, each with start conditions that refer to earlier
  steps (`done(1)`, `active(2)`) or to belief facts (`at(squad-2, release line)`), plus the **assumptions** the plan
  rests on (believed, not observed). This is a new format; it is logged with the plan so a replay can show it.
  Because a condition can only name an earlier step, a plan cannot form a cycle. A step can still wait for ever (a
  belief fact that never becomes true, or an earlier step that never finishes), so every step has a time limit, a
  doctrine value: a step that has not started or finished by then counts as failed.
- **Execution monitor.** Gives each step to the order path when its conditions hold, and watches the assumptions, the
  results of the orders it gave and the steps' time limits.
- **Replanning.** A plan stands until a trigger: a new mission, an order refused (section 5), a step failed or timed
  out, a subordinate squad halted (under P5 the main trigger), a reflex ended, an assumption broken, or a periodic
  check. No plan is swapped for another without a trigger. The target is local repair: the lowest broken part is
  planned again, then its parent, and a failed root is reported upward. The first version may plan again from the root,
  and a unit whose order is the same in the new plan carries on without a new order. The plan keeps its decomposition
  tree from the start, so the change to local repair does not change the plan format. The backlog item for replanning
  decides when.
- **Event log.** A `PlanChosen` event records the chosen and rejected methods, the failed preconditions and the node
  count, so a replay shows why a leader did what it did. It is a new event type under ADR 0014. A periodic check that
  picks the same plan again logs no new event.

### 3. Determinism (ADR 0005)
- Methods in written order, bindings by score and then id; no hash-order iteration anywhere.
- The search budget is counted in **nodes** (method decompositions) per tick, never in clock time. A search that runs
  out of budget is paused with its own stack and goes on in the next tick from the same place, so a plan does not
  depend on how the search was split over ticks. That holds only if the planning state is fixed when the search
  starts; this is still open (Q7). A depth limit stops recursive methods.
- The **planning delay** (how long a leader of that level takes to plan and give orders) is simulated time, a doctrine
  value. It is also what gives the search room over several ticks.
- With several planning leaders, the budget goes round them in id order; a leader whose unit is under fire goes first.
  Whether the budget is shared or per leader is open (Q8).
- The planner draws no random numbers. If it ever needs one, it draws from its leader's stream with a purpose of its
  own, as ADR 0018 says for group decisions.
- **Planner state is the leader's own state** (ADR 0017 section 1, ADR 0019): the current plan, a paused search with
  its stack and undo log, and the monitor's progress live on the leader and are part of the state hash
  (`ComputeStateHash`). Planner code lives in `Twin.Sim.Decisions` and reads only `IAgentView`, under the ADR 0019
  architecture test; it returns orders and its new state, and changes nothing else.
- Regression test: the same scenario and seed give the same sequence of `PlanChosen` events.

### 4. Where it runs (ADR 0013)
The planning step runs after perception, so it reads this tick's belief. Its orders go through `Simulation.Issue` and
take effect at the start of the next tick in `OrderSystem`, like every order today. Its place in the ADR 0013 table is
set by the backlog item that adds it, with the table and `SystemOrderTests` changed in the same pull request.

### 5. ADR 0017's open points
- **Open point 1, an explicit arbitration layer: the reflex/planner split.** Reflexes keep the priority rules of the
  ADR 0017 table in the systems, where they are pinned by tests. A leader's own initiative moves into its plan; between
  a plan and a reflex the order path is the only meeting point, so every rule in that table that says how an order
  meets a reflex or a squad leader's own decision applies to planned orders unchanged. No behaviour tree or central
  priority list is added. The table in ADR 0017 section 3 stays the overview and is updated as today.
- **Open point 2, the leader as one component: one interface.** A leader is one interface: it reads its `IAgentView`
  and the results of its earlier orders, and returns orders. Implementations: the planner, a scripted leader (today's
  `ScriptedLeader` grows into one) and a person (orders from outside the simulation). The platoon leader is built
  behind this interface from the start. Today's squad rules are the exception: they act on the squad directly, not
  through orders, so they stay in the systems until a backlog item moves a decision behind the interface, as a refactor
  with its scenario tests unchanged.
- **Open point 9, orders from a planner during a drill: a planner waits for the drill.** The execution monitor gives no
  order while a drill under fire is still before `ReturningFire` (aimed fire from where it lies) in any unit the order
  will reach: the squad leader it is given to and the members it passes the order on to, so no member is pulled out of
  its move to cover. That is later
  than `IsAwaitingOrders`, which is set at the contact report, before cover: the planner lets the fighter reach cover or
  a firing position before it moves it again. The step waits, and "reflex ended" is one of the replanning triggers. The
  short drill on a bound under fire or while coming level (P1) is ended by `FiringPositionSystem` in the tick its snap
  shots end; the step waits for that end. Not every drill is known to reach `ReturningFire` (a pinned fighter, for
  example), so the wait has a time limit, a doctrine value; after it the step counts as failed, which is a trigger.
  The orders P2 already lets through without ending a drill (`SetPosture`,
  `SetSquadPosture`, `DirectSquadFire`, `SquadCeaseFire`, and a `Rejoin` by a member that already follows) may still be
  given. Orders from a person or a scenario file keep P2 as it is: a person may still cut a drill short.
- **Open point 10, refused orders: refusal is a result, with a reason.** Besides the throwing `Simulation.Issue`, which
  stays for people, scenario files and tests, the order path offers a call that returns the refusal: a reason from a
  closed set (unknown unit, out of action, off the map, not a squad leader, ...) and a text. Only this returning call
  logs the refusal as an event; the throwing `Simulation.Issue` logs nothing new, so existing runs with a rejected
  order keep their event logs. The planner treats a refusal as a trigger: the precondition that failed becomes a fact
  in its planning state (not in its belief, which only perception writes, ADR 0019), and it plans again. Orders that
  fail later, while running (a route that turns out to be blocked), report back the same way; which ones do is decided
  in the backlog item that needs it.
- **Open point 8 is not decided here.** The hybrid depends on the principle that the platoon leader's orders stand over
  the squad leader's own ideas; in the hybrid, the platoon planner gives those orders. The product owner must confirm
  the principle before this ADR and ADR 0017 can be accepted.

### 6. Order of work
Each step is a backlog item with spec tests first:
1. **No behaviour change:** the leader interface; the refusal result and its event (open point 10).
2. **The engine alone:** planning state with an undo log, the search with node budget and pause, the decomposition
   tree. Tested in `tests/Twin.Sim.Tests` without the simulation: hand-built states give the expected steps,
   backtracking included, and budgets of 1, 10 and unlimited give the same plan.
3. **The platoon leader with one mission**, `attack(E)` with a few methods (for example left flank, right flank,
   frontal), the terrain queries it needs, the execution monitor and the drill rule (open point 9). Scenario tests
   assert the outcome and the `PlanChosen` sequence, not single ticks.
4. **Replanning** after a refused order, a failed or timed-out step, a halted squad, a broken assumption and an ended
   reflex; from the root first, local repair when this item decides (section 2).
5. More missions, one backlog item each. Every method gets one test where it is chosen and one where it is rejected for
   the right reason. Method thresholds are doctrine values marked **[PROPOSAL]** until a military expert has checked
   them.

## Alternatives considered
- **Rules only, a platoon leader written as more rules.** No new machinery, and it would work for one or two missions.
  But every mission adds flags and priority entries, plans cannot be seen or replayed as plans, and replanning after a
  failure has to be written by hand for every case. It does not scale to a second and third leader level.
- **A planner for everything, reflexes included.** Rejected in ADR 0017 (Alternatives): the drill's step-by-step tests
  would become outcome tests and the system order would collapse into one decision step. Reflexes do not plan ahead,
  so a planner adds nothing there.
- **Goal-oriented action planning (GOAP) for leaders.** Searches from actions toward a goal state, with no hierarchy:
  doctrine's "how to attack" structure would be lost into action costs, the search space grows with the number of
  squads, and a plan is harder to explain. HTN keeps doctrine as readable methods.
- **Utility AI for leaders.** Scores options by weighted sums: hard to test as a specification (small weight changes
  move many tests) and it plans no sequence of steps across squads.
- **An existing HTN library** (for example Fluid HTN). A useful model, but its determinism is not checked, it does not
  pause a search on a node budget, and the engine is small; the work is in the method library. Our own engine stays
  under our rules (ADR 0005, ADR 0006).
- **Partial-order or cost-based planning now.** Better plans in some cases, but more search and harder to test. The
  totally ordered engine gets parallel steps from per-unit order and start conditions; scoring a few complete plans
  can be added later on the same search.

## Consequences
- Good: missions become reviewable methods, and a replay explains a leader's choice (`PlanChosen`).
- Good: the simulation core does not change shape. Reflexes, the system order, the order path and its validation stay;
  the planner is one more order source above them, and can be swapped for a person or a script behind the leader
  interface.
- Good: natural-language control gets a clear target: words become missions for a planner, or orders and standing
  rules as before (ADR 0017, Consequences).
- Bad: a second way of deciding. Developers must know which side a new behaviour belongs on: a reaction within seconds,
  local to one unit, is a reflex; anything that coordinates subordinates over time is a planner method.
- Bad: plan quality depends on the method library and the terrain service, both new work, and the method thresholds
  need a military expert's review.
- Bad: replanning adds new combinations of plan and reflex. The drill rule (open point 9) and the triggers keep them
  few; each mission's backlog item names the ones it touches, as ADR 0017 open point 5 asks.
- Watch: node budget and binding limits are set from the first working version and measured; if planning shows up in
  profiling, ADR 0016's hotspot rule applies.

## Open questions
- **Q1: methods as code or as data.** C# code first; a data format once the structure has settled.
- **Q2: budget values.** Node budget per tick, depth limit and bindings per method, measured on the first version.
- **Q3: the squad leader on the planner.** Whether, and when, the squad leader's rules move onto the planner; decided
  per backlog item (section 1).
- **Q4: orders that fail while running.** Which running orders report a failure back to their leader, and how
  (section 5).
- **Q5: periodic check interval** for replanning without another trigger, per level, as a doctrine value.
- **Q6: the platoon leader's picture.** What a leader knows of its subordinates and of the enemy they see, before a
  report chain exists (backlog 0015 B4), and how the results of its orders reach it. A task of its own in the backlog
  item for the platoon leader.
- **Q7: the input of a paused search.** Is the planning state fixed when the search starts? What happens when a trigger
  arrives while a search is paused: restart, or finish and then check?
- **Q8: scaling to many leaders.**
  - The lowest planning level as a scenario setting: below it leaders run rules, at and above it they plan (a
    battalion scenario may plan down to platoon only).
  - A subordinate whose order did not change does not plan again when its leader does, so one trigger at the top does
    not become a search in every unit below.
  - One shared node budget, or a budget per leader.

## Sources
- Champandard, Verweij, Straatman (2009), *Killzone 2 Multiplayer Bots*: reflexes plus HTN at squad and individual
  level.
- Gorniak, Davis (2007), *SquadSmart*: a squad's shared HTN plan, synchronisation, search spread over frames.
- van der Sterren (2013), *Hierarchical Plan-Space Planning for Multi-unit Combat Maneuvers*, Game AI Pro: company-level
  planning, task durations and predecessors.
- Menif, Guettier, Cazenave (2013), *Planning and Execution Control Architecture for Infantry Serious Gaming*: planning
  separate from execution control, replanning triggers.
