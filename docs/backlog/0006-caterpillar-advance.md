# 0006. Advancing by bounds, caterpillar style (telaketjuna eteneminen)

**Status:** A1, A1b and A1c specified, tests reviewed and implemented (2026-12-02). A2e (breaking contact) specified and
implemented 2026-12-03, tests reviewed by the developer with A2e2; refined 2026-12-04 (A2e2, BC3b, BC4b, BC8, BC9;
specified, tests reviewed and implemented 2026-12-04); A2f decided, not yet specified; A2g (findings of the
`st3-forest` demo) decided 2026-12-07; its EW1–EW3 with EW5 and EW6 specified 2026-12-14, implemented 2026-12-15; CL1 and CL2 specified and implemented 2026-12-15; CL3–CL5 (found in `st3-hilltop`) decided, specified and implemented 2026-12-15; A4
(a bound under fire, BF1–BF4) decided, specified and implemented 2026-12-15. Model
described by the product owner on 2026-12-02. Builds on [0004](0004-squad-movement-and-leadership.md) (squad, chain of command, S5b fire
control) and [0005](0005-firing-positions-in-contact.md) (firing positions, the team position search). It replaces
0004's part **S6a** (bounding forward), and breaking contact on the platoon leader's order (A2e) takes over that part
of 0004's S6b; the RJ's own break-contact stays open (Q15). Values marked **[PROPOSAL]** are starting
values; tests read them from one place in `tests/Twin.Testing`.

**Who decided:** decisions are marked with who made them. The developer who drives this ticket also does the product
owner's part of the workflow (reviewing the tests, deciding the ticket's behaviour); the product owner makes the larger
policy decisions. A2e and A2e2 mark the developer's decisions as such. Older marks "product owner" in this ticket and in
0004 and 0005 most likely record the developer's decisions (or another team member's), not the product owner's.

## Why
Smoke test II asks whether single fighters can be made to work together as a squad. The squad can now move, spot, report,
distribute fire and find firing positions, but in contact it stays where it halted. The next step is the squad's main
manoeuvre in a fire fight: moving forward under its own covering fire.

## The model (product owner, 2026-12-02)
The squad leader (RJ) advances the squad like a caterpillar track: the teams (partio) bound **past** each other, one at a
time, each to the **next suitable piece of terrain** (not a fixed distance), while the others fire.

1. **The objective.** The RJ advances toward an objective: a piece of terrain worth fighting from (the bigger picture: a
   nearby hill, in case the fight drags on), or the one its platoon leader (JJ) ordered it to take.
2. **Bounds go past.** A team's bound ends ahead of the team that is furthest forward: the rear link of the track goes to
   the front.
3. **Each bound ends at the next suitable terrain**, an intermediate point on the way to the objective: the best team
   position (0005's score: cover, concealment, height, less the way there, more so over open ground).
4. **Which team moves:**
   - a team **off to the side** (the wrong direction) or **left behind** moves first, toward the right place, with the best
     terrain on the way as its intermediate point. It moves **forward at the same time, not only level** with the others,
     unless there is a weighty reason, such as bringing it level so that with its support another team can reach a good
     piece of terrain;
   - when the teams are **in line**, the team nearest the best intermediate point moves (field on the left, a small hump on
     the right: the right-hand team moves).
   The RJ **decides the place first and the team then** (2026-12-02): it picks the next intermediate point, then which
   team goes there. A team behind or off to the side may come level first, and another team then advances from there.
5. **The rest of the platoon** (other squads) should be taken into account. There is only one squad in the simulation for
   now, so this is left for later.
6. **It starts** on an order from outside (the JJ), or on the RJ's own decision against a weak enemy (0004 UF8: at most 3
   fighters, no heavy machine gun).
7. **It ends** at assault distance from the enemy, or when the dominant terrain is held (for example the JJ ordered it to
   be taken: once it is held, the squad stops).

## Parts
Each part is its own spec → review → implement cycle and pull request.

| Part | Content |
|---|---|
| **A1** | The ordered advance: a squad order to take an objective; teams bound past each other to the best intermediate terrain toward it, one at a time, the others firing; the teams take turns point, command, support; it ends when the whole squad holds the objective or the front team is at assault distance |
| **A1b** | Decisions from the A1 review (2026-12-02, Q4–Q7): the objective order overrides the forest edge on the way and a corridor it lies outside; a new enemy ends the hold; no bound ends inside assault distance; the advance in a system of its own |
| **A1c** | Decisions from the A1b review (2026-12-02): the move in formation before contact keeps to the corridor; the RJ may ask permission to bound across a drawn hard boundary of the corridor it keeps |
| **A2** | The RJ's own decisions: it advances on its own against a weak enemy (UF8) and picks the objective itself, the best terrain within a radius toward the enemy |
| **A2b** | The product owner's refinement: an attack finishes its enemy; a transfer strikes only a weak enemy near its route; an order given in contact goes on; hold fire stops the RJ's own strike (AW13–AW18) |
| **A2c** | Following a known enemy: a member who sees it knows where it is, and reports a move (ET1–ET4; changes 0004) |
| **A2d** | Contact or reconnaissance contact (`Reconnoitre`), passing an enemy by bounds on a movement order, watching by direction (RC1–RC4, AW15b, AW16b, AW16c, WD1, WD2) |
| **A2e** | Breaking contact (*irti*): the `BreakContact` order, by bounds back to a rally point until out of contact; the contact dropped; a reconnoitring squad fired on strikes a weak enemy or breaks contact from a strong one (BC1–BC7; resolves Q13 with A2f) |
| **A2e2** | The A2e review's refinements: the platoon leader's intent (to the point or entirely), the decision at the rally point still in contact, a new contact on the way, only following members count (BC3b, BC4b, BC8, BC9; decided, specified and implemented 2026-12-04) |
| **A2f** | Moving concealed: a move back in contact breaks contact and moves by a concealed route when there is one; the platoon leader chooses how a move in contact is made (CM1–CM3; decided, not yet specified) |
| **A2g** | Found in the `st3-forest` demo: in contact the teams behind that cannot fire come level all at once, in the open line's order; a bound's way keeps out of the enemy's sight and takes a concealed route; open field is heavily avoided; an objective order approaches concealed before contact (CL1, CL2, EW1–EW4; decided 2026-12-07); with no concealed bound the RJ asks its platoon leader, breaking contact goes anyway (EW5, EW6; EW1–EW3, EW5, EW6 specified 2026-12-14, implemented 2026-12-15; CL1, CL2 specified and implemented 2026-12-15; CL3–CL5, found in `st3-hilltop`: a contact drill does not end coming level, teams come level before every bound, two teams moving at once go by rushes; specified and implemented 2026-12-15) |
| **A3** | The finer choice of team: in line, the team nearest the best intermediate point; bringing a team level to support another (the "weighty reason") |
| **A4** | A bound under fire: the team leader judges whether its team can go and the RJ urges the others to fire harder (open question Q1); an inexperienced team's bound ends on its team leader's word (0004 BO3); a suppressed member stays and follows (BO4); a team that cannot bound reports it and the next one goes (BO5); BF1–BF4 decided and specified 2026-12-15 |
| **A5** | The st1 ambush and patrol demos advance; the Godot replay shows the objective, the bounding team and its intermediate point |

## A1: acceptance criteria (draft for review)
Terms: a team's **place** is the mean position of its members in action; its **progress** is how much nearer the
objective its place is than the squad leader was when the order arrived; the **front** is the largest progress of any
team; the **axis** runs from where the RJ was when the order arrived to the objective.

- **AD1** `TakeObjective(objective)`, a squad order, is accepted only by a squad leader and only for a point on the map. It
  reaches the members through the chain of command (0004 S1) and keeps no other movement order: the squad's corridor
  order is suspended, as on a halt (0004 S5a1). While the RJ knows of no enemy the squad moves to the objective in
  formation, as on `MoveTo`; the bounds start when it learns of one.
- **AD2** Exactly one team bounds at a time; the others hold their positions and fire as they do today (0004 S5b, 0005).
  The next bound is ordered only when the team that moved is **ready to fire** (decided 2026-12-02): every member in
  action is at its spot, has stopped and has taken its firing posture (crouching as in 0005, prone if suppressed), its
  posture change done; a member unable to move does not hold the next bound up.
- **AD3** The place first: the RJ picks the next intermediate point, the best team position (as 0005 `TeamSpots`: a line of
  the team's spots across the direction to the enemy at the squad interval; the most members able to fire, then the
  highest score) in the band at least `BoundMinAheadMeters` (`10 m` **[PROPOSAL]**) ahead
  of the front along the axis and at most `BoundMaxMeters` (`100 m` **[PROPOSAL]**, decided 2026-12-02: an intermediate
  point may lie that far) from the bounding team's place. (Steering a team off to the side back toward the axis is A3.) **The team must be able to fire at the enemy from it** (decided
  2026-12-02: otherwise it is not dominant terrain); a point scored well but without a line of fire does not count. No
  bound goes past the objective: once the front is at the objective (within `ObjectiveRadiusMeters`), the next point is
  the best team position with every spot within that radius of it. No spot lies nearer than the squad interval (0004,
  `10 m`) to a member of another team.
  **The terrain decides** (decided 2026-12-02): a position scores 0005's cover (`+20`), concealment (`+10`) and height
  above the enemy (`+4` per metre) for each member, less `1` per metre of each member's way that runs over open ground
  (exposure on the move). Unlike 0005 there is no charge for the length of the way itself, so a hill 40 m off beats open
  ground 10 m off; ties go to the point nearer the team.
- **AD4** The team then: the teams take turns in the order **point, command, support** (decided 2026-12-02: the
  machine gun supports while the point and command teams move), then point again. Since every bound goes past the
  front, after the first round the team whose turn it is is the rearmost. (The finer choice, and bringing a team level so
  another can advance, are A3.)
- **AD5** If the team whose turn it is has no such point in its band, the turn passes to the next team in the order;
  the skipped team keeps its place in the order for the next round. **If no team has one, the squad still gets to the
  objective** (decided 2026-12-02): the team whose turn it is bounds to the best-scoring position of its band all the
  same, without a line of fire, and so on until the squad holds the objective.
- **AD6** The RJ orders each bound as a squad command (`CommandIssued`, team and intermediate point), delivered with the
  chain of command's delays, **whatever the fire situation** (decided 2026-12-02). In A1 the team leader moves its team
  as soon as the command reaches it; whether it judges it can go is A4 (see Q1). The team's members move as in 0005
  (`MovingToFiringPosition`: crouching when free, crawling when lightly suppressed).
- **AD7** The advance ends, and the squad holds where it is and keeps firing (logged as `AdvanceEnded(squad, reason)`):
  1. **Objective held:** every member in action is within `ObjectiveRadiusMeters` (`30 m` **[PROPOSAL]**: room for three
     team lines at the squad interval) of the
     objective (decided 2026-12-02: the whole squad, on the hill for example).
  2. **Assault distance:** once the front team is within `AssaultDistanceMeters` (`50 m` **[PROPOSAL]**) of the nearest
     enemy the RJ knows of, no team bounds further forward than it; the others come level (a bound to a position
     within `InLineDepthMeters` of the front, from which they can fire), and then the advance ends. The 50 m is not a
     goal in itself (decided 2026-12-02): a squad that holds its objective stops there even if the enemy is farther
     off, rather than going out onto open ground just to close to 50 m. The assault itself needs more thought (Q3).
- **AD8** A new movement order or `Stop` to the RJ ends the advance (0004 UF10: an order overrides). As implemented:
  `MoveTo`, `MoveThroughCorridor`, `Stop`, `Watch`, `ResumeMovement` and a new `TakeObjective` end it (logged with
  reason `Order`; so do `Defend`, `Attack`, `Reconnoitre` and, with A2e, `BreakContact`); orders that keep the leader's order (`SetPosture`, squad posture and formation, fire control) and
  `FireAt` do not.
- **AD9** Deterministic: the same seed gives the same bounds (the state hash covers the advance's state).
- **AD10** While the squad advances, 0005's firing-position moves are suspended for its members (a member does not look
  for a position of its own, a team leader does not move its team): the bounds place the teams. A member already on
  a 0005 route when the order arrives finishes it.

## A1b: acceptance criteria (decisions of 2026-12-02 on the A1 review, Q4–Q7)
- **AB1** An objective outside the squad's corridor overrides the corridor: its outer limit and drawn hard boundaries no
  longer limit the bounds, and the squad gets to the objective.
- **AB2** An objective inside the corridor keeps it: no bound puts a member outside the corridor's outer limit.
- **AB3** The objective order overrides the forest edge on the way: the squad leaves the forest without asking for a
  permit (no `PermissionRequested`) and gets to the objective.
- **AB4** A new enemy ends the hold: when the RJ of a squad holding its objective learns of an enemy it did not know of,
  0005's own firing-position moves apply again (a member that cannot fire reports it to its team leader).
- **AB5** No bound's intermediate point lies nearer than `AssaultDistanceMeters` to an enemy the RJ knows of. So the
  front can always reach assault distance, AD7.2 counts it reached once the front team is within
  `AssaultDistanceMeters + BoundMinAheadMeters` of the nearest known enemy (no further bound of the shortest length could
  stay outside it).
- **AB6** The advance runs in a system of its own, `SquadAdvanceSystem`, just before `FiringPositionSystem` (ADR 0013,
  `SystemOrderTests`).

Tests: `tests/Twin.Scenarios.Tests/Squad/CaterpillarAdvanceDecisionTests.cs`; AB6 in `SystemOrderTests`.

## A1c: acceptance criteria (decisions of 2026-12-02 on the A1b review, draft for review)
- **AC1** With no enemy known, `TakeObjective` is a normal movement order (decided 2026-12-02): when the objective lies
  inside the squad's corridor, the squad moves there through the corridor in formation, as on `MoveThroughCorridor`
  (its route stays inside the corridor, drawn hard boundaries need a permit as in 0004 S2b), along the corridor's
  centerline up to the point nearest the objective and then to the objective. When it lies outside, the corridor is
  overridden (AB1) and the squad moves straight, as on `MoveTo`.
- **AC2** The RJ may ask permission to bound across a drawn hard boundary of the corridor it keeps (decided 2026-12-02).
  It asks only when no team has an intermediate point without crossing one (as in spec v0.1: permission when the
  boundaries leave no way). It asks its platoon leader (the scripted leader) for the first boundary that the best
  intermediate point across it would cross (`PermissionRequested` by the RJ). On a grant the squad has a permit for
  that boundary (as 0004 S2b) and the bound goes; on a denial or no answer the squad does not ask about that boundary
  again during the advance, and holds and fires where it is.

Tests: `tests/Twin.Scenarios.Tests/Squad/CaterpillarAdvanceCorridorTests.cs`.

## A2: acceptance criteria (the RJ's own decision; product owner, 2026-12-02; draft for review)
A **weak** enemy is 0004's (UF8, decided 2026-11-17): the RJ's enemy estimate is at most 3 fighters and has no
reinforcing factor (no heavy machine gun heard).

- **AW1 At once in contact.** When the RJ learns of an enemy and its estimate is weak, it strikes on its own, its
  reaction time later (decided: at once, not waiting for the fire distribution): it takes the objective itself, as on
  `TakeObjective` (the bounds start; logged as the RJ's `CommandIssued`), with no order from outside.
- **AW2 The objective is the enemy's positions** (decided): the middle of the positions of the enemies it knows of that
  are in action, when it decides.
- **AW3 To the end** (decided, overriding AB5 for a strike): no bound is kept outside assault distance, and the advance
  does not end at it; the bounds go on into the enemy's positions. The corridor and the forest edge are overridden as
  needed, as for any objective (AB1, AB3).
- **AW4 The end** (decided): the strike ends when every enemy the RJ knows of is out of action (`AdvanceEnded`, new
  reason `EnemyDefeated`), or when the squad holds the enemy's positions (`ObjectiveHeld`, AD7). The squad then holds
  and waits for its platoon leader's order (decided: it does not take up a suspended movement order).
- **AW5 A strong enemy** (4 or more fighters, or a heavy machine gun): the RJ does not advance on its own; the squad holds
  and fires (decided). Breaking contact on order is A2e; on the RJ's own decision, Q15.
- **AW6 An order overrides** (0004 UF10): an order to the RJ after it learns of the enemy and before it strikes means it
  does not strike; an order during the strike ends it (AD8).
- **AW7 The estimate turns strong** during a strike (more enemies learned, or a heavy machine gun heard): the RJ stops
  the strike (`AdvanceEnded`, new reason `EnemyStrong`) and the squad holds and fires where it is (accepted
  2026-12-02).
- **AW8 The platoon leader's orders stand over the RJ's own decisions** (decided 2026-12-02). The JJ may decide, for
  example, that this squad holds where it is and fixes the enemy by fire while another squad outflanks it. So an order
  that tells the RJ to hold or to take an objective (`Stop`, `Watch`, `TakeObjective`, and the hold after it) stands
  until the JJ gives a movement order (`MoveTo`, `MoveThroughCorridor`, `ResumeMovement`): until then the RJ does not
  strike on its own, also against enemies it learns of later. A movement order is a mission on the way; contact on it
  leaves the RJ free to strike (AW1).

**Refined by the product owner, 2026-12-02** (after the first implementation broke 17 tests of 0004 and 0005 whose
squads met one or two enemies and waited; those tests were wrong under this rule and are changed to it):
- **AW9 Strike unless there is a reason not to.** The squad strikes a weak enemy on its own on any mission, unless the
  mission gives a reason not to: with no order at all, on a movement order (`MoveTo`, `MoveThroughCorridor`), and on an
  attack (AW11). **This may need to change** (decided to start with; to be revisited). A held objective is defended
  (decided 2026-12-02, resolving a conflict with AB4): once an advance has ended and the squad holds, the RJ does not
  strike on its own until the platoon leader's next order; a new enemy ends the hold and 0005 applies (AB4).
- **AW10 Defend.** A new squad order `Defend(position)`: hold or defend this point (pidä / puolusta). The squad goes
  there if it is not there (as on `TakeObjective`, by bounds in contact), then holds and fires; the RJ never strikes on
  its own, nor chases an enemy, while the order stands. `Stop` and `Watch` are holds too (AW8).
- **AW11 Attack** (hyökkää ja lyö). A new squad order `Attack(objective)`: attack toward a point and strike any enemy
  met. In effect it takes the objective (as `TakeObjective`), but breaking off is not wanted: every enemy the RJ knows
  of on the way is struck to the end, weak or strong (no `EnemyStrong` stop, AW7), and then the squad goes on to the
  objective. Changed by 0029 (BO1): after losing a third of its members the squad breaks off, on the platoon leader's
  leave.
- **AW12 Taking an objective goes on.** While the squad bounds toward an objective (`TakeObjective`), a weak enemy met on
  the way does not divert it: it goes on to the objective (decided), its bounds' fire dealing with the enemy. Once the
  objective is held, the squad defends it (AW9). Changed by AW17: a weak enemy on or near the route is struck first.
- As implemented (2026-12-02): `TakeObjective` no longer stands as a hold for AW8 (AW9, AW12: no strike while the
  squad advances, and once the objective is held it is defended); `Stop`, `Watch` and `Defend` do. The RJ's own strike
  keeps the squad's suspended movement order, so `ResumeMovement` takes the squad on afterwards. An objective counts as
  held only once every member in action is within its radius and has stopped; a squad that came in formation (no
  contact) closes up on the objective first (teams in lines across the axis, logged as `CloseUp <team> (x, y)`).
  `Defend` where the squad stands is a hold with no advance (0005 applies); elsewhere the squad goes there by bounds
  and then holds without an advance.
- In 0004 and 0005's tests whose squads should hold in contact (their subject is spotting or firing positions, not the
  RJ's decision), the squad is given `Defend` where it stands; the tests whose squads were meant to wait for orders
  after a halt now expect the strike.

- ~~Provisional (A2 review): an attack that has taken an enemy's positions counts those enemies as struck and goes on,
  even if one is still in action.~~ **Rejected by the product owner (2026-12-02)**, replaced by AW13: a squad does not
  move through a firing position and leave enemies there who can still fight. An attack ordered at the enemy's own
  position bounds into it.
- As implemented (A2 review): a successor leader who knows of an enemy decides whether to strike its reaction time after
  taking over. A strike counts the enemy defeated only when no member in action knows of an enemy in action. A
  member that cannot move (pinned, heavily suppressed) does not keep the objective from counting as held. Close-up
  spots off the map, on ground a member cannot stand on, or outside the radius are not taken (the member stays).

**Refined again by the product owner, 2026-12-02 (part A2b; draft for review).** The aim of a transfer is that it gets
there: a lateral move succeeds although there is enemy ahead, and in a built-up area the squad moves into its objective
house although it is fired on from another house. But an enemy on or near the route, if weak, is struck (the terrain
taken, the enemy destroyed or captured), so it cannot shoot the squad in the back. The platoon leader's orders stand over
the RJ's own ideas.
- **AW13 An attack finishes its enemy** (decided; replaces the provisional rule above). When the attack has taken the
  enemy's positions and an enemy there is still in action, the squad stays in them and fires until every enemy it knows
  of there is out of action. An enemy known to be somewhere else (it moved away) is struck again there. Only then does
  the squad go on to the attack's objective. An enemy that is never put out of action holds the attack there; it does
  not end. (Capture is not modelled; out of action stands for destroyed or captured.)
- **AW14 On or near the route.** An enemy is on or near the squad's route when it is within *d* of the leader's remaining
  route to its destination, where *d* = min(`NearRouteFraction` × the remaining route's length, `NearRouteMaxMeters`).
  Values to start with (to be honed): 0.5 and 100 m. The remaining route is the straight line from the leader to the
  destination of a `MoveTo` or the objective of a `TakeObjective`, or the rest of a corridor's centerline from the
  point nearest the leader. (Proposed: the remaining route, measured when the RJ decides; to hone, Q8.)
- **AW15 A movement order meets an enemy** (`MoveTo`, `MoveThroughCorridor`; decided). A weak enemy on or near the
  route is struck (AW1–AW4: the squad then holds and waits for its platoon leader). With no enemy near the route, the
  contact is a new fire contact: the squad halts and waits for the platoon leader's order (0004 S5a1), and the RJ does
  not strike. (**Changed 2026-12-03 by AW15b**, part A2d: the squad goes on by bounds, firing at the enemy.) A strong enemy: the squad holds and fires (AW5). With no order at all, a weak enemy is struck wherever it
  is (AW9).
- **AW16 An order given in contact goes on** (decided; **changed 2026-12-03 by AW16b**, part A2d). A movement order (`MoveTo`, `MoveThroughCorridor`,
  `ResumeMovement`) the RJ gets while it knows of an enemy takes the squad on toward its destination: the enemies it
  knew of when the order came neither halt it nor make it strike. An enemy it learns of afterwards is a new contact
  (AW15).
- **AW17 Taking an objective strikes a weak enemy on the route, then goes on** (decided; replaces AW12's "does not
  divert"). While the squad takes an objective (`TakeObjective`), a weak enemy on or near the route is struck as on an
  attack (AW13), and once it is out of action the squad goes on to the objective. An enemy off the route does not divert
  it (AW12). (Proposed, for review: if the estimate turns strong during that strike, the squad stops striking and goes
  on to the objective, by bounds.)
- **AW18 Hold fire stops the RJ's own strike** (decided). A leader whose rules of engagement are `HoldFire` does not
  strike on its own (AW1). The platoon leader's orders (`Attack`, `TakeObjective`) still apply.

Tests (A2b): `tests/Twin.Scenarios.Tests/Squad/CaterpillarAdvanceRouteTests.cs`; 0004's SP10 test of a halted squad now
expects a squad holding fire to wait for orders (AW18).

## A2c: following a known enemy (changes 0004 S5a1; product owner, 2026-12-03; draft for review)
AW13's enemy that moves away from the positions the squad took can only be struck again if the squad learns where it
went. Until now a known enemy's position was set only when it was first spotted or reported, or when it fired at the
member itself; a member who watched it move kept the old position, and nobody reported a move.
- **ET1 Following an enemy in sight** (decided). A fighter that has spotted an enemy itself knows where it is while it
  sees it: in its field of view and line of sight, as for spotting, with no spotting time. Its known position follows the
  enemy (updated whenever the enemy is more than `TrackStepMeters` from it, logged as `EnemyTracked`). Out of sight, the
  last position seen stays.
- **ET2 Reporting a move** (decided). A squad member who sees a known enemy more than `TrackReportMeters` from the
  position it last reported or learned reports it as it would a spotting (its command reaction time later, spoken, within
  voice range; logged as `SpotReported`). Every hearer takes the new position (`SpotReceived`). The report is relayed on
  until the leader has heard it or newer news (changed by backlog 0015 B4.7).
- **ET3 Not a new contact** (decided). A known enemy's new position, seen or heard, neither stops nor alerts a member, nor
  halts the squad, nor starts a strike decision, nor ends a hold (AB4 stays for a new enemy).
- **ET4 An advance acts on it.** A strike leg goes for the enemy's latest known positions (AW13).
- **ET5 The squad turns to a moving enemy** (product owner, 2026-12-03: the enemy must be followed and reacted to,
  above all one crawling round to the squad's rear). When the RJ learns a known enemy's new position (seen or reported)
  and the bearing to it lies outside the squad's front (the last fire distribution, 0004 S5b), it distributes fire again,
  its reaction time later, as on a new enemy: the members' fire areas, and so their watch, turn to it, and they keep it
  in sight. A move within the front changes nothing. A leader holding fire does not distribute fire (S5b), so this does not
  apply to it.
  (A squad in reconnaissance contact watches the enemy by direction instead, without fire areas: A2d, RC3.)

Tests (A2c): `tests/Twin.Scenarios.Tests/Squad/EnemyTrackingTests.cs` (ET1–ET3, ET5); kit `tests/Twin.Testing/SpecTracking.cs`.
ET4 is AW13's withdrawal test in `CaterpillarAdvanceRouteTests.cs`; its wait for the withdrawal is now 40 min (the pair,
suppressed by the squad's fire, crawls).
- As implemented (ET5): the check runs whenever the leader's known position of an enemy changes (its own sight, a report
  it hears, or fire from an enemy it knows), with the bearing from where the leader is now against the front of the last
  fire distribution; a distribution already due is not moved. A strike that holds the enemy's positions retargets on the
  middle of its targets' latest known positions once a member is farther than `ObjectiveRadiusMeters` from it (AW13,
  ET4); before, it retargeted only once the middle had moved more than that from the old objective, so a squad could stay
  where a crawling enemy had been partway through its withdrawal.

Tests: `tests/Twin.Scenarios.Tests/Squad/CaterpillarAdvanceStrikeTests.cs`, `CaterpillarAdvanceMissionTests.cs`,
`CaterpillarAdvanceMissionEdgeCaseTests.cs`.

## A2d: contact or reconnaissance contact; watching by direction (resolves Q11; product owner, 2026-12-03; draft, not yet specified)
Every enemy the squad spots starts either a **contact** (the default: the enemy is destroyed) or a **reconnaissance
contact** (stay quiet and watch). Only the platoon leader's separate order makes it a reconnaissance contact (decided).

- **RC1 `Reconnoitre(point)`** (decided). A new squad order: go to the point and observe it, staying quiet. A new enemy
  met on the way or there starts a reconnaissance contact (RC2). Neither a strong enemy nor a transfer makes any other
  order quiet (decided: only this order does).
- **RC2 A reconnaissance contact** (decided in principle). The squad halts, as on a new enemy (0004 S5a1), and does not
  give itself away: the RJ does not strike (AW1), does not distribute fire (S5b) and does not open fire. **Fired on, it
  always returns fire** (decided 2026-12-03, Q12: at the least to break contact): the members' contact drill applies as
  now, also for a squad told to hold fire (decided 2026-12-03). It holds until the platoon leader's next order. Keeping
  the contact and reporting it on is out of scope; **heads-up (product owner):** keeping a reconnaissance contact may later mean moving with the enemy.
- **RC2b Fired on, a reconnaissance contact becomes a contact** (decided 2026-12-03, refines Q12). Fire is opened by
  the squad as a whole, at every target: once the squad is fired on it is no longer quiet; the leader distributes fire
  and decides whether to strike as in any contact (A2). (Refined by BC5, part A2e: a weak enemy is struck; from a strong
  one the squad breaks contact on its own.) A squad told to
  hold fire returns fire too (Q12): fired on, its members fight returning fire (their rules of engagement count as
  `ReturnFire`; decided 2026-12-03). Firing at every target, not only at the one firing, takes the initiative against
  the others too, who would hear the fire and come into contact anyway, and may cause them greater losses (product
  owner).
- **RC3 Watch in a reconnaissance contact, by direction** (decided: by direction, not by fire areas; refined
  2026-12-03). Split by team:
  - the team nearest the enemy watches the enemy's direction;
  - the team nearest the main direction (the farthest along it; the main direction is the squad's watch before the
    contact: its direction of movement, or the order's watch direction) watches the main direction. If that team is the
    one watching the enemy, the team next nearest the main direction **moves up alongside it** (abreast, across the main
    direction) and watches the main direction from there (decided 2026-12-03);
  - the remaining team covers the rest of the 360°: the directions neither of the others watches, and the air. (Not
    literally the last team in the order of turns, but the one left over.)
  - the machine gunner watches the enemy, whichever team it is in.
  A fighter watches a direction when the centre of his watch is within ±15° of it (the focus, `FocusHalfAngleDegrees`;
  decided 2026-12-03: whoever watches the most important direction looks straight at it, not from the corner of his eye).
  With fewer teams in action: **[PROPOSAL]** with two, the nearest watches the enemy and the other the main direction
  and the air; with one, its members split between the enemy and the main direction.
  These are observation sectors (0004 S2c) given without fire areas, so a squad holding fire watches its enemy too.
- **RC4 Otherwise a contact** (decided). On any other order a spotted enemy is engaged as A2 and A2b say. **Later, not
  specified yet** (decided to record and implement later): the RJ takes dominant terrain and opens the fire fight;
  against a strong enemy the rest of the platoon supports the squad by default; with no platoon, the squad opens fire
  hard and breaks contact (0004 S6b). Rules of engagement are to be set in natural language too
  ([`docs/squad-behaviour.md`](../squad-behaviour.md)).
- **AW15b A transfer destroys an off-route enemy on the move** (decided; changes AW15's "halt and wait"). On a movement
  order (`MoveTo`, `MoveThroughCorridor`) an enemy off the route no longer halts the squad: unless the platoon leader
  orders otherwise, the squad goes on to its destination by bounds (A1), firing at the enemy as it goes, and holds there
  (AW4). An enemy on or near the route is still struck first (AW15). A strong enemy off the route is treated the same
  (decided 2026-12-03), unless the order is quiet (`Reconnoitre`, RC2). **[PROPOSAL]** A strong enemy on or near the
  route, as AW5.
- **AW16b A movement order given in contact follows the same rules** (decided 2026-12-03; changes AW16). There is no
  point in standing up in a fire fight and walking on as if the enemy were not there: a movement order the platoon
  leader gives while the squad knows of an enemy is carried out as AW15 and AW15b say: a weak enemy on or near the route
  is struck, any other is passed by bounds, firing at it. Only a separate order to break contact (*irti*, `BreakContact`,
  part A2e) lets the squad drop the contact and move on normally. **Confirmed 2026-12-03 (Q13):** it is the platoon
  leader's job to tell the squad to break contact; a move toward where the enemy fires is, by bounds, in effect breaking
  contact (BC7). A move back that has a concealed way is part A2f.
- **AW16c A move ordered in contact passes a strong enemy near the route too** (decided 2026-12-03). There must be a
  way to move in a fight even against a strong enemy, or no manoeuvre in contact can be made: a movement order given in
  contact goes on by bounds to its destination, firing, past a strong enemy on or near the route as well (only a weak
  one there is struck). A strong enemy the squad meets on the move, with no new order, still halts it (AW5).
- **WD1 Watch while bounding past an enemy** (decided, for AW15b and every advance in contact; refined 2026-12-03). The
  forward watch (for more enemies: straight along the direction of advance, the route's direction) is kept by the team
  that moves; the teams in place watch and fire at the enemy. When the team that moved is ready and is now the point
  (no team ahead of it), its foremost fighter (decided) watches straight forward and the other two watch and fire at the
  enemy. When another team bounds past it, that fighter turns to fire at the enemy once the first fighter of the passing
  team has passed his level (decided 2026-12-03: not before). Watching means the watch's centre within ±15° (RC3).
- **WD2 A bound past an enemy ends in a line facing it** (decided 2026-12-03). A team bounding along the route past an
  enemy off it extends the squad's line facing the enemy: running forward in file, its first fighter stops first, at
  the near end, as the line's continuation; the next stops beside him, farther along the direction of movement; the
  last farthest along, and he watches forward (WD1). (Example: with the enemy ahead and the movement to the right, each
  stops to the right of the one before.) The line runs along the direction of advance, but so that everyone in it can
  fire at the enemy: at least 50° off the bearing to the enemy (decided 2026-12-03).
- **FA1 A fire area as an angle or as an area** (decided: there should be both). In the simulation a fire area is
  already a direction sector (an angle from the fighter, 0004 S5b). A fire area given as a piece of terrain (between
  landmarks, as in real orders) is not modelled; both forms should be available to the platoon leader and to the
  natural-language layer. Not part of A2d's tests.

Specified (spec phase, 2026-12-03): RC1–RC3, AW15b, AW16b, WD1 and WD2; RC2b and AW16c after the implementation's
review (tests in `ReconnaissanceContactTests.cs` and `CaterpillarAdvanceRouteTests.cs`). AW14's existing tests of a squad that halts on
an off-route enemy change with AW15b, and AW16's test with AW16b. Tests: `tests/Twin.Scenarios.Tests/Squad/ReconnaissanceContactTests.cs` (RC1–RC3),
`CaterpillarAdvancePastEnemyTests.cs` (AW15b, WD1, WD2), the AW14 tests in `CaterpillarAdvanceRouteTests.cs`; kit
`tests/Twin.Testing/SpecWatch.cs` (a fighter watches a direction when the centre of his watch is within ±15° of it).

- As implemented (A2d, 2026-12-03):
  - `Reconnoitre` makes the squad quiet (`Squad.Quiet`) until the platoon leader's next order; a posture, formation or
    fire command, or `ResumeMovement`, keeps it. Quiet, the leader halts on a new enemy and gives no strike and no fire
    distribution; 0005's firing-position moves stand aside; a member fires only at an enemy firing at it, whatever the
    rules of engagement.
  - RC3's watch is a squad command (`SquadWatchAssignment`, logged `AssignWatch`), given the leader's reaction time
    after it learns of the enemy, from the teams' places then. Each member's watch (`Unit.AssignedWatch`: sectors and
    the air) stands over its formation sectors and fire area until the next order. The main direction is the way to
    the suspended movement order's destination, or the leader's heading. The team moving alongside takes spots level
    with the first, on the side away from the enemy, at the squad interval.
  - AW15b and AW16b: the leader's decision (its reaction time after a new enemy, or after a movement order given while
    it knows of one) starts an advance of the new kind `Pass` to the order's destination when no enemy lies near the
    route, or when the enemy is strong and none lies near it. A strong enemy near the route still halts the squad (AW5).
    A pass keeps every bound's middle within `ObjectiveRadiusMeters` of the straight line from where it started to the
    destination, keeps its bounds outside assault distance but does not stop there, and ends `ObjectiveHeld` at the
    destination. A pass at the reference squad's pace takes about 35 minutes for 400 m.
  - WD1 holds in every advance in contact (`SquadAdvancing.ForwardWatch`): a member on its way to its spot watches
    along the axis, turning forward as it sets off; of the members in place, the one nobody is past along the axis
    watches forward too.
  - WD2 needed no change: a bound's line already runs across the bearing to the enemy.
  - A pass inherits the advance's start: permits and refusals start afresh, and the squad gets a forest-edge permit
    (AB3), also on a plain `MoveTo`. With a kept corridor the corridor limits the bounds instead of the straight line; at
    its destination a pass may come within assault distance of an enemy.
  - RC2b: a quiet squad any of whose members has an attacker becomes a contact (`SquadSystem`): `Squad.Quiet` ends,
    `Squad.FiredOn` is set until the platoon leader's next order, the leader distributes fire and decides whether to
    strike its reaction time later. `CombatQueries.RulesOf` gives `ReturnFire` for a member told to hold fire while
    `FiredOn`; every rules-of-engagement check reads it.
  - AW16c: the leader's decision on a movement order passes a strong enemy near the route when the squad is not halted
    (the order given in contact set it moving); met on the move (the squad halted for it), it holds (AW5).
  - Not done: during a pass a new weak enemy near the route is not struck (the leader decides only with no advance
    under way). A `Reconnoitre` given while the leader already knows of an enemy walks on quietly without halting or
    setting a watch (the order un-halts the squad for the enemies it knows, as any order does). After a strike started
    by a move ordered in contact, `ResumeMovement` has nothing to take up (the order is not suspended).
  - Waiting for the break-contact order (*irti*, Q13), skipped until it is specified (human-approved test change): `AB1`,
    `AB2` in `CaterpillarAdvanceDecisionTests.cs`, `AC2` grant in `CaterpillarAdvanceCorridorTests.cs`, and
    `A_new_movement_order_to_the_squad_leader_ends_the_advance` in `CaterpillarAdvanceEdgeCaseTests.cs`. Reworked and
    un-skipped with part A2e (BC6, BC7). Changed with
    AW16b: `While_a_team_bounds_the_others_stay_put_even_when_the_order_came_while_the_squad_moved_on` waits for the
    move by bounds to end instead of the leader's arrival.

## A2e: breaking contact (*irti*) (resolves Q13 with A2f; developer, 2026-12-03; implemented 2026-12-03)
Dropping a contact is the platoon leader's decision (AW16b stands): a movement order given in contact goes on by bounds,
firing. Breaking contact is an order of its own. Terms as in A1, with the **axis** running from where the RJ was when the
order arrived to the rally point, and a team's **progress** measured along it; the **rearmost** team is the one with the
most progress (farthest back from the enemy).

- **BC1 `BreakContact(rallyPoint)`** (irtaudu; decided). A squad order, accepted only by a squad leader and only for a
  point on the map (as `TakeObjective`, AD1). It ends an advance under way (AD8, reason `Order`) and keeps no other
  movement order. With no enemy known it is a move to the rally point in formation, as `MoveTo`, with no bounds.
- **BC2 By bounds back, the others firing** (decided). In contact the teams bound back toward the rally point, one at a
  time, as A1 does forward: each bound ends at least `BoundMinAheadMeters` behind the rearmost team along the axis and at
  most `BoundMaxMeters` from the bounding team's place; the next bound waits until the team that moved is ready to fire
  (AD2); the teams in place hold and fire at the enemy (S5b). **[PROPOSAL]** The place and the team are chosen as in A1
  (AD3–AD5: the best team position, one from which the team can fire at the enemy if there is one, otherwise the best
  without; turns point, command, support). No bound goes past the rally point; once the rearmost team is at it, the
  bounds fill its radius (AD3). No smoke: it is not modelled (a later ticket).
- **BC3 Out of contact, then to the rally point** (decided; 0004 S6b's rule). Once, for `OutOfContactSeconds` (60 s
  **[PROPOSAL]**), no member in action has been in sight of an enemy in action (a line of sight, as `Simulation.CanSee`)
  and none has been shot at, the squad has broken contact (logged `AdvanceEnded`, new reason `ContactBroken`). It bounds
  no more, moves to the rally point in formation (as `MoveTo`) and holds there, waiting for the platoon leader's next
  order. **[PROPOSAL, not tested]** If it reaches the rally point still in contact, it holds and fires there
  (`ObjectiveHeld`) and waits; `BreakContact` stands as a hold (AW8): the RJ does not strike on its own while it stands.
- **BC4 The contact is dropped** (decided). Once the squad has broken contact, the enemies of that contact no longer
  count as a contact: the platoon leader's next movement order is a normal move in formation (AW16b does not apply),
  and the RJ does not strike them on its own. Seeing one of them again, or being fired on, is a new contact: the squad
  halts as on a new enemy (0004 S5a1) and the RJ decides as in A2.
- **BC5 A reconnoitring squad fired on** (decided; refines RC2b). The RJ decides its reaction time after the squad is
  fired on, as in any contact: a weak enemy is struck (A2). From a strong one it breaks contact on its own: it bounds
  (BC2) straight away from the middle of the enemies it knows of, with no rally point, until out of contact (BC3); then
  it holds where it is and waits for the platoon leader. **A pre-mission setting** (developer): this reaction must be
  definable before the mission. A long-range reconnaissance patrol might break from any contact; a forward patrol of an
  infantry platoon or company might not. For now there is one default; the setting comes with the mission profile
  ([`docs/squad-behaviour.md`](../squad-behaviour.md), "Toward natural-language control").
- **BC6 An objective order given in contact bounds as before** (decided). `TakeObjective`, `Attack` and `Defend` given
  in contact do not break contact; a strike under way ends (AD8, reason `Order`) and the order's own advance follows.
  AB1, AB2 and AC2's grant test changed with this: the corridor order before them, given in contact, strikes the enemy on
  its route (AW16b), so they read the objective order's own end.
- **BC7 A move back by bounds goes back** (follows from the developer's remark that a move away from the enemy by
  bounds is in effect breaking contact; for review). A movement order given in contact whose destination lies no nearer
  the enemy than the RJ, and that goes by bounds (AW16b; no concealed way, A2f), never bounds a team toward the enemy: no
  bound ends nearer the enemy than the bounding team's place. Found when reworking the AD8 edge-case test: ordered back
  to where the RJ stood, the pass filled its destination's radius by bounding the point team 12 m toward the enemy.
- **Refined by the developer, 2026-12-04 (review of the A2e implementation; to specify, part A2e2):**
  - **BC8 The platoon leader's intent** (decided). `BreakContact` carries the platoon leader's intent: **to the point**
    (break contact to the rally point, for example to counterattack or take up a position from there) or **entirely**
    (get away from the enemy). **[PROPOSAL]** The default is *to the point*. How the platoon leader gives it is the
    same kind of option as A2f's CM3.
  - **BC3b At the rally point, still in contact** (decided). The squad has not broken contact. The RJ decides by the
    platoon leader's intent (BC8): *to the point*, the squad holds and fires there and the RJ decides as in A2 (strikes a
    weak enemy, holds against a strong one); *entirely*, the RJ picks the next good point behind the rally point from the
    map and terrain and bounds on to it (BC2), until out of contact (BC3). That point is the squad's rally point from then
    on: out of contact, the squad moves to it in formation and holds there. **[PROPOSAL]** The next point: the point of
    the axis beyond the rally point, at most 2 × `BoundMaxMeters` (200 m) further, from which a standing fighter would be
    out of sight of every known enemy's last known position, the nearest such; with none, the farthest; kept on the map.
    Replaces BC3's "[PROPOSAL, not tested]" sentence.
  - **BC4b A new contact after the contact was broken** (decided), on the way to the rally point or holding there: the
    squad halts and the RJ decides as in A2, and the platoon leader's order stands over that decision again: *to the
    point*, the RJ decides (it may strike a weak enemy); *entirely*, the squad breaks contact again toward the rally point
    and does not strike.
  - **BC9 Only members following the squad count** (decided for now). The squad's contact (BC3) is judged, and dropped
    (BC4), only for members that follow the squad. A member detached by an order of its own (0004 S1: any order straight
    to a member, such as `FireAt` or `DefendPosition`) keeps its own enemies and does not keep the squad in contact; nor does it
    bound with its team: the bound commands go only to following members (today they reach every team member). For
    review: this follows 0004 S1 (an order straight to a member takes it out of the squad's movement). The
    developer's principle: a soldier should never be intentionally alone on the battlefield (Q16).
  - API the A2e2 tests need: `BreakContact(Vec2 RallyPoint, BreakContactIntent Intent = BreakContactIntent.ToPoint)`
    and `enum BreakContactIntent { ToPoint, Entirely }` (`Twin.Sim.Orders`); the intent goes into the state hash.
  - Tests (spec, 2026-12-04): `BreakContactRefinedTests.cs` (to the point: BC3b strong and weak, BC4b weak and strong,
    BC9 twice, and BC2's "no bound goes past the rally point", which the A2e tests left uncovered) and
    `BreakContactEntirelyTests.cs` (BC3b twice, BC4b); kit `SpecBreakContact.NextPointMaxMeters`. With them, 0004's
    `SquadTurnBackTests.cs` for the `SquadSlots.Append` fix found with BC4. On the A2e code, BC3b strong, BC2 and the
    turn-back test pass and pin the decisions; BC3b weak and BC4b weak fail on no strike, BC4b strong on no fire at the
    new contact, BC9 on t1 bounding with its team and forgetting its enemies; the entirely tests until
    `BreakContactIntent` exists.
- As implemented (A2e, 2026-12-03):
  - `BreakContact` starts an advance of the new kind `BreakContact` to the rally point: A1's bound search along the
    axis back, with no bound kept outside assault distance. It stands as a hold (AW8) until the platoon leader's next
    mission on the move.
  - Out of contact (BC3): the advance keeps the time of the last contact: a tick on which a member in action had a line
    of sight to an enemy in action (`CombatQueries.Sees`), or the last time a member came under fire (new
    `Unit.UnderFireAt`, set where fire is felt). It counts only while the leader knows of an enemy, or fire comes.
  - Dropping the contact (BC4) is forgetting (`SquadAlerts.DropContact`): every member forgets the enemies the squad
    knew of (positions, spotting, reports, the fire it took from them), and the squad's halt for them, its reports on
    their way, a strike decision due and its fire distribution go. `Simulation.KnowsOf` is false for them afterwards;
    seeing one again is a new enemy (0004 S5a1).
  - BC5: a reconnoitring squad fired on decides about a weak enemy as in any contact (A2, with AW14's route rule). From
    a strong one it breaks contact toward a point ten `BoundMaxMeters` straight away from the middle of the enemies it
    knows of (kept on the map); out of contact it holds where it is (`AdvanceEnded` `ContactBroken`, then no hold logged).
  - Once in contact, the count to out of contact runs on even when every enemy the leader knew of goes out of action;
    meanwhile the squad bounds no more (implementation review; `BreakContactEdgeCaseTests.cs`).
  - BC7: a **move back** is a movement order given in contact whose way lies 90° or more off the bearing from the RJ to
    the middle of the enemies it knows of (a destination at the RJ's own place counts; CM1's angle, without its
    concealed route). Such a destination lies no nearer that middle than the RJ. This is narrower than "no nearer the
    enemy" on purpose: in AW15b's layout the destination, level with the enemy, lies exactly as far from the nearest red
    as the RJ, and the squad must still pass. On a move back the RJ does not strike, not even a weak enemy, and the pass
    ends no bound nearer the nearest known enemy than the bounding team's place (`Squad.MovingBack`,
    `SquadAdvancing.GoesBack`).
  - A 0004 fix found with BC4: a leader turning back on its own trail (north from the rally point) lost its place on
    the path its formation is laid along. The route ahead dropped the trail's 0.5 m steps one "jog" at a time
    (`SquadSlots.Append`), so the slots lay up to 100 m off, the members stopped out of the leader's voice range on
    seeing the enemy, and the leader waited for them for good. The route ahead now drops at most `JogMeters` (3 m) of
    the path. *(Since 2026-12-13 a leader whose own order turns it about starts its walked path again where it
    stands: see 0004 S2e, "An about turn re-forms the squad".)*
- As implemented (A2e2, 2026-12-04):
  - BC8: the intent is on the order and the advance (`SquadAdvance.Intent`, in the state hash); `OrderValidator` refuses
    an undefined intent.
  - BC3b *to the point*: at the rally point, still in contact, the advance ends as a hold (`AdvanceEnded`
    `ObjectiveHeld`) and the RJ decides its reaction time later as in A2 (`DecideSoon`). Holding on a break-contact
    order no longer blocks that decision.
  - BC3b *entirely*: the next point (`NextPoint`) steps 5 m along the axis past the rally point, up to `NextPointBounds`
    (2) × `BoundMaxMeters`, on the map. It takes the first point from which, and from every 5 m step of the objective's
    radius before it toward the enemy, a standing fighter's eye is out of sight of every known enemy's last known
    position; with none, the farthest. It becomes the advance's objective and its end (`SquadAdvance.RallyAt`), so it is
    not a strike leg. **Differs from the text above:** out of contact the teams **close up** on it in team lines, as at
    an objective (`CloseUp`), instead of moving to it in formation. A formation is laid along the leader's trail, here
    back toward the enemy, and brought members into its sight again, so the squad broke contact over and over. Once
    closed up the RJ logs `Arrived` at its place and the squad holds.
  - BC4b: a new enemy the RJ learns of after the contact was broken (`SquadAlerts.Learn`), or fresh fire, calls
    `SquadAdvancing.ContactAgain`. *Entirely*, the break-contact advance takes up its bounds again toward its rally point
    (contact count restarted, the move in formation ended, everyone alerted) and the RJ does not strike. *To the point*,
    the advance is over and the RJ decides as in any contact.
  - BC4b, found while implementing: the RJ hears the reds coming back one at a time and, as in A2, decides on what it
    knows a reaction time after the first: one fighter, so weak, a strike. The first fix remembered the enemies of the
    broken contact by identity, which the RJ cannot know.
  - **BC4b The same enemy** (decided by the developer, 2026-12-04, on that fix; specified 2026-12-04): the RJ
    **judges whether a new enemy is the enemy it broke contact with**, and if it judges so, uses what it knew of it: its
    estimate counts that enemy's fighters and its heavy machine gun. It cannot tell one enemy fighter from another; it
    judges by where the enemy comes from. **[PROPOSAL]** A new enemy seen within `SameEnemyDegrees` (45°) of the bearing
    from the RJ to that enemy's last known positions is taken for it; elsewhere, a new enemy is judged only by what the
    RJ knows of it (A2). API: `AdvanceRules.SameEnemyDegrees` (default 45), mirrored by
    `SpecBreakContact.SameEnemyDegrees`. Tests: `BreakContactSameEnemyTests.cs` (one fighter never seen before, from
    the north, the broken contact's direction: not struck, the squad holds and fires; one from the east: struck). On the
    first fix the north test fails on a strike and the east test passes.
    As implemented: `DropContact` keeps what the leader knew of the enemy dropped (`Squad.LastBrokenContact`: its last
    known positions, the leader's first, then its members'; its fighters, the larger of the leader's estimate and the
    positions known; a heavy machine gun known to anyone). The estimate (`SpotReportSystem`) takes the leader's known
    enemies within `SameEnemyDegrees` of the bearing to the middle of those positions for that enemy and counts them as
    at least its fighters, with its heavy machine gun; the rest as they are known. The memory stays until the next
    contact the squad breaks. Not yet: forgetting it after a time, or when the enemy is seen elsewhere.
  - BC4b strong, found while implementing: after half an hour of breaking contact with weapons that never hit, every
    member is down to the ammunition reserve (0003: fire without an order stops at 20 %), so the squad cannot fire at
    the reds when they come back, whatever the RJ decides. The tests give the squad ten times the rounds (developer,
    2026-12-04); a squad out of ammunition withdrawing is a ticket of its own.
  - BC9: `InAction` and the bound commands (`TeamMembers`) take only members following the squad, and
    `DropContact` drops the enemies only of those. `InAction` serves every advance, so this holds for all bounds, not
    only breaking contact: a detached member no longer holds up a held objective or `EnemyDefeated`. A detached member's
    spot reports still reach the leader (a shout is information), so a member that kept its enemies may bring the squad
    a new contact (BC4b).
  - From the implementation review (2026-12-04):
    - *Entirely*, with no point past the rally point on the map (`NextPoint` none), the squad holds and fires there and
      the RJ does not strike. Where the next point is the farthest one and still in sight, the squad bounds on again
      from it, up to 200 m at a time, until out of contact or at the map's edge.
    - A new contact while breaking contact *entirely* calls off a close-up on its way and lets the squad close up at
      its rally point again (`ClosedUp` reset).
    - A contact broken with no enemy position known (fire alone) leaves no memory: an older one goes too.
    - **[To check]** BC5 changes with BC4b: a reconnoitring squad that broke contact on its own carries the default
      intent, *to the point*, so a new contact after that is decided as in A2 (it strikes a weak enemy). Before A2e2 the
      squad held and did not strike. The developer (2026-12-04) does not know a reconnaissance squad's standing
      operating procedures (*PTM*) well enough to decide: to check with someone who does, and probably to define in the
      order, as BC5's pre-mission setting already is (a long-range patrol might break from any contact, a forward patrol
      of an infantry platoon might not). Until then the behaviour stays as implemented.
    - **[For review]** Not covered by a test: BC4b *on the way* to the rally point (every BC4b test waits until the
      squad holds there). *To the point*, the leader's move to the rally point is then a movement order given in
      contact, so it passes by bounds (AW15b) unless it strikes. A new contact by fire alone, with no enemy reported
      yet, ends the advance but halts the squad only when the contact report reaches the leader (0004 S5a).

Tests: `tests/Twin.Scenarios.Tests/Squad/BreakContactTests.cs` (BC1–BC5), kit `tests/Twin.Testing/SpecBreakContact.cs`
(`OutOfContactSeconds`, `InSightOfAnEnemy`, `ShotAtSince`); BC6 in AB1, AB2 (`CaterpillarAdvanceDecisionTests.cs`) and
AC2's grant test (`CaterpillarAdvanceCorridorTests.cs`); BC7 in `A_new_movement_order_to_the_squad_leader_ends_the_advance`
(`CaterpillarAdvanceEdgeCaseTests.cs`). The layout for BC1–BC4: a 3 m bank across open ground between the squad and a
strong enemy, the rally point behind it; on today's code a move back by bounds gets every member out of sight after about
9 minutes. In the spec phase BC5's weak case and BC6's three tests passed on the code of the day and pinned the decisions; the
rest failed until `BreakContact` and `AdvanceEndReason.ContactBroken` existed (BC1–BC5) and on the bound toward the
enemy (BC7). All pass since the implementation.

API the A2e tests need:
- `BreakContact(Vec2 RallyPoint)`: a public squad order (`Twin.Sim.Orders`), validated in `OrderValidator`, applied in
  `OrderSystem`.
- `AdvanceEndReason.ContactBroken` (`Twin.Sim.Squads`).
- `OutOfContactSeconds` (60 s) as a doctrine value with the simulation's default (as `NearRouteFraction`).
- The state hash covers the break-contact's state and the dropped contact (AD9).

## A2f: moving concealed (decided 2026-12-03 with Q13; not yet specified)
- **CM1 A move back breaks contact and moves concealed** (decided). A movement order given in contact whose way to the
  destination is more than 90° off the bearing to the enemy, and for which a concealed route exists (CM2), breaks
  contact toward the destination (BC2, BC3) and then moves there by the concealed route. With no concealed route it goes
  by bounds (AW16b, BC7). (To specify: the bearing to the nearest known enemy or to the middle of them.)
- **CM2 A concealed route** (decided: mostly concealed). A route to the destination on which a crouching fighter is out
  of sight of every known enemy's last known position (ridges block, forest by its transmission, as for spotting),
  except for at most `ExposedShare` (20 % **[PROPOSAL]**) of its length: a short dash across a gap. It may be longer
  than the straight way.
- **CM3 The platoon leader chooses** (decided). How a move in contact is made is an option the platoon leader can give
  with the order: bound to the destination (AW16b), or break contact and move concealed. It can also give the point to
  break contact to (`BreakContact(point)`, then the move), for example to hide the move to a flank rather than bound
  there straight.

## A2g: coming level, and keeping out of the enemy's sight (st3-forest demo; developer, 2026-12-07; specified and implemented 2026-12-15)
Found in the `st3-forest` demo (0009, on main at `599d9c9`): a red squad of nine attacks a blue squad's forest block
across a field (`Attack`, AW11). Before contact red keeps to the forest. Once in contact, at t = 884 s:
1. **Only one team fights.** Red moves in file. The first bound goes to the point team (AD4's order), already in front
   and under fire; the command team's turn comes 83 s later, the support team's 105 s later. Until then one team of
   three fights the whole blue squad. The model's item 4 (a team left behind moves first) is part A3, not implemented.
2. **A bound crosses a field.** The support team bounds across a field clearing inside the forest to (391, 633).
3. **A flank through the kill zone.** The point team bounds to better terrain, a forest tongue at (437, 726), by a
   strip of field that opens onto the field in front of blue.

Items 2 and 3 have one cause: a bound's way is the straight line, and its score (AD3) takes off `1` per metre of open
ground whether the enemy sees it or not, while a spot gains `+20` for cover and `+10` for concealment. Twenty metres of
field in the enemy's sight cost less than a good spot beyond it.

- **CL1 In contact, the teams behind come level first, all at once** (decided). When an advance by bounds starts in
  contact (A1, A2, AW11, AW16b) and the teams are not in line (`InLineDepthMeters`), for example in file, every team
  behind the front team bounds level with it at the same time: each to the best position (AD3) within
  `InLineDepthMeters` of the front team's progress from which it can fire at the enemy. The front team holds and fires.
  The turns of AD4 begin once the teams are in line. This takes over A3's "a team left behind moves first" for the start
  of an advance; the rest of A3 stays open. (Changed on 2026-12-15: only a team that cannot fire comes level, and each
  member chooses its own place in its team's slice; see "A2g, second part" below.)
- **CL2 Fixed sides, for now** (decided). Coming level, the command team goes to the left of the front team and the
  support team to its right, facing the enemy (with the command team in front, the point team takes the left). **To change** once the planner comes: then the terrain or the plan decides the side.
  (Changed on 2026-12-15: the open line's order, see "A2g, second part" below.)
- **EW1 A bound's way keeps out of the enemy's sight** (decided). A bound's way may be in the sight of a known enemy's
  last known position (a crouching fighter, as for spotting; CM2) for at most `ExposedShare` of its length. A spot
  that no such way reaches is not a candidate. If no team has one, AD5's fallback applies as now.
- **EW2 A team bounds by a concealed route** (decided). The team takes the concealed route of CM2 to its spot when the
  straight way is too exposed, even if it is longer. The route finding is CM2's, shared with A2f.
- **EW3 Open field is heavily avoided** (decided). Under EW1's limit, a bound's score takes off
  `ExposedWayWeightPerMeter` (**[PROPOSAL]** 10) per metre of each member's way that is open ground in a known enemy's
  sight, and `OpenWayWeightPerMeter` (**[PROPOSAL]** 3) per metre of open ground out of sight (today both are 0005's
  `1`).
- **EW4 Before contact, an objective order approaches concealed** (decided). `Attack` and `TakeObjective` given before
  contact move toward the objective by a route on which a crouching fighter is out of sight of the objective (its point
  and the ground within `ObjectiveRadiusMeters` of it: where the enemy is expected) except for at most `ExposedShare`
  of its length. With no such route the move is a normal movement order (AC1). A corridor still binds the route (AC1).

To specify: whether CL1 applies when the advance starts with the teams already deployed but not in line. (Resolved on
2026-12-15, below: a team behind comes level when it cannot affect the enemy, deployed or not. And on 2026-12-14:
EW1–EW3 apply to every bound; a team follows a concealed route in file behind its team leader.)

### A2g, first part: EW1–EW3, asking the platoon leader (EW5), breaking contact (EW6); specified 2026-12-14
Seen again in `./dev replay st3-hilltop` (main at `cde4a5b`, seed 1): red's command team bounds about 60 m across the
open field toward the hilltop, 73–81 % of each member's way in blue's sight. Decided by the developer on 2026-12-14:
EW1, EW2 and EW3 together, with EW5 and EW6 below; CL1, CL2 and EW4 come later. The rules apply to every bound: A1's,
the strike (A2), `Attack` (AW11), AW16b's bounds past an enemy and on a move back, and breaking contact (BC2, BC7).

- **In sight.** A point of a way is in a known enemy's sight when a crouching fighter there (its aim point) is visible,
  as for spotting, from the eye of a standing fighter at the enemy's last known position in the RJ's picture: ridges
  block, forest by its transmission (CM2). Standing, because the RJ does not know how the enemy lies: it assumes the
  most the enemy can see. Each way is measured in steps of 2 m (0005's way sampling).
- **EW1** Each member's way to its spot may be in sight for at most `ExposedShare` of the bound's progress: how far the
  middle of the team's new line lies ahead of the team's place along the advance's axis (developer, 2026-12-15; it
  was `ExposedShare` of the way's length). A spot that no such way reaches is not a candidate. Why: with routes, a share
  of the length can be diluted. A team walked 50–60 m sideways behind a bank or a wall and then stepped 7–10 m into the
  open, under 20 % of its way, and that bound outscored the hidden lane. A bound that gains no ground (sideways, or
  back) may not be in sight at all. The tests still measure a share of the walked way; the stricter rule meets them.
- **EW2** If a member's straight way is too exposed, the team goes by a concealed route, when there is one. The team
  leader leads; the others follow in file, in squad order, a squad interval apart (as 0004's file); at the end each
  goes to its own spot. The route may be longer than the straight way. It stays within `BoundMaxMeters` of the team's
  place and inside the corridor the squad keeps, on ground the members can walk. When every member's straight way
  passes EW1, the team goes straight, in its line, as before.
- **EW3** Among the candidates, a bound's score (AD3) loses `ExposedWayWeightPerMeter` per metre of each member's way
  over open ground in sight, and `OpenWayWeightPerMeter` per metre of open ground out of sight (both were 0005's `1`).
  The length of the way itself still costs nothing. **[Not tested on its own]**: the weights are proposals; the EW1,
  EW2 and EW6 tests run with them. (With them the RJ takes the end of a hidden lane rather than a mound 5 m higher whose
  way is 13 m longer: 3 per metre outweighs 4 per metre of height.)
- **Order of the search.** AD4 and AD5 as before, but over the candidates that pass EW1: first a spot from which the
  team can fire, then one without (AD5). In an advance, only if no team has either does EW5 apply. Breaking contact and
  on a move back, EW6 applies team by team (below).
- **EW5 No concealed bound: the RJ asks its platoon leader** (developer, 2026-12-14). In an advance (every mode but
  breaking contact and a move back), the RJ never bounds a team into the enemy's sight on its own. When no team has a
  candidate, it asks its platoon leader (`ExposedBoundRequested`) and holds and fires while it waits.
  - **Grant** (`ExposedBoundAnswered`, `Grant`): for the rest of the advance a concealed route may leave the corridor's
    limits (its spots stay inside them, and a hard boundary still needs its own permission, AC2) and reach
    `DetourMaxMeters` from the team's place. If there is still no concealed bound, the bounds go as before
    A2g (AD3–AD5: straight, open ground at `1` per metre). The platoon leader decides that the squad crosses, not the
    RJ.
  - An answer that takes time is acted on from the next tick; an answer given at once (as the test kit's) is acted on
    at once.
  - **Denial, or no answer** within the permission timeout (0004 S2b): the squad holds and fires where it is; nobody
    goes onto the field. The RJ does not ask again during this advance, but keeps looking for a concealed bound every
    `RetrySeconds` and takes one if it appears.
  - For the planner: the request is the squad's refusal, the place where a planner (or a person) chooses between a
    longer way round, crossing anyway and holding.
- **EW6 Breaking contact goes anyway** (developer, 2026-12-14). Breaking contact and a move back prefer a concealed way,
  as EW1–EW3 say. With none, the teams bound back as before A2g, without asking. Team by team (developer, 2026-12-15):
  the team whose turn it is (AD4) bounds by a concealed way if it has one, otherwise as before A2g, so the teams keep
  their turns. A team with a concealed bound only from which it cannot fire takes that one, not an open one from which
  it can; AD5's "fire first" then picks among the teams. Why: when any team's concealed bound came first, the team that reached a bank's cover bounded back five
  times alone while the others stayed in sight, and the squad reached its rally point still in contact. **To do with the planner:** a
  situation assessment may judge that holding, supported by other squads, is better than crossing open ground; only
  when no other course of action is left must the squad cross.
- **The older 0006 tests** run on open flat ground, where every way is in sight. The test kit's squad scenarios
  (`Scenario.ForSquad`) get a platoon leader that grants EW5's request at once, so they keep testing what they tested;
  the A2g tests set their own answer.

Tests: `CaterpillarAdvanceConcealedTests.cs` (EW1, EW2), `CaterpillarAdvanceExposedTests.cs` (EW5) and
`BreakContactConcealedTests.cs` (EW6) in `tests/Twin.Scenarios.Tests/Squad`, on the synthetic ground of
`ConcealedLayouts.cs` (a sunken lane, a wall with a dip behind a cut, a gully up a slope). They measure the way each
member walked (its trail), as EW1 says, and allow it 4 m more in sight than `ExposedShare` (**[PROPOSAL]**: the walked
way is not exactly the planned one). The golden event log gets a line for each new event.

API the A2g tests need:
- `AdvanceRules`: `ExposedShare`, `ExposedWayWeightPerMeter`, `OpenWayWeightPerMeter`, `DetourMaxMeters`.
- Events `ExposedBoundRequested(Time, AgentId)` and `ExposedBoundAnswered(Time, AgentId, Answer)`; on a timeout the
  answer is `NoAnswer`.
- `ScriptedLeader.ExposedBound`, a `ScriptedAnswer(Answer, DelaySeconds)`: how the platoon leader answers EW5's request
  (null: as it answers every other request). The test kit sets it with `Scenario.WithExposedBoundAnswer`.

### A2g, second part: coming level (CL1, CL2); specified 2026-12-15
Why: in `st3-forest` only the point team fought at first, and in `st3-hilltop` there was little shooting. Decided by the
developer on 2026-12-15: the line need not be straight. It should look like an open line in which every member can
fire at the enemy. 0007's defensive positions choose the places, as 0009 does.

- **Can fire.** A fighter can fire at the enemy from a place when a known enemy (its last known position) is within its
  weapon's range and in sight, and no one of its side stands within its fire sector (0005, ±30°).
- **CL1 Who comes level.** When an advance by bounds starts in contact, a team behind the front team (more than
  `InLineDepthMeters` behind it along the axis) comes level only if it cannot affect the enemy: some member in action
  cannot fire from where it stands. A team in file behind another usually cannot. The RJ orders every such team level at
  once (`Level <team> (x, y)`, the middle of its slice), and they move together. This settles the old question of a squad
  that is already deployed but not in line.
- **CL2 The slices, in the open line's order** (changes CL2 above, "command left, support right").
  - The squad faces the nearest enemy the RJ knows of, seen from the front team's place. The line runs across that
    direction through the front team's place.
  - A slice is as wide as the team's members in action times the squad interval (30 m for three). It reaches
    `InLineDepthMeters` ahead of and behind the line.
  - The front team's slice is centred on its place. The others lie next to it in the open line's order (0004): from the
    left, the support team, the command team, the point team. With the point team in front, both go to its left.
- **Each fighter chooses its own place** in its slice (0007's search, as in 0009); the RJ never chooses it. A place
  counts only if the fighter can fire from it. Among those, 0007's score and 0008's spacing decide, so the line need not
  be straight. The fighter logs `PositionChosen`.
  - With no such place in its slice, it looks one slice width farther out (away from the front team), at the same depth.
  - With none there either, it takes the best place in its slice, holds and keeps looking (0009 D3b).
- **The front team holds.** Its members that can fire stay where they stand. Those that cannot look for a place in the
  team's slice in the same way; with none, they stay.
- **The turns** of AD4 begin when every member that moved is ready to fire (AD2's rule) or has found no place.

Implemented 2026-12-15 (`SquadLevelling`; notes below). Tests: `ComingLevelTests.cs` in `tests/Twin.Scenarios.Tests/Squad`, on flat ground with a bank or a wall where a test
needs one. The squad stands in file as it walks, or in a layout the test places. In the tests, every member must be ready
in its slice (within 1 m) when the first bound is ordered.

To note:
- The demo case, contact on the move in file (`st3-forest`), is checked in the replay, not in a test.
- Tests that start an advance with a team in file behind another may change: `BoundUnderFireTests` stands the squad in a
  row along the axis. Such changes need the developer's approval. (Changed on 2026-12-15, approved by the developer:
  for the point team's bound under fire the support team stands level with the command team, so the point team still
  bounds at once, while red-a can fire.)

API the CL tests need: the RJ logs `CommandIssued` with the text `Level <team> (<x>, <y>)` (the middle of the team's
slice), and `Hold <team> (<x>, <y>)` for the front team (added in the implementation). The kit can place a squad
member by member (`Scenario.WithSquadPlaced`), and `SpecComingLevel` reads the `Level` commands and checks
who can fire.

### A2g, third part: coming level on the way and between bounds (CL3–CL5); specified 2026-12-15
Found in `./dev replay st3-hilltop` (seed 1) with CL1 and CL2. At t = 2097 s red's RJ orders the command and support
teams level. At 2120.5 s blue opens fire again: every red member still on its way starts a new contact drill and stops.
Nobody goes on, they count as ready, and the bounds begin at 2126 s with the command team 20–30 m and the support team
50–60 m short of their slices. From then on only the support team has a concealed bound from which it can fire (AD5),
round the south flank. The command team does not fire again, and once the support team is more than `BoundMaxMeters`
ahead of it, it has no bound at all. The support team attacks the blue positions alone. Decided by the developer on
2026-12-15:

- **CL3 A contact drill does not end coming level.** A member that a new contact drill stops on its way to its place
  drops and fires its snap shots, as on a bound (A4). Once it has reported contact it goes on to its place. The turns
  wait for it (AD2).
- **CL4 The teams behind come level before every bound, not only the first.** Each time the RJ would order the next
  bound (the team that moved is ready, AD2), it looks again as in CL1. Every team more than `InLineDepthMeters` behind
  the front team, with a member in action that cannot fire from where it stands, comes level with the front team in the
  open line's order (CL2). So with the support team in front, the command team comes level on its right and the point
  team beyond. The turns go on in their order once those teams are ready. A team behind that can fire stays and covers.
  As in CL1, not when breaking contact, moving back or at assault distance.
  **Narrowed by the developer on 2026-12-15, in the implementation:** after the first bound a member of the squad in a
  fire sector does not count. Only a team with a member that cannot see an enemy, or reach it, comes level; one masked
  by its own team in front bounds past it in its turn. Counted, it made a team behind come level after nearly every
  bound in the open, which slowed the advance about twofold and broke 13 earlier advance tests.
- **CL5 Two teams moving at once go as caterpillars of their own,** for their own protection. When two or more teams come
  level at the same time (CL1 or CL4), each goes as a team under fire goes on its bound (BF1, BF2, BF2a): one member
  rushes at a time, the one with the longest way left to its place first, and the next gets up when the last lies prone
  at its place. The teams' caterpillars run side by side. A team that comes level alone walks, as before: the others
  cover it.

Settled in the spec, for the developer to confirm:
- CL5 is for the teams ordered `Level`. Members of the front team that move within its slice walk, as before.
- A team that comes level alone walks even under fire: BF1 is for bounds.
- As on a bound (A4), a team's first rush waits until the `Level` order has reached every member of the team.

Tests: in `ComingLevelTests.cs`, on the same ground as CL1 and CL2.
- CL3: only the command team comes level (the staggered layout). The red fighters watch the squad from the start, and
  their weapons never hit. Once the command team is on its way, red-a fires one round at `j1` and then ceases fire. At the first bound, every member of the command team is ready, at the place it chose last.
- CL4: the squad stands in an open line, the command team 9 m back behind a wall it cannot see over. No team comes level
  at the start. After the point team's first bound, the command team comes level before the next bound, and the next
  bound waits until it is ready in its slice. The support team, which can fire, does not come level.
- CL5: in the file the command and support teams come level at once. From when the order has reached each team until
  the first bound: in each team no two members walk or rush in the same tick, each rush is made by the member with the
  longest way left, the next member sets off only when the last lies prone, a rush that does not end at the place lasts
  `RushMinSeconds`–`RushMaxSeconds`, and the two teams move at the same time. With only the command team coming level
  (the staggered layout), its members walk together. Two of these tests passed before CL5 was implemented: the two
  teams moving at the same time (they walked at once before), and the single team walking together, which guards it.
- Other tests that start an advance or bound past a team that cannot fire may change with CL4, as with CL1. Such changes
  need the developer's approval. None did, once CL4 was narrowed to sight.
- CL4's second test checks the command team at the last tick before the next bound (changed 2026-12-15, approved by the
  developer): the bound may be the command team's own, and `rj` sets off on it in the tick it orders it.

### Implementation notes, A2g third part (2026-12-15)
Settled in the implementation, for the developer to confirm (no test pins them):
- **CL3:** a member in a contact drill is not ready. Once it has reported, its drill ends and it goes on to the place it
  chose. One that had reached its place takes its posture there: prone if suppressed, otherwise crouching.
- **CL4:** a bound clears the look, so the RJ looks once before each bound. The first look counts a squad member in a
  fire sector as before (CL1); later ones do not.
- **CL5:** the way left is measured straight to the member's place, not along its route: a grid route's bends would
  decide near ties. Each team has its own rusher. A rush follows BF1, BF2 and BF2a: 3–5 s, prone before the next gets up.
  A member that cannot rush (suppressed, even lightly) does not hold the turns up, as one that cannot move does not on
  foot; it would otherwise wait for a turn it never gets (`ComingLevelReadyTests`). The stage stays by rushes if one of
  its teams is put out of action on the way.
- **Open:** after a team reports it cannot bound (BF3), the next look may send it level (CL4); its members then hold
  nothing up, since they cannot move or rush. Not seen in a demo yet.
- **St3-hilltop** (seed 1): the command and support teams reach their places at the start (from 2097 s) and the
  command team fires (rounds after 2126 s: `r-rj` 120, `r-j1` 58, `r-j2` 26; before: none). The stage ends at 2306 s.
  Then only the point team bounds (2306, 2686.5 and 2846 s), onto the hilltop; the command and support teams can see the
  enemy, so they stay about 150 m back and cover. The command team bounds next at 3489 s, after asking for an exposed
  bound. Out of action at the end (3577.5 s): blue 5/9, red 1/9 (before, at 3083 s: blue 3/9, red 2/9).
- **Open:** in `st3-hilltop` the point team ends up on the enemy's positions alone. Nothing keeps a team that can fire
  within supporting distance of the front team: CL4 as first decided (a squad member in a fire sector counts) brought the
  command team level at 2723 s, but slowed the advance in the open. A rule for this is for the developer to decide.
- **Unpinned:** no test fails if one of these rules is removed (found in the review of #103). They stay without a test
  for now (developer, 2026-12-15):
  - CL1 and CL4: no team comes level at assault distance (`SquadAdvancing.Update`).
  - CL2: a member with no place to fire from takes the best place in its slice (`SquadLevelling.Take`).
  - CL3: a member in a contact drill is not ready (`SquadLevelling.Ready`).
  - CL3: a member that the drill stops at its place takes its posture there (`FiringPositionSystem.Fighter`).
  - A new target keeps the coming-level stage under way (`SquadAdvancing.Retarget`).
  - A held squad ends the stage (`SquadAdvancing.End`).
  - A detached member ignores the `ComeLevel` order (`SquadSystem.CarryOut`).

## A4: a bound under fire (developer, 2026-12-15; specified 2026-12-15)
Seen in `./dev replay st3-forest` with A2g's EW1–EW3 (seed 1): the support team's leader `vj` was already under fire
when its bound began. Its contact drill ended its bound at once, and `kk` walked the team's 106 m concealed route alone;
`t1` dropped out the same way later. (EW2's file lets a follower go on when the one ahead is no longer on its way, so a
file never stalls.) Decided by the developer on 2026-12-15; for an advance by bounds this replaces 0004's BO4:

- **BF1 A team under fire bounds as a caterpillar of its own.** When a member of the bounding team comes under fire,
  the team goes on by short rushes, one member at a time: two cover while one rushes, as the squad's teams do (AD4–AD6)
  at team size. The member with the longest way left to its spot rushes first, past the others; the next goes when the
  last is down at its place, ready to fire. Each keeps to its own way (straight, or its concealed route, EW2).
- **BF2 A rush lasts 3–5 s, from getting up to lying prone again** (`RushMinSeconds` 3, `RushMaxSeconds` 5
  **[PROPOSAL]**): "I'm up, he sees me, I'm down" (developer, 2026-12-15). Getting up and lying down take
  `PostureChangeSeconds` each (1 s), so it runs 1–3 s. It runs at `RushSpeedFactor` 2.5 × its walking speed on the
  ground it crosses (**[PROPOSAL]**, developer, 2026-12-15): about 3.3 m/s on open ground and 2.3 m/s in forest, so
  3–10 m a rush in the open and 2–7 m in forest. While it runs it is a target as a crouching fighter: size and aim
  point (developer, 2026-12-15; motion in the hit and spotting model is a ticket of its own, backlog 0018). Before it
  gets up, the member picks the best place ahead of it on its way that it reaches in that time (BF2a). It goes prone
  there, and at its spot too. The last rush ends at its spot.
- **BF2a The rush place** (developer, 2026-12-15). The member picks it itself, from its own picture, just before it
  gets up.
  - Candidates: points of its way (straight, or its EW2 route) that it reaches running 1–3 s, every 2 m (0005's way
    step) and at both ends, and up to 2 m to either side of each. If its spot is within reach, the rush goes there.
  - Score: 0005's `20 · cover + 10 · concealment + 4 · height above the enemy`, without the path terms. Cover is the
    share of the enemies it knows of that could not see it lying prone there, even standing (it does not know their
    posture); height is above the nearest of them.
  - If a candidate lets it see at least one enemy it knows of (from its eye lying prone, to the enemy crouching at
    its believed position, within its weapon's range), only such candidates count: it must be able to cover the next
    member's rush (BF1).
  - Ties go to the farthest place: the fewest rushes, the least time up in all. With no enemy known, the farthest.
  - The enemies it knows of are its own belief (ADR 0019: observed, last seen, fired upon, reported), at their
    believed positions. An enemy it does not know of does not change its choice; where an enemy really is matters
    only to the fire.
- **BF3 Fire the team cannot get through: it holds and reports.** When no member of the team can rush (each one in
  action is suppressed: lightly suppressed members can still crawl, more heavily suppressed or pinned ones cannot move,
  0003), the team stops its bound where it is and its team leader reports `BoundImpossible` to the RJ (0004 BO5). The
  RJ gives the turn to the next team (AD4) and orders this team no bound until one of its members can rush again. Its
  members still crawl to better firing positions where they can (0005), so they keep supporting the others' bounds.
  "Nobody can move" means nobody can rush, so crawling stays possible (developer, 2026-12-15).
- **BF4 Every team has reported: the RJ reports to its platoon leader.** When every team with a member in action has
  reported BF3, one after another, and none can rush yet, the RJ looks again after `RetrySeconds`. If a team can rush
  by then, the bounds go on. Otherwise it reports to its platoon leader (`SquadCannotMoveReported`), once until a team
  can rush again. The squad holds and fires. What the platoon leader then does is for the planner.
- BF1–BF4 apply to every bound, as EW1–EW3: an advance, the strike, `Attack`, AW16b, and breaking contact.
- Settled in the implementation (2026-12-15):
  - The first rush waits until the bound has reached every member of the team: before that the longest way left is
    not known. A member the bound has not reached yet lies prone and waits too.
  - A member in its contact drill on such a bound drops and fires its snap shots; once it has reported contact, the
    bound answers the fire as a new bound would. It does not go to cover on its own, and keeps its way.
  - A rush ignores EW2's file interval: the members of a file rush one after another anyway.
  - A rusher that cannot go on (suppressed, in a new drill, given an order) drops prone where it is, and the next is
    picked.
  - Members still on their way that cannot rush, while another member of the team can (one already at its spot), stay
    where they are: the bound ends once the others are ready to fire, as before A4, without a report. BF3's report
    comes only when no member of the team in action can rush.
  - `BoundImpossible` reaches the RJ at once, with no relay or reaction time (BF3 does not say; open).
  - The members of a team that cannot bound look for a better firing position of their own (0005's first step); they
    report no `CannotFireReported`, as the bounds still place the teams.
  - A new target (a strike's next leg) keeps the teams that cannot bound and the squad's report; a held squad
    forgets them.
- Unpinned: no test fails if one of these rules is removed (found in the review of #101). They stay without a test
  for now (developer, 2026-12-15):
  - BF3: the members of a team that cannot bound look for a better firing position (`FiringPositionSystem.Fighter`).
  - BF4: the RJ may report again once a team could rush (`SquadAdvancing.CanBoundAgain`).
  - BF2a: a step aside does not cross a cliff, a drawn boundary or the corridor (`BoundRushes.Plan`).
  - No `BoundImpossible` while another member of the team can rush (`SquadAdvancing.StopBound`).
  - A rusher that enters a drill or gets an order drops prone, and the next is picked (`BoundRushes.Interrupted`).
  - A wounded member rushes slower (`BoundRushes.Step` and `Plan`).
  - A new target keeps the teams that cannot bound (`SquadAdvancing.Retarget`).
  - A held squad forgets them (`SquadAdvancing.End`).
  - A team with nobody left in action leaves the list (`SquadAdvancing.CanBoundAgain`).
  - The search for an exposed bound skips a team that cannot bound (`SquadAdvancing.Ask`).
- Still open: the RJ urging the others to fire harder (Q1), an inexperienced team's bound ending on its team leader's
  word (0004 BO3). Look at suppression's strength together with these (Q9).

Tests: `tests/Twin.Scenarios.Tests/Squad/BoundUnderFireTests.cs`, kit `tests/Twin.Testing/SpecAdvanceUnderFire.cs`. On
open flat ground the reference squad stands in a row along the axis, so the point team is in file and its last member
has the longest way. Every weapon misses, so fire suppresses but hurts nobody. The kit records each member tick by
tick and cuts the record into rushes: from the last tick a member lay prone and still to the first tick it lies so
again, with at least one tick faster than crawling (`CrawlMaxMps` 0.3 m/s; crawling on open ground is 0.13 m/s).
- BF1: one shot puts the point team under fire on its bound. From then on no two members walk or rush in the same
  tick; each rush is made by the member with the longest way left (0.5 m slack); the next sets off only when the last
  lies prone; every member reaches its spot.
- BF2: a rush that does not end at the spot lasts `RushMinSeconds`–`RushMaxSeconds` from getting up to lying prone, a
  tick slack at each end; in its fastest tick (of a rush that runs 1 s or more) it runs at 0.9–1.1 × `RushSpeedFactor` ×
  1.3 m/s; once it stops running, it lies prone within `PostureChangeSeconds` and a tick.
- BF3: a machine gun keeps each point team member suppressed: `pj` reports `BoundImpossible` for its team, which then
  makes no rush for 30 s; the next bound goes to another team; the point team gets no bound while it is suppressed and
  one again when a member is free.
- BF4: with the whole squad suppressed, `rj` reports `SquadCannotMoveReported` `RetrySeconds` after the last team's
  report (a tick early, a second late), and only once; with only the command and point teams under fire, the support
  team gets the turn, and `rj` does not report before the support team has reported too and `RetrySeconds` have
  passed. (That test first asked for no report at all, with the support team free; but the fire at the other two
  passes it, 3–24 m behind them on the line of fire, and suppresses it as well. Changed by the developer, 2026-12-15.)
- The best place of BF2, and that only the enemies a member knows of count, is not a scenario test: a layout where
  belief and truth differ and nothing else changes is fragile. It has unit tests on the code that picks the place, with
  a belief that differs from the truth: `tests/Twin.Sim.Tests/Squads/RushPlaceTests.cs`.

API the A4 tests need:
- `AdvanceRules`: `RushMinSeconds`, `RushMaxSeconds`, `RushSpeedFactor` (and the existing `RetrySeconds`).
- Events `BoundImpossible(Time, AgentId, Team)` and `SquadCannotMoveReported(Time, AgentId)`, logged with the field
  `team` and none; a line each in the golden v1 log.

### A4: open work for the next pair (2026-12-15)
- **A lightly suppressed member crawls on** (developer, 2026-12-15; Jere's question on `BoundRushes.Step` in the
  review of #101). On a bound under fire, a member that cannot rush because it is lightly suppressed crawls on along its
  way while another member rushes, as before A4. Today it lies still until it can rush again. **Not implemented.** Found
  so far, on a scratch copy:
  - A test: a rifle round from about 95 m north suppresses k1, and only k1, lightly. Once k1's contact drill is over,
    for 4 s while k2 rushes, k1 should lie prone and crawl toward its spot at 0.13 m/s. Today it fails for the right
    reason: k1's ground speed is 0 m/s.
  - The fix is small: in `BoundRushes.Step`, a member that is not the rusher, cannot rush, is lightly suppressed and
    has its way ahead moves by `FiringPositionSystem.Move` (made internal), which crawls prone. All tests then pass on
    A4 and with coming level but one. CL5 still holds: a member that cannot rush holds no turns up; it only crawls.
  - It breaks `FireControlEdgeCaseTests.A_team_with_everyone_out_of_action_gets_no_share_of_the_front`. The run goes
    otherwise: the point team holds out longer and the squad gets about 35 m farther. From there red-right lies 32° off
    the centre of j2's fire area, past its 31° edge. What the test names still holds (two shares of the front, not
    three). The developer approved a stricter assertion: each command team member's fire area is half the front,
    widened by `TeamShareWidening`, and takes in red-right seen from rj. It passes with and without the crawl.
  - Not decided: once nobody left on the way can rush, the bound ends without waiting for the crawler, as now
    (`SquadAdvancing.StopBound`).

## API the A1 tests need
- `TakeObjective(Vec2 Objective)`: a public squad order (`Twin.Sim.Orders`), validated in `OrderValidator`, applied in
  `OrderSystem`.
- `AdvanceRules(BoundMinAheadMeters, BoundMaxMeters, InLineDepthMeters, ObjectiveRadiusMeters, AssaultDistanceMeters)`
  (`Twin.Sim.Squads`), as `SquadDoctrine.Advance` (an init property, like `FiringPositions`).
- `AdvanceEnded(Time, AgentId, SquadId, AdvanceEndReason Reason)` (`Twin.Sim.Events`), with `AdvanceEndReason`
  `ObjectiveHeld`, `AssaultDistance`, `Order` (`Twin.Sim.Squads`); written to the log with the fields `squad` and `reason`
  (a line is appended to the golden v1 log, ADR 0014).
- A bound is a squad command logged as `CommandIssued` with the text `Bound <team> (<x>, <y>)` (invariant culture, the
  middle of the team's line), read by `SpecAdvance.Bounds`.
- Tests: `tests/Twin.Scenarios.Tests/Squad/CaterpillarAdvanceTests.cs`; kit: `tests/Twin.Testing/SpecAdvance.cs`.

## Decisions (product owner, 2026-12-02)
- **No enemy known:** `TakeObjective` is a plain squad move to the objective in formation (as `MoveTo`); the caterpillar
  starts on contact.
- **Scoring:** the terrain decides; no charge for the length of the way, only for its open part (AD3).
- **No suitable terrain:** see AD3 and AD5. The intermediate point must let the team fire; otherwise the next team;
  with none for any team, the squad still bounds on toward the objective.
- **Ending:** the whole squad holds the objective; at assault distance the others come level (AD7).
- **The machine gun and the order of turns:** the support team bounds in its turn like the others, last: point, command, support. The machine gun supports while the point and command teams move.
- **Ready to fire:** the next bound waits until the team that moved is ready to fire (AD2).

## Implementation notes (2026-12-02)
- A1 ran the advance at the start of `FiringPositionSystem`'s update; A1b moved it into `SquadAdvanceSystem` (AB6).
- A1b review: the corridor an inside objective keeps is stored with the advance, so it still limits the bounds after a
  formation move (no contact yet) has dropped it from the squad. An objective outside the corridor clears the squad's
  corridor, so 0005 is not held to it after the advance either. A member waiting at a boundary stops asking when the
  objective is taken. At assault distance, if no team behind has a level point outside it, the advance ends there
  instead of retrying.
- A1c: a bound's straight way may cross a drawn boundary of the kept corridor where a squad permit covers the crossing.
  0005's team search uses the same check, so a squad permit now lets a team move to a firing position across a drawn
  boundary too (before, it never could). The leader's request is its own (not a member's request, 0004 S2b) but is
  answered the same way.
- A1c review: taking an objective is a new order: the squad's permits and refusals of the last order lapse (as on any
  movement order, 0004 S2b), and the squad gets a forest-edge permit, so the move in formation through a kept corridor
  leaves the forest without asking (AB3). Permits and refusals then hold for the whole advance, also across a move in
  formation after every known enemy is out of action. The move in formation goes straight (`MoveTo`) when the leader is
  not on the corridor's way to the objective (past it, or off the corridor), or when the corridor route finds no way
  and no boundary was refused. In contact a member waiting at a boundary stops asking, so the leader's request is the
  only one. To decide with the product owner: whether a second `TakeObjective` should be able to ask again about a
  boundary the first was refused (now: yes, the refusal lapses with the order).
- AB5 changes when an objective counts as held: an objective 50–60 m short of a known enemy now ends the advance at
  assault distance, possibly before every member is in.
- After the advance ends at the objective or at assault distance, the squad **holds**: 0005's own moves keep standing
  aside until the RJ's next order or until it learns of a new enemy (AB4).
- When the RJ takes the objective in contact, every member stops where it is (as on a halt), so only the bounding team
  moves even if the squad was moving on when the order came.
- When every enemy the RJ knew of is out of action, the squad moves on to the objective in formation, as with no enemy
  known (AD1).
- When no team has anywhere to go, the squad holds and fires, and the RJ looks again after `RetrySeconds`.
- A member unable to move (pinned, out of action, heavily suppressed) does not hold the next bound up (AD2).
- The RJ orders no bound that would move nobody where it still has to go: to a team that has bounded in this advance,
  where each member is pinned, heavily suppressed, still on a route, at its spot, or already level with the front (at
  assault distance) or within the objective's radius (at the objective). Its turn passes as in AD5, and the RJ looks
  again later (bug fix, developer, 2026-12-10). Before, such a bound counted as done at once (AD2) and was ordered again
  and again: every tick on `scenarios/st1`, where an acting squad leader alone in its team could not move while breaking
  contact, and every few seconds for a team kept short of the objective, or of level, by one member (at assault
  distance the others' spots shifted a little each time). A bound that moves a member where it still has to go is still ordered whatever the fire
  situation (AD6), and so is a team's first bound; a team bounds on without a member that cannot move (AD2). A new
  advance, or a broken contact, starts afresh. At assault distance the squad waits for such a team behind to come level
  instead of ending the advance (AD7).
- A completed `MoveTo` now logs `Arrived`, as a corridor move does (AD1's test waits for it). A squad run whose leader
  has a `MoveTo` now ends when the leader arrives (`RunEnd`), as corridor runs already did.

## Implementation notes, A2g first part (2026-12-15)
- **Sight.** A way is sampled in 2 m pieces at their midpoints. Whether a point is in sight is remembered per known
  enemy position and per world-aligned 2 m square (its centre), for the whole run (`GroundSightCache`), so the search
  costs about the same as before A2g: `./dev test` takes about 1 min, as before.
- **Routes.** Each team's routes are found once per decision, on a 4 m grid anchored at the team leader, 8 neighbours
  (Dijkstra). A step costs its length plus 10 times its metres in sight (`2 / ExposedShare`), so a route takes a long
  way round before it shows itself. A route stays within its reach of the team's place (and inside the corridor's
  limits unless the platoon leader granted EW5), is at most twice its reach long, and has at most
  `ExposedShare × BoundMaxMeters` in sight. A step must be walkable for every member: not steeper than any member can
  climb, no cliff, no hard boundary without a squad permit. The forest edge is not checked.
- **A route's end.** A member leaves the route at the grid point nearest its spot (within one diagonal) from which it
  can walk straight there. A follower joins the route at its grid point nearest it.
- **In file.** A follower holds while the member ahead of it on the route is within `IntervalMeters` and still on its
  way (or has a bound order still on its way to it). A member ahead that is pinned, heavily suppressed or out of action
  does not hold it.
- **Straight first.** When every member's straight way passes EW1 (and the member can walk it), the team goes
  straight, as before A2g; the score then counts the straight way.
- **St3-hilltop** (seed 1): red's bounds after contact were 0–10 % in blue's sight on every member's way (before:
  73–100 % on four of nine bounds). Red's command and support teams went through the forest south of the field to the
  hilltop's edge, about as far as before; the point team held its first positions. Out of action at the end: blue 1/9,
  red 1/9 (before: blue 4/9, red 1/9).
- **Unpinned:** no test fails if one of these rules is removed (found in the review of #105). They stay without a test
  and are left to the next pair (developer, 2026-12-16):
  - EW5: a scripted platoon leader with no answer of its own to this request answers it as every other request
    (`ScriptedLeader.ExposedBoundAnswer`). The tests set `ExposedBound` through the kit, but the demos (`st1-patrol`,
    `st3-forest` and the others) and the scenario files use this fallback.
  - EW5: after a denial or no answer, at assault distance the advance ends instead of holding (AB5;
    `SquadAdvancing.AskToBoundIntoSight`).
  - EW6: a team takes a concealed bound it cannot fire from rather than an open one it could fire from
    (`SquadAdvancing.FindBound`).
  - EW5: the request and its answer carry over when the advance turns to a new target (`SquadAdvancing.Retarget`).
  - EW2: a file does not wait for a member out of action, pinned or heavily suppressed
    (`FiringPositionSystem.HeldInFile`).
  - EW2: a concealed route does not cross a cliff (ADR 0010; `TeamRoutes.Walkable` in `ConcealedWays.cs`). No A2g
    layout has a cliff.
  - EW3: the weights (`WayMeasure.Cost`), already marked "Not tested on its own" above.

## Implementation notes, A2g second part: coming level (2026-12-15)
Settled in the implementation, for the developer to confirm (no test pins them):
- **Once an advance.** (Changed on 2026-12-15 by CL4: before every bound.) The RJ looks when the bounds would start: at
  once on an order in contact, or at the first contact of a squad that came in formation. A strike's new target keeps
  what it found. Not when breaking contact, moving back, or at assault distance.
- **Can fire,** for the RJ and for a place: crouching, at an enemy the RJ or the member knows of, where it was last
  seen. Teammates count where they are going once they have chosen, the front team where it stands until then, and a
  member coming level not at all until it has chosen.
- **The choice** is 0007's tactical score over a 60° sector toward the nearest enemy, spaced at the squad interval from
  the others and out of their lines of fire. Only places from which the member can fire are candidates.
- **No place anywhere:** a member coming level takes the best place in its slice whether or not it can fire there, and
  does not keep looking yet. A front team member stays.
- **No time limit.** The RJ waits until every member is ready, as it does after a bound. A member that cannot move (pinned,
  or suppressed more than lightly) does not hold the turns up, nor one the order never reached. The stage has nothing like
  A4's rushes or reports: under fire it ends when the members that can move are ready. (Changed on 2026-12-15 by CL5:
  two or more teams at once go by rushes; one that cannot rush does not hold the turns up.)
- **A new contact drill** stops a member on its way to its place, and it is not sent on again: it may hold outside its
  slice (as in A4 before the rushes). (Changed on 2026-12-15 by CL3: it goes on.)
- **A new target with no enemy known** (the squad moves on in formation) starts the advance afresh: the next contact
  looks again whether a team must come level.
- **Demos** (seed 1): the stage lasts 37 s in `st3-forest` (red), 29 s in `st3-hilltop` (red) and 104 s in `st1-ambush`
  (blue, ambushed in file in the corridor), from the `Level` orders to the first bound.

## Open questions
- **Q1 May the team go? Needs more thought (2026-12-02).** The RJ gives the bound whatever the situation (AD6), but the
  team leader has to judge whether its team can go. It could use 0005's fire superiority formula (the squad's rounds in
  the last 10 s at least twice the enemy rounds its members heard; with no fire either way the squad has it). If it does
  not hold, the RJ could urge the others to fire harder. Not part of A1; decide before A4. **Partly decided
  2026-12-15 (developer):** a team under fire goes on as a caterpillar of its own unless no member can rush (A4,
  BF1–BF4). Urging the others to fire harder is still open.
- **Q2 0005's team logic needs a second look (2026-12-02).** How a team leader decides to move its team to a firing
  position, asks the RJ, and how the RJ grants on fire superiority (backlog 0005, FP6–FP9, `FiringPositionSystem`) should be
  reviewed together with Q1, so a team's move in contact and a bound follow one logic.
- ~~**Q4 The corridor.**~~ **Decided 2026-12-02 (product owner):** the objective order overrides the forest edge when
  the edge lies on the way (no separate permit), and overrides the corridor when the objective lies outside it (its
  outer limit and drawn hard boundaries then no longer limit the bounds). An objective inside the corridor keeps the
  corridor. The RJ's own decision to strike a weak enemy (A2) overrides the corridor and the forest edge in the same
  way, as needed. Not yet specified or implemented: part **A1b**.
- ~~**Q5 Holding after the end.**~~ **Decided 2026-12-02:** a new enemy ends the hold. When the RJ learns of an enemy
  it did not know of while the squad holds, 0005's own firing-position moves apply again. Part **A1b**.
- ~~**Q6 Its own system.**~~ **Decided 2026-12-02:** the advance moves into a `SquadAdvanceSystem` of its own, just
  before `FiringPositionSystem` (ADR 0013 table and `SystemOrderTests` updated, a human-approved test change). Part
  **A1b**.
- ~~**Q7 Bounding into assault distance.**~~ **Decided 2026-12-02:** keep the 50 m for now: no bound's intermediate point
  lies nearer than `AssaultDistanceMeters` to an enemy the RJ knows of. This will soon be overridden: against a weak
  enemy (A2) the squad goes on to the end, destroying the enemy unless it breaks contact, until the enemy's positions
  are held. Part **A1b**; the override is A2.
- **Q3 The assault (rynnäkkö) needs more thought (2026-12-02).** In A1 the squad holds and fires at assault distance.
  When to close in at all, and when to stay on dominant terrain that already lets the squad affect the enemy (a hill
  with a field between), is decided with the assault ticket.
- **Q8 How near is "near the route"? To hone (2026-12-02).** AW14's band is a fraction of the route's length with a cap
  (0.5 and 100 m to start with). Both numbers, and whether the length is of the whole route or of what remains, are to
  be tuned on real map data.
- **Q9 Is suppression too strong? To look into (product owner, 2026-12-03).** In AW13's withdrawal test two red fighters,
  suppressed by the squad's fire at close range with weapons that never hit, took about 400 s to crawl some 110 m away;
  the test allows 40 minutes for it. The suppression mechanics (backlog 0002/0003) may be too strong. Look at it together
  with A4 (a bound under fire), where the same mechanics slowed the squad's own bounds to about 40 m in 20 minutes.
- ~~**Q10 Does the squad's watch follow a moving enemy?**~~ **Decided 2026-12-03 (product owner):** the enemy must be
  followed and reacted to, above all one that crawls to the squad's rear; AW13's test stays as it is. See ET5.
- ~~**Q11 Contact or reconnaissance contact.**~~ **Decided 2026-12-03 (product owner):** a reconnaissance contact only on
  the platoon leader's separate order (`Reconnoitre`, RC1); otherwise a contact. A strong enemy does not make an order
  quiet (AW5/AW7 stand until the platoon-support and break-contact rules come, RC4). AW15 changes: an off-route enemy is
  destroyed on the move (AW15b). The watch turns by direction, by team (RC3, WD1). See part A2d and
  [`docs/squad-behaviour.md`](../squad-behaviour.md), which also records the long-term goal of describing behaviour in
  natural language for an LLM to turn into parameters.
- ~~**Q12 Fired on in a reconnaissance contact?**~~ **Decided 2026-12-03 (product owner):** it always returns fire, at
  the least to break contact, also a squad told to hold fire (RC2).
- ~~**Q13 Breaking contact (*irti*) and orders given in contact.**~~ **Decided 2026-12-03 (developer):** breaking
  contact is the platoon leader's order `BreakContact(rally point)`: by bounds back, the others firing, until out of
  contact for 60 s, then to the rally point in formation; after it the contact is dropped (A2e, BC1–BC4). A movement
  order given in contact still goes on by bounds (AW16b stays: the platoon leader decides when to break contact); a move
  back by bounds is in effect breaking contact (BC7). Objective orders given in contact bound as before (BC6). A move
  back with a concealed way breaks contact and moves concealed, and the platoon leader can choose how a move in contact
  is made (A2f, CM1–CM3). A reconnoitring squad fired on strikes a weak enemy and breaks contact from a strong one on its
  own; that reaction is to become a pre-mission setting (BC5). The four skipped tests are reworked (BC6, BC7).
- **Q14 Spotting is symmetric. To look into (product owner, 2026-12-03).** Today spotting time depends on the
  observer's experience, the distance, the angle off its watch, the target's posture (size), the sight's transmission
  and muzzle flash; not on movement. Two like fighters facing each other spot each other at once: a reconnoitring squad
  gains only from a low posture and from not firing. Movement giving a fighter away, and careful movement, are to be
  considered for reconnaissance (RC1).
- **Q15 The RJ's own break-contact. Open.** 0004 S6b proposed that the RJ breaks contact on its own after 2 casualties
  or 120 s of fire without the enemy going out of action; RC4 records that with no platoon the squad opens fire hard and
  breaks contact against a strong enemy. Neither is part of A2e (only BC5's reconnoitring squad breaks contact on its
  own). To decide with the platoon-support rules.
  **Decided 2026-12-04 (developer), not for now:** a squad acting alone, with no platoon support nearby, breaks
  contact on its own against a strong enemy, not against a weak one. To specify with the platoon-support rules (RC4).
  The squad leader withdrawing after casualties or with its ammunition spent, on the platoon leader's leave, is
  [backlog 0012](0012-squad-withdrawal.md) (decided 2026-12-04).
- **Q16 A soldier alone. Open (developer, 2026-12-04).** A soldier should never be intentionally alone on the
  battlefield. Today any order straight to a member detaches it from its squad (0004 S1), even a posture change, and
  BC9 leaves a detached member out of the squad's contact. To revisit: whether a single member may be detached at all
  (pairs), and attaching a member to another squad.
- **Q17 Forgetting a broken contact. Open (implementation review, 2026-12-04).** The leader remembers what it knew of
  the enemy of the last contact it broke (BC4b) until the squad breaks another. Meanwhile any enemy within
  `SameEnemyDegrees` of the bearing to its old positions counts as that enemy, on every later mission: a weak enemy
  that way is not struck, and a strike there ends as `EnemyStrong` (AW7). To decide: whether the memory goes after a
  time, on a new mission order from the platoon leader, or once the squad has moved far from where it broke contact.
  **Decided 2026-12-04 (developer); to specify and implement in a pull request of its own:**
  - **A different enemy.** The leader judges a new enemy *not* to be the enemy it broke contact with when it comes from
    a direction **at least 60°** off that enemy's (replaces the 45° `SameEnemyDegrees` proposal), **or** its make-up
    looks clearly different: the strength estimate differs from what the leader knew by **more than 2 fighters**, either
    way.
  - **Reports to the platoon leader.** A new enemy is reported to the platoon leader as a new enemy; the enemy judged the
    same is reported as the old enemy's change of position.
  - **Time.** The memory is used for about **an hour [PROPOSAL]** after breaking contact; after that the old observation
    may still support the judgement, but no longer decides it.
  - **The "different enemy" judgement is to be refined, for example by time** (developer, 2026-12-04). The direction
    alone is too coarse: an enemy outflanking the squad may be the same enemy although it comes more than 60° off. The
    leader can judge whether the old enemy would have had time to make that move, from where it was last known, the time
    since and how fast it could have moved there (on foot, over that ground). An enemy that could have got there is
    possibly the same; one that could not is a different enemy.
  - Open for the spec phase: (a) the leader first sees only part of an enemy coming back (BC4b's strong reds appear one
    at a time): when is the make-up compared, so that one fighter of a four-fighter enemy is not judged a different
    enemy (for example once its reaction time has passed, or only when the new picture is larger)? (b) What "supports
    the judgement" means after the hour. (c) How the reports to the platoon leader are modelled (no platoon-leader
    picture exists yet; today only `EnemyEstimateChanged` is logged).

## Values
| Name | Value | Meaning |
|---|---|---|
| `BoundMinAheadMeters` | 10 m **[PROPOSAL]** | A bound ends at least this far ahead of the front, along the axis |
| `BoundMaxMeters` | 100 m **[PROPOSAL]** | A bound ends at most this far from the team's place |
| `InLineDepthMeters` | 10 m **[PROPOSAL]** | Teams within this progress of each other are in line |
| `ObjectiveRadiusMeters` | 30 m **[PROPOSAL]** | The squad holds the objective when every member in action is this near it |
| `AssaultDistanceMeters` | 50 m **[PROPOSAL]** | No bound's intermediate point nearer than this to a known enemy; the front is at assault distance once within this plus `BoundMinAheadMeters` (AB5) |
| `SearchGridMeters` | 4 m **[PROPOSAL]** | Spacing of the points the RJ looks at for an intermediate point (not in the tests) |
| `RetrySeconds` | 5 s **[PROPOSAL]** | Having found nowhere to go, the RJ looks again after this (not in the tests) |
| `TrackStepMeters` | 2 m **[PROPOSAL]** | A fighter's known position of an enemy in sight is updated once the enemy is this far from it (ET1) |
| `TrackReportMeters` | 10 m **[PROPOSAL]** | A member reports a known enemy seen this far from where it last reported or learned it (ET2) |
| `NearRouteFraction` | 0.5 **[PROPOSAL]** | An enemy is near the route within this fraction of the remaining route's length (AW14, Q8) |
| `NearRouteMaxMeters` | 100 m **[PROPOSAL]** | ...but never farther than this from it (AW14, Q8) |
| `OutOfContactSeconds` | 60 s **[PROPOSAL]** | A squad breaking contact is out of contact once no member has been in sight of an enemy or shot at for this long (BC3; 0004 S6b) |
| `SameEnemyDegrees` | 45° **[PROPOSAL]** | After breaking contact, the RJ takes a new enemy seen within this angle of the bearing to the old enemy's last known positions for that enemy (BC4b; Q17) |
| `ExposedShare` | 20 % **[PROPOSAL]** | A concealed route may be in the enemy's sight for at most this share of its length (A2f, CM2; the approach before contact, EW4; not yet specified). A bound's way: this share of the bound's progress along the axis (EW1) |
| `ExposedWayWeightPerMeter` | 10 **[PROPOSAL]** | A bound's score loses this per metre of each member's way over open ground in a known enemy's sight (A2g, EW3) |
| `OpenWayWeightPerMeter` | 3 **[PROPOSAL]** | ...and this per metre of open ground out of the enemy's sight (A2g, EW3; today 0005's `OpenGroundWeightPerMeter`, 1) |
| `DetourMaxMeters` | 200 m **[PROPOSAL]** | With the platoon leader's grant, a concealed route may reach this far from the team's place (A2g, EW5) |
