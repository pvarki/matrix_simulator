# 0014. Soldiers dig pits that protect them from fire

**Status:** decided (2026-12-07); P1 specified, reviewed and implemented (2026-12-07); P2 decided, specified, reviewed
and implemented (2026-12-07); P3 decided and implemented (2026-12-07), with no new tests; the developer watched the
replay and found the digging in works well (2026-12-07). The review of PR #73 found gaps (2026-12-08); the fixes are
specified as tests and implemented (2026-12-08). The points under "Decided" were confirmed by the developer.
Everything marked **[PROPOSAL]** is a starting value or a design to confirm. Builds on the hit model of
[0002](0002-shooting.md), the position search of [0007](0007-defensive-position-single-fighter.md) and
[0008](0008-improving-a-defensive-position.md), and, for its demo, on [0013](0013-exchange-and-backup-positions.md).

Source: the developer, 2026-12-07.

## Story
A soldier with nothing else to do digs a pit where it stands. The longer it digs, the better the pit protects it: a
fully dug pit cuts the chance of being hit by 90%. Pits stay on the map: a soldier who leaves its pit can come back
to it, and others can use it and deepen it. When fighters choose a position, a good pit makes a spot more attractive.
In the replay I see a small marker on the ground at every pit that protects by at least half.

## Decided (2026-12-07, developer)
- **Protection.** A pit's protection p grows with the time dug into it, t, halving the gap to 90% every 30 minutes:
  p(t) = 0.9 · (1 − 2^(−t / 30 min)). That is 45% at 30 min, 50% at about 35 min, 67.5% at 1 h, 78.75% at 1.5 h,
  and it approaches 90% without reaching it.
- **The hit chance.** In a pit, the target's size factor for its posture (standing 1.0, crouching 0.7, prone 0.4) is
  replaced by the better of the two: min(size factor, 1 − p). A deep pit then counts instead of the posture (0.1
  instead of 0.4 when fully dug); a shallow one never makes a fighter easier to hit than lying in the open. The forest
  transmission and every other factor of the hit chance stay as they are.
- **Hit chance only.** A pit does not change suppression from near misses, being seen, or line of sight. A later
  ticket can add those.
- **Who digs: any idle soldier.** A soldier digs whenever it is doing nothing else: standing still and idle, not
  firing, not suppressed or pinned, not in the contact drill. That includes a halt on a move, which leaves a shallow
  pit behind.
- **Pits stay** on the map, and anyone can use one: a soldier standing in a pit is protected by it, and deepens it if
  it digs.
- **Choosing a position.** A pit adds to the score of a spot (0007, 0008): the better the pit, the more points.
- **The marker.** The replay draws a small marker on the ground at a pit once its protection reaches 50%.

## Decided for P2 (2026-12-07, developer)
- **A fighter looks for pits.** Its search scores spots on a 2 m grid laid from where it stands, so a pit (1 m
  radius) often lies between the grid's points. The search therefore looks at the deepest pits in the ground it
  searches as spots of their own, five at most, and the walk to a pit ends at its centre.
- **Criterion 10 with a pit dug beforehand.** A calm fighter looks for a better spot every 10 s and stops after four
  looks that find nothing, about 40 s; its own pit is then under 3%. So the test gives it a pit dug for an hour, and
  how often it looks stays as it is.
- **Only pits worth a look** (decided while implementing): the search looks at a pit only if it adds at least 0.03
  to a score, the least gain that moves a calm fighter (0008's `MinGain`), about three and a half minutes of digging.
  Every soldier standing idle starts a pit on its first tick, and in `st3-forest` the leader's first search spent 300
  of its 1500 sight lines on five pits half a second deep.
- **The weight stays 0.4**, as cover's: a pit dug for an hour adds 0.3, a full one at most 0.4. In calm time an undug
  forest edge (about +0.45 over open ground) still beats a fully dug pit in the open; in the first choice a pit dug for
  an hour beats a forest edge (+0.25).

## Decided for P3 (2026-12-07, developer)
- **Pits a scenario places stay unlogged.** Only tests place pits (`AddPit`); the demo digs its own, so it starts with
  none. The replay marks the pits that reach 50% while it runs.
- **The marker:** a dark ring at the pit, 1.5 m across but never under 20 px, so it shows at the demo's zoom; drawn
  under the soldiers. The replay's event list reads "pit-3 dug in". First decided at 8 px; changed while implementing,
  as the replay draws 1 px per metre and a soldier's dot is about 12 px across, so an 8 px ring under a soldier in its
  pit would not show. At 20 px it shows around the soldier and around the ring of its remembered position.
  **[PROPOSAL]** 26 px, found in review: a squad leader's ring is 22 px across and drawn over the pit's, so the leader's
  pit would not show at 20 px. As the replay zooms the whole picture, the minimum always applies there: the ring is 26 m
  across on the map, and neighbours' rings cross.
- **No new tests.** P3 changes only the replay client and the demo's script, which no test project reaches (as 0013's
  client markers and hilltop demo). The developer checks it by watching the replay.

## Terms
- **Pit:** a hole at a fixed point on the map. It has a centre, a time dug and an id. Its protection follows from the
  time dug.
- **In a pit:** a soldier standing within the pit radius of its centre (the nearest such pit, if more than one).
- **Dug in:** a pit's protection has reached the marker level (50%).

## What already exists and is reused
- `HitModel.Probability` (`src/Twin.Sim/Combat/LineOfSight.cs`): P0 · exp(−d / falloff) · T · Size(posture) · the
  shooter's factors. `FireSystem` calls it for every shot (`CombatSystems.Fire`).
- `Unit.Activity` (`Idle`, `Moving`, `Suppressed`, `Pinned`, `ChangingPosture`, ...), `Unit.Velocity`, `Unit.Drill`,
  `Unit.IsSuppressed`, `Unit.FlashUntil` (when the last shot's muzzle flash ends).
- The position score (`DefendPositionSearch.Looker`, `PositionScore`): weighted terms such as cover (0.4) and field
  of fire (0.4). `PositionScore`'s later terms are written to the log only when they are not zero (ADR 0014).
- ADR 0013's system order; `SystemOrderTests` pins it.
- The replay client draws from the event log (`ReplayLayer`).

## Model **[PROPOSAL]**
- **Rules:** a new `DiggingRules` record on `SimulationConfig` (`Digging`), with `Default`:
  - `Enabled = true`
  - `MaxProtection = 0.9`, `HalfGapSeconds = 1800`
  - `PitRadiusMeters = 1.0`
  - `QuietAfterShotSeconds = 30`: a soldier that fired within this time is still fighting, not idle
  - `MarkerProtection = 0.5`
  - `ScoreWeight = 0.4`, as cover's
- **The test kit** switches digging off in `Scenario.Create()`, so existing tests keep their meaning; this ticket's
  tests switch it on (`WithDigging()`), as 0013 did with the preparation.
- **State:** `Pit(Id, Centre, DugSeconds)` in a list on the simulation, in id order (`pit-1`, `pit-2`, ...), added to
  the state hash. Pits are never removed.
- **A new system, `DiggingSystem`, last in the tick** (row 15 of ADR 0013, after `ObservationSystem`), so it sees
  where everyone ended the tick and who fired in it. For each unit with a combatant, in id order:
  - It digs when its activity is `Idle`, its velocity is zero, it is not suppressed, it has no contact drill, and it
    has not fired for `QuietAfterShotSeconds`.
  - A digger in a pit deepens it; one in none starts a new pit at the point where it stands.
  - A pit deepens by one tick per tick, however many dig in it: two soldiers dig no faster than one.
  - When a pit's protection first reaches `MarkerProtection`, the system logs `PitDug(Time, AgentId, PitId,
    Position)`, with the digger that got it there (the first in id order).
- **The hit chance:** `HitModel.Probability` takes the target's pit protection (0 when not in a pit), and the size
  factor becomes min(Size(posture), 1 − p). `FireSystem` passes the protection of the pit the target stands in, and
  only while it stands still: one on the move is not protected (review of PR #73, **[PROPOSAL]**).
- **The position score:** a new term `Pit` = p / `MaxProtection` (0 to 1) of the pit at the spot, weighted by
  `ScoreWeight` in both the full and the calm weights, and in the quick look. `PositionScore` gains `Pit` (0 by
  default), written to the log only when it is not zero, after the other terms. Teammates in a pit are kept apart by
  the spacing term, but not from a deep pit (review of PR #73). The squad leader's estimate of a place (0009 D3) scores
  its spots the same way, so a pit counts there too when one of its spots lies in it; the leader does not look for
  pits. While a squad looks for its exchange and backup positions (0013), the pits at its remembered primary spots
  count for nothing (review of PR #73, **[PROPOSAL]**).
- **Looking at pits:** `DefendPositionSearch` gives the deepest pits whose centre lies in the ground it searches (the
  ordered area for the first choice; for the calm improvement, within 40 m of the fighter and not too far outside the
  area) the full score as spots of their own, deepest first, older first among equals, at most five
  (`PitsLooked`, internal, **[PROPOSAL]**). A pit is a spot if the walk reached one of the four grid points around its
  centre from which a step onto the centre keeps the rules of every step (no leaving the forest without a permit, no
  cliff, no slope too steep), the nearest such point first; the way there ends with that step. A pit out of reach
  takes no place among the five. Its looks count against the search's effort, and they come before the lattice's, so
  a deep pit is never left out for want of effort.
- **Events (v1 log, ADR 0014):** `PitDug` is new, with a golden line in
  `tests/Twin.Sim.Tests/Core/Data/event-log-v1.jsonl`; `PositionScore`'s `"pit"` is written only when it is not zero.
- **Queries** (public, for the tests and later the client): `Simulation.Pits` in id order; `Simulation.AddPit(centre,
  dugSeconds)` for a pit a scenario starts with (a negative time is an error); `Simulation.PitOf(unitId)`; and
  `Simulation.HitChance(shooterId, targetId)`, the chance that an aimed shot fired now would hit. An unknown unit is an
  error, as for `GetUnit`. `DiggingRules.Protection(dugSeconds)` gives the curve.
- **Switched off,** `Enabled = false` stops the digging only: pits already on the map still protect and still count.
- **The replay client:** on `PitDug`, a small dark ring about 1.5 m across (at least 26 px) on the ground at the pit,
  drawn under the units; in the event list, "pit-3 dug in".
- **The demo** (`St3HilltopDemo`): red appears once every blue member's pit at its remembered primary spot is dug in
  (a `PitDug` within the pit radius of the spot, whenever it was logged), or 40 min after the squad is
  prepared, whichever comes first; still after 3000 s at most if the squad never finishes preparing. Its outcome line
  says when the last primary pit was dug in.

## Findings while implementing P1 (2026-12-07)
- **The hit chance has one home.** `CombatQueries.HitProbability` gives the chance of a shot both to `FireSystem` and
  to the new query `Simulation.HitChance`, so the tests read the same number a shot uses. The pit is looked up at the
  target's position when the shot is fired.
- **Who fired lately:** `Unit.LastShotAt`, set by `FireSystem` for every shot and in the state hash. A soldier digs
  again `QuietAfterShotSeconds` after its last shot.
- **Which pit:** a soldier is in the nearest pit within 1 m of where it stands; of two equally near, the older one. A
  digger in none starts a pit where it stands, so a soldier who halts 1.5 m from an old pit digs a new one beside it.
- **The demos hardly change.** With digging on, `st3-forest`'s log is byte-identical: no pit reached 50%, and no hit
  draw fell between the old and the new chance. A pit below 30% (about 22 min of digging) cannot beat crouching's
  0.7, so shallow pits change nothing for a crouching soldier. `st3-hilltop`'s log is the same but for three
  `PitDug` lines late in the fight (3841–4121 s); the outcome is unchanged. P3 makes red wait for the pits.
- **Pinned counts on the tick of the hit.** `FireSystem` pins a soldier it hits, but its activity shows it only from
  the next tick's `CombatStatusSystem`. So the digging asks the health too, not only the activity (found in review;
  `DiggingSystemTests` tests each reason not to dig on its own).
- **The drill has no end of its own.** It ends with a new order, a squad command or going out of action. A lone
  fighter that has been in contact and gets no order does not dig again; a squad member digs again once its leader
  commands it. This follows "not in the contact drill" as decided.
- **The rules are checked** where they enter the simulation: `MarkerProtection` must lie above 0 and below
  `MaxProtection`, or no pit could cross it and `PitDug` would never be logged; `AddPit` rejects a centre off the map.
- **C17 is wall-clock bound.** In one `./dev check` run, the st1 tick-time test (0009 C17) went over its 1 s limit
  while the scenario suite ran alongside it. Alone it passed three times out of three, and the next `./dev check`
  passed. It runs with the test kit, so digging is off in it: the miss was load on the machine, not the pits.

## Findings while implementing P2 (2026-12-07)
- **A pit as a spot** is reached by way of the nearest of the four grid points around its centre that the walk
  reached, then a step onto the centre. That step keeps the rules of a step on the grid (`CoverSearch.Grid.CanStepOff`):
  the first version did not check it, so a fighter in forest without a permit could be led out onto a pit just beyond
  the edge (found in review). Pits out of reach no longer take a place among the five. `SpotsLooked` counts the pits
  looked at.
- **The pits' looks cost the lattice.** Five pits take up to 300 of the 1500 sight lines before the lattice; in a
  300 m area the first pass then scores about six lattice spots in full instead of ten. That is the price of never
  missing a deep pit; with digging on it applies wherever pits worth a look lie in the area.
- **The lattice does not count the pits' looks.** The first pass still scores up to ten lattice spots with a field of
  fire, besides the pits; a pit at a grid point is that point's full score, and the lattice does not repeat it.
- **A soldier's own shallow pit counts.** From its first tick an idle soldier's spot carries its pit: 0.0075 after
  20 s. So the scores of every defence change a little, and with them later choices. `st3-forest` keeps its course
  (two placements, both good enough, red at 784 s) but the fight ends otherwise: blue 3 and red 2 out of action
  (before: blue 4, red 2). `st3-hilltop` is prepared at 1850 s and red appears at 1910 s (before: 1967 s and 2027 s);
  the fight ends as before, blue 2 and red 3.
- **Wall-clock tests under load.** In some `./dev check` runs C17 (st1 tick time, 0009) or C8 (st1 position choice,
  0007) went over its 1 s limit while the scenario suite ran alongside. Alone they take 350 to 380 ms and about 190 ms,
  as before P2; the next runs passed. Worth a look of its own: those tests could run apart from the others.

## Findings while implementing P3 (2026-12-07)
- **The hilltop demo** (`./dev replay st3-hilltop`): the squad is prepared at 1850 s, as after P2. Its nine primary
  pits are dug in between 3537.5 and 3816.5 s, and red appears at 3816.5 s, about 33 min after the squad was prepared,
  so before the 40 min limit. First shot at 3892 s; 1720 shots; nobody out of action on either side (after P2, with red
  at 1910 s and no pit dug in: blue 2 and red 3). The run ends at 7042 s.
- **Only the primary pits are marked.** Every halt leaves a pit, the rehearsals' too, but none of those reach 50%: the
  log has nine `PitDug`, one at each primary position.
- **`st3-forest` is unchanged:** its log is byte-identical to the one after P2; nobody stands idle long enough there
  for a pit to be dug in.
- **The demo's end** (developer, 2026-12-07, after watching it): it ended 300 s after the last shot, at 4901 s, while
  red's support team was still on a bound. It now ends once nobody has fired for 10 min and nobody is on the move. Red
  bounds on: one more burst at 5183 to 5453 s (r-k1 pinned, then wounded), then red's bounds into the blue line, until
  its last soldier stops at 7042 s. The only lull longer than a minute is 582 s, from 4600.5 to 5183 s. An end at
  7042 s leaves little room under the replay's usual limit of 7200 s, so the demo runs for three hours at most (found
  in review).
- **Why nobody fires after 5453 s: the ammunition reserve** (2026-12-07; first written down as a matter of sight,
  which was wrong: `EnemyTracked` is logged only when an enemy moves a step, so a still enemy is not tracked though
  known). Every soldier who fired is down to the reserve: fire without an order stops when 20% of the rounds are left
  (0003), and each rifleman fired 120 of its 150 rounds, each machine gun 400 of 500, most of them within six minutes.
  Red's last shot was at 5283 s, blue's at 5453 s. Only a `FireAt` order uses the reserve and nobody gives one, so not
  even an enemy 5 m off is fired on: the reserve stops returning fire too. The 1720 shots, at 126 to 200 m, hit five
  times; nobody went out of action. Red's attack does not weigh its own rounds, so it bounds on, across the open field
  (r-pj from about 5950 to 6190 s) and into the blue line, and stands there: there is no close combat. 0006 found the
  same (BC4b) and left a squad out of ammunition to a ticket of its own.
- **Three blue soldiers never fired.** k2, vj and t1 spotted reds from 3936 s on and still have all their rounds; at
  the end vj and t1 stand 21 m from r-k2. Not explained yet; their fire areas from the leader's fire distribution are a
  guess.

## Review of PR #73 (2026-12-08)
Two reviews: xenial requested changes, Valdorama42 commented. Their points were checked against the code, the
`st3-hilltop` log and runs of the demos. The fixes are specified as tests and implemented (findings below).
- **A soldier on the move through a pit was protected by it.** The hit chance looked the pit up at the target's
  position, whatever the target did. **[PROPOSAL]** A pit protects a soldier standing still in it (zero velocity),
  whatever else it does: idle, firing, suppressed, pinned or changing posture. A soldier on the move through a pit is
  hit as in the open. The reviewers proposed "idle and still"; that would take the pit from a soldier suppressed or
  pinned in it, exactly when it is under fire. Being *in* a pit (`PitOf`) stays a matter of where the soldier stands.
  Tests: `PitStandingStillTests`. The walk through a pit fails now; stopping in a pit, and keeping it while
  suppressed, pinned or changing posture, already pass and guard the rule.
- **Exchange positions are drawn to the primary pits** (0013). The exchange searches look in the same area as the
  primary one, where the primary pits lie. In the `st3-hilltop` log, rj's remembered left exchange spot is vj's
  primary pit (the pit added only 0.008 there), and the pits decided two moves that later improvements undid: t1 into
  kk's pit at 502 s, and kk into j1's at 794 s. It stays small there only because the rehearsals follow the occupation
  at once: the primary pits were at most about 10 minutes deep, worth at most 0.085 of a score. With pits dug for two
  hours at the primary spots, 8 of 9 left exchange spots and 7 of 9 right ones fall in primary pits on the test's
  ground; in the right exchange, rj, j1 and pj stay in their own. **[PROPOSAL]** While the squad looks for its exchange
  and backup positions, the pits at its remembered primary spots (within the pit radius of one) count for nothing, in
  the members' searches and in the leader's estimate of a place, and are not among the pits looked at. Tests:
  `DefencePreparationPitTests` run the preparation with and without such pits, up to the right exchange positions,
  and expect the same events. The backup band lies 100 to 200 m behind, out of reach of the primary pits.
- **A deep pit draws teammates together** (found while writing those tests). The pit term counts at every point within
  the pit radius, and a pit dug for two hours adds 0.375 to a score, more than the spacing term takes off for a
  teammate 1 m away (0.4 · about 0.83). With the pits above, rj and j2 took left exchange spots at the edge of pj's
  pit, 1 m on either side of pj. The proposal above takes it out of the exchange searches; elsewhere it is an open
  question.
- **The hit model took any protection.** `HitModel.Probability` is public, and a protection above 1 gave a negative
  chance. That cannot happen inside the simulation (the configuration keeps `MaxProtection` within 0 to 1), but a
  protection outside 0 to 1 becomes an error, as a negative time dug is. Tests: `PitProtectionRangeTests`.
- **A pit placed already dug in is never logged** (decided for P3) had no test: `PlacedPitLogTests` (passes).
- **The pit count and its cost** (a Release build): `st3-hilltop` ends with 137 pits after 7042 s, 99 of them by the
  end of the preparation; 108 were never worth a look, and 89 were dug for under a minute. `st3-forest` ends with 86
  after 1901 s. A squad on the move leaves a pit every 6 to 10 s, its members idle at their slots included:
  `st1-patrol` 51 in 407 s, `st1-hill` 63 in 416 s, `st1-contact` 76 in 742 s, nearly all under a minute deep. Finding
  the pit at a point scans the whole list: about 0.6 µs at 137 pits, so once for every soldier every tick costs about
  10 µs of a 1.6 ms tick. Small now, but it grows with every halt, so a grid index finds the pit at a point instead
  (implement phase; the behaviour stays, and the tests of which pit a soldier is in cover it). No new wall-clock test:
  C8 and C17 already miss their limits under load.
- **`SpotsLooked` counted a pit on a lattice point twice**, once for the pit's look and once in the lattice, and the
  lattice gave that point a quick look after its full score. To fix in the implement phase **[PROPOSAL]**: the spot
  counts once and the quick look is not repeated. Only the logged count and a few sight lines change.
- **Settled without a change:** the base branch (0013's PR #72 is merged); a pit protects enemies too (intended: anyone
  can use one); the conflict with #71 is in the golden log, where this ticket's lines follow 0013's at t = 118 and 119,
  so whichever PR merges second re-times its lines.

## Findings while implementing the review fixes (2026-12-08)
- **Standing still is zero velocity.** The hit chance takes the target's pit only while its velocity is zero. Every way
  a soldier stops sets it to zero: arriving, an order ending, the contact drill, a follower at its slot, a leader held
  by its squad, and each combat state (suppressed, pinned, changing posture: `CombatQueries.UpdateActivity`, each tick
  before anyone moves or fires). So stopping in a pit already kept the protection, and only the walk through a pit
  needed the fix. A member moved by `FiringPositionSystem` moves after `FireSystem`, so a shot sees its velocity of the
  tick before (ADR 0013). Two older gaps, found in review, are an open question below.
- **Which paths set the primary pits aside** (`DefencePreparation.PitsSetAside`): the squad's own, as for the crossing
  permits: a following member's choice of a position the squad gave (`DefendPositionMovement.Begin`), its looks for a
  better one (`DefendPositionImprovement`), and the leader's estimate of a place (`SquadDefending`, asked once a tick
  for the leader). An operator's `DefendPosition` sets none aside, nor does a member detached from its squad. A pit set
  aside still protects whoever stands still in it; it only scores nothing. As a soldier is in the nearest pit only, a
  pit set aside also hides another pit that overlaps it, so criterion 14 ("the same events") holds where no other pit
  lies within 2 m of a primary pit, as in its test.
- **The grid index:** cells two pit radii across (2 m), each holding its pits in the order they were made; the pit at a
  point is still the nearest within the radius, the first made of equals (P1's tests of which pit a soldier is in
  straddle a cell edge). A lookup looks at the cells around the point only, so its cost no longer grows with the pits
  made: 160 to 190 ns at the 138 pits `st3-hilltop` ends with (a Release build; about 0.6 µs before), about 3 µs a
  tick for every soldier once (about 10 µs before). The review found that a point far off the map gave cell numbers at
  the end of the integer range, where the loop over the cells never ended; the cell numbers now stop far beyond any
  map (`PitIndexTests`).
- **`SpotsLooked`** counts a pit on a grid point once, and neither the lattice nor its halving looks at it again (the
  halving was found in review).
- **The demos.** `st3-forest` is byte-identical. In `st3-hilltop` the left exchange step is the first to change
  (266.5 s on): the primary pits no longer add to the members' scores there (before: 0.03 to 0.08), and no remembered
  exchange spot lies in a primary pit (before: rj's left one was vj's pit). The rehearsals take 80 s longer, so the
  squad is prepared at 1930 s (was 1850 s), its pits are dug in at 3896.5 s and red comes 80 s later. The fight is the
  same, 80 s later: 1720 shots, the same five hits, nobody out of action; the run ends at 7122 s. The other built-in
  demos (`st1-combat`, `st1-ambush`, `st1-patrol`, `st1-hill`, `st1-contact`, `st3-defend`, `st3-contact`,
  `st3-attack`, `st3-squad`) are byte-identical: no hit draw in them comes out differently.
- **C17 under load:** in one `./dev test` run (Debug, the test projects in parallel) C17's slowest tick passed its 1 s
  limit. Alone it takes about half a second, before and after the change (three runs each: 474 to 519 ms before, 515
  to 565 ms after), and `./dev check` passed.

## Findings after merging main again (2026-12-15)
Main was merged in twice that day: first up to #91, then #102 (0015 B3).
- **Conflicts.** `FireSystem` keeps `CombatQueries.HitProbability` and draws the hit from main's keyed stream,
  `RandomFor(shooter, Fire)` (#76, ADR 0018). In the golden log main has added six lines since this ticket's: `RunStarted`
  (65), `ContactLost` (66), `FormationChanged` (67), `FiredUpon` (68), `ContactReported` (69) and `ContactForgotten` (70).
  This ticket's lines move to t = 122 and 123 (lines 71 and 72). #102 moved the search grid from `CoverSearch.Grid` to
  `Decisions/SearchGrid`; this ticket's `Spacing`, `CanStepOff` and `MayCross` moved with it, unchanged. In ADR 0013's
  table, row 10 has both sides' additions; the other rows are taken from whichever side changed them.
- **`SpotsLooked`** now has a test (`PitSpotsLookedTests`): a pit at the bare search's own lattice point leaves the count
  as it is (52). With the old counting it is 53.
- **The demos, against main at #102.** Every random draw has changed since the numbers above (#76). `st1-combat`,
  `st1-ambush`, `st1-patrol`, `st1-hill`, `st1-contact` and `st3-defend` are byte-identical to main (apart from
  `RunStarted`). `st3-contact` differs only in the pit term of position scores. The rest change:
  - `st3-hilltop`: prepared at 1930 s (main: 1967 s), all nine primary pits dug in between 3656.5 and 3896.5 s, red
    moves at 3897.5 s and the first shot is at 3965 s. 1360 shots, 12 hits; blue loses 5 out of action, red none. The
    run ends at 7381 s. Of the 10 hits on blue, six struck a soldier standing in a dug-in pit (a pit cuts the chance by
    90%, not to nothing).
  - `st3-forest`: no pit reaches 50%. The position scores' pit term changes the squad's places, so the fight differs:
    615 shots and 7 hits (main: 1073 and 6), ending at 1228.5 s (main: 1262 s).
  - `st3-attack`: 336 shots and 11 hits (main: 363 and 10); red loses 5 out of action, as on main.
  - `st3-squad`: only the scores of the squad's places change; no shots on either branch.
- **Wall-clock tests under load:** SM10 (17 s budget) and C17 (1 s a tick) failed in full `./dev check` runs. Alone,
  both pass, and the branch takes as long as main: SM10 about 16 s and C17's slowest tick about 355 ms on both.

## Stages (each a small pull request, tests first)
| Stage | Content |
|---|---|
| **P1** | Pits, digging and the hit chance; `PitDug` |
| **P2** | Pits in the position score |
| **P3** | The replay marker, and a demo in which a squad digs in before red attacks |

## Acceptance criteria (draft)
P1:
1. A soldier standing idle digs a pit where it stands. After 30 min of digging its protection is 45%, after 1 h
   67.5% (within a tick's digging).
2. A soldier does not dig while it moves, changes posture, is suppressed or pinned, is in the contact drill, or within
   30 s of its last shot.
3. A pit stays when its soldier leaves it, with the protection it had. Another soldier who stands in it is protected
   by it and deepens it further.
4. Two soldiers in the same pit dig it no faster than one.
5. The hit chance (pure `HitModel` tests): a target in a pit gets min(size factor, 1 − p) in place of its size factor.
   Standing in a fully dug pit gives 0.1 of the open-ground chance; prone in a 45% pit stays 0.4 (prone is better);
   prone in a 67.5% pit gives 0.325. Forest transmission still multiplies.
6. In a fight, the shooter's hit chance on a dug-in target uses the target's pit; a target that leaves its pit loses
   the protection.
7. `PitDug` is logged once per pit, when its protection first reaches 50% (about 35 min of digging), with the pit's
   position.
8. Determinism: the same run twice gives the same events and state hash, pits included. `PitDug` round-trips through
   the log, and a golden v1 line is appended.

P2:

9. A spot with a pit scores `ScoreWeight` · p / 0.9 more than the same spot without one, every other term unchanged
   (DPP1). On ground where every spot is alike, a fighter ordered to defend an area chooses a deep pit in it, though it
   lies off its search grid, and stands at its centre (DPP2). Of two pits it takes the deeper, though it lies farther
   (DPP3); among more pits than it looks at, it still finds the deepest (DPP4). A pit outside the area does not draw
   the first choice; in calm time a fighter in the open moves into one in reach (DPP5).
10. A fighter in a pit dug for an hour stays in it in calm time, where without that pit it moves into a shallower one
    nearby (DPP6).
11. `PositionScore`'s `pit` round-trips through the log, written last and only when not zero, and logs without it
    still read (`PitScoreEventLogTests`); a golden v1 line is appended (72).
    Added while implementing: a pit worth less than 0.03 is not looked at; one worth more is
    (`DefendPositionShallowPitTests`). A fighter in forest is not led out onto a pit beyond the edge; pits out of reach
    take no place among the five; the search looks at five pits, not six (`DefendPositionPitReachTests`).

P3:

12. `./dev replay st3-hilltop --godot` shows the markers. Red attacks once every blue member's pit at its primary
    spot is dug in (logged `PitDug`), or 40 min after the squad is prepared, whichever comes first.

Review of PR #73 (2026-12-08):

13. A soldier on the move through a pit is hit as in the open; one that stops in it is protected by it, and keeps the
    protection while suppressed, pinned or changing posture (`PitStandingStillTests`).
14. While a squad looks for its exchange positions, pits at its primary spots change nothing: the same preparation with
    pits dug for two hours there gives the same events (`DefencePreparationPitTests`).
15. A pit protection outside 0 to 1 is an error in the hit model (`PitProtectionRangeTests`).
16. A pit placed already dug in is never logged, though a soldier digs it deeper (`PlacedPitLogTests`).
    Added while implementing: a point far off the map is in no pit, and the lookup answers at once (`PitIndexTests`).

## Risks and known limits
- **Every demo and acceptance run changes.** Digging is on by default, so any run with soldiers idle for minutes has
  pits, and from then on slightly different hit draws. The test kit switches it off, but tests that build a
  `SimulationConfig` directly (the acceptance tests, the golden log) get it. The spec phase shows which of them
  change; a test that needs a change is reported, not edited.
- **Many shallow pits.** Every halt leaves a pit, so a long move leaves a trail of them. They cost a little in each
  position search and each shot (finding the nearest pit). The review of PR #73 measured them; a grid index finds the
  pit at a point.
- **The contact drill's cover search does not know pits.** A soldier under fire goes for cover behind the ground, not
  for a pit nearby. A later ticket can add it.
- **Pit radius and the squads' spacing.** A 1 m radius is smaller than any interval in a squad, so teammates rarely
  share a pit.

## Open questions
- Should digging slow down a soldier who is wounded, or stop at night? Not in this ticket.
- Should a pit hide a soldier from view (lower its aim point) or protect it from suppression? Not in this ticket
  (decided: hit chance only).
- Should a squad leader tell its members to dig in, or to stop digging to stay quiet? Not in this ticket: digging is
  automatic.
- A pit a scenario starts with (`AddPit`) is not logged, even when it is dug in already, so the replay does not mark
  it. Decided for P3: leave it, as only tests place pits; a scenario file that places pits would need it.
- **One soldier to a pit?** A deep pit draws teammates to its edge (review of PR #73). Should a pit count for one
  soldier only, or the spacing term weigh more against a deep pit?
- **Pits the agent never saw.** The position search reads every pit from the true state (`DefendPositionSearch`),
  enemy pits included. That is fine while the search reads the true state anyway; once it moves behind `IAgentView`
  (backlog 0015), should a soldier know only the pits it has seen? (xenial, review of PR #73)

Open points for a later ticket (Valdorama42, review of PR #73):
- **A soldier stopped with a velocity** (older than this ticket, found in the review of the fixes for PR #73). A member
  whose firing route is dropped halfway (`FiringPositionSystem`, or the end of a fire distribution) keeps the velocity
  of its last step until something moves it again. A leader held by its squad on the way to its own `DefendPosition`
  keeps it too (`DefendPositionMovement`). Such a soldier stands still but neither digs (since P1) nor, now, has the
  protection of a pit it stands in. Decided: not in this PR. Later, as its own small change with its own test: set the
  velocity to zero wherever a route is dropped.
- **Reuse before digging.** An idle soldier should not start a pit where it stands when a pit with some protection lies
  within a short distance (about 30 m), even a half-dug one 5 m away: it walks there and digs on. That would also bound
  the pit count. It is new behaviour (movement, tests), so a ticket of its own.
- **Terrain.** No digging where the ground does not allow it. The map knows bog, water, buildings and roads; bare rock
  is not in the data.
- **Trenches.** Connected pits as trench lines (direction, length, protection inside) could later replace many single
  pits.

## Notes
- Scenario tests go in `tests/Twin.Scenarios.Tests/Combat/DiggingTests.cs` (P1) and
  `tests/Twin.Scenarios.Tests/Positions/DefendPositionPitTests.cs` (P2), with shared runs where facts only read a
  run (0010). Pure hit-chance tests go next to the existing `HitModel` tests in `tests/Twin.Sim.Tests`.
- The new system goes in ADR 0013's table and in `SystemOrderTests`.

## Done when
The definition of done in AGENTS.md is met, and the developer has watched soldiers dig in in a replay.
