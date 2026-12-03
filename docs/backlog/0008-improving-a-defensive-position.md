# 0008. Improving a defensive position while there is no contact (Smoke test III, part 1b)

**Status:** draft (2026-12-03). The points under "Decided" were confirmed by the developer. Values marked
**[PROPOSAL]** are starting values to calibrate. Builds on [0007](0007-defensive-position-single-fighter.md).

## Why
In the `st3-contact` demo a blue fighter held a spot on the open field: well hidden (cover 0.97) but seeing almost
nothing of the threat sector (field of fire 0.1), with forest nearby. 0007 chooses once, when the order takes effect,
only among points inside the ordered area (that fighter's was a 20 m circle on the field), and has no forest term.

## Decided (2026-12-03, developer)
- **A fast first position, then better ones.** The first choice stays as in 0007 (bounded, inside the area). While
  there is no contact the fighter keeps looking around where it is, for the same threat sector, and moves when it
  finds a clearly better spot.
- **In calm time the walk hardly matters.** Poor cover and a poor view weigh much more than the way there.
- **Good enough stops it.** The fighter stops looking when its spot scores at least a threshold. The threshold starts
  high and drops a little with each move, so it does not move forever.
- **The ordered area is a score term, not a wall, for improvements.** No penalty up to about 30 m outside the area,
  then a penalty growing with the square of the distance beyond that.
- **Forest counts in its own right.** Forest at the spot gives points; a forest edge facing the threat more; such an
  edge on higher ground more still.

## Model **[PROPOSAL]**
- **New score terms** (each 0 to 1), in `PositionScore` and the event log (written only when not 0, so older lines
  still read and round-trip, ADR 0014 rule 2):
  - `Concealment`: 1 if the spot is forest.
  - `ForestEdge`: 1 if the spot is forest and open ground lies within 10 m of it along the threat sector's centre.
    Weighted by `1 + Elevation`, so an edge on higher ground scores more.
  - `OutsideArea`: `((d − 30) / 30)²` for a spot `d` metres outside the area, 0 within 30 m, at most 1. Subtracted.
- **Weights.**
  - First choice: cover 0.4, field of fire 0.4, elevation 0.1, cost −0.1, concealment 0.1, forest edge 0.15, outside
    area −0.4.
  - Calm improvement: the same, but cost −0.02.
- **Improvement loop.**
  - The fighter takes a look every 10 s of simulated time once it has occupied its position, while it is calm: no
    known enemy, not in the drill, not suppressed, the order still standing.
  - If its current spot scores at least the threshold (starting at 0.75), it is settled and stops looking.
  - Otherwise it searches within 40 m of where it is, within 0007's effort cap of 1500 sight lines.
  - If the best spot beats the current one by at least 0.03, the fighter walks there, logs `PositionImproved` (from,
    to, scores, threshold) and the threshold drops by 0.05. If no spot beats it, the fighter is settled.
- **Contact** ends the improvement as it ends the order (0003's drill). A known enemy stops further looks.

## Acceptance criteria
1. An area on open field with a forest edge facing the threat 25 m beyond the area: the first choice is in the area;
   in calm time the fighter moves into the forest at the edge and logs `PositionImproved` with a higher score.
2. The same with the forest 90 m beyond the area: the fighter does not go there (area penalty).
3. A forest edge facing the threat beats deep forest; an edge on higher ground beats a low one.
4. A fighter at a spot already good enough never moves; the number of moves is bounded and each move lowers the
   threshold by the stated step.
5. Contact stops it: no `PositionImproved` after the fighter knows of an enemy.
6. Determinism: the same run twice gives the same events.
7. Event log: `PositionImproved` and the new score terms round-trip; a golden v1 line is appended.
8. In the `st3-contact` demo the fighter on the open field moves off it before red appears.

## Difficulty log
Fill in as we go.

## Open questions
- Does a squad's fighter improve on its own, or does the squad leader assign positions (#94)? This ticket covers a
  single fighter.
- Should improving cost the fighter something visible (it is moving, so easier to spot)? Spotting already sees a
  moving fighter more easily; nothing extra for now.
