# 0007. Finding a firing / defensive position: single fighter (Smoke test III, part 1)

**Status:** implemented (PR #57, merged 2026-12-04; updated 2026-12-03). The points under "Decided" were confirmed by the
developer; the pair reviewed the ticket in the pull request. Everything marked **[PROPOSAL]** is a starting value to
confirm or calibrate.

## Decided (2026-11-30, developer)
- **Weighting:** cover and field of fire dominate. Elevation is a small bonus and never beats cover. A position with
  no field of fire is rejected.
- **Area:** a circle or a rectangle. A polygon can come later.
- **No cover in the area:** the fighter still takes the best position available, and the event records
  `NoCoverAvailable`.

## Decided (2026-12-03, developer)
- **A good position within a fixed effort, not the best point of the area.** Scoring every reachable point took 7.7 to
  49 s on st1 (criterion 8). The fighter now looks the way a soldier does: spots on a lattice over the area (at most
  60), a quick look at each (8 sight lines: the sector's centre near and far, both edges), the full score down that
  list until ten spots with a field of fire are found, then a finer lattice around the best spot, its effort set aside
  first. The effort is counted in sight lines (at most 1500 **[PROPOSAL]**), never in time, so the choice stays
  deterministic. The
  `PositionChosen` event records the spots looked at and the sight lines cast (optional fields, no version bump).
- **`PositionNotFound`:** an area with no usable position logs the event with a reason, `NoReachablePoint` or
  `NoFieldOfFire` (none of the spots looked at sees into the sector). The fighter stays put and the order ends.

Source: pvarki/markdown-projectmatrix-pm#93, a sub-task of #9. The squad part (#94) is a separate ticket that builds
on this one.

## Story
As an operator, I give a fighter an area and the direction a threat is expected from, and the fighter finds a good
firing / defensive position in that area using the terrain (elevation, cover, line of sight), moves there and
occupies it. I can see why it chose that position.

## What already exists and is reused
- [0005 (firing positions in contact)](0005-firing-positions-in-contact.md): `FiringPositionSearch` scores candidate
  points by cover, concealment and height above a *known enemy*, within a search radius. This ticket starts from the
  same scoring, but for an *expected* threat given as an area and a sector, so it must be adapted before it is reused.
  Stacked on the branch of that ticket (PR #24, itself on #23) until both are merged.
- `LineOfSight.Between` (0002): sight lines over ground, buildings and forest, with forest transmission.
- `CoverSearch` (0003): a deterministic grid search over walkable ground that respects hard boundaries and forest
  edges (ADR 0009, 0010). It reacts to known attackers and takes the *nearest acceptable* point. This ticket needs
  the best point for an *expected* threat, so it reuses the grid and route code, not the acceptance rule.
- `IWorldQuery`: ground height, terrain class, world extent.
- `ObservationSector` (0004 S2c): a direction and a width, used here to describe the threat direction.
- Event log and Godot replay (0004): used to show the reasoning.

## Model **[PROPOSAL]**
- **Input:** a new order `DefendPosition(area, threatDirection)`. The area is a circle or rectangle in local meters;
  the threat direction is an `ObservationSector` (centre and width). Validated in `Simulation.Issue`.
- **Candidates:** points on the search grid inside the area that the fighter can reach without crossing a hard
  boundary (same rules as `CoverSearch`).
- **Score per candidate**, a weighted sum of terms, each between 0 and 1:
  - *Cover:* how hidden the fighter is from the threat sector, lying prone and crouching (reuses `Hidden`).
  - *Field of fire:* how much of the threat sector the fighter sees from the firing posture, within weapon range
    (rays sampled across the sector, `LineOfSight`).
  - *Elevation:* height relative to the ground in the threat sector (a small bonus; it must not beat cover).
  - *Cost:* a small penalty for walking distance.
- **Choice:** the highest score among the spots looked at within the effort cap (see Decided, 2026-12-03); ties by
  grid order, so the result is deterministic (ADR 0005). A position with no field of fire is rejected however well
  hidden it is.
- **Explanation:** a `PositionChosen` event with the chosen point, its score terms and the next best candidates.
  The replay viewer can mark the point.
- **Behaviour after choosing:** the fighter walks the route, then occupies the position: takes the firing posture and
  sets its observation sector to the threat sector. The existing spotting, fire-at-spotted and drill rules then apply
  unchanged. Under fire on the way, 0003's drill wins.

## Acceptance criteria (draft)
1. Given an area and a threat direction on synthetic terrain, the fighter picks a good position by the model within a
   fixed effort (changed 2026-12-03 from "the position that scores best": see Decided). Cases: a ridge crest against a
   hollow, a forest edge against open ground, a position hidden from the threat but with no field of fire (rejected),
   cover behind a low bank in the largest area the order accepts (`DefendPositionEffortTests`).
2. The choice depends on the threat direction: turning the threat sector turns the chosen position.
3. The fighter moves to the position and occupies it (firing posture, observation sector set).
4. The position is never outside the area and never across a hard boundary or a cliff.
5. The choice can be explained: the `PositionChosen` event carries the score terms, and a test reads them.
6. Same scenario and seed give the same position and event log (determinism).
7. A hand-checked case on the real `st1` area (acceptance test, `./dev smoke`). Done: `DefendPositionOnSt1Tests`, red
   about 180 m off; blue ends hidden from red lying prone and sees red crouching.
8. Performance: choosing a position in a 200 × 200 m area takes under **[PROPOSAL]** 50 ms. Measured
   (`DefendPositionPerformanceTests`, 2026-12-03, one developer laptop): 100 / 200 / 300 m areas took 7.7 / 25 / 49 s
   with the exhaustive search, 0.10 / 0.20 / 0.22 s with the bounded search. Not met yet: see Difficulty log.

## Difficulty log (input to "is a bottom-up simulator feasible")
Written down while working, not at the end. Fill in as we go:
- What was easy or hard in using spatial data for a decision (queries, cost, edge cases)?
- Which parts of 0002/0003 could be reused as they were, and which had to be changed?
- How many lines and how many hours did it take?
- What would break at 10× the fighters or a 10× larger area?

Findings so far (2026-12-02):
- **Reuse went well.** 0003's grid (walkable ground, slopes, cliffs, forest edge) and the 0002 line of sight were used
  as they were. 0005's search could not be reused: it needs a known enemy. A new search was written next to it.
  New code is 560 added lines in 12 files of `src/Twin.Sim` (order, area, search, walk, event, validation). The hours
  were not tracked; fill them in.
- **A plausible score can mislead, and only a real enemy showed it.** The cover term looks for a standing attacker at
  two assumed distances (100 m and 150 m) along the threat sector. In the `st3-defend` demo the fighter ended in a spot
  hidden from both, but the red fighter 182 m away saw it, even lying prone; the area held 35 points that were hidden
  from red. The spec tests could not catch this: they use the same 100 m and 150 m convention, so they check the
  convention, not the world. Lesson: a test or a demo with a real enemy at a stated distance is worth more than another
  synthetic case.
- **Cost of the search.** The grid grows with the distance to the area (radius = farthest corner + 60 m; one `int` per
  2 m cell), and each candidate point costs up to 60 line-of-sight casts (5 directions × 6 distances × 2). That is about 600 000 casts for a 200 × 200 m area and 1.4 million for 300 × 300 m on the 2 m grid, an upper bound: only points inside the area that can be stood on count. Tracked in pvarki/matrix_simulator#59. The order is limited to areas at most 300 m across
  and 500 m away to keep that cheap. Not measured yet (criterion 8).

Findings (2026-12-03):
- **Measured, the exhaustive search was 500 times over budget.** 7.7 / 25 / 49 s for 100 / 200 / 300 m areas on st1,
  against 50 ms. It runs once per order, on the tick the order takes effect, and the whole simulation waits for it.
- **A fixed effort instead of the best point.** The bounded search (see Decided) casts at most 1500 sight lines, about
  65 to 100 ms of the time. It found the same position as the exhaustive search in the `st3-defend` demo and in the
  turned-threat case on st1, but only after the number of fully scored spots was raised from 6 to 10: with 6 it settled
  for a nearby spot that scored 0.45 instead of 0.52. A quick look must rank spots that see into the sector first, or
  hidden but blind spots crowd out the usable ones.
- **The hidden cost was in 0003's grid, not the sight lines.** With the sight lines capped, the grid's walk still took
  1.5 to 3.7 s: every step was tested against every cliff segment of the map. Binning the cliffs by area gave the same
  answers about 30 times faster; a box around the start and the area trims the walk further. The drill's cover search
  (0003) uses the same grid and gets faster too.
- **Review of the bounded search (2026-12-03) found three ways "good enough" went wrong, each now covered:** the box
  lost an area reachable only by a long way round (now: if the box reaches no point of the area, walk the whole
  radius; `DefendPositionDetourTests`); the first pass could spend the effort the refinement needed (now set aside
  first); a quick look along the sector's centre alone ranks spots blind when only the centre line is blocked (now the
  edges are looked at too). A quick look at one distance was tried and lost the cover behind a low bank: it cannot
  tell a spot close behind the bank from one far behind it, so the quick look keeps a near and a far sample.
- **Where the rest goes (200 m area):** the grid walk about 45 ms, collecting the area's cells about 35 ms, scoring
  about 100 ms. 50 ms needs a lower sight-line cap (quality) or cheaper sight lines; a follow-up.
- **What the order does not cover:** the position is judged lying prone but the fighter ends crouching (the firing
  posture); contact on the way drops the order (0003's drill); a leader's squad is not told.

## Open questions
- **Where is the threat likely to be?** Now: sample points at 50, 100, 150, 200, 250 and 300 m along the sector (commit aeb4275), a fixed guess. Better in the end: derive where an enemy can plausibly be
  from the terrain itself. Example: the fighter lies at a forest edge with a 250 m field in the threat direction and a
  forest edge on its far side: the enemy is expected at that far edge, and looking at the middle of the field is a waste.
  Candidate rules: the nearest cover on the far side, the edge of the open ground, the longest sight line in the sector.
  The first step is small; the second is its own ticket.
- Exact weights of the score terms: calibrate on the synthetic cases in the spec phase.
- Does the fighter prefer a position that sees *far* or one that sees *wide*? Does it matter for a rifleman?
- **Contact on the way, and 0005.** 0005's firing positions in contact move a squad member in contact that cannot fire.
  If a fighter that has a `DefendPosition` order is in a squad and comes into contact on the way, who decides:
  0003's drill (decided: the drill wins), 0005's search, or this order? **[PROPOSAL]** the drill first; while the
  order stands and the fighter can fire where it is, 0005 does not move it; otherwise 0005's rule applies and the
  order is kept for after the contact. Not covered by the spec tests; add a test when this is decided.
  **Implemented (2026-12-02):** the drill wins, and it drops the order (0003 does that for every order), so a fighter
  under fire ends the walk or the hold and is not sent back to it afterwards. Keeping the order for after the contact
  is not built; it would need the drill to give the suspended order back, which it does not do for any order today.
- **Area with no usable point.** Decided 2026-12-03: the fighter logs `PositionNotFound` with a reason (see Decided).
- **A squad leader given `DefendPosition`.** `MoveTo` makes a leader start its squad movement afresh; `DefendPosition`
  does not, so the squad's halt state is left alone. Decide whether leaders may take the order, or reject it for them.
- **Limits of the area.** An area may be at most 300 m across and its farthest corner at most 500 m from the fighter
  (**[PROPOSAL]**, `DefendPositionSearch`), so the search stays cheap; larger orders are rejected. With the bounded
  search the sight lines no longer grow with the area, only the grid walk does (0.19 s for 300 m on st1), so the
  limits could be relaxed once the walk is cheaper.
- **Concealment.** 0005 scores forest at the point as concealment (weight 10). This ticket's score has no such
  term, so a forest edge only wins through cover and field of fire. **[PROPOSAL]** leave it out for now; add a
  `Concealment` term to `PositionScore` if the forest edge turns out to lose to open ground it should beat. The spec
  tests read only the four existing terms, so a fifth term does not break them.
- Two fireteams must agree on this design before it counts as the architecture (pm#7).

## Notes
- New order in `src/Twin.Sim/Orders`; the search and the handling in a system (`src/Twin.Sim/Systems`), not in the
  client.
- Scenario tests in `tests/Twin.Scenarios.Tests/` (new folder, e.g. `Positions/`), built with `TestMap`.
- The squad ticket (#94) will reuse the single-fighter score to assign positions; keep the search a function of
  (world, area, threat, unit), not tied to one fighter's state.

## Done when
Definition of done in AGENTS.md is met, the difficulty log is filled in, another fireteam has reviewed the design and
tests, and its findings are handled.

## Follow-ups from review (PR #57)
- **Criterion 7:** done (2026-12-03), `DefendPositionOnSt1Tests`.
- **Criterion 8:** measured (2026-12-03); the bounded search takes 0.1 to 0.2 s on st1, still over 50 ms. Open:
  a lower cap, cheaper sight lines or collecting the area's cells without walking the whole box
  (pvarki/matrix_simulator#59). `DefendPositionPerformanceTests` asserts under 1 s per choice on st1, a guard against
  the search growing with the area again.
- **`PositionNotFound` event:** done (2026-12-03).
- **Later:** the effort cap can stand for a fighter's skill or the time it has; the search can be spread over a few
  ticks so the fighter visibly takes a moment to decide.
- **Posture.** A fighter pressed prone in its position crouches again when the fire stops (`DefendPositionPostureTests`).
- **Numbering.** Renumbered from 0006 to 0007 because PR #56 uses 0006 (`0006-caterpillar-advance.md`).
