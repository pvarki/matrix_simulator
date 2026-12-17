# 0023. The platoon leader's picture (reports from squads)

**Status:** draft, 2026-12-17. ADR 0020 open question Q6, a task of its own in ADR 0020 step 3. Can run in parallel
with step 2 (the planner engine): it needs no planner. Depends on the platoon leader as a unit on the map, which
pm#111 builds.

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

## Decisions (developer, 2026-12-17)
- **The platoon leader is a unit on the map.** pm#111 builds it. This item only gives it a picture.
- **Reports go by radio, with a fixed delay** (a doctrine value). In this version the radio always works. Radio range,
  moving a radio, radio silence and a runner when the radio fails are a follow-up (see below).
- **The picture is what the squad leader believes,** passed on word for word, as a relay in 0015 B4. The radio adds no
  error of its own.
- **Four kinds of report** in this version: starting and done, the enemy, casualties and ammunition, halted or cannot
  move.

## Acceptance criteria (draft, for the spec review)
Setup: a platoon of a platoon leader and two squads on one side.

- **R1 Starting.** When a squad leader takes up an order from the platoon leader, it reports that it starts. The report
  reaches the platoon leader one radio delay after it is sent.
- **R2 Done.** When a squad ends its task, it reports done, with the reason (`AdvanceEnded`: objective held, contact
  broken, enemy defeated, enemy strong, ...; a move: arrived).
- **R3 Enemy.** The squad leader reports a new enemy, an enemy that moved, and a changed estimate (fighters, heavy
  machine gun, strong or weak). The platoon leader's belief gets the enemy as the squad leader believes it: position
  and radius as reported, source `Reported`.
- **R4 Casualties and ammunition.** The squad leader reports the squad's casualties when they change, and its
  ammunition when it falls past a threshold (doctrine values).
- **R5 Halted or cannot move.** The squad leader reports when the squad halts, resumes, or cannot move.
- **R6 The picture.** The platoon leader holds, per squad, the latest reported state (task and its stage, position,
  casualties, ammunition, halted) with the time of the report. A decision of the platoon leader can read it through
  its view (ADR 0019), and nothing else.
- **R7 Truth stays apart.** The platoon leader learns nothing that its squad leaders have not reported: an enemy only
  the squad sees, but has not reported yet, is not in the platoon leader's picture.
- **R8 Log.** Sending and receiving a report are events (ADR 0014: new event types, no version bump; one golden line
  each). A replay shows what the platoon leader knew and when.
- Determinism: reports in a tick are sent and received in a fixed order (squad id, then report kind).

## Out of scope
- The platoon leader acting on its picture: ADR 0020 step 3 (the planner) and step 4 (replanning).
- Radio failure and the runner: the follow-up below.
- A platoon headquarters group (deputy, runners) and taking over when the platoon leader falls.
- Reports from the platoon leader up the chain.

## Follow-up (pm#113)
- Radio range: distance and terrain.
- Moving a radio to another fighter: takes time, depending on the radio.
- Radio silence.
- When the radio does not work, a runner: the squad leader sends one fighter on foot to the platoon leader. The runner
  leaves the squad for the trip and comes back; the delay is the walk.

## Open questions
- **Q1 Batching.** One report per cause, or a situation report (tilanneilmoitus) that bundles what changed within a
  reaction time? Doctrine?
- **Q2 Position.** Does every report carry the squad's position (the squad leader's own), or only some?
- **Q3 Thresholds.** How far an enemy must move to be a new report to the platoon leader (inside the squad it is
  10 m), and the ammunition thresholds.
- **Q4 The view type.** Does the platoon leader's picture extend `IAgentView`, or get a leader view of its own? Agree
  with whoever builds ADR 0020 step 3, so the planner can read it.
- **Q5 Interface with pm#111.** How the platoon leader unit and its squads are set up (scenario builder, scenario
  file), so both items use the same platoon.
