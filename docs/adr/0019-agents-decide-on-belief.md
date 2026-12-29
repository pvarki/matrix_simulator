# 0019. Agents decide on belief, not on truth

- Status: Accepted
- Date: 2026-12-08
- Builds on [0018](0018-keyed-random-streams.md) (keyed random streams) and decides the question that
  [0017](0017-behaviour-model-and-interrupt-priority.md) leaves to its own ADR

## Context
The simulation holds the true state of the world: every unit's position, posture and health. An agent should act only
on what it has perceived. If decision code can read the true state, an agent reacts to threats it never perceived. The
behaviour looks smart and no test fails, so the error goes unnoticed while results become too optimistic. Only a
boundary that the build enforces prevents it; a convention does not, as the leaks below show.

Today the boundary is only half there ([ADR 0017](0017-behaviour-model-and-interrupt-priority.md), Consequences, names
the same gap):
- Knowledge decides *which* enemies an agent may engage (`Unit.KnownEnemies`, `CombatQueries.Knows`), and aimed fire
  needs the shooter to have spotted the target and to see it now (`FireSystem`, `Engageable`).
- But decision code reads the true positions of enemies:
  - the drill under fire and its cover search judge against `attacker.Position` (`ContactDrillSystem`, `CoverSearch`),
    and the contact report carries it (`ContactReported`);
  - in a drill, the watch direction turns toward the true nearest attacker (`SpottingSystem.WatchToward`);
  - the firing-position search reads the true shooter position from `ShotHeard` events and counts enemies in sight
    whether they are spotted or not (`FiringPositionSystem`, `CanFireAt`).
- `Unit.KnownEnemies` holds a position only: no time, no source, no uncertainty. The squad systems read it
  (`SquadAdvancing`, `SquadDefending`, `SquadWatch`, `SquadSystem`, `OrderSystem`), as do `CombatSystems` and
  `FiringPositionSystem`. The event log (`KnownEnemySnapshot`) and the replay client show it.
- `Unit.KnownEnemies` is written by spotting and spot reports (`SpottingSystem`, `SpotReportSystem`), and by two squad
  steps besides:
  - when a halt ends, `SquadAlerts.Resume` copies the leader's known enemies to every member and logs `SpotReceived`
    (called from `OrderSystem` and `SquadAdvancing`);
  - when the squad breaks contact, `SquadAlerts.DropContact` removes the enemies of that contact (called from
    `SquadAdvancing`).
- **Knowledge has two paths.** With observation on (the default) a fighter knows the enemies it has spotted or been told
  of (`KnownEnemies`). With `ObservationRules.Off`, which the scenario tests use through `SpecShooting.Rules`, a fighter
  knows every enemy it sees, at once and all round, and `KnownEnemies` stays empty. `CombatQueries.Knows` covers both,
  but code that reads `KnownEnemies` directly behaves differently in the two modes (backlog 0013 found this in
  `SquadDefending.KnowsOfAnEnemy`).
- Every system receives the whole `Simulation`, so nothing stops new code from reading the truth.

Whether behaviour stays hand-written rules or becomes a hybrid or a planner is still open (ADR 0017, Alternatives). The
boundary is needed for all of them, so it is decided first.

## Decision

### Three sides
| Side | What it is | Who writes it | Who reads it |
|---|---|---|---|
| **Truth** | `Simulation`, `Unit`, `Squad`, the world raster | engine systems | engine and perception |
| **Belief** | one `AgentBelief` per agent: its contacts | perception only | decision code, through `IAgentView` |
| **Decision** | code that chooses what an agent does | — | belief, own state, the issued map |

Perception is the only path from truth to belief. Decisions change no state: they return what the agent wants (a route,
a posture, a target, a watch direction, or for a leader, orders to its subordinates), and the engine system that owns
that state applies it or refuses it. Orders a decision returns go through the same validation as a person's orders.
State a decision keeps between ticks (the drill's stage today, a plan later) is the agent's own state: decision code
reads it through the view and changes it only through what it returns.

**What is true and what is believed in v1.** Only enemies are believed. The agent's own position and state, its own
side (squad mates and subordinates) and the map are read through the view but are exact in v1. Each can later get error
in one place, behind the view, without changing decision code (see Consequences).

### Belief in v1: contacts
A contact is what an agent believes about one enemy. `AgentBelief` replaces `Unit.KnownEnemies`.

| Field | Meaning |
|---|---|
| `EnemyId` | the enemy; identity is exact in v1 |
| `Position` | the believed position, local meters |
| `TimeSeconds` | when the belief was last refreshed |
| `Source` | `Observed`, `LastSeen`, `FiredUpon` or `Reported` |
| `Radius` | how uncertain the position is, in meters: the farthest the error can have put it; a fired-upon contact's grows while it ages |

How each source sets the position:
- **Observed:** the agent has spotted the enemy and sees it now. The position is the true position, moved whenever the
  enemy has gone more than `ObservationRules.TrackStepMeters` from it (backlog 0006 ET1), so it is never further off
  than that. `TimeSeconds` is refreshed every tick. This keeps today's tracking.
- **LastSeen:** the agent has lost sight of an observed enemy. The position stays where the enemy was last seen, and the
  contact ages; the enemy may have moved.
- **FiredUpon:** the agent is shot at by an enemy it does not observe. The position is the shooter's true position plus
  a random error, drawn as a bearing error and a range error from the agent.
- **Reported:** a report from another agent: today a squad mate in voice range, later also reports up the chain of
  command. A first-hand report (from an agent whose contact is observed or last seen) carries a random report error
  around the reporter's believed position, drawn once per sighting: the speaker says the same again, in a repeat, a drill
  report or the briefing, until it reports a move, or its belief of the enemy moves more than
  `SquadDoctrine.TrackReportMeters` from where it drew, or it forgets the enemy; each of these gives a new draw.
  Everything else (a fired-upon or reported contact) is passed on word for word, so errors do not add up or change
  along the chain, and a report is never more precise than the speaker's own belief (decided 2026-12-14 and
  2026-12-15, backlog 0015 B4; this replaces "errors add up along the chain"). A member that relays a report and
  sees or has seen the enemy itself says its own sighting instead, with its own draw. A member that knows an enemy
  only from a report or from fire and then sees it reports its own sighting once (decided 2026-12-19, B4.12).

**A sighting beats a guess from fire** (decided 2026-12-19, backlog 0015 B4.13 and B4.14). A report carries its kind,
a sighting or a guess from fire; a relay keeps it and a hearer remembers it. A reported sighting is news to an agent
whose contact is a guess, whatever the news times, and a leader that has only a guess has not heard a sighting, so its
relay goes on. Fire received does not replace a position that comes from a sighting while the shot can have come from
there: the agent's own last-seen contact within the guess's radius of the guess, or a sighting it heard within the
guess's radius plus its own. A reported guess is treated the same way as fire received, not by the news times (B4.15,
2026-12-22). Before this a guess, set anew at every shot, always counted as the newest news. Open: an old sighting
against a fresh guess; the sighting wins for now, and later a last-seen radius grows with time and the smaller radius
wins, with forgetting.

A heard shot (`ShotHeard`) creates no contact in v1, as today.

**Error is drawn once per event** that creates or refreshes a contact (a shot received, a report sent), never per tick,
so a believed position stays put until new information arrives. Each kind of error has its own stream
([ADR 0018](0018-keyed-random-streams.md)), so a draw of one kind never shifts the draws of another:
- fired-upon error: the agent that is shot at draws from `RandomFor(agentId, RandomPurpose.FiredUponError)`;
- report error: the reporter draws once, when it first sends a first-hand report, from `RandomFor(reporterId,
  RandomPurpose.ReportError)`. Every squad mate who hears the report gets the same position, as from one radio message.
  Repeats, and relays by a member that has only heard, reuse the position: no new draw until the reporter's belief
  changes;
- later sources, such as detection, get a purpose of their own.

The stream gives only the random number; a parameter sets its scale. The error sizes are new values in the existing
`ObservationRules` (`src/Twin.Sim/Combat/Observation.cs`), one set per source, each marked **[PROPOSAL]** with its unit
and source, like the record's other values. Error is on by default.

**Ageing and forgetting.** The radius starts at the farthest the error of the event that set it can reach (0 for an
observed contact; Q1). A fired-upon contact's radius grows while no new information arrives, at a rate from
`ObservationRules`, and when it passes the forget radius, also from `ObservationRules`, the contact is forgotten. A
reported contact keeps its starting radius for now and is not forgotten: its growth belongs with forgetting and
"position unknown", later (decided 2026-12-19). A new observation, shot or report resets it. Growth
needs no random draw. A forgotten enemy is no longer spotted either: seeing it again is spotting it anew. An enemy seen
again, if only by its muzzle flash, while its contact is a guess from fire is observed where it is, as when it is first
spotted (review of #93). So is an enemy whose contact is a reported one: a reported position carries the report error
and is no position to keep (backlog 0015 B4.12, review of #104). In both cases the agent reports its own sighting
once. A last-seen contact seen again only by a flash keeps
its position, as the position follows only a clear view (backlog 0006, ET1).

**The two squad writers.** Both go through perception, so perception stays the only writer:
- **Briefing at resume.** The leader's copy to its members when a halt ends is a report: for each enemy a member does
  not already know, as today, it gets a `Reported` contact, as from a spot report. A member's own contacts stay. Every
  member gets the same position. The leader draws the report error only for an enemy it sees or has seen itself; an enemy it
  knows from a report or from fire is passed on as it is (backlog 0015 B4, Hugo, 2026-12-14).
- **Dropping a contact.** Breaking contact is a decision. It returns the enemies to forget, and perception removes those
  contacts. The leader's memory of the broken contact (`Squad.LastBrokenContact`) is squad state, not belief, and stays
  where it is.

**Observation off.** `ObservationRules.Off` is a tool to isolate tests, and it stays: the scenario tests of firing,
the drill, cover and squads test behaviour, not spotting, so they keep instant all-round sight (product owner,
2026-11-18, backlog 0004). It is the default of `Scenario.ForCombat()` and `ForSquad()`, used by most scenario tests
(about 470 of 760 in 2026-12); no demo, scenario file or replay uses it. One rule says what the agent believes in it:
*an agent has a contact of every enemy it sees or that has fired on it, exact when it was perceived.* So perception
still writes contacts: every enemy the agent sees now is an observed contact, and nothing is spotted, reported or halted
for. An enemy it no longer sees is dropped, not kept as last seen (review decision, 2026-12-10, backlog 0015 B2),
unless it has fired on the agent: an attacker's contact stays where the fire placed it or where it was last seen, so
the drill can take cover from it. Fire taken from an unseen enemy still gives a `FiredUpon` contact, as fire taken
counts in both modes (backlog 0015 B3). `Off` is also exact belief: its error sizes are 0 and no contact ages or is
forgotten for its age. Contacts and `CombatQueries.Knows` then agree in both modes, except for an attacker out of
sight, which the agent places but does not `Know` (`Knows` is sight with observation off). Decision code has one path,
and the scenario tests that use `Off` through `SpecShooting.Rules` run with exact belief without any test change.
Tests of error and ageing use observation on, with rules of their own.

Decided in the review of backlog 0015 B3 (2026-12-12): with observation off, decision code reads contacts, never the
truth, so the tests run the same decision code as real runs; reading the truth with observation off was rejected, as
it would give decisions a second path, which real runs never take, and need an exception to the belief boundary.
- When later parts (B5) move decisions onto belief, any new need of observation off is met within the rule above,
  not by an exception in decision code. When target choice reads contacts, `Knows` with observation off should read
  contacts too, so the two agree for an attacker out of sight.
- An all-knowing agent (a baseline of "what if it knew everything"), if ever wanted, is a mode of perception that sets
  a contact of every enemy at its true position each tick, not a path in decision code.
- Known gap: observed contacts are not logged with observation off, so a fired-upon contact that is later seen and then
  dropped stays in the replay. No replay runs with observation off; if one does, log `ContactForgotten` when such a
  contact is dropped.

**Exact belief.** With every error size 0 and no forgetting, every contact is set at the enemy's true position each
time it is set or refreshed. Decisions then come out as they do before this ADR, still through the view, except where
today's code reads the live position of an enemy between two refreshes: a fired-upon contact stays where the last shot
came from while the shooter moves, a last-seen contact stays where the enemy was last seen, and an observed contact lags
by up to `TrackStepMeters`. Exact belief is the baseline for tests of other mechanisms and for comparing a scenario with
and without uncertainty. A truth view in which decision code reads `Simulation` directly is not offered: it would bypass
the boundary.

### What uses the truth and what uses belief
- **Aimed fire** stays as it is: only at an enemy the shooter observes, resolved against the truth. That agrees with the
  rule for observed contacts.
- **Decisions** use believed positions: cover and firing-position search, the drill's choice of attacker, movement away
  from or around enemies, watch direction, the squad halt and the leader's decisions on a new enemy, defence placement
  against known enemies, and what goes into a report.
- **Fire at an unseen believed position** (suppressive or area fire on a contact) is decided as a concept: decision code
  may choose it from a contact, and the engine resolves the rounds against the truth around that spot. When and how it
  is built is open (Q4).

### Where the code goes
- `src/Twin.Sim/Belief/`: `AgentBelief`, `Contact`, `ContactSource`. Contacts are held in a `SortedDictionary` by enemy
  id, and `ComputeStateHash` includes them.
- `src/Twin.Sim/Perception/`: the code that writes belief. `SpottingSystem` moves here, and so do the fired-upon and
  report steps, which today live in `FireSystem` and `SpotReportSystem`.
- `src/Twin.Sim/Decisions/`: decision code, starting with cover search and the drill's choices. It reads only
  `IAgentView`:
  - the agent's own state: id, `OwnPosition`, posture, health, weapon, rounds, current order, and what it was told to
    remember (such as `RememberedPositions`);
  - its contacts;
  - its own side: its squad mates and, for a leader, its subordinate units, with their state as reported (exact in v1),
    through view types, never `Unit` or `Squad`;
  - the issued map, the existing `IWorldQuery`: terrain, classes and cliffs, and sight lines over it
    (`LineOfSight.Between`) through terrain and forest but not units;
  - the time and the rules (`CombatRules`, `Doctrine`, `ObservationRules`);
  - which enemies in action have fired on it (its attackers), exact in v1; where they are is only what its contacts say.

  A contact carries a posture only while the agent observes the enemy: the one it sees, refreshed every tick. Once the
  enemy is out of sight, or known only from fire or a report, the posture is unknown, as the enemy may change it unseen
  (review decision, 2026-12-12, backlog 0015 B3). Decisions take an unknown posture at its worst for the question:
  standing eyes when judging cover (they see the most), a prone target when judging a firing position (the hardest to
  hit). The replay rebuilds an observed contact's posture from `PostureChanged`, with no new log fields.
  `Simulation.FindCover` and `FindFiringPosition` take each attacker to stand where it is.

### Enforcement
A new test in `tests/Twin.Architecture.Tests` checks every type in the `Twin.Sim.Decisions` namespace:
- by reflection: no field, property, parameter or return type is `Simulation`, `Unit`, `Squad`, `EventLog` or another
  truth type;
- by a source scan, in the style of the determinism bans: no file under `src/Twin.Sim/Decisions/` names those types,
  matched as whole identifiers, so `SquadDoctrine` and the `Twin.Sim.Units` namespace still pass.

The same test checks that only types in `Twin.Sim.Perception` write `AgentBelief`. Squad code that changes belief (the
briefing at resume, dropping a contact) calls perception for it.

### Tick order
The system order of [ADR 0013](0013-system-order.md) stays. The drill still runs before spotting, so an agent that has
just gone prone or moved to cover spots from its new place in the same tick. The drill's decisions therefore read
contacts as perception left them at the end of the previous tick. A fired-upon contact is written where `FireSystem`
runs, so the drill sees it on the next tick, just as it sees its attackers today: no new lag. A contact from spotting
reaches the drill one tick later than today's live read: 50 ms at the default 20 Hz, 500 ms at the 2 Hz of scenario
files and spec tests (ADR 0005). Both are accepted: even 500 ms is below the base spotting times the contact itself took
(1 to 1.5 s, `ObservationRules`). A spec test that shows the lag matters at 2 Hz reopens this. The fired-upon and report
steps move into perception code but keep the places of `FireSystem` and `SpotReportSystem` in the order. The priority
rules P1–P15 of ADR 0017 keep their meaning; only their inputs change from true to believed positions.

### Event log
Existing position fields keep their meaning ([ADR 0014](0014-event-log-compatibility.md)).
`ContactReported.AttackerPosition` stays the true position and gains an optional `believed`.
`SpotReceived.EnemyPosition` is already the reported position, the belief; it gains an optional `radius`, the heard
contact's radius, and an optional `actual`, the enemy's true position at that moment (backlog 0015 B4). `KnownEnemySnapshot` keeps its position (it is already the known position) and gains
optional `source`, `time` and `radius` fields. A new `ContactLost` event marks an observed contact becoming last
seen (out of sight, or either side out of action); seeing the enemy again logs `EnemyTracked`, so the replay rebuilds
observed and last-seen contacts (fired-upon and dropped contacts follow in B3). None of this bumps the version
(ADR 0014, rule 2); the golden log gets lines for the new fields. The replay client can then show truth and belief side
by side.

### Order of work
Each step is a part of one backlog item, with spec tests first:
1. Belief types, `IAgentView`, the empty `Decisions` namespace and the architecture test. No behaviour change.
2. `KnownEnemies` becomes `AgentBelief` contacts with time and source, in every system that reads it and in the event
   log snapshot; observation off writes observed contacts. The briefing at resume and dropping a contact go through
   perception. No behaviour change with observation on. Tests with observation off whose outcome changes (code that read
   only `KnownEnemies`) are reviewed by a person.
3. Fired-upon contacts with error. The drill and cover search move to `Decisions` and use believed positions. This
   changes behaviour.
4. Reports carry the report error, the briefing at resume too.
5. The remaining decisions move behind `IAgentView`: target choice, watch direction, the squad halt and the leader's
   decisions, defence placement, and the firing-position search (its `ShotHeard` reads and its sight check of unspotted
   enemies).

## Alternatives considered
- **A separate assembly for decisions.** The compiler would enforce the boundary, but it needs new projects and solution
  edits, and a large move of internals while the interface is still changing. Revisit when a planner arrives: one
  planner behind one interface is easy to move into its own assembly.
- **Convention and review only.** This is how the current leaks got in.
- **No position error in v1** (exact positions that only go stale). Simpler and independent of the seed, but it hides
  the cases where agents act on wrong information. With keyed streams the error costs little and disturbs no other
  draw; exact belief stays available as a setting.
- **Error drawn every tick.** Believed positions would jitter, and decisions could flip back and forth.
- **Observed contacts moved every tick** instead of by `TrackStepMeters`. Exact, but it changes today's tracking
  (backlog 0006 ET1) and its tests for no gain in v1.
- **A switch that lets decisions read the truth.** It would keep today's behaviour without the view, but every decision
  would need two code paths and the boundary could not be enforced. Exact belief gives nearly the same baseline.
- **Uncertain identity and probabilistic tracks now.** Recommended in the long term, but too large for one step.

## Consequences
- Agents can be wrong about where an enemy is, so behaviour is more realistic and less optimistic.
- **Seeded results change once more:** drill and cover outcomes, contact report positions and the recorded replay. Each
  changed test is reviewed by a person (golden rule 5). Landing this right after ADR 0018 means one review of the
  changed seeded tests instead of two. Open pull requests that touch the same systems land first or are rebased.
- New decision code cannot read the truth by accident: the architecture test fails first.
- Tests that depend on believed positions are checked over several seeds, not one.
- **Known simplifications in v1**, each a later decision:
  - contact identity is exact;
  - the agent's own position is exact (read as `OwnPosition`, so navigation error can be added in one place);
  - friendly positions are exact;
  - the issued map is the true terrain;
  - a heard shot creates no contact;
  - an agent in the drill with no enemy in sight holds fire and does not look for one (B5 turns its watch toward the
    believed attacker; active search is later);
  - a muzzle flash is seen only along a sight line, which is not symmetric (a prone eye sees less); the direction of
    a flash without one, at night for example, is later; where on the shooter the flash is seen is Q7;
  - a shot that makes a fighter go prone is judged from the prone eye (the open line is judged after the pressure
    forces the fighter down), so it gets the full error, not the open-line half; open, a small follow-up (backlog 0015,
    task 6, item 3);
  - a hidden enemy that keeps firing logs an `EnemyTracked` and `ContactLost` pair per burst; readers filter them,
    the log stays as it is (ADR 0014).
- The view is the natural input for a planner if the team chooses one. The boundary does not depend on that choice.

## Open questions
Recorded only; the values they need are **[PROPOSAL]** values until decided.

- **Q1: error sizes** per source (bearing, range, report), and the source behind each value. Starting values for
  backlog 0015 B3 (2026-12-10), all **[PROPOSAL]** placeholders with no source yet. Each error is uniform within its
  bounds, so tests can check "within the error":
  - fired upon: bearing within ±15°, range within ±40 % of the true range; half that over an open line to the shooter
    (one along which it would see the muzzle flash, as across a lake), as flash and dust give a better guess than sound
    through forest (decision 2026-12-10);
  - repeated fire from the same shooter: each new guess is fused with the fired-upon contact already held, weighted
    by `1/radius²`, the old radius grown by its age; the fused radius is `1/√(1/r_before² + 1/r_shot²)` (backlog 0015,
    sprint task 2a; the developer's decision of 2026-12-17, not yet confirmed by the product owner);
  - report: bearing within ±10°, range within ±20 % of the range from the reporter to its believed position;
  - the starting radius is an upper bound (decided 2026-12-19; it replaces "a size, not a bound" of 2026-12-14): the
    farthest both errors together can put the believed point from the true one, `r · √(s² − 2s · cos θ + 1)`, with s
    the largest range factor and θ the largest bearing error. That is about 0.51 · r under fire (0.25 · r over an
    open line) and 0.28 · r for a report. Forgetting reads it, the rule that fire does not replace a sighting reads
    it, and the fusion of repeated fire above reads it as the weight. A fused radius is smaller than both and is no
    bound: whether fusion should keep one is open, with its confirmation by the product owner.
  - the distance of 10 m after which a squad member reports an enemy's move again (`SquadDoctrine.TrackReportMeters`;
    backlog 0015, task 6) has no source yet either.
- **Q2: growth rate and forget radius**: one general value, or one per enemy type? One option: the radius grows at the
  enemy type's top speed, so one common forget radius still forgets fast vehicles sooner than infantry. Starting values
  for B3 (2026-12-10), **[PROPOSAL]** placeholders: one growth rate for all, 1.5 m/s (walking infantry, the only enemy
  type today), and a forget radius of 250 m. With these a fired-upon contact from near is forgotten after about
  2.8 min, and one from farther away sooner: one from beyond about 495 m starts past the forget radius (0.51 × range) and
  would be forgotten at once. So a fired-upon contact is remembered at least 60 s after the last shot, **[PROPOSAL]**:
  fire is never ignored, however far it comes from, and a sniper who keeps firing stays a contact (decision
  2026-12-10). Later the growth rate should depend on the enemy
  type (infantry or a tank, for example) and on the situation (faster when the enemy breaks away from the fight, for
  example); only the rate changes, not the decision code or the tests.
  Fusion (Q1) has a side effect here: it makes a fired-upon contact's radius smaller, so the contact reaches the forget
  radius later, and a sharp belief that has become wrong (the shooter ceased fire and moved) lives longer. In
  `st1-firedupon` b-hold's belief of red-1 ends at a radius of 22 m instead of 51 m and is kept about 19.5 s longer (measured 2026-12-17, before the starting
  radius became an upper bound),
  while red has walked 60 m away. Open for the product owner, together with beliefs that age while the enemy moves
  (backlog 0015, sprint task 1) and part 2b.
- **Q3: heard shots**: should a heard shot create a contact, with a larger error than a shot received, and when?
- **Q4: fire at an unseen believed position**: when it is built, and how: who decides it, how large the target area is,
  how rounds and hits are resolved against the truth, its ammunition cost, and whether the contact's radius must be
  under a limit to fire at it. A first answer for one case: the machine gunner's cover fire during a bound, at
  the known enemies near the bounding team (backlog 0016, parts D0 and D1).
- **Q5: dug pits** (backlog 0014, in review at the time of writing) change the terrain during a run. Are they on the
  issued map: all pits, only the own side's, or the enemy's only once seen?
- **Q6: routing on belief**, later. v1 routes on the true terrain through `IWorldQuery`, so any of these can replace it
  in one place: (a) random error on the issued map, drawn once per run and smooth over space; (b) an issued map that is
  older or coarser than the truth; (c) learning while moving: when the engine refuses a move (an unmapped cliff), the
  agent adds it to its map and plans again. (b) needs (c).
- **Q7: where a muzzle flash is seen**: at the shooter's aim point, as today, or at its eye height? A muzzle is at
  about eye height, and a line that is clear from the shooter's eye to its target is also clear from the target's eye
  back. So at eye height a shooter that sees its target and fires shows its flash to it, forest allowing; today a prone
  target can miss it (backlog 0015, task 6, item 2). It changes who spots whom in a fire fight, so it needs spec tests
  and the PO's view first.
- Refused orders with a reason, and orders from a planner during a drill, are ADR 0017's open points 10 and 9. They are
  not needed in v1, but are needed before a planner can plan again.
