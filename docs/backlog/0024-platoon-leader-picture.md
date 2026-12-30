# 0024. The platoon leader's picture (reports from squads)

**Status:** reviewed on PR #121; the leader view's types are built, nothing fills them yet (2026-12-30); the squads' reports about
the start and end of an order are built (2026-12-31).
ADR 0020 open question Q6, a task of its own in ADR 0020 step 3. The planner engine (backlog 0023, merged in #120)
leaves the leader's picture out on purpose. Builds the platoon leader as a fighter on the map; Oskari details its
movement later (pm#111).

## Story
As the platoon leader (JJ), I know what my squads are doing and what they see, from their reports, so I can decide
what to order next. Today a squad's leader (RJ) knows this, but nothing reaches the platoon leader: it is only in the
event log.

## What exists (on `main`, 2026-12-17)
- The platoon leader is only `ScriptedLeader` in `SimulationConfig`: no id, no position, no belief. It answers some
  requests after a fixed delay (crossing a boundary, an exposed bound, a repeated order).
- Reports inside a squad are spoken (`SpotReported`, `SpotReceived`, within voice range, relayed to the leader).
  Backlog 0015 B4 (PR #104) adds report error where a sighting is first put into words; a relay passes a report on
  word for word.
- The squad leader already has: the enemy estimate (`EnemyEstimateChanged`: fighters, heavy machine gun), the end of
  an advance with its reason (`AdvanceEnded`), `SquadHalted`/`SquadResumed`, `SquadCannotMoveReported`. Casualties are
  logged per unit (`CasualtyOccurred`), and rounds left are a unit property, not an event.
- `IAgentView` (ADR 0019) has nothing about subordinates. ADR 0019 plans "for a leader, its subordinate units, with
  their state as reported".

## Doctrine
Sources: Maavoimat, *Jääkärijoukkueen ja -ryhmän käsikirja* (2018), pp. 23, 28–29, 57, 81–90, 107, 128–129;
Pääesikunta, *Johtajan käsikirja* (2022), pp. 84–86, 90, 99–107. In short:
- The platoon leader builds its picture from its own observations, the squad leaders' reports and the battle management
  system. Once fighting starts, the picture rests above all on the reports.
- A leader reports at once and on its own initiative. The most urgent matters come first: contact, the enemy,
  casualties, critical needs. A fast report that says what is known and what is estimated beats a late, certain one.
- A report keeps observed facts apart from estimates, and names an estimate as one.
- The situation report (tilanneilmoitus) has six parts: 1 position; 2 the enemy (combat contact, reconnaissance
  contact or none; its number, kind and action); 3 own action (deployed, moving, attacking, breaking contact); 4 own
  state (fit to fight, wounded, killed); 5 weapons and ammunition as a colour (green over 80 %, yellow over 50 %, red
  over 10 %, black under 10 % of the standard load); 6 whether the unit can carry out its task.
- Squad leaders report: the enemy when the first squad meets it; that the squad cannot destroy the enemy it met
  (it holds level and reports); that the squad is ready, once deployed for defence or to repel; a situation report
  once the objective is reached and at the assembly point; a wounding, first in the squad's casualty care. The leader
  also asks for reports on the stages of a task: goals reached, obstacles, delays, surprises.
- A report goes by radio; when the radio fails, by runner.

## Decisions (developer, 2026-12-17)
- **The platoon leader is a fighter on the map,** built in this item. For now it holds a place behind the squads, given
  by the scenario. Oskari details its movement later (pm#111). No headquarters group, no takeover yet.
- **The platoon is the platoon leader and its squads:** a platoon definition in the scenario kit
  (`Scenario.ForPlatoon().WithPlatoonLeader(...).WithSquad(...)`) and in the scenario file. `ScriptedLeader` keeps
  answering requests as today.
- **Reports go over the platoon radio net** (backlog 0027): one speaker at a time, a time on the air per kind of
  message. In this version the radio always works. Radio range, moving a radio, radio silence and a runner when the
  radio fails are a follow-up (pm#113).
- **The picture is a summary of the squad leaders' beliefs,** plus what the platoon leader sees itself. A report passes
  on what its squad leader believes, word for word, as a relay in 0015 B4. The radio adds no error of its own.
- **Two kinds of message.** Short **advance reports** (ennakkoilmoitus) go at once, one per cause: contact, a strong
  enemy, a casualty, a halt. **Situation reports** (tilanneilmoitus, the six parts) bundle the state at set moments:
  after a fight, when the squad is ready in defence, when it reaches its objective.
- **Every report carries the squad's position** (its leader's own).
- **An enemy that moved 50 m** is a new report to the platoon leader **[PROPOSAL]** (inside the squad it is 10 m).
- **No battle management system yet** (there is none in the simulation). Build the picture so that one can be added
  simply: a report is one way of updating the picture; the system's automatic position reports at set intervals would
  be another source, feeding the same per-squad state.
- **Read through a leader view of its own** (`ILeaderView`, extending `IAgentView`, ADR 0019). A fighter's view does not
  change. Agree its shape with Hugo before the spec, so the planner (backlog 0023, ADR 0020 step 3) can read it.

## Acceptance criteria (draft, for the spec review)
Setup: a platoon of a platoon leader, holding a place behind, and two squads on one side.

- **R1 Starting.** When a squad leader takes up an order from the platoon leader, it reports that it starts. The report
  reaches the platoon leader when its time on the net ends (0027).
- **R2 Contact and the enemy (advance report).** When a squad meets an enemy, its leader reports contact and the enemy
  as it believes it. Later it reports a new enemy, an enemy that moved more than a threshold, and a changed estimate
  (fighters, heavy machine gun, strong or weak). The platoon leader's belief gets each enemy as reported: position and
  radius as the squad leader believes them, source `Reported`.
- **R3 Cannot destroy, halted, cannot move (advance report).** The squad leader reports when the squad halts or resumes,
  when it holds level because the enemy is too strong, and when it cannot move.
- **R4 Casualty (advance report).** The squad leader reports a wounded or killed fighter at once.
- **R5 Situation report.** After a fight, when the squad is ready in defence, and when it reaches its objective or ends
  its task (`AdvanceEnded` with its reason), the squad leader sends the six parts: position, the enemy (contact kind,
  number, kind, action), own action, own state (fit, wounded, killed), the ammunition colour, and whether it can carry
  out its task. An estimate is marked as one.
- **R6 Ammunition.** The ammunition colour follows the doctrine thresholds (80, 50, 10 % of the standard load). A squad
  whose colour drops reports it in an advance report.
- **R7 The picture.** The platoon leader holds, per squad, the latest reported state (task and its stage, position,
  enemy contact, own state, ammunition colour, able or not) with the time each part was said and the time the report
  arrived, and the enemies it was told of. A squad that goes silent keeps its last state. Its decisions read this through `ILeaderView`, and nothing else.
- **R8 Truth stays apart.** The platoon leader learns nothing that its squad leaders have not reported and it has not
  seen itself: an enemy only a squad sees, and has not reported yet, is not in the picture.
- **R9 Log.** Sending and receiving a report are events (ADR 0014: new event types, no version bump; one golden line
  each). A replay shows what the platoon leader knew and when.
- Determinism: reports in a tick are sent and received in a fixed order (squad id, then report kind).

## The leader view (agreed with Hugo on PR #120, 2026-12-17)
What the planner needs, read from backlog 0023 (PR #120, 2026-12-17):
- The engine reads no view. It takes a `PlanningState`: a set of facts, each a name and arguments, such as
  `covered-route(right)`, and tasks with squad ids as arguments (`support(s1)`, `move(s2, right)`). ADR 0020 step 3
  adds a situation estimate that turns the leader's view into these facts. So the view must hold what such facts are
  made of, as plain values.
- The execution monitor needs to know when a step has started or is done (`StepCondition.Done`, `Active`), and the
  triggers for replanning include a halted squad and a failed step (ADR 0020 section 2).
- Code under `src/Twin.Sim/Decisions/` may not name `Unit`, `Squad`, `Simulation` or `EventLog` (the belief boundary
  test, whole words). `SquadId`, `Squads` and `SquadReport` are fine; a type named `Squad` is not.

In `Twin.Sim.Decisions`:
- `ILeaderView : IAgentView`. The inherited `Contacts` already hold the enemies the platoon leader was told of (source
  `Reported`) and those it sees itself, ordered by contact id.
- `IReadOnlyList<SquadReport> Squads`, ordered by squad id: per squad, the latest reported state. Every squad of the
  platoon is there; one that has not reported yet has the stage `NoReport`, so it is never missing.
- `SquadReport`: `SquadId`, `LeaderId`, `Position` and `PositionAt` (time), `OrderId` and `Task` (the order's type
  name), `Stage` (`NoReport`, `Starting`, `Underway`, `Done` with its reason,
  `Interrupted` with its reason, `Halted`, `HoldsLevel`, `CannotMove`)
  with `StageAt`, `Contact` (`None`, `Reconnaissance`, `Combat`), the enemy estimate (fighters, heavy machine gun,
  strong or weak; marked as an estimate; it names the ids of the contacts in `Contacts` it is about), own state (fit,
  wounded, killed), the ammunition colour, `CanCarryOut` (an estimate), and `ReportedAt`.
- `LastEnded` per squad: the last order that ended, with its id, how it ended (the reason) and the two times below: when
  the squad leader said it and when the report reached the platoon leader. A squad that ends one order and starts the
  next before the leader reads the view would otherwise overwrite the `Done`, and the monitor would miss it.
- Each part keeps its own time, so the monitor sees a change (a stage that turned `Done` after a step was given) without
  a list of messages, and a later source, such as a battle management system, can update `Position` alone.
- **Decided (developer, 2026-12-17):**
  - The situation estimate that turns the view into facts belongs to the item for ADR 0020 step 3, not this one: only
    the attack methods know which facts they need.
  - A report names the order it answers by an **order id**, so the monitor can tie "starting" and "done" to a plan step,
    and tell the "done" of an old order from a new one. Orders have no id today; the spec decides how one is given.
  - The view holds the **latest state per squad with times**, no list of messages, plus the last ended order. The
    history is in the event log.
- **Agreed with Hugo (PR #120, 2026-12-17):**
  - An order id is enough for the monitor: it keeps the table from order id to plan step; the engine knows only step
    numbers.
  - The `Starting` report carries the order id, since the monitor reads "active" from it.
  - An order rejected when it arrives also reaches the platoon leader with its id and reason (0025).
  - The view → facts step is one function that both the planner and the monitor use, since start conditions can wait
    for a fact. It belongs to step 3 (0026).
- **Agreed with Hugo (PR #121, 2026-12-19):**
  - **Two times.** Each part's time (`PositionAt`, `StageAt`) is when the squad leader said it, so it tells how old
    the state is. `ReportedAt` is when the report reached the platoon leader. On the net of 0027 a report can wait its
    turn, so the two differ by a varying amount. The monitor needs both: a step's time limit runs on what the leader
    knows (`ReportedAt`), an assumption's age on when it was true (the part's own time).
  - **A squad that goes silent.** The view does not mark it. In 0027 task 1 a message is lost only when its sender
    falls, and then no later report comes either: the picture keeps that squad's last stage. The monitor sees the
    silence from the age of `ReportedAt` and the step's time limit. So R7's "latest reported state" is not always
    current; how old it is, is in its times.
  - **A report the platoon leader misses.** With 0027 task 2 (range, terrain, jamming) a report can be lost while its
    sender lives, and the sender does not learn of it. The picture catches up from the squad's next report; nothing is
    sent again. The spec tests of this item stay within reach. Whether reports and orders need an acknowledgement is
    decided only if a scenario shows a lost one doing real harm; it would belong to pm#113.
- **Built first, on its own (2026-12-30).** The types alone, so that backlog 0026 can start its situation estimate from a
  hand-made view. The spec is `LeaderViewTests` (`tests/Twin.Architecture.Tests`). It settles what was left open here
  **[PROPOSAL, for the test review]**:
  - An order id is an `int`, a counter as a radio message's id is (0027). 0025 decides who gives it.
  - Each of the six parts has its own time: `PositionAt`, `EnemyAt` (contact and estimate together), `StageAt`,
    `StrengthAt`, `AmmunitionAt`, `CanCarryOutAt`. A part not reported yet is null.
  - `OrderEnd` says how an order ended: the reasons of `AdvanceEndReason`, and `Arrived` for a movement order.
  - An order that was rejected or lapsed (0025) is not in the view yet: the squad never took it up, so it is not a
    `LastEnded`. 0025 adds its place when it builds the refusal.
- **Decided for the reports (developer, 2026-12-30):**
  - A squad that is ready in defence (R5, `DefendArea`) reports `Done` with `ObjectiveHeld`.
  - A squad that breaks off its order before finishing it, such as a strike stopped because the enemy is too strong,
    reports a stage of its own, `Interrupted`. `LastEnded` has the reason (`EnemyStrong`). So `Done` means that the squad
    finished the order, and `HoldsLevel` that the order still stands.
- **`LeaderId` can be out of date (developer, 2026-12-30).** It is the squad leader the platoon leader last knew of. After
  a takeover nobody has reported it still names the fallen leader (R8). So the planner and the monitor (0026) address an
  order to `SquadId`, as `PlatoonOrder` does (0025), never to `LeaderId`.
- **Built second: what a squad reports about an order (2026-12-31).** R1, and of R5 when the report on an order's end is
  sent and how the order ended. The spec is `PlatoonOrderReportTests` and `PlatoonOrderReportInContactTests`
  (`tests/Twin.Scenarios.Tests/PlatoonOrders`), with edge cases in `PlatoonOrderReportEdgeTests`; the code is
  `SquadOrderReports`. It needs no platoon: the report goes to the net the squad is on.
  - Decided (developer, 2026-12-31):
    - **Every platoon order is reported as `Starting`,** when it takes effect. An order that waits at the squad, or never
      takes effect, is not. The end is reported only of a task to finish: a movement, an attack, a defence, breaking contact.
    - **A movement order is `Done` when the whole squad has arrived:** its leader is there and every able member stands still.
    - **An order the platoon leader replaces has no report of its own;** the start of the newer one says it. If a person
      replaces it, the squad reports `Interrupted` with `NewOrder`.
  - Settled in the test review (developer, 2026-12-31):
    - A movement order the leader left to strike on its own is `Interrupted` when the strike ends, with the strike's reason,
      also when the enemy was defeated: the squad then holds short of its destination and waits (0006, AW4).
    - A squad that halts on an enemy has not ended its order: it is `Done` once it has gone on and arrived.
    - Breaking contact is `Done` when the contact is broken, not at the rally point.
    - The start goes as an advance report, the end as a situation report. It carries the leader's position, the order's type
      and the time it was said. The six parts come later.
  - **[PROPOSAL, chosen while building]**
    - A defence that stops at assault distance, short of its place, is `Interrupted`; an objective order that does is `Done`.
    - A reconnaissance the leader broke off to break contact is `Interrupted` with `ContactBroken`.
    - Breaking contact that ends at the rally point still in contact (0006, BC3b) is `Interrupted` with `ObjectiveHeld`.
    - Only a newer mission of the platoon leader's replaces an order without a report. Any other order that ends it counts as
      `Interrupted` with `NewOrder`, also the platoon leader's own: `ResumeMovement` while the squad advances by bounds, or
      `FireAt` to its leader.
    - A report nobody in the squad has a working radio for is logged but not sent, and not said again later.
  - Open:
    - A movement order taken up again with `ResumeMovement` after it was reported `Interrupted`: its arrival is not reported.
    - These have no end to report while they last, so the platoon leader hears only the start: a defence of an area while the
      leader knows of an enemy before the squad is ready; a leader that finds no way through its corridor; a movement held for
      a pinned or fallen member; a successor that never heard the order and gets no answer. The situation report (R2, R4)
      should tell of them.
  - New event: `OrderReported`.
- Facts the situation estimate could make of it, for example: `squad(s1)`, `stage(s1, done)`, `halted(s1)`,
  `contact(s1, combat)`, `ammo(s1, red)`, `unable(s1)`, `enemy(E1)`, `strong(E1)`.

## Out of scope
- The platoon leader acting on its picture: ADR 0020 step 3 (the planner) and step 4 (replanning).
- Radio failure and the runner: the follow-up below.
- Reports from the platoon leader up the chain (to the company commander), and supply reports (the deputy's).
- A platoon headquarters group (deputy, runners) and taking over when the platoon leader falls.

## Follow-up (pm#113)
- Radio range: distance and terrain.
- Moving a radio to another fighter: takes time, depending on the radio.
- Radio silence.
- When the radio does not work, a runner: the squad leader sends one fighter on foot to the platoon leader. The runner
  leaves the squad for the trip and comes back; the delay is the walk.
