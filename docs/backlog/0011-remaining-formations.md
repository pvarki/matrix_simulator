# 0011. Remaining squad formations (takes over 0004 S3)

**Status:** O1 (the open line) implemented (2026-12-07, see "O1: the open line (avorivi)"); the other formations' questions
still open (2026-12-04). Takes over part S3 of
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
- **Natural squad movement** (0004 S2e, SM11–SM15, on `main` since PR #58): the RJ moves off once `MoveOffShare` (2/3)
  of the squad is in place and the rest take their places on the move; its pace falls evenly with the largest lag
  between 5 m and 20 m; a member ahead of its slot only moves sideways and waits for it; the formation's direction is
  smoothed along the path. These rules do not depend on the formation.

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

## O1: the open line (avorivi)
The first slice: only `OpenLine`. The other formations wait for their questions.

### O1 spec decisions (2026-12-07)
Decided by the developer. Q1, Q3 and Q4 are direct answers; Q9, Q10, Q11 and Q13 are research proposals the developer
accepted. The product owner has not confirmed them yet.
- **Q3:** the open line is a formation of its own, `SquadFormation.OpenLine`, not a spacing given with the order.
- **Q1:** this slice covers only the open line. Line, open file, double file and echelon stay open.
- **Q4:** the open line's interval is the proposal, `8 m` (`SquadDoctrine.OpenLineIntervalMeters`). File and wedge keep
  their 10 m (`IntervalMeters`).
- **Q9, the squad leader's place:** the RJ walks the route itself at its own place in decision 20's order, as in file and
  wedge. Reference squad, left to right: t1, vj, kk, **rj**, j1, j2, pj, k1, k2. So three members are to its left
  (24 m out) and five to its right (40 m out); everyone is level with the RJ (along = 0). Sources: a fan-made guide
  ([Kyllikki](https://kyllikki.fi/?p=tactics_eteneminen)) puts the fighters on both sides of the RJ; the same order is
  already used for the forest-edge line (0004 S2c), so there is one line, not two.
- **Q10, open line and the forest-edge line:** the same order (`FormationSlots.LineOrder`). The forest-edge deployment
  does not change: it keeps its 10 m interval and the second-line rule, whatever formation the squad arrives in. On the
  move the open line uses the moving formations' corridor rule (Q11), not the second-line rule.
- **Q11, narrow terrain:** as the wedge: an open line wider than the corridor's inner zone is compressed evenly to fit;
  if the gap between neighbours would fall below `MinimumGapMeters` (1 m) the squad moves in file (10 m). This replaces
  0004's FO4 draft "a corridor too narrow for a line gives an open file", because the open file is not built.
- **Q12:** the 1 m minimum gap and slot tolerance stay; at 8 m they work as at 10 m.
- **Q13, watch directions on the move:** everyone observes ahead; the two ends of the line also observe their own flank,
  the rear and the air (left end t1: left; right end k2: right). This is the forest-edge line's rule with "out of the
  forest" replaced by "ahead". A line's strength is to the front, and its flanks are the weak side, so the ends cover
  them.
- **Q14:** order only (`SetSquadFormation(OpenLine)`), as proposed.
- **Movement:** the open line moves under 0004 S2e as file and wedge do. After `SetSquadFormation(OpenLine)` from a
  file, the members ahead of the RJ are ahead of their new slots (along 0): they step sideways and wait for the line to
  come abreast (SM12), while the rear catches up and paces the RJ (SM13).
- **Leader waits after a change (decided 2026-12-07):** after `SetSquadFormation(OpenLine)` from a file the rear is up
  to 50 m behind its new slot, so the RJ may halt briefly until it is within the straggler distance. Accepted.
- **The inside end at a bend (decided 2026-12-07):** round a bend the inside end's slot swings back toward where the
  squad came from. The inside end does not step back after it: it moves sideways to the slot's line and waits for the
  line to come abreast (S2e's rule for a member ahead of its slot), so the line is bent for a moment after the corner and
  the RJ may wait briefly. Stepping back would keep the line straight but costs the inside end about 80 m of walking
  back and forth. An urgent case in which stepping back is allowed was considered and left out: the simulation has no
  notion of urgency yet.
- **Open: the RJ's route squeezes a wide formation (found 2026-12-07).** The RJ plans the shortest route through the
  corridor, so round a bend it cuts the corner and then follows the corridor's inner edge. Slots on the far side of the
  edge give way toward its path: in a 100 m corridor the open line's right wing is folded back into a file behind the
  end of the line, along the outer limit (see "Where slots give way" below).
  File and wedge are affected the same way, the open line most. A fix (plan the RJ's route in a zone narrowed by the
  formation's half-width) changes every formation's route, so it is left out of O1 and needs its own spec.
- **T2** (event-log version for the new enum member): an amendment to ADR 0014 rule 2, a new enum member needs no
  version bump; the golden log gets an `OpenLine` line. Confirmed by the team in the review of PR 71 (2026-12-08).
- **The line's ends are fixed by role (noted 2026-12-07):** the watch rule takes the first and last in the line order
  (t1 and k2) as the ends. If one is out of action, nobody watches that flank; file and wedge work the same way. Left
  for T1 (what happens to the slots when members are out of action).
- **Smoothing (implementation, 2026-12-07):** a member in the open line is level with the RJ, so its slot swings with
  the path's direction more than in a wedge. The direction is smoothed over the open line's farthest slot from the RJ (40 m: the
  line reaches 24 m to the left and 40 m to the right) instead of S2e's 15 m while anyone moves in it, also members
  still in file or wedge during a change; otherwise file and wedge are unchanged. Members out of action do not count
  (review of PR 71): they never act on a change of formation, so they would hold the wide span after the squad left the
  open line. They keep their slots in their own formation.
- **Lay-off point at bends (review of PR 71, decided 2026-12-09):** a side slot is laid off from the path smoothed over
  at most 25 m, not the direction's 40 m. The middle of the 40 m chord sits about 15 m inside a 45° bend of the RJ's
  route, so the RJ's neighbour's slot came up to 23 m from it. The review proposed S2e's 15 m, but under about 25 m the
  point and the 40 m direction disagree so much round a bend that a wing steps back (against OL1). At 25 m the neighbour
  stays within 18 m. File and wedge are unchanged while nobody moves in the open line. The rest is left for the open
  route question above. The reviewer confirmed this compromise and the 18 m limit (2026-12-12).
  Round a bend the RJ's neighbours' slots came up to about 2 m past the RJ, kk onto j1's side and j1 onto kk's side.
  *(Review of PR 71, 2026-12-14: before it gives way, every open-line slot is now kept on its own side of the RJ,
  measured along the line: the k-th slot outward at least k minimum gaps (k m) from it. The neighbour can still be up
  to 18 m from the RJ round a bend.)*
- **Where slots give way (review of PR 71, decided 2026-12-14):** every open-line slot is level with the RJ, so slots
  that had to move toward its path all stopped at the same point and the members stood on it. Now:
  - *At a forest edge or a hard boundary* (the slot would leave the forest sideways or cross the boundary): on each
    side, outward from the RJ, the first such member stands at the edge, level with the line; each further one stands
    one open-line interval (8 m) behind the one before it, along the edge, as a wedge's arm does there. If the first
    one's point is within 1 m of its inner neighbour's slot, it is the first one behind.
  - *At the corridor's outer limit:* the part of the line beyond the limit is folded back along the path the RJ walked:
    a slot lies as far back on that path as it lay beyond the limit, and stays at the limit. This also applies where
    a forest edge lies beyond the limit. The stepped rule above was
    tried here first, but the number of slots beyond the limit changes from step to step as the RJ's route nears it,
    so slots jumped 8 m and the inside wing turned back (against OL1).
  - *In impassable terrain* (a building, OL4): unchanged, the slot moves to the nearest usable point.

  A member out of action that still follows keeps its place in the file, so the others stand behind an empty place
  (with T1). Tests: `OpenLineGiveWayTests`. Measured on the L corridor of `OpenLineTests` after the first minute: two slots of one
  wing were within 0.5 m of each other on 460 of 613 steps before; now no two slots are under 1 m apart on any step.
- **Scenario start (review of PR 71):** a squad in a scenario file starts compressed to fit the corridor's inner zone,
  or as a file, as on the move (OL3). Before, an open line started uncompressed and could start outside the inner zone.

### O1 acceptance criteria
- **OL1 slots:** on flat open ground, each member's slot is level with the RJ (along 0) and `(k − i) · 8 m` across, where
  `i` is its place in the line order and `k` the RJ's; the RJ's slot is its own position. Once formed up, members keep
  their slots on the move (1 m). Round a bend no member leaves the corridor's outer limit and the inside end never steps
  back; on a route that zigzags through cell centers no member turns back or walks much farther than the RJ
  (as SM14). The squad reaches its destination in the open line (SM1).
- **OL2 command:** `SetSquadFormation(OpenLine)` changes the squad's formation at once and logs `FormationChanged`; each
  member takes its new slot when it acts on the command (S1 delays), and the squad moves on in the open line. After a
  change from file the members ahead of the line never walk back (S2e, SM12); the leader never halts on open ground once
  moving in an open line (SM13). A squad in the open line changes to another formation the same way.
- **OL3 narrow corridor:** an open line wider than the inner zone is compressed evenly (the RJ still on its path); one
  that would leave less than 1 m between neighbours becomes a file.
- **Giving way (review of PR 71):** in a forest strip narrower than the line, and round the bends of a corridor, no two
  members' slots are closer than 1 m; the members whose slots are outside the strip follow in a file along its edge,
  8 m apart, behind the end of the line.
- **OL4 impassable slot:** a slot in impassable terrain moves toward the RJ's path to the nearest usable point; on the
  move, members whose slots cross a building go round it and rejoin the line.
- **OL5 watch:** on the move everyone observes ahead and faces ahead; only the two ends also observe their flank, the
  rear and the air, also in a line compressed to fit; the squad observes all round. A line compressed into a file
  observes as a file. Each member watches the centre of its first sector (SP7).
- **OL6 forest edge:** a squad that arrives at the forest edge in an open line deploys in the edge line at 10 m, as from
  any other formation.
- **OL7 scenario files:** `"formation": "openLine"` in a scenario's `squad` section starts the squad in its open-line
  slots (8 m). `SquadFormed` and `FormationChanged` with the open line survive the event log, and a replay shows it.
  A forest-edge permit covers the whole open line's crossings, as for file and wedge.
- **OL8 default:** `SquadDoctrine.Default.OpenLineIntervalMeters` is 8 m.

## Out of scope
- The squad leader choosing a formation on its own (unless Q14 decides otherwise).
- Platoon formations.
- Spacing by terrain (unless Q5 brings it in).
