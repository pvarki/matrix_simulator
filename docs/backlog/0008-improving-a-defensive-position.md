# 0008. Improving a defensive position while there is no contact (Smoke test III, part 1b)

**Status:** implemented (2026-12-03), tests DI1–DI6 and the event log tests green. The points under "Decided" were confirmed by the developer. Values marked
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
- **In forest the free margin is 20 m, not 30 m** (changed 2026-12-03): keeping in touch is harder in forest.
- **Forest scores by its depth** (changed 2026-12-03), so a small patch is not taken for a forest. Depth is the gap
  from the spot's map cell to the nearest open cell; the forest points are depth / 5 m, at most 1 (a lone forest cell
  0, 2.5 m 50 %). The forest-edge bonus scales the same way, counting only open ground behind or beside the spot, so a
  real edge with deep forest behind keeps the full bonus and a lone bush gets none.
- **In calm time open ground is penalized** (changed 2026-12-03): a fighter not in immediate danger should not stay in
  the open when forest is near. While improving, a spot loses 0.2 × (1 − forest points) **[PROPOSAL]**: open ground or
  a lone bush the full 0.2, deep forest nothing. The first choice is not affected.
- **A long calm move is walked upright** (decided 2026-12-03): a move of at least 10 m **[PROPOSAL]** while improving;
  the fighter crouches again on arrival. Shorter moves are made crouching.
- **Teammates spread out** (decided 2026-12-04): neither right next to the nearest teammate nor far from it. The best
  distance follows the squad doctrine (0004's interval between neighbours, 10 m): the interval in forest, twice it
  (20 m) in the open (changed 2026-12-04 from 20 / 30 m); the penalty is min(1, ((d − best) / best)²) when too close and
  min(1, ((d − best) / 50 m)²) when too far (so a teammate 60 m off still pulls), × 0.4 **[PROPOSAL]** (0.15 at first:
  too weak against the pull toward forest, so groups bunched up or broke; 0.4 chosen by the developer 2026-12-04),
  in the first choice and while improving. Teammates are fighters of the same side with the same unit id; a teammate
  walking to its position counts where it is going. Known limit: a settled fighter does not look again when a
  teammate moves later.
- **The group holds together as a numbered chain** (decided 2026-12-04): a member's number is its place among its
  teammates in the order they were added (a squad's member order); member k keeps the best distance to k − 1 and k + 1.
  The spacing penalty is the larger of the mean over the chain neighbours and the too-close part against the nearest of
  all teammates; a neighbour out of action is skipped. The demos give the whole group one shared area. (Found while
  specifying: with one shared area, the fighters choosing one after another already end as a chain; the per-fighter
  areas 60 m apart caused the pairs in `st3-contact`.) A teammate about to choose its own position in the same tick
  does not count yet: otherwise each member settled halfway toward the start of the next.
- **No teammate in the line of fire** (decided 2026-12-04): a spot with a teammate in front of it, toward the threat,
  within 30° of the threat's centre direction is penalized: 1 straight ahead, 0 at 30°, the largest over the teammates,
  × 0.4 **[PROPOSAL]**. Both pay (changed 2026-12-04; at first only the fighter behind paid, and in `st3-attack` two
  fighters still improving stepped in front of one that had settled). With the chain the group stands in a line or a
  shallow "(" across the threat rather than in depth.
- **Several looks before settling** (implementation, 2026-12-03): a look that finds nothing better is repeated 10 s
  later at spots shifted half a lattice step; the fighter settles after four such looks in a row.
- **Forest counts in its own right.** Forest at the spot gives points; a forest edge facing the threat more; such an
  edge on higher ground more still.

## Model **[PROPOSAL]**
- **New score terms** (each 0 to 1), in `PositionScore` and the event log (written only when not 0, so older lines
  still read and round-trip, ADR 0014 rule 2):
  - `Concealment`: 1 if the spot is forest.
  - `ForestEdge`: 1 if the spot is forest and open ground lies within 10 m of it along the threat sector's centre.
    Weighted by `1 + Elevation`, so an edge on higher ground scores more.
  - `OutsideArea`: `((d − m) / 30)²` for a spot `d` metres outside the area, 0 within the free margin `m` (30 m in
    the open, 20 m in forest), at most 1. Subtracted.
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
8. In the `st3-contact` demo the fighter on the open field moves off it before red appears. Checked by running the demo
   (2026-12-03, with forest scored by depth, the calm open-ground penalty and upright calm moves): all four blue
   fighters end in forest edges facing the threat (blue-1 0.48 → 0.65 → 0.69, blue-2 0.46 → 0.37 → 0.41 on the calm
   scale, blue-3 0.50 → 0.67; blue-4 already in forest). Red appears earlier (146.5 s) because blue settles sooner. The
   fight ends blue 3/4, red 1/6 out of action; before 0008 it ended blue 4/4, red 0/6. Being in the forest edge does not
   yet win the fight: red attacks from deeper forest with six against four. Not an automated test yet.
## Difficulty log
- **The first search and the improvement share one search.** 0007's bounded search was split into a core over any set
  of candidate points; the first choice passes the area's points, the improvement a 40 m disc around the fighter with
  the area as a penalty. About 200 lines added in `src/Twin.Sim`.
- **The calm search shows what the bounded first choice misses.** On a low rise the first choice took a spot 14 m behind
  it (0.71); ten seconds later the improvement found the spot right behind it (0.80). The two together give a fast
  answer and a good one.
- **"Knows of an enemy" has two meanings.** With spotting on, a fighter knows enemies it spotted or heard reported;
  with spotting off (most scenario tests) it knows any enemy it sees, and no spotting event is logged. The first version
  checked only the spotting list, so under test rules a fighter kept moving with red in plain view. The check now uses
  the same rule as `Simulation.KnowsOf`; a spec test (DI5) waited for a spotting event that those rules never log and
  was rewritten to step the run and ask `KnowsOf`.
- **A narrow good band is easy to step over.** With forest scored by depth, the best spots in a forest edge lie in a band
  2 to 4 cells inside it: deep enough for full forest points, near enough to the edge for the edge bonus. The 10 m
  lattice of the calm search stepped over it, and refinement only looked around the best spot found, 15 m away. Looking
  again at shifted spots before settling found it; it costs no more per look, only more looks.
- **Spacing pulls a spread-out line together** (2026-12-04). First at 20 m (forest) / 30 m (open), then at the
  doctrine's 10 m / 20 m. With 10 m the old curve was at its maximum 20 m off, so teammates in areas 60 m apart felt no
  pull (one ended 145 m from the nearest); the gentler far side (50 m) fixed it. With the final values the defenders end
  10 to 11 m apart in `st3-attack` (red defends: blue 5/8, red 0/8 out of action) and 9 to 16 m in `st3-contact` (blue
  defends, four against six: blue 4/4, red 0/6). Outcomes swing a lot between runs of these demos as the rules change;
  they show behaviour, not balance.
- **Spacing against terrain is a weighting question** (2026-12-04, shared areas, chain). Gaps between chain neighbours
  before contact: `st3-attack` (8 red, forest all along) 0.15 → 6–56 m, the chain broke; 0.4 → 11–30 m; 0.6 → 10–33 m,
  all in forest. `st3-contact` (4 blue, one small forest patch in reach) 0.15 → 3–4 m, bunched; 0.4 → 4, 4, 19 m, three
  crowd into the patch; 0.6 → 6, 23, 46 m, no bunching but stretched. 0.4 was chosen. Where forest is scarce the pull
  toward it still crowds a group.
- **A line of fire against a tight chain** (2026-12-04). With "only the one behind pays", `st3-contact` had no one in
  another's line of fire but in `st3-attack` red-3 ended behind red-1 and red-2, which stepped in front of it while
  improving after it had settled. With "both pay" neither demo has anyone in another's line of fire before contact,
  but the line stretches: chain gaps 9 to 42 m in `st3-attack` (red defends: blue 0/8, red 5/8 out of action) and 5, 7
  and 54 m in `st3-contact` (blue 4/4, red 0/6). Spacing (0.4) and the line of fire (0.4) pull in different directions
  where the good ground is narrow.
- **Moving crouched is slow (now upright for long calm moves).** A fighter improving its position walks crouching (it occupied the position crouched):
  34 m took about 50 s. Realistic enough for calm time; a follow-up could let it stand to move when no enemy is known.
- **Cost:** a look costs a full score of the current spot (60 sight lines) every 10 s, and a search (at most 1500) only
  while the spot is below the threshold; a settled fighter costs nothing.

## Open questions
- Does a squad's fighter improve on its own, or does the squad leader assign positions (#94)? This ticket covers a
  single fighter.
- Should improving cost the fighter something visible (it is moving, so easier to spot)? Spotting already sees a
  moving fighter more easily; nothing extra for now.
