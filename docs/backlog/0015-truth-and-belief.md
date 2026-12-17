# 0015. Truth and belief: keyed random streams, and agents that decide on what they believe

**Status:** R1 and B1 implemented (PRs #76 and #77, merged 2026-12-12). B2 and B3 implemented (PRs #91 and #102,
merged 2026-12-15). B4 implemented on branch `feature/0015-b4-report-error` (2026-12-14; one draw per sighting, B4.11,
added 2026-12-15); `main` was merged into its branch on 2026-12-17 (Jere took PR #104 over); the review's four problems
(relay loops, corrections reported as moves) were fixed on 2026-12-17; it waits for review. B4 changed SP8 and SP10 (reviewed spec), and AW13 and BC5 now measure from what the leader believes, checked against the
report error, instead of the enemy's true position (Arttu, 2026-12-14). B5 not implemented; drafted 2026-12-08. Fired-upon contacts age and are
forgotten (B3); reported contacts carry the report radius, which grows, but are not forgotten (B4); last-seen contacts
keep their exact position until a later part. An enemy known only from fire received is not news to the squad (no halt, no
squad alert) until the drill reports it, as before B3 (SP10). A contact carries the posture seen only while the enemy is
observed; decisions take an unknown posture at its worst (ADR 0019). The decisions are made in
[ADR 0018](../adr/0018-keyed-random-streams.md) and [ADR 0019](../adr/0019-agents-decide-on-belief.md); this item
splits their work into parts. Each part
starts with spec tests that a person reviews before implementation. Everything marked **[PROPOSAL]** is a starting
value to confirm. Run metadata in the event log is a separate item, not part of this one.

## Story
As a trainer using the twin, I want agents to act on what they have perceived, not on the true positions of enemies,
so that they can be wrong as real soldiers are and the training is not too optimistic. As a developer, I want each
random draw to come from its own stream, so that adding an agent or a draw does not change unrelated outcomes.

## What exists (on `main`, 2026-12-08)
- One shared generator, `Simulation.Random`; the only draw is the hit roll (`FireSystem`, `HitModel.Roll`).
- `Unit.KnownEnemies`: enemy id to last known position, written by spotting and spot reports, read by the squad
  systems and logged as `KnownEnemySnapshot`. With `ObservationRules.Off` it stays empty and `CombatQueries.Knows`
  falls back to sight.
- Decision code that reads true enemy positions: `ContactDrillSystem` and `CoverSearch` (`attacker.Position`),
  `SpottingSystem.WatchToward`, `FiringPositionSystem` (`ShotHeard` positions, `CanFireAt`). The full list is in
  ADR 0019, Context.

## Parts
Each part is its own pull request, in this order. R1 and B3 both change seeded results: do them back to back, so the
changed seeded tests and demos are reviewed once.

| Part | What | Behaviour change |
|---|---|---|
| R1 | Keyed random streams (ADR 0018) | Seeded results change once |
| B1 | Belief types, `IAgentView`, the empty `Decisions` namespace, the architecture test (ADR 0019 step 1) | None |
| B2 | `KnownEnemies` becomes `AgentBelief` contacts with time and source (step 2) | Only in tests with observation off |
| B3 | Fired-upon contacts with error; the drill and cover search decide on belief (step 3) | Yes |
| B4 | Reports carry the report error (step 4) | Yes |
| B5 | The remaining decisions behind `IAgentView` (step 5) | Yes, small |

**Merge order.** The parts touch files that open pull requests change (2026-12-08: #73, digging in, in `CoverSearch`,
`CombatSystems`, `Unit` and the event log; #49, the sight cache, in `SpottingSystems` and `CombatSystems`, and it
changes the seed-dependent `EngagementOnSt1Tests`). Code work starts
after they land, or rebases onto them.

## Acceptance criteria (draft)

### R1. Keyed random streams
1. The same scenario and seed give the same event log and state hash (determinism, as today).
2. A second fire fight far away (out of weapon range) does not change the first fight's hits. (An agent that never
   fires would not do: it draws nothing, so it changes nothing even with one shared generator.)
3. A stream is stable across processes. Its seed is `Mix(Mix(runSeed ^ Fnv1a64(Utf8(entityId))) ^ (ulong)purpose)`,
   `Mix` one SplitMix64 step and the world stream's entity id empty, and tests pin its first values. The purposes keep
   their numbers: `World` 0, `Fire` 1, `FiredUponError` 2, `ReportError` 3. (Decided 2026-12-08: pin the formula.)
4. Two purposes of one entity, and the same purpose of two entities, are independent: drawing from one does not change
   the other's values. Only the world draws with `World`.
5. `Simulation.Random` is gone, and the architecture tests fail on any draw in `src/Twin.Sim` other than through
   `RandomFor`.
6. `ComputeStateHash` differs when only a stream's state differs.
7. Every seed-dependent test whose expected value changes is listed in the pull request and reviewed by a person (golden
   rule 5). The `./dev replay st1-combat` demo is regenerated and watched once.

### B1. The boundary
1. `AgentBelief`, `Contact`, `ContactSource` and `IAgentView` exist, with XML doc comments; `IAgentView` gives the
   issued map as the existing `IWorldQuery`.
2. The architecture test checks the `Twin.Sim.Decisions` namespace by reflection and by source scan, and that only
   `Twin.Sim.Perception` writes `AgentBelief`. A deliberate violation makes it fail (shown in the pull request).
3. No behaviour change: every existing test and the golden log pass unchanged.

### B2. Contacts with time and source
1. A spotted enemy in sight is an `Observed` contact; its position follows the enemy by `TrackStepMeters`, as today,
   and its time is the current time.
2. An enemy that goes out of sight becomes `LastSeen`: the position stays where it was last seen.
3. A spot report from a squad mate gives a `Reported` contact at the reported position.
4. With observation off, every enemy the agent sees is an `Observed` contact, and an enemy it no longer sees is none
   (review decision, 2026-12-10); `CombatQueries.Knows` and the contacts agree. These contacts are not logged, and, as
   ADR 0019 says, nothing is halted for.
5. When a halt ends, each member gets the leader's contacts it does not already know, as today, as `Reported` contacts,
   logged as `SpotReceived`; its own contacts stay. When the squad breaks contact, the contacts of that contact are
   forgotten. Both are written by perception and pass the architecture test.
6. `KnownEnemySnapshot` carries the optional `source`, `time` and `radius`; the golden log gets a line with them, and an
   old log still reads. The replay rebuilds them from the events (review decision, 2026-12-10): `EnemySpotted` and
   `EnemyTracked` give an observed contact, whose time is the snapshot's; `SpotReceived` a reported one; a new event,
   `ContactLost`, a last-seen one from its time. Seeing the enemy again logs `EnemyTracked`. Radius is 0 until B3.
7. With observation on, every existing test passes unchanged. Tests with observation off whose outcome changes are
   listed in the pull request and reviewed.

### B3. Fired-upon contacts with error
1. A fighter shot at by an enemy it does not observe gets a `FiredUpon` contact, within the bearing and range error of
   the shooter's true position (sizes **[PROPOSAL]**, ADR 0019 Q1).
2. The error is drawn once per shot received, from the fighter's `FiredUponError` stream: between shots the believed
   position does not move.
3. With error sizes 0 the contact is at the shooter's true position when each shot is received (exact belief).
   `ObservationRules.Off` has error sizes 0 and no forgetting, so the existing drill and cover tests, which use it
   through `SpecShooting.Rules`, run with exact belief and pass unchanged, except where an attacker moves between its
   shots; each such test is listed in the pull request and reviewed.
4. The drill's choice of attacker and its cover search use the believed position: with a contact far from the truth,
   the fighter takes cover against the believed direction.
5. The radius starts at the error size, grows at the growth rate while nothing new arrives, and the contact is
   forgotten past the forget radius (values **[PROPOSAL]**, ADR 0019 Q2).
6. `ContactReported` gets the optional `believed` field; the golden log gets a line with it.
7. The drill and cover search live in `Twin.Sim.Decisions` and pass the architecture test.
8. Tests on believed positions hold over several seeds (**[PROPOSAL]** 10).
9. The replay rebuilds fired-upon contacts (`FiredUpon`) and forgotten ones (`ContactForgotten`, also after
   `DropContact`), gaps left by B2 (review of #91).

### B4. Report error
Rule (Hugo, 2026-12-14): an error is drawn only where something seen is put into words for the first time. A report is
never more precise than the speaker's own belief, and errors do not add up or change along the chain: a report is
passed on word for word.
1. A report from a member that sees or has seen the enemy (its contact is observed or last seen) carries the report
   error: the speaker draws it from its `ReportError` stream, around where it believes the enemy when it speaks. The
   rule follows the contact's source, not its radius (Hugo, 2026-12-15).
2. Every squad mate who hears the report gets the same position and radius.
3. A relay, a repeat, and any report of a fired-upon or reported contact add no error: they pass on the speaker's
   belief as it is. The drill's contact report about an enemy the member sees or has seen is a first-hand report (item
   1). A repeat of a report draws nothing new; the hearers' position changes only when the speaker's belief changes.
4. A heard report's radius is at least the speaker's own: the report error size (`0.2 · r`) for a first-hand report,
   the speaker's contact radius for a relayed or fired-upon one.
5. The leader's briefing at the end of a halt is a report too: every member that did not already know the enemy gets
   the same position. It carries the report error only for an enemy the leader sees or has seen itself.
6. A report about an enemy the hearer observes changes nothing: seeing beats hearing.
7. A relay stops once the leader has heard this report or a newer one of that enemy, or observes it; the relaying member
   is the one nearest the leader of those who have this report or newer news of the enemy, or observe it, and never
   the leader itself (review of PR #104, 2026-12-17). A hearer that already believes the enemy at the reported
   position takes the report's news time, so it has heard it too.
8. A report carries no posture: a reported contact's posture is unknown (decision 2026-12-14).
9. `SpotReceived.EnemyPosition` stays the reported position; `SpotReceived` gets the optional `radius` field and the
   optional `actual` field, the enemy's true position. The golden log gets a line with them.
10. A spotter's belief changes, for a new draw, when it makes a new move report (the enemy
    moved more than `TrackReportMeters`, 10 m, ET2).
11. One draw per sighting (Hugo, 2026-12-15): a speaker says the same position of an enemy in every first-hand report
    (a spot report, the drill's contact report, the briefing) until it reports a move (item 10), or its belief of the
    enemy moves more than 10 m from where it drew, by any path (a mate's report, fire), or it forgets the enemy. The
    hearers' position changes only when the speaker's belief changes (Hugo, 2026-12-14).
12. Corrections are not reported (Hugo, 2026-12-17): when a member that heard of an enemy sees it, it holds the enemy
    where it sees it, if only by its muzzle flash, and reports only a move of more than `TrackReportMeters` from
    there (ET2). Known cost: members who do not see the enemy keep the reported position, with its error, until the
    enemy moves that far. This holds however far the seen position is from the heard one: an enemy that moved unseen
    after the report and then stands still is not reported again by a member that had heard of it (open, for Hugo).

Open, not decided in B4 (review of PR #104, 2026-12-17): a contact guessed from fire received is set anew at every
shot, so it counts as newer news than an older sighting. A leader or hearer under fire therefore keeps its guess, and
the relay of a squad mate's sighting stops (item 7; `HasHeard` and `IsNews` compare the news times, not how good the
contact is). Whether the sighting should win is decided in sprint task 2b ("a better contact is not replaced by a
worse one").

Open, not decided in B4 (2026-12-17): cover fire (backlog 0016) is specified and tested with exact reports only. Its
tests, the second CL4 test (coming level, backlog 0006 A2g) and the second RC2b test run with the report error at 0
(`SpecBelief.ExactReports`): with the error, the cover zone and the aim points lie around where the leader believes
the enemy, not where it is, and the tests measure from where it is. How cover fire and these two cases should behave
under report error is its own work: the behaviour first, then tests and code.

### B5. The remaining decisions
1. In a drill, the watch turns toward the believed nearest attacker.
2. The firing-position search no longer reads `ShotHeard` positions or counts unspotted enemies in sight; it uses
   contacts.
3. Target choice, the squad halt, the leader's decisions on a new enemy and defence placement read contacts through
   `IAgentView`.
4. With exact belief, the existing tests pass unchanged, except where an enemy moves while the agent does not observe
   it; each such test is listed in the pull request and reviewed.
5. These decisions live in `Twin.Sim.Decisions` and pass the architecture test.

## Watching belief
Tests check single cases; two built-in demos show the behaviour on the st1 map, so a person can spot what no test asks
about. Both print each agent's contacts at every step (where, source, radius at the last refresh, age, metres off the truth).
In the Godot replay beliefs are off by default, so every replay looks as plain as before; `b` shows them (with
the truth, then beliefs only, then off again) with a key in the corner. Shapes: diamond seen, square last seen, triangle
reported, cross fired upon; a circle for the radius at the last update (the log does not carry the growth rate) and a
dotted line to where the enemy really is. Beliefs close together share one label block.

| Demo | Shows |
|---|---|
| `./dev replay st1-contacts --godot` | B2: a red walker crosses a blue squad's view into a wood and out again. Observed, then last seen at the wood, then observed again; squad mates that never see red follow it by report. |
| `./dev replay st1-firedupon --godot` | B3: a hidden red rifle that never hits fires at a blue rifleman holding fire: the believed position jumps per shot, then the contact stays put until it is forgotten. Red moves and fires at a second rifleman, whose drill reacts to the believed position. |

Seen in the first runs (2026-12-12), for review, not yet decided:
- Possible defect: a spotted enemy stays spotted for good: after `ContactLost`, seeing it again is `EnemyTracked` at once, with no new
  spotting time, even well inside a wood.
- A suppressed fighter goes prone in the same tick the shot arrives, so that shot's error is drawn as if the line were
  not open (full error); the shot before it, standing, got half error.
- Return fire gives the shooter a fired-upon contact that replaces its exact last-seen contact of the same enemy.
- Possible defect: the second burst in `st1-firedupon` is one shot: the target drops prone in its drill and the shooter loses sight. The
  target then stays in `ReturningFire` for over a minute without firing, until it spots the shooter.
- Every member that sees the enemy repeats a voice report about every 7.5 s; a member that only hears reports lags
  behind the enemy by up to that.

## Replay tools (sprint task 5)
**Goal.** Checking behaviour from a replay is quick and repeatable, so tuning (task 4) and later belief work are not
judged by eye alone. Today a person watches the map and counts by hand. The tool reads the event log as it is; it adds
no log field (ADR 0014) and lives in `src/Twin.Headless`, outside `src/Twin.Sim` (ADR 0002).

**Vocabulary** (new, in `Twin.Headless`, public so that `tests/Twin.Sim.Tests` can reach it):
- `RunReport.From(IReadOnlyList<SimEvent> events, double stepSeconds = 1.0)` sums a run up. It has `EndSeconds`,
  `Shots`, `OutOfAction(Side)`, `Moves(ContactDrillStage)`, `Moves(string agentId, ContactDrillStage)`,
  `SecondsIn(string agentId, ContactDrillStage)`, `BeliefErrors` and `ToText()`.
- `BeliefError(AgentId, EnemyId, Source, Samples, MeanMeters, MaxMeters, InsideRadiusShare)`.
- `EventFilter.Select(events, type, agentId, enemyId)` lists events; each filter is optional (null).

**Decided in this draft (to confirm in the test review).**
- A move to cover is a `ContactDrillStageChanged` to `MovingToCover`; a move to a firing position is one to
  `MovingToFiringPosition`. No new event is needed.
- Belief error is sampled at every whole `stepSeconds` from 0 to the end of the run, with `EventReplay.SnapshotAt`. A
  sample counts only while the agent holds a contact of that enemy, the enemy is not out of action and the agent
  itself is not out of action (an agent out of action believes nothing more; review of #106). Contacts are
  grouped by agent, enemy and source. The radius is the radius at the last refresh (the log carries no growth rate).
- `InsideRadiusShare` is the share of samples in which the true position lies within the radius; null when the
  contact has no radius or a radius of 0 (an observed contact).

### Acceptance criteria (draft)
RT1. `EndSeconds` is the time of the last event; `Shots` counts `ShotFired` events. The text calls it "Last event at":
     the log does not record when a run really ended, so the tool does not claim to know (review of #106).
RT2. `OutOfAction(side)` counts the agents of that side out of action at the end of the run.
RT3. `Moves(stage)` counts the changes into that stage over all agents, `Moves(agent, stage)` for one agent. A stage
     entered again after another stage counts again.
RT4. `SecondsIn(agent, stage)` is the time from each change into the stage to that agent's next change (or the end of
     the run), summed.
RT5. `BeliefErrors` has one entry per (agent, enemy, source) with the mean and the maximum distance in meters between
     believed and true position.
RT6. `InsideRadiusShare` is as decided above, and null without a radius.
RT7. A sample is skipped while the enemy is out of action, and while the believing agent is out of action.
RT8. `EventFilter.Select` filters by event type name (case-insensitive), by agent and by enemy (events that carry an
     enemy id), alone or together; the order of the log is kept.
RT9. `ToText()` is a pure function of the log: the same log gives the same text, whatever the culture, and the text
     contains every number of RT1–RT6: the time of the last event, the shots, the agents out of action per side, the
     moves, the time in a stage, and per belief the samples, the mean, the maximum and the share inside the radius.
RT10. A report of a log that went through `EventLog.ToJsonLines` and back equals the report of the events in memory
     (the tool needs the log file alone).
RT11. `EventFilter.IsEventType(name)` is true for the name of an event type (whatever the case) and false for any
     other. `./dev replay --events <name>` with a name that is neither an event type nor `all` prints the usage and
     exits with code 1, instead of an empty list that reads as "no such event in the run" (review of #106).

Not covered by a unit test, checked by hand and written in the pull request: the `--summary` option of
`./dev replay`; the exit code 1 of an unknown `--events` type; that the summary of each demo in task 4's table gives the numbers counted by hand at the same
commit; the branch rebased on main with `./dev check` green, the belief view still off by default and the existing
demos unchanged. The two `./dev replay` rows for `AGENTS.md` go in the pull request description (human-only file).

**Use.** `./dev replay st1-firedupon --summary` prints the summary of a run (a demo or a `.jsonl` log) instead of the
state at every step; `./dev replay st1-firedupon --events FiredUpon --agent b-hold` lists matching events (`--events
all`, `--agent` and `--enemy` also work alone).

**Open.** Output as text only, or also CSV or JSON? Running a demo over several seeds and summing (belief tests use
10): this task or a later one? Showing the radius growing in the Godot replay needs the growth rate in the log (ADR
0014): out of this task.

## Open questions
The questions of ADR 0019 (Q1–Q6). For this item:
- **Error sizes, growth rate and forget radius** (Q1, Q2): B3 starts with **[PROPOSAL]** values, read by the spec tests
  from one place in `tests/Twin.Testing`, so calibrating them later does not change what a test checks. Starting values
  (2026-12-10, placeholders; ADR 0019 Q1 and Q2 give the details):

  | Value | Starting value |
  |---|---|
  | Fired-upon error | bearing ±15°, range ±40 %, uniform; half that over an open line to the shooter |
  | Report error | bearing ±10°, range ±20 %, uniform, from the reporter |
  | Starting radius | the larger error extent: 0.4 · r under fire, 0.2 · r for a report, 0 when observed |
  | Growth rate | 1.5 m/s, one value for all |
  | Forget radius | 250 m, but a fired-upon contact is kept at least 60 s after the last shot |
  | Seeds for belief tests | 10 |

  They live in `ObservationRules` as properties with defaults, like `TrackStepMeters`; `ObservationRules.Off` sets the
  errors to 0 and forgets nothing. Later the growth rate should depend on the enemy type (infantry or a tank) and on the
  situation (faster when the enemy breaks away from the fight).
- **Last-seen and reported contacts must age too** (2026-12-10). In B3 only fired-upon contacts age. With every contact
  ageing, two squad tests failed (AW13, ET3; cause not traced yet): forgetting a contact erases the enemy, so a squad
  can act as if an enemy it lost track of were gone. Forgetting a position should not erase the enemy: past the forget
  radius a contact could become "position unknown" while the squad still knows the enemy exists. Plan: in B4 a
  reported contact gets a starting radius that grows, but is not forgotten (decision 2026-12-10). When and how
  last-seen and reported contacts are forgotten, and "position unknown", stay open for the next sprint, with B5, which
  moves the decisions that read contacts onto belief and rechecks AW13 and ET3.
- **Heard shots, fire at believed positions, dug pits, routing on belief** (Q3–Q6): not in this item.
- **Squad and unit ids share one key space in `RandomFor`** (review of #76): decided 2026-12-12, only units have
  streams; a group's decision draws from its leader's stream ([ADR 0018](../adr/0018-keyed-random-streams.md), #92).

## Done when
- [ ] R1 and B1–B5 merged, each with its acceptance criteria covered by tests a person reviewed before implementation.
- [ ] ADR 0013's table updated where a part moves a system's reads or writes.
- [ ] `docs/squad-behaviour.md` says where the squad leader's decisions read believed positions.
