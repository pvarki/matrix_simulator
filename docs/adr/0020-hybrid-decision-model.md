# 0020. Decision model: reflex rules for fighters, an HTN planner for leaders

- Status: Proposed (until the team has reviewed it). The principle of
  [0017](0017-behaviour-model-and-interrupt-priority.md) section 2 is decided (its open point 8).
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
person or a scenario file. The simulation sees a planning leader as one more source of orders. No new order path
and no back door into unit or squad state. A new squad order is added like any other: an `Order` record validated in
`OrderValidator`, with its own backlog item and scenario tests (backlog 0025). A platoon leader's order goes over the
radio net first (`Simulation.TrySendOrder`, 0025); on arrival it takes this same path.

The first planner is the **platoon leader**, a level that does not exist yet, so the first step changes no existing
behaviour. The squad leader's decisions stay the rules they are today; they count as one fixed plan, and move onto
the planner method by method, each with its own backlog item, only if a ticket asks for a squad behaviour the rules
cannot express well. The same engine serves every level, with a method library per level.

"No behaviour change" does not mean that the plan always wins. A halted squad still decides on its own after its
reaction time (P5). If the platoon leader's planning delay is longer, the squad acts first and the plan meets a squad
that is already acting; if it is shorter, the planned order calls off the squad's own decision (P6). Both are today's
rules, unchanged.

**Decided (development team, 2026-12-19): a squad under a platoon mission does not strike on its own.** While a squad
carries out an order from its platoon leader's plan, its leader halts and reports on contact as today, but does not
make the strike decision itself: that is the platoon leader's. This is a behaviour change (P5 and the decision table
"On a new enemy"), so it has a backlog item of its own (0028) in step 4 (section 6), with scenario tests, and ADR
0017's table changes in the same pull request. That item also says what counts as the squad's own strike (an order
such as `Attack` prescribes one), whether P9 stays, and what a squad does when no order comes. Until it is built the
paragraph above holds. A squad with no planning platoon leader keeps today's rules.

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
- **Replanning.** A plan stands until a trigger: a new mission, an order rejected (section 5), a step failed or timed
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
- **Every search runs from the root to the end within one tick** (Q7, decided: developer, 2026-12-17). Nothing of a
  search is kept between ticks: no paused search, no stack, no undo log. The planning state is built from that tick's
  belief, so it is fixed for the whole search by construction. A **node limit** (method decompositions, never clock
  time) caps a search; one that hits it fails, and that counts as a failed root. A depth limit stops recursive
  methods. Why not pause a search over ticks:
  - **Less state.** A paused search keeps its stack, undo log and planning state on the leader, all in the state hash
    and in a saved run; a search that ends in its tick leaves only the plan.
  - **No stale input.** A paused search either plans on old belief or needs a rule for belief that changed under it.
    Here a search always plans on the belief of the tick it runs in.
  - **No lost work worth keeping.** A platoon mission is a search of tens to a few hundred nodes; doing it again from
    the root costs less than storing and hashing a paused one. It would not hold for a search far larger than the node
    limit of one tick, which this design rules out (it fails instead).
  - **Simpler tests.** A plan cannot depend on how a search was split over ticks, because it never is.
- The **planning delay** (how long a leader of that level takes to plan and give orders) is simulated time, a doctrine
  value. The search runs in the tick the delay ends, so it reads the latest belief, and a trigger that arrives during
  the delay needs no rule of its own.
- Leaders whose delay ends in the same tick plan in id order. Whether the node limit is per leader or shared in a tick
  is open (Q8).
- The planner draws no random numbers. Decided (development team, 2026-12-19): a leader's choice always has a reason,
  so it is not drawn at random. Choices that are equally good are the one case still open (Q9). If the planner ever
  needs a random number, it draws from its leader's stream with a purpose of its own, as ADR 0018 says for group
  decisions.
- **Planner state is the leader's own state** (ADR 0017 section 1, ADR 0019): the current plan with its decomposition
  tree, the planning delay still to run, and the monitor's progress live on the leader and are part of the state hash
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
  meets a reflex or a squad leader's own decision applies to planned orders unchanged (the one planned exception is
  the squad's own strike under a platoon mission, section 1). No behaviour tree or central
  priority list is added. The table in ADR 0017 section 3 stays the overview and is updated as today.
- **Open point 2, the leader as one component: one interface.** A leader is one interface: it reads its `IAgentView`
  and the results of its earlier orders, and returns orders. Implementations: the planner, a scripted leader (today's
  `ScriptedLeader` grows into one) and a person (orders from outside the simulation). The platoon leader is built
  behind this interface from the start. Today's squad rules are the exception: they act on the squad directly, not
  through orders, so they stay in the systems until a backlog item moves a decision behind the interface, as a refactor
  with its scenario tests unchanged.
- **Open point 9, orders from a planner during a drill: the order waits at the squad** (developer, 2026-12-29, as Hugo
  proposed on PR #126).
  - The execution monitor gives a step's order when the step's start conditions hold. It cannot wait for the drill
    itself: it reads only belief (ADR 0019), and the platoon leader's view has no drill stage.
  - The order path holds the order when it reaches the squad, while a drill under fire is still before `ReturningFire`
    (aimed fire from where it lies) in any unit the order will reach: the squad leader it is given to and the members it
    passes the order on to. So no member is pulled out of its move to cover. That is later than `IsAwaitingOrders`,
    which is set at the contact report, before cover: the fighter reaches cover or a firing position before it is moved
    again. The short drill on a bound under fire or while coming level (P1) is ended by `FiringPositionSystem` in the
    tick its snap shots end; the order waits for that end.
  - Not every drill is known to reach `ReturningFire` (a pinned fighter, for example), so the wait has a time limit, a
    doctrine value. After it the order lapses, and the platoon leader is told with the order's id and a reason, the way
    a rejected order returns (open point 10). The step then counts as failed, which is a replanning trigger.
  - A new mission order (or `Stop`) from the platoon leader to the same squad replaces a waiting mission order, so a
    waiting order cannot go stale. A posture or formation command does not (2026-12-30, Hugo, PR #123).
    `ResumeMovement` replaces one that is not a movement, and a mission order or `ResumeMovement` that arrives late does not
    override a newer mission (2026-12-30, Hugo, PRs #175 and #130; details in backlog 0025).
  - The order waits at the squad, so it passes to the successor if the squad leader falls. A mission order or
    `ResumeMovement` from a person or a scenario file cancels it, and the platoon leader is told that it lapsed
    (2026-12-30, Hugo, PR #123; `ResumeMovement`: PR #169).
  - The first version holds every planner order, also those P2 lets through without ending a drill (`SetPosture`,
    `SetSquadPosture`, `DirectSquadFire`, `SquadCeaseFire`, and a `Rejoin` by a member that already follows).
  - Orders from a person or a scenario file keep P2 as it is: a person may still cut a drill short. So the order path
    has to know who sent an order. The mechanism is backlog 0025's.
- **Open point 10, rejected orders: a rejection is a result, with a reason.** Besides the throwing `Simulation.Issue`,
  which stays for people, scenario files and tests, the order path offers a call that returns the rejection: a reason
  from a closed set (unknown unit, out of action, off the map, not a squad leader, ...) and a text. When an order is
  given, only this returning call logs a rejection as an event; the throwing `Simulation.Issue` logs nothing new, so
  existing runs with a rejected order keep their event logs. (The one exception, an accepted order dropped before it
  takes effect, is below; it cannot happen today.) The planner treats a rejection as a trigger: the precondition that
  failed becomes a fact in its planning state (not in its belief, which only perception writes, ADR 0019), and it
  plans again. Orders that fail later, while running (a route that turns out to be blocked), report back the same way;
  which ones do is decided in the backlog item that needs it. Built in step 1 (`Simulation.TryIssue`, `OrderRejected`):
  - The event names the order by its type (`MoveTo`), not by the record's text, which depends on the culture and on
    property names. Renaming an order record therefore changes the log format (ADR 0014). An order's parameters can
    follow later as fields of their own.
  - `Simulation.Issue` throws with the same reason (`OrderRejectedException.Reason`).
  - An accepted order whose unit goes out of action before it takes effect is dropped and logged as rejected, whichever
    call gave it. Today this is only a guard and never happens: units go out of action only in the fire system, after
    `OrderSystem`, and orders are given between ticks, so existing event logs do not change. An order that takes time
    to arrive (backlog 0025) is validated on arrival, at the end of a tick, so it is still only a guard.
  - The two limits of the defence position search (area side, distance) are invalid values for now. They guard the
    search's cost and are not military reasons; dropping the distance limit, and letting the platoon leader bound the
    area, are follow-ups.
- **Open point 8, who set the principle: the development team** (2026-12-19, recorded in ADR 0017). The hybrid depends
  on the principle that the platoon leader's orders stand over the squad leader's own ideas; in the hybrid, the platoon
  planner gives those orders.

### 6. Order of work
Each step is a backlog item with spec tests first:
1. **No behaviour change:** the leader interface; the rejection result and its event (open point 10).
2. **The engine alone:** planning state with an undo log for backtracking within the search, the search from the root
   with a node limit, the decomposition tree. Tested in `tests/Twin.Sim.Tests` without the simulation: hand-built
   states give the expected steps, backtracking included, the same state always gives the same plan, and a search that
   hits the node limit fails.
3. **The platoon leader with one mission**, `attack(E)` with a few methods (for example left flank, right flank,
   frontal), the terrain queries it needs, the execution monitor and the drill rule (open point 9). Scenario tests
   assert the outcome and the `PlanChosen` sequence, not single ticks. This step **reviews again** the leader
   interface from step 1 now that a real leader uses it, and changes it if the platoon leader needs something else; the
   platoon leader's picture (Q6) is a task of its own here.
4. **Replanning** after a rejected order, a failed or timed-out step, a halted squad, a broken assumption and an ended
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
- **A search paused over ticks** (a node budget per tick, the search going on in the next tick from where it stopped,
  as in SquadSmart). Spreads the work, but keeps a stack, an undo log and a planning state on every leader in the
  state hash, and needs a rule for belief that changes under a paused search. Our searches are small enough to finish
  in one tick (section 3).
- **An existing HTN library** (for example Fluid HTN). A useful model, but its determinism is not checked, it has no
  node limit of the kind section 3 needs, and the engine is small; the work is in the method library. Our own engine
  stays under our rules (ADR 0005, ADR 0006).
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
- Watch: the node limit and binding limits are set from the first working version and measured; if planning shows up
  in profiling, ADR 0016's hotspot rule applies. A search that runs in one tick puts its whole cost in that tick; if
  many leaders plan at once, Q8 decides how that is spread.

## Open questions
- **Q1: methods as code or as data.** C# code first; a data format once the structure has settled.
- **Q2: limit values.** Node limit per search, depth limit and bindings per method, measured on the first version.
- **Q3: the squad leader on the planner.** Whether, and when, the squad leader's rules move onto the planner; decided
  per backlog item (section 1).
- **Q4: orders that fail while running.** Which running orders report a failure back to their leader, and how
  (section 5).
- **Q5: periodic check interval** for replanning without another trigger, per level, as a doctrine value.
- **Q6: the platoon leader's picture.** What a leader knows of its subordinates and of the enemy they see, before a
  report chain exists (backlog 0015 B4), and how the results of its orders reach it. A task of its own in step 3. At
  least these reports from a squad:
  - **starts to carry out** an order, and **done** with it;
  - **the enemy picture changed**: the enemy moved, or its size changed (the estimate, and strong or weak);
  - **what stops it acting**: casualties, ammunition.

  Much of this is already in the squad, but only for its own leader and the event log: `AdvanceEnded` with a reason
  (`ObjectiveHeld`, `ContactBroken` when breaking contact is done, `EnemyDefeated`, `EnemyStrong`, `AssaultDistance`,
  `Order`), `SquadHalted`/`SquadResumed`, `EnemyEstimateChanged` (fighters, heavy machine gun), `CasualtyOccurred` per
  unit and `RoundsLeft` per unit. Missing: a "started" report, a moved enemy as a report of its own, a squad's
  casualty and ammunition state as one report, and a way for any of it to reach the platoon leader.
- **Q7: the input of a search. Decided** (developer, 2026-12-17; section 3): every search runs from the root in one
  tick, on that tick's belief; nothing is paused.
- **Q8: scaling to many leaders.**
  - The lowest planning level as a scenario setting: below it leaders run rules, at and above it they plan (a
    battalion scenario may plan down to platoon only).
  - A subordinate whose order did not change does not plan again when its leader does, so one trigger at the top does
    not become a search in every unit below.
  - A node limit per leader, or one shared by the leaders that plan in the same tick.
- **Q9: choices that are equally good.** Today methods are not compared: they are tried in written order and the first
  that gives a complete plan wins. Bindings with the same score go by id (section 3). Both are fixed, but neither is
  a military reason. To study when the attack methods show a real tie: is there a reasoned way to choose, or is the
  case rare enough to allow a draw from the leader's stream (ADR 0018)? One reasoned way to study: plan with more than
  one method and compare the complete plans by a score (Alternatives, "cost-based planning"); the engine does not do
  this today.

## Sources
- Champandard, Verweij, Straatman (2009), *Killzone 2 Multiplayer Bots*: reflexes plus HTN at squad and individual
  level.
- Gorniak, Davis (2007), *SquadSmart*: a squad's shared HTN plan, synchronisation, search spread over frames.
- van der Sterren (2013), *Hierarchical Plan-Space Planning for Multi-unit Combat Maneuvers*, Game AI Pro: company-level
  planning, task durations and predecessors.
- Menif, Guettier, Cazenave (2013), *Planning and Execution Control Architecture for Infantry Serious Gaming*: planning
  separate from execution control, replanning triggers.
