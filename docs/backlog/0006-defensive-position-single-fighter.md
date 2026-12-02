# 0006. Finding a firing / defensive position: single fighter (Smoke test III, part 1)

**Status:** draft (2026-11-30). The three points under "Decided" were confirmed by the developer; the pair reviews
the ticket in the pull request. Not yet specified as tests. Everything else marked **[PROPOSAL]** is a suggestion to
confirm or change before the spec phase.

## Decided (2026-11-30, developer)
- **Weighting:** cover and field of fire dominate. Elevation is a small bonus and never beats cover. A position with
  no field of fire is rejected.
- **Area:** a circle or a rectangle. A polygon can come later.
- **No cover in the area:** the fighter still takes the best position available, and the event records
  `NoCoverAvailable`.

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
- **Choice:** the highest score; ties by grid order, so the result is deterministic (ADR 0005). A position with no
  field of fire is rejected however well hidden it is.
- **Explanation:** a `PositionChosen` event with the chosen point, its score terms and the next best candidates.
  The replay viewer can mark the point.
- **Behaviour after choosing:** the fighter walks the route, then occupies the position: takes the firing posture and
  sets its observation sector to the threat sector. The existing spotting, fire-at-spotted and drill rules then apply
  unchanged. Under fire on the way, 0003's drill wins.

## Acceptance criteria (draft)
1. Given an area and a threat direction on synthetic terrain, the fighter picks a position that scores best by the
   model. Cases: a ridge crest against a hollow, a forest edge against open ground, a position hidden from the threat
   but with no field of fire (rejected).
2. The choice depends on the threat direction: turning the threat sector turns the chosen position.
3. The fighter moves to the position and occupies it (firing posture, observation sector set).
4. The position is never outside the area and never across a hard boundary or a cliff.
5. The choice can be explained: the `PositionChosen` event carries the score terms, and a test reads them.
6. Same scenario and seed give the same position and event log (determinism).
7. A hand-checked case on the real `st1` area (acceptance test, `./dev smoke`).
8. Performance: choosing a position in a 200 × 200 m area takes under **[PROPOSAL]** 50 ms.

## Difficulty log (input to "is a bottom-up simulator feasible")
Written down while working, not at the end. Fill in as we go:
- What was easy or hard in using spatial data for a decision (queries, cost, edge cases)?
- Which parts of 0002/0003 could be reused as they were, and which had to be changed?
- How many lines and how many hours did it take?
- What would break at 10× the fighters or a 10× larger area?

## Open questions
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
- **Area with no usable point.** If no reachable point of the area has a field of fire, the order ends silently and the
  fighter stays put. **[PROPOSAL]** log a `PositionNotFound` event; the event log is a versioned contract (ADR 0014),
  so this needs a decision first.
- **A squad leader given `DefendPosition`.** `MoveTo` makes a leader start its squad movement afresh; `DefendPosition`
  does not, so the squad's halt state is left alone. Decide whether leaders may take the order, or reject it for them.
- **Limits of the area.** An area may be at most 300 m across and its farthest corner at most 500 m from the fighter
  (**[PROPOSAL]**, `DefendPositionSearch`), so the search stays cheap; larger orders are rejected.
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
