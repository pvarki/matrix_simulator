# 0024. The platoon leader's picture (reports from squads)

**Status:** draft, 2026-12-17. ADR 0020 open question Q6, a task of its own in ADR 0020 step 3. Can run in parallel
with step 2, the planner engine (backlog 0023, Hugo), which leaves the leader's picture out on purpose. Builds the
platoon leader as a fighter on the map; Oskari details its movement later (pm#111).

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
- **Reports go by radio, with a fixed delay** (a doctrine value). In this version the radio always works. Radio range,
  moving a radio, radio silence and a runner when the radio fails are a follow-up (pm#113).
- **The picture is a summary of the squad leaders' beliefs,** plus what the platoon leader sees itself. A report passes
  on what its squad leader believes, word for word, as a relay in 0015 B4. The radio adds no error of its own.
- **Two kinds of message.** Short **advance reports** (ennakkoilmoitus) go at once, one per cause: contact, a strong
  enemy, a casualty, a halt. **Situation reports** (tilanneilmoitus, the six parts) bundle the state at set moments:
  after a fight, when the squad is ready in defence, when it reaches its objective.
- **Every report carries the squad's position** (its leader's own).
- **Read through a leader view of its own** (`ILeaderView`, extending `IAgentView`, ADR 0019). A fighter's view does not
  change. Agree its shape with Hugo before the spec, so the planner (backlog 0023, ADR 0020 step 3) can read it.

## Acceptance criteria (draft, for the spec review)
Setup: a platoon of a platoon leader, holding a place behind, and two squads on one side.

- **R1 Starting.** When a squad leader takes up an order from the platoon leader, it reports that it starts. The report
  reaches the platoon leader one radio delay after it is sent.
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
  enemy contact, own state, ammunition colour, able or not) with the time of each report, and the enemies it was told
  of. Its decisions read this through `ILeaderView`, and nothing else.
- **R8 Truth stays apart.** The platoon leader learns nothing that its squad leaders have not reported and it has not
  seen itself: an enemy only a squad sees, and has not reported yet, is not in the picture.
- **R9 Log.** Sending and receiving a report are events (ADR 0014: new event types, no version bump; one golden line
  each). A replay shows what the platoon leader knew and when.
- Determinism: reports in a tick are sent and received in a fixed order (squad id, then report kind).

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

## Open questions
- **Q1 Thresholds** **[PROPOSAL]**: an enemy that moved 50 m is a new report to the platoon leader (inside the squad it
  is 10 m); the radio delay. Doctrine gives the ammunition colours but no movement threshold.
- **Q2 The battle management system.** Doctrine has the platoon's positions sent automatically at set intervals. Leave
  it out for now, or report positions on a timer?
