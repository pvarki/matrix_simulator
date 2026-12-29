# 0015. Truth and belief: keyed random streams, and agents that decide on what they believe

**Status:** R1 and B1 implemented (PRs #76 and #77, merged 2026-12-12). B2 and B3 implemented (PRs #91, #93 and #102,
merged 2026-12-15). The replay tools are implemented (PR #106, merged 2026-12-17). B4 has an implementation in review
(PR #104, branch `feature/0015-b4-report-error`, 2026-12-14; one draw per sighting, B4.11, added 2026-12-15): `main`
was merged into its branch on 2026-12-17 (Jere took the PR over) and again on 2026-12-19, and the first review's four
problems (relay loops, corrections reported as moves) were fixed on 2026-12-17. The second review (Hugo, 2026-12-19)
changed rules, marked below: a sighting beats a guess from fire, an enemy known only second-hand is reported once when
it is seen, a relay that sees the enemy says its own sighting, and a radius is an upper bound. His answers of
2026-12-22 added item 15 and settled items 7 and 12 to 14. B4 changed SP7, SP8 and SP10 (reviewed spec), and AW13 and
BC5 now measure from what the leader believes, checked against the report error, instead of the enemy's true position
(Arttu, 2026-12-14). B5 not implemented; drafted 2026-12-08. Fired-upon contacts age and are forgotten (B3); reported
contacts carry the report's radius, which does not grow for now, and are not forgotten (B4); last-seen contacts keep
their exact position until a later part. An enemy known only from fire received is not news to the squad (no halt, no
squad alert) until the drill reports it, as before B3 (SP10). A contact carries the posture seen only while the enemy
is observed; decisions take an unknown posture at its worst (ADR 0019). The decisions are made in [ADR
0018](../adr/0018-keyed-random-streams.md) and [ADR 0019](../adr/0019-agents-decide-on-belief.md); this item splits
their work into parts. Each part starts with spec tests that a person reviews before implementation. Everything marked
**[PROPOSAL]** is a starting value to confirm. Run metadata in the event log is a separate item, not part of this one.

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
   the shooter's true position (sizes **[PROPOSAL]**, ADR 0019 Q1). Later shots from the same shooter are fused in
   (sprint task 2 below), so this bound holds for the first shot.
2. The error is drawn once per shot received, from the fighter's `FiredUponError` stream: between shots the believed
   position does not move.
3. With error sizes 0 the contact is at the shooter's true position when each shot is received (exact belief).
   `ObservationRules.Off` has error sizes 0 and no forgetting, so the existing drill and cover tests, which use it
   through `SpecShooting.Rules`, run with exact belief and pass unchanged, except where an attacker moves between its
   shots; each such test is listed in the pull request and reviewed.
4. The drill's choice of attacker and its cover search use the believed position: with a contact far from the truth,
   the fighter takes cover against the believed direction.
5. The radius starts at the farthest the two errors together can put the guess from the shooter (an upper bound;
   Hugo, 2026-12-19, ADR 0019 Q1), grows at the growth rate while nothing new arrives, and the contact is forgotten
   past the forget radius (values **[PROPOSAL]**, ADR 0019 Q2).
6. `ContactReported` gets the optional `believed` field; the golden log gets a line with it.
7. The drill and cover search live in `Twin.Sim.Decisions` and pass the architecture test.
8. Tests on believed positions hold over several seeds (**[PROPOSAL]** 10).
9. The replay rebuilds fired-upon contacts (`FiredUpon`) and forgotten ones (`ContactForgotten`, also after
   `DropContact`), gaps left by B2 (review of #91).

### B4. Report error
Rule (Hugo, 2026-12-14): an error is drawn only where something seen is put into words for the first time. A report is
never more precise than the speaker's own belief, and errors do not add up or change along the chain: a member that
has only heard of the enemy passes the report on word for word. A report is a sighting or a guess from fire, and a
sighting beats a guess (Hugo, 2026-12-19; items 13 and 14).
1. A report from a member that sees or has seen the enemy (its contact is observed or last seen) carries the report
   error: the speaker draws it from its `ReportError` stream, around where it believes the enemy when it speaks. The
   rule follows the contact's source, not its radius (Hugo, 2026-12-15).
2. Every squad mate who hears the report gets the same position and radius.
3. A repeat, and any report of a fired-upon or reported contact, add no error: they pass on the speaker's belief as it
   is, with the radius it has. A relaying member that sees or has seen the enemy says its own sighting instead, with
   its own draw (item 11) and its own news time (Hugo, 2026-12-19; for a last-seen contact the newer of that and the
   news it has heard since of the same place). The drill's contact report about an enemy the
   member sees or has seen is a first-hand report (item 1). A repeat of a report draws nothing new; the hearers'
   position changes only when the speaker's belief changes.
4. A heard report's radius is the speaker's own: for a first-hand report the farthest the report error can put the
   enemy from where the speaker believes it (about `0.28 · r`, an upper bound; ADR 0019 Q1), for a relayed or
   fired-upon one the speaker's contact radius. A reported contact's radius does not grow for now: growth belongs
   with forgetting and "position unknown", later (Hugo, 2026-12-19).
5. The leader's briefing at the end of a halt is a report too: every member that did not already know the enemy gets
   the same position. It carries the report error only for an enemy the leader sees or has seen itself.
6. A report about an enemy the hearer observes changes nothing: seeing beats hearing.
7. A relay stops once the leader has heard this report or a newer one of that enemy, or observes it. The relaying
   member is the one nearest the leader of those who see or have seen the enemy (no earlier than the report's news)
   or have heard this report, and never the leader itself (reviews of PR #104, 2026-12-17 and 2026-12-19): a member
   that has not heard the report and has no sighting of its own is not picked, however new its own guess from fire
   is. A hearer that already believes the enemy at the reported position takes the report's news time, so it has
   heard it too. Only a relay on its way stops a new relay of that enemy from being scheduled; a member's own report
   that is still due does not (Hugo, 2026-12-22): with item 12 every member that turns to look has one.
8. A report carries no posture: a reported contact's posture is unknown (decision 2026-12-14).
9. `SpotReceived.EnemyPosition` stays the reported position; `SpotReceived` gets the optional `radius` field and the
   optional `actual` field, the enemy's true position. The golden log gets a line with them.
10. A spotter's belief changes, for a new draw, when it makes a new move report (the enemy
    moved more than `TrackReportMeters`, 10 m, ET2).
11. One draw per sighting (Hugo, 2026-12-15): a speaker says the same position of an enemy in every first-hand report
    (a spot report, the drill's contact report, the briefing) until it reports a move (item 10), or its belief of the
    enemy moves more than 10 m from where it drew, by any path (a mate's report, fire), or it forgets the enemy. The
    hearers' position changes only when the speaker's belief changes (Hugo, 2026-12-14).
12. An enemy known only second-hand is reported once when it is seen (Hugo, 2026-12-19; replaces "corrections are
    not reported", 2026-12-17). A member whose contact comes from a report or from fire received, and that then sees
    the enemy, if only by its muzzle flash, holds the enemy where it sees it and reports its own sighting once, as a
    spotting. After that it reports only a move of more than `TrackReportMeters` from there (ET2). The same holds
    for a member that saw the enemy earlier, then took a newer report or a guess from fire, and sees it again. Without
    this an enemy that moved unseen after the report and came into view was never reported. A member whose own report
    and turn to relay fall due in the same step says its sighting once, as its own report, which names the weapon.
13. A report carries its kind, a sighting or a guess from fire; a relay keeps it, and a hearer remembers the kind of
    what it heard (Hugo, 2026-12-19). A reported sighting is news to a hearer whose contact is a guess from fire (its
    own, or one it heard), whatever the news times, also when both name the same position, as they do with exact
    reports. A leader that has only a guess has not heard a sighting report, so the relay goes on, and a pending guess
    report does not stop a sighting report from being relayed.
14. Fire received does not replace a position that comes from a sighting while the shot can have come from there
    (Hugo, 2026-12-19): the fighter's own last-seen contact while it is within the guess's radius of the guess, a
    sighting it heard while it is within the guess's radius plus its own. Nothing changes then and nothing is logged:
    `FiredUpon` means the contact was set. Fire that cannot have come from there replaces the contact with the guess,
    and a heard guess is always replaced. The radius compared is the single shot's, which is an upper bound.
15. A reported guess is treated as fire received (Hugo, 2026-12-22): it replaces a hearer's position that comes from
    a sighting only when that position is outside the guess's radius, plus the heard sighting's own radius. The news
    times do not decide it. A hearer that keeps its sighting has heard the guess, so a relay to a leader that keeps
    its sighting ends, and such a member can be picked to pass the news on: it then says the sighting it holds. A
    member whose heard contact fire has replaced with its own guess has not heard a report it was out of range of.

Decided in the second review (2026-12-19; it was open on 2026-12-17): fire received against an older sighting, items
13 and 14; and on 2026-12-22 a reported guess against a sighting, item 15.

Open (Hugo, 2026-12-22):
- An old last-seen or heard sighting against a fresh guess: the sighting wins for now. Later a last-seen radius grows
  with time and the smaller radius wins; this comes with forgetting.
- A fused fired-upon radius (part 2a) is an estimate, not an upper bound, and fusion stays as it is. Items 14 and 15
  compare against a single shot's radius, which is a bound; a reported guess carries the speaker's contact radius,
  which may be a fused one.

Known, for the same later part (found in the review before the merge, 2026-12-22; not changed here):
- A first-hand report's radius is taken at the speaker's range when it speaks, while reused words (item 11) may have
  been drawn from farther away; then it is not strictly a bound.
- A first-hand report of an enemy the speaker has only last seen carries the larger of the item 4 radius and 1.5 m/s
  times the time since it lost sight (`RadiusAt`), although the last-seen contact itself keeps radius 0. So an old
  last-seen sighting is passed on with a large radius, and items 14 and 15 then seldom replace it.
- A member that reported an enemy, forgot it and sees it again does not report it: `Unit.Reported` is not cleared
  when a contact is forgotten (older than B4).

Open, not decided in B4 (2026-12-17, detailed 2026-12-19): cover fire (backlog 0016) is specified and tested with
exact reports only. Its tests, the second CL4 test (coming level, backlog 0006 A2g) and the second RC2b test run with
the report error at 0 (`SpecBelief.ExactReports`). Why it matters (Hugo, read from the tests, not run): in the cover
fire tests the enemies are 240 m away, so a reported position can be about 40 to 48 m off, while the cover zone
reaches 25 m from the nearest enemy and a burst suppresses only near its aim point. A leader that only heard of the
enemy commands a zone around what it believes; a gunner that sees the enemy then fires at the commanded zone, 40 m to
the side, and nobody is suppressed while the team bounds. To decide first: does the leader's command or the gunner's
own sighting win? To test then, with the default report error: a leader that knows the enemy only from a report and a
gunner that sees it (where the bursts land, and whether the enemy is suppressed while the team bounds); the same with
nobody seeing the enemy; and the second CL4 and RC2b cases. The behaviour first, then tests and code.

### B5. The remaining decisions
1. In a drill, the watch turns toward the believed nearest attacker.
2. The firing-position search no longer reads `ShotHeard` positions or counts unspotted enemies in sight; it uses
   contacts.
3. Target choice, the squad halt, the leader's decisions on a new enemy and defence placement read contacts through
   `IAgentView`.
4. With exact belief, the existing tests pass unchanged, except where an enemy moves while the agent does not observe
   it; each such test is listed in the pull request and reviewed.
5. These decisions live in `Twin.Sim.Decisions` and pass the architecture test.

## Fired-upon contacts converge (sprint task 2)
**Problem.** In B3 every shot received draws a new, independent guess that replaces the last one. In `st1-firedupon`
ten shots from one hidden shooter made the believed position jump inside a box of about 130 m × 90 m, and beliefs from
fire were 20–80 m off (task 4's measurements). Repeated fire from the same shooter should sharpen the belief.

**Decision (2026-12-17).** A new guess is fused with the fired-upon contact the fighter already holds of that shooter,
each weighted by `1/radius²`; the fused radius is `1/√(1/r_before² + 1/r_shot²)`. `r_before` is the old radius grown
by its age (`ObservationRules.RadiusAt`), so old knowledge weighs less. No shot counter and no new state in a
contact. A shooter that moved needs no reset rule: after a pause the grown radius lets the new shot decide. This is
the developer's decision, not yet confirmed by the product owner.

### Part 2a: criteria
- **FC1.** After several shots from the same shooter, the mean error of the believed position is smaller than after
  one shot (over the 10 seeds of the belief tests).
- **FC2.** Each shot after the first shrinks the radius to `1/√(1/r_before² + 1/r_shot²)`, where `r_before` is the
  grown radius.
- **FC3.** After a pause the new shot decides the belief almost alone: a shooter that moved is found without a reset
  rule.
- **FC4.** A shot over an open line (half the error) weighs more than one from cover.
- **FC5.** The draws stay in the fighter's own `FiredUponError` stream, two values per shot as before: fire received
  by another fighter does not change the result (ADR 0018).
- **FC6.** With error sizes 0 the belief is the shooter's true position at every shot (B3.3 unchanged).
- **FC7.** The log does not change: `FiredUpon` carries the fused position and radius, and the replay matches the
  live state.

### Part 2b: waits for B4 (#104)
- A new contact replaces an older one of the same enemy only if its current radius is smaller ("a better contact is
  not replaced by a worse one"); an observed contact is never replaced. The same weighting can fuse them.
- A last-seen contact's radius is 0 until last-seen contacts age (sprint task 1), so the rule "the smaller current
  radius wins" needs that task too.
- The finding from the review of #104, a guess from fire against an older sighting, is decided in B4 (items 13 and
  14, 2026-12-19): the sighting wins while the shot can have come from there. The rest of 2b stays here.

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
| `./dev replay st1-firedupon --godot` | B3: a hidden red rifle that never hits fires at a blue rifleman holding fire: the believed position settles as each shot is fused in (sprint task 2), then the contact stays put until it is forgotten. Red moves and fires at a second rifleman, whose drill reacts to the believed position. |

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

## Task 4: B3 in replays (2026-12-17)
Each demo was run once at commit `5877169` (seed 1) with `./dev replay <demo> --summary`, then read with `--events`
and the log file. Not watched in Godot. One seed per demo: these are observations, not statistics.

| Demo | Last event | Shots (hits) | Out of action | To cover | To a firing position | Agents that never fired |
|---|---|---|---|---|---|---|
| `st1-ambush` | 524.0 s | 1043 (5) | blue 0/9, red 1/3 | 8 | 3 | 2 of 12 |
| `st1-patrol` | 336.0 s | 87 (18) | blue 9/9, red 0/3 | 4 | 0 | 7 of 12 |
| `st1-hill` | 263.0 s | 45 (7) | blue 0/9, red 3/3 | 3 | 0 | 5 of 12 |
| `st1-combat` | 201.5 s | 101 (6) | blue 3/3, red 0/3 | 2 | 3 | 1 of 6 |
| `st1-firedupon` | 263.5 s | 18 (0) | none | 0 | 0 | 1 of 3 (holds fire) |
| `st1-contacts` | 211.0 s | 0 | none | 0 | 0 | no fight |

Against the runs of 2026-12-14 (the sprint task list, not in this repository): `st1-hill` is unchanged. `st1-ambush`
then ended at 798.5 s with 1058 shots, 4 out of action, 8 moves to a firing position and 12 to cover. `st1-patrol`
ended at 328.5 s with 65 shots, no move to a firing position and 6 to cover. Several changes merged in between; which
one moved the numbers was not traced.

**Believed position against the truth.**
- Observed, last-seen and reported contacts are close: a mean of at most 12.5 m off (the walker in `st1-contacts`),
  under 10 m in the fights.
- Fired-upon contacts are mostly 20 to 80 m off (`st1-ambush`, `st1-hill`, `st1-combat`, `st1-firedupon`) and under
  8 m in `st1-patrol`, where the ambush is 3 to 60 m away.
- The truth lies inside the radius in most samples, not all: the lowest shares are 54 % (`st1-hill`, red-1 of rj) and
  70 % (`st1-firedupon`, red-1 of b-drill). This fitted the radius of that time, a size and not a bound; since 2026-12-19 a
  single shot's radius is an upper bound, and only a fused radius can leave the truth outside (ADR 0019 Q1).
- In the squad demos a fired-upon contact is often short-lived: the shooter is spotted soon after, so many such
  contacts have 1 to 4 samples. The belief error matters most for a fighter that never gets a view.

**What looked right.**
- Every place a squad member chose on coming level had cover (`PositionChosen`, `noCover` false in all 16). Whether
  the drill's own cover lies against the believed position cannot be read from the summary (item 3).
- `st1-hill`: blue spots the ambush and fires first; red is out of action in 31 s.
- `st1-firedupon`: the believed position jumps per shot and is forgotten at 164.5 s, as B3 says.

**What did not look right.**
1. **A fighter in `ReturningFire` with no target in sight stays passive.** `st1-firedupon`: b-drill, 74.5 s without a
   shot, until it spots the shooter. `st1-combat`: red-2 holds a fired-upon contact of blue-2 for 163 s, about 40 m
   off, and fires nothing after 65.5 s. Known ("Watching belief" above): B5 criterion 1 turns the watch; looking for a
   view is later.
2. **In a squad the drill seldom gets to return fire from its own position.** Something ends the
   drill first: in `st1-ambush` 10 of 13 drills end before `ReturningFire`, in `st1-patrol` 8 of 11, and the other
   three in the tick they reach it. A new squad command ends it, and so does a coming-level or bound order the member
   already holds: that order ends the drill as soon as the member reports contact (`FiringPositionSystem`, backlog 0006
   CL3 and BF1; 7 of the 10 in `st1-ambush`). The squad's own position choice takes over. Tuning the drill's
   firing-position search would change little in these demos.
3. **The log does not say why a drill skipped a stage.** "No cover needed" and "no cover found" look the same, and so
   do "already at a firing position" and "none found". The first question of this task (how often the drill finds
   nothing) cannot be answered from a replay. It needs a log field (ADR 0014).
4. **`st1-ambush` is a long exchange with few hits**: 5 hits in 1043 shots at about 200 m. Six of the eight
   rifles that fire stop at 120 of 150 rounds and both machine guns at 400 of 500: what may be fired without an order
   (backlog 0003 DR15), blue too. The last shot is at 404 s and the run ends on 120 s of silence. Not a B3 effect.
5. **`st1-patrol`: the squad is lost in 46 s and 7 of 9 never fire.** All nine observe the enemy within 3 s. They are
   suppressed at 3 to 60 m and stay so (k2 for 44 s at 52 m, without firing). Likely right for a close ambush,
   and not a B3 effect, but worth a look by someone who knows the drill.
6. **No demo fires at one drilling fighter from two places.** In `st1-firedupon` each blue fighter is fired at from
   one place only, so "does the drill react to a moved shooter" has no demo yet.

**Reading the summary.** Time in `None` goes on after an agent is out of action, to the end of the run. A drill that an
order or a casualty ends shows as a change to `None`.

**Tuning (criterion 2): not started.** Proposal: do not build the scored search yet. Items 1 and 2 explain the passive
fighters seen here better than a strict firing-position rule does, and item 3 means a tuned search could not be judged
from replays. First: the log field of item 3 and a two-shooter demo (item 6); then decide with the PO how much risk a
fighter takes.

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

## Task 6: decisions on possible defects and small gaps (2026-12-17)
Each item of sprint task 6 was looked at and then fixed, accepted (also in ADR 0019, "Known simplifications") or moved.

1. **A drill stays in `ReturningFire` for over a minute without firing** (`st1-firedupon`, second burst). Intended: an
   agent fires only at an enemy it has spotted and sees (`Engageable`), and a fired-upon contact is no target. The gap is
   that it does not look for one. Turning the watch toward the believed attacker is B5, criterion 1; actively
   looking for a view (changing place, peeking) is a later proposal, to build on B5.
   The wait itself is the spotting time, as logged: 1.25 s × (1 + 168 m / 100 m) / 0.4 (prone) / 0.115 (forest
   transmission) ≈ 73 s. Whether that is right for a silent, prone enemy at a forest edge 170 m away is a question of
   the spotting values, not of the drill.
2. **Red never spots a muzzle flash** (`st1-hill`). Checked in a run: red spots vj, t1 and kk 0 to 0.5 s after their first
   shots; only rj is never spotted. Not the field of view (rj lies among those spotted). Most likely the low prone eye
   and the terrain: a sight line is not symmetric. Accepted, not confirmed as a bug. Later: the direction of a flash
   without a sight line (at night, for example).
   Traced with sight lines in `st1-firedupon` (2026-12-17): the ground blocks the line from a prone eye (0.3 m) to a
   crouching shooter's aim point (0.7 m), while the line from the crouching eye (1.1 m) to the prone aim point (0.2 m)
   is clear. A flash is judged on the line to the shooter's aim point, though a muzzle is at about eye height: ADR 0019,
   Q7.
3. **A suppressed fighter goes prone in the same tick the shot arrives**, so that shot gets the full error, not the
   open-line half. **Open, a small follow-up** (review of Jere): the order is inside one call of `FireSystem.Fire`:
   `AddPressure` forces the target prone, and only then `UnderFire` calls `ContactAgeing.FiredUpon`, which judges the
   open line from the prone eye. It is not one shot in effect: in `st1-firedupon` the shots at 6.5 s, 19 s and 32 s
   got radius 51.4 m where 25.7 m was expected (measured 2026-12-17; with the upper bound of 2026-12-19 it is 64.9 m
   against 31.6 m), and each is the last of its burst, so it is the contact that then ages.
   The fix is to judge the open line before the pressure is applied, about 15 lines in `CombatSystems.cs` and
   `ContactAgeing.cs`; it goes through the spec phase. Not done in this PR.
4. **A member that sees an enemy repeats the voice report as it moves**, so one that only hears lags behind it. There
   is no timer: `SquadAlerts.ReportMove` reports again when the enemy is more than `SquadDoctrine.TrackReportMeters`
   (10 m) from where the member last reported it, so the interval depends on the enemy's speed (the 7.5 s seen in the
   demo is 10 m at the walker's speed). Accepted. The value, 10 m, needs a source: task 7. Checked against B4 (#104,
   2026-12-19): the move report stays as it is. Each move report draws the report error anew (B4.10), a repeat
   between moves says the same words (B4.11), and a member that only heard of the enemy says its own sighting once
   when it sees it (B4.12).
5. **A hidden enemy that keeps firing logs an `EnemyTracked` and `ContactLost` pair per burst.** Accepted: both are true
   and the replay rebuilds the contact from them. The log is not changed (ADR 0014); readers filter (`--events`, the
   Godot log hides `EnemyTracked` while beliefs are shown).
6. **`SquadAlerts.Learn` looked the spotted enemy up again for its posture.** Fixed: the caller passes it.
7. **No hash test changed only a contact's posture.** Added: `ContactStateHashTests`, cases `posture` and
   `posture-known`. The hash already saw it.
8. **Already accepted in ADR 0019:** a flash-only sighting of a known contact, observation off, a posture one tick old.
   B4 (#104) narrows the first: a contact that comes from a report or from fire is placed where the enemy is when it
   is seen, if only by its flash (B4.12); only a contact the fighter saw itself keeps its position on a flash.

## Open questions
The questions of ADR 0019 (Q1–Q7). For this item:
- **Error sizes, growth rate and forget radius** (Q1, Q2): B3 starts with **[PROPOSAL]** values, read by the spec tests
  from one place in `tests/Twin.Testing`, so calibrating them later does not change what a test checks. Starting values
  (2026-12-10, placeholders; ADR 0019 Q1 and Q2 give the details):

  | Value | Starting value |
  |---|---|
  | Fired-upon error | bearing ±15°, range ±40 %, uniform; half that over an open line to the shooter |
  | Report error | bearing ±10°, range ±20 %, uniform, from the reporter |
  | Starting radius | the farthest both errors together reach (2026-12-19): about 0.51 · r under fire, 0.28 · r for a report, 0 when observed |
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
  reported contact gets a starting radius and is not forgotten (decision 2026-12-10); the radius does not grow for
  now (Hugo, 2026-12-19). When and how
  last-seen and reported contacts are forgotten, and "position unknown", stay open for the next sprint, with B5, which
  moves the decisions that read contacts onto belief and rechecks AW13 and ET3.
- **Heard shots, fire at believed positions, dug pits, routing on belief** (Q3–Q6): not in this item.
- **Squad and unit ids share one key space in `RandomFor`** (review of #76): decided 2026-12-12, only units have
  streams; a group's decision draws from its leader's stream ([ADR 0018](../adr/0018-keyed-random-streams.md), #92).

## Done when
- [ ] R1 and B1–B5 merged, each with its acceptance criteria covered by tests a person reviewed before implementation.
- [ ] ADR 0013's table updated where a part moves a system's reads or writes.
- [ ] `docs/squad-behaviour.md` says where the squad leader's decisions read believed positions.
