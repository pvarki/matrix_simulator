# 0011. Remaining squad formations (takes over 0004 S3)

**Status:** questions open (2026-12-04). Not specified; no tests yet. Takes over part S3 of
[0004](0004-squad-movement-and-leadership.md), which the ambush slice put off ("Formations in S2: file (jono) and wedge
(kiila). The other five come with S3, after the slice."). The questions below go to the product owner and the designers; the spec
phase starts when the ones marked **[needed to start]** are answered. Everything marked **[PROPOSAL]** is a starting
value to confirm.

## What exists (on `main`, 2026-12-04)
Built and tested in 0004 S2a–S2c:
- **Two formations:** `SquadFormation.File` (jono) and `SquadFormation.Wedge` (kiila). `SetSquadFormation(formation)`
  is issued to the squad leader, which logs `FormationChanged` once when it gives the command (not when the squad is already in that formation); each member changes
  slot when it acts on the command, after its command delay (`CommandReceived`). A scenario
  sets the starting formation with the `formation` key of its `squad` section.
- **Slots** are worked out from the members' roles and teams (`FormationSlots.For`), not read from a table:
  `(along, across)` relative to the squad leader, measured along its path. The squad leader walks the route itself.
- **Spacing:** one value, `SquadDoctrine.IntervalMeters` = 10 m, for file and wedge (0004 S2a, marked provisional:
  it should depend on terrain).
- **Order of members.** File, front to back: point team, the squad leader's team, the second-in-command's team.
  Open line and wedge (decision 20, 2026-11-18), left to right: support team (machine gunner next to the squad
  leader), squad leader, command team, point team; the wedge is that line folded back at its middle:

  ```
            j1
         rj    j2
      kk          pj
   vj                k1
  t1                    k2
  ```
- **Narrow corridor:** a formation wider than the corridor is squeezed evenly to fit; if the gap between neighbours
  would fall below `MinimumGapMeters` (1 m) the squad moves in file.
- **Impassable slot:** moved to the nearest usable point toward the squad leader's path (FO5).
- **Forest-edge deployment** (S2c): the squad deploys in an open line inside the edge; members that do not fit form a
  second line (provisional).
- **Watch directions** (S2c, S5a1): file: the point man ahead, the others alternately left and right, the last ones
  the rear and the air; wedge: the apex (j1) ahead, each arm its own side, the two ends the rear and the air. Every other formation
  would get the wedge's rule today (`ObservationSystem`).
- **Criteria FO1–FO5** (0004 "S3: formations") are tested for file and wedge (0004 "S2a tests").

## The draft from 0004 S3 (proposals, not decisions)

| Formation | Finnish | Shape | Default interval **[PROPOSAL]** |
|---|---|---|---|
| `File` | jono | one behind the other on the leader's path | 2 m (built: 10 m) |
| `OpenFile` | avojono | as above, open | 8 m |
| `DoubleFile` | parijono | two files, one each side of the path | 8 m along, 6 m across |
| `Line` | rivi | side by side across the path | 2 m |
| `OpenLine` | avorivi | as above, open | 8 m |
| `Wedge` | kiila | point man ahead, the rest in two arms back and out | 8 m (built: 10 m) |
| `EchelonLeft` / `EchelonRight` | porrastus vasemmalle / oikealle | diagonal line back to one side | 8 m |

0004 also drafted `SetFormation(formation, interval?)`, with a spacing; the built order has no spacing.

## Questions for the product owner and the designers

### A. Scope
- **Q1 Which formations are needed now?** All of open file, double file, line, open line and echelon, or only those
  [Smoke test II](0004-squad-movement-and-leadership.md) uses (which?). Depends on Q3: if "open" is a spacing (Q3 b),
  open file and open line drop out of this list, so answer Q3 first. **[needed to start]**
- **Q2 Echelon left and right:** two formations, or one mirrored?

### B. Spacing
- **Q3 Is "open" a formation of its own or a wider spacing?** (a) separate formations, each with its default spacing;
  (b) fewer formations, and the platoon leader gives a spacing with the order ("file, 8 m"). **[needed to start]**
- **Q4 Default spacings.** The table's 2, 6 and 8 m are proposals; S2a decided 10 m for file and wedge. Which values
  hold, and do file and wedge keep 10 m? **[needed to start]**
- **Q5 Spacing by terrain** (closer in forest and at night, wider in the open): part of this item, or later?

### C. Where each member stands
- **Q6 Line:** the same order as the open line (decision 20), only closer? **[needed to start]**
- **Q7 Double file:** who walks in which file, and where is the squad leader? (For example, support and command teams
  in the left file, point team in the right, the squad leader at the front of the left file.) **[needed to start]**
- **Q8 Echelon:** which end leads (the point team?), and where is the squad leader? **[needed to start]**
- **Q9 The squad leader's place:** does it walk the route itself in every formation, as in file and wedge, or beside
  it in some (for example in the middle of a line)? **[needed to start]**
- **Q10 Open line and the forest-edge line:** is the `OpenLine` formation the same line as the forest-edge
  deployment? On the move, does it use the second-line rule or squeeze closer?

### D. Narrow terrain
- **Q11 Fallback per formation.** Today a wedge is squeezed, then becomes a file. 0004's FO4 says "a corridor too narrow
  for a line gives an open file". What does each new formation become? **[PROPOSAL]** squeeze first, then file;
  exceptions to name (double file → file? line → open file?). **[needed to start]**
- **Q12 Minimum gap and slot tolerance:** both are 1 m, set for 10 m spacing: the gap below which a squeezed
  formation becomes a file, and FO1's tolerance for a member's distance from its slot. Are they still right when
  spacings can be 2 m?

### E. Watch directions
- **Q13 Who watches where in each new formation?** If there is no doctrine to follow, **[PROPOSAL]** a general rule:
  the front watches ahead, each side its own side, the rear the rear and the air.

### F. Who chooses the formation
- **Q14 Order only, or also the squad leader's own choice** (by terrain, near the enemy, when advancing or breaking
  contact)? **[PROPOSAL]** order only: a formation changes only on `SetSquadFormation`. The decision between hand-written
  rules, a hybrid and a planner is still open (ADR 0017, proposed: Context), and an order-only formation fits all three: a
  planner would issue the same order.

### For the team (no product-owner input needed)
- **T1** Slots from a table per squad size (0004's draft) or worked out from roles and teams (as built); what happens
  to the slots when members are out of action.
- **T2** New `SquadFormation` members appear in `FormationChanged`, `SquadSnapshot` and scenario files. Read
  literally, ADR 0014 asks for a version bump: rule 2 does not list a new enum member, and rule 3 covers "anything
  else". Old logs would stay readable without one, and rule 1 promises no forward compatibility, so an amendment adding
  new enum members to rule 2 is worth proposing. Decide before the first implementation PR, so the golden log gets its
  new lines under the agreed rule.

## Acceptance criteria
To be written from the answers, in the style of 0004's FO1–FO5, which apply to every formation:
- FO1 each formation's members are within the slot tolerance (Q12) of their slots after settling on flat open ground;
- FO2 in a file-like formation, members walk the leader's path;
- FO3 `SetSquadFormation` changes the members' slots after their command delays, not at once;
- FO4 a formation wider than the corridor is squeezed or falls back (Q11);
- FO5 a slot in impassable terrain is moved toward the route.

New criteria per formation (slot layouts, watch directions) follow from Q6–Q13.

## Out of scope
- The squad leader choosing a formation on its own (unless Q14 decides otherwise).
- Platoon formations.
- Spacing by terrain (unless Q5 brings it in).
