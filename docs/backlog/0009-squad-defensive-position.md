# 0009. A squad takes a defensive position: the leader divides the area, the fighters choose (Smoke test III, part 2)

**Status:** D1, D3 and D3b implemented (PR #68, merged 2026-12-07). D2, D4, D5 and D6 not implemented; drafted
2026-12-05. The points under "Decided" were confirmed by the developer. Everything marked
**[PROPOSAL]** is a starting value or a design to confirm. Builds on
[0007](0007-defensive-position-single-fighter.md) and [0008](0008-improving-a-defensive-position.md).

Source: pvarki/markdown-projectmatrix-pm#94, a sub-task of #9. 0007 and 0008 both leave this to a squad ticket
("A squad leader given `DefendPosition`", "does the squad leader assign positions").

## Decided (2026-12-05, developer)
- **The leader gives slices, the fighters choose.** The squad leader (RJ) divides the ordered area into one slice per
  team. Each fighter chooses its own spot in its slice with the search of 0007 and improves it as in 0008. The search
  and its spacing rules (0008: chain, line of fire) are reused as they are.
- **A new squad order, `DefendArea`,** with the area and the threat direction. Both are given with the order: the
  leader does not estimate the threat direction in this ticket. `Defend(point)` (0006) keeps its meaning.
- **The fallback direction is assigned separately.** If none is assigned, it is the opposite of the threat direction.

## Story
As an operator, I give a squad leader an area and the direction the enemy is expected from. The leader takes the
squad there and places it: the teams side by side across the threat direction, every fighter in a position it chose
itself, observing its part of the threat sector. I can see how the leader divided the area and why each fighter chose
its spot.

## What already exists and is reused
- **0007 / 0008:** `DefendPosition(area, threat)` for one fighter: bounded search, `PositionChosen`, occupation, calm
  improvement, teammate spacing along a numbered chain, no teammate in the line of fire. The search is a function of
  (world, area, threat, unit), as 0007's notes ask.
- **0006:** `Defend(point)`: the squad goes to a point (in formation, or by bounds in contact) and holds; while it
  holds the leader does not strike on its own (`Squad.HoldsOnOrder`).
- **0004:** squad commands reach members with the doctrine's delays (`SquadSystem.Command`); the closest existing
  command is `SquadWatchAssignment` (0006 RC3). Succession fills a leader's place.
- **0004 S5b:** fire distribution over the squad's front, with overlapping team shares (`TeamShareWidening`).

## Model **[PROPOSAL]**
- **Order:** `DefendArea(DefenceArea Area, ObservationSector Threat)`, accepted only by the leader of a squad, with
  0007's limits on the area. Validated in `Simulation.Issue`.
- **Getting there:** if the squad is not at the area, it goes to the area's centre as on `Defend` (0006), then the
  leader places it. At the area already, the leader places it at once.
- **Slices:** the leader lays a line through the area across the threat's centre direction and cuts the area into one
  slice per team along that line.
  - The teams keep their left-to-right order as they stand now, seen toward the threat, so no team crosses another.
  - The command team takes the middle slice when there are three teams.
  - A slice's width follows the number of members of its team in action.
  - Each team gets a share of the threat sector, widened as in fire distribution so neighbouring shares overlap.
- **Delivery:** an internal squad command (`SquadDefenceAssignment`: slice and sector per team), sent with
  `SquadSystem.Command`. When it reaches a member, the member takes `DefendPosition(slice, sector)` and 0007 / 0008
  run unchanged. The members stay under the squad's command: they are not detached as by an order given straight to
  them, but they stand in their positions, not in formation slots, while the defence stands.
- **The squad's state:** the squad keeps the area, the threat, the slices and the fallback direction while the order
  stands. They go into the state hash. A successor carries them on.
- **Fallback direction:** a direction kept with the squad's defence. It is assigned separately from `DefendArea`;
  unassigned, it is the opposite of the threat's centre direction. This ticket only stores and reports it: the
  withdrawal itself is the withdrawal ticket's (branch `claude/backlog-withdrawal-q17`, its Q3 asks how the fallback
  area is given).
- **Ready check:** when every member in action has occupied a position, the leader logs how much of the threat sector
  the squad covers. The first version only reports; it does not move anyone.
- **Events** (appended to the v1 log, ADR 0014):
  - `SquadDefenceAssigned(Time, AgentId, SquadId, Threat, FallbackDirection, Slices)`
  - `SquadDefenceReady(Time, AgentId, SquadId, Coverage)`
- **The end of the order:** another mission order or `Stop` to the leader ends the defence, as it ends an advance.

## Spec decisions, D1 (2026-12-05, to confirm in the test review)
- **Which team gets which slice:** the command team takes the middle; the other teams take the side they already stand
  on, seen facing the threat. (The model above said both "keep their order" and "command in the middle"; where they
  disagree, the command team moves.)
- **The event:** `SquadDefenceAssigned(Time, AgentId, SquadId, Centre, Threat, Slices)`; a slice is
  `DefenceSlice(Team, FromMeters, ToMeters, Sector)`, measured across the threat direction from the area's centre,
  positive to the left. The fallback direction joins the event in D2 as an optional field (ADR 0014).
- **The command** is logged as `DefendArea`. The leader chooses its own position on the tick it commands the squad.
- **Shares of the threat sector:** divided evenly between the teams, left slice to left share, each widened by
  `TeamShareWidening` as in fire distribution.
- **"No team between another"** is checked on the first choices, which lie inside the slices. 0008's calm improvement
  may then move a fighter up to its free margin outside its slice; the end state is checked for the area, for the
  line lying across the threat and for members not bunching (at least half the doctrine's interval apart).
- **"At the area"** means the leader stands inside it.

## Decided (2026-12-05, developer): a member with no position keeps looking
- A squad member that finds no position in its slice (no field of fire, or no reachable point) logs
  `PositionNotFound`, as a lone fighter does (0007), but **keeps its order**: it holds where it stands, crouching,
  observing its team's share, and while calm it looks around every 10 s for a spot it can fire from, as 0008's
  improvement does (PR #61). The slice is a score term for those looks, not a wall, and 0008's spacing terms push it
  away from the others. After four looks in a row that find nothing it stays where it is, still holding.
- A lone fighter's `DefendPosition` is unchanged: its order ends (0007).
- Tests: `SquadDefendAreaKeepLookingTests` (KL1, KL2).

## Findings while implementing D1 (2026-12-05)
- **In deep forest most of a squad finds no position.** On `st1`, at the start of the corridor, six of nine members
  found no field of fire in their slices (0007's rule: a position must see into the sector at 50 m or more). They now
  hold and keep looking, but in deep forest the looks find nothing either. Whether a forest position with a short
  field of fire should count is a question for 0007's score, not for this ticket.
- **The way to the area does not use 0006's arrival.** On `Defend(point)` a squad that arrives in file never reports
  that it holds the point when its tail is farther than the objective's radius (seen with the reference squad on open
  ground: the leader stays in "moving to firing position"). `DefendArea` therefore places the squad as soon as the
  leader has ended its move and stands in the area; the members go from where they are to their slices. The 0006
  behaviour is left as it is: worth its own issue.
- **Stepping back from an obstacle gives a field of fire.** Behind a deep block of buildings the members moved 30 to
  40 m back, to where they see the ground in front of the block. Thin walls do not stop the looks either: spots just
  beyond a 2 m wall were taken. Both come from 0008's search as it is.
- **Review of D1 (2026-12-05), handled:** the squad is placed only when its leader stands in the area and knows of no
  enemy in action (a squad stopped short of the area by a contact fights where it is); placing replaces a movement
  order suspended by a halt, as `Defend` does; only another mission order or `Stop` ends the defence (not an order for
  the leader alone, such as `FireAt`); ADR 0013 names the new reads and writes; `SquadDefendAreaOrdersTests` covers a
  second order, the end of the defence and a squad of two teams.
- **Left for D4 (contact and succession), untested so far:** a squad that meets the enemy on the way is never placed
  until its next order; a leader or member in the contact drill when the command comes takes no position; a team
  wholly out of action gets no slice; a successor's team becomes the middle team.
- **Known limits:** a keep-looking member more than about 50 m outside its slice finds the slice a wall after all
  (0008's search drops spots whose area penalty is 1); members keep their crouch when the defence ends.
- **A leader that places the squad must be released from 0004's cohesion,** or it waits for members that will never
  come back to their formation slots.

## The leader chooses the place and reconsiders it (stage D3)
**Decided (2026-12-06, developer):** the required ground is the threat sector; the machine gunner counts three times
in the leader's score of a place; the rest is the assistant's choice, to confirm in the test review.

Asked by the developer on 2026-12-06: the leader ordered to defend area x against direction y also decides where in
the area the squad stands. It scores a place by the squad's combined score and by how well each fighter sees the
required ground. When everyone is placed it reconsiders, and if the place is not good enough it puts the squad in a
better one. The points below are the assistant's reading of that, to confirm before the tests are written.

- **What the leader chooses.** A *place*: a band of the ordered area laid across the threat direction. It is as wide
  as the squad needs, 20 m for each member in action (twice the doctrine's interval: 0008's best distance in the
  open) and at least 100 m, and 100 m deep. The slices of D1 are then cut from the place, not from the whole area, and
  a member searches the part of its slice that lies in the place. The leader never chooses ground outside the ordered
  area. Where the area is no wider than a place, the place takes its whole width; the same for the depth. An area no
  larger than one place has one candidate, the whole area: D1's behaviour is unchanged there (a 50 m circle, for
  example).
- **Candidates.** Across the threat: against the left edge, in the middle, against the right edge. In depth: at the
  front, in the middle, at the back. At most nine. A place is given as four distances from the area's centre:
  right and left edge across the threat (positive to the left, as a slice), back and front edge along it (positive
  toward the threat).
- **The required ground** is the threat sector: the ground in front of the place, inside the sector's width, out to
  the weapon's range. Nothing new is given with the order.
- **The leader's estimate of a place,** one place each tick, from where it stands (it knows the map, as a fighter's
  own search does):
  - it lays one sample spot per member in action along the place's middle line, evenly from left to right, in the
    order the members will stand (slice by slice, squad order within a team). A spot outside the area, or one nobody
    can stand on, scores nothing. The leader does not check that the place can be reached;
  - *combined score:* the mean of the sample spots' position scores (0008's calm score for the whole threat sector,
    without the walk, the spacing and the line of fire, which do not exist yet);
  - *sight:* the mean share of the whole threat sector's sample points each sample spot sees (not only its team's
    share);
  - **the machine gunner counts three times** in both means;
  - `total = combined score + 0.5 x sight`.
  - Cost: nine spots times one full look each tick (540 sight lines), about a third of one member's own search.
- **The choice.** The place with the highest estimate; ties go to the place nearest the leader. The event
  `SquadDefenceAssigned` says which place, its estimate and the other candidates' estimates (new optional fields,
  ADR 0014).
- **Reconsidering.** When every member in action holds a position (or holds without one, D1), the leader works out
  the *achieved* score the same way from where the members really are and logs
  `SquadDefenceReady(Time, AgentId, SquadId, Place, Score, Members, GoodEnough)`, with each member's score, sight and
  weight.
  - *Good enough:* the achieved total is at least 0.6, and no more than one member in three sees nothing of the
    threat sector.
  - *Not good enough:* the leader places the squad again in the untried place with the highest estimate, if that
    estimate is higher than the achieved score. Otherwise the squad stays.
  - At most two moves per order. After the last one the squad stays where it is, whatever it scores.
  - The leader reconsiders once per placement, not all the time: 0008's calm improvement goes on for each member.
- **Not in this stage:** the machine gunner's place (moved to D6), a place chosen for depth or for a reverse slope on
  purpose, an estimate from what the leader has seen rather than from the map.

### Findings while implementing D3 (2026-12-06)
- **The leader estimates one place each tick,** not all nine on the tick it places the squad: with nine places the
  squad is placed 0.4 s after the leader looks at the area. Where the area holds one place, it is placed at once (D1).
- **A member's search now walks its slice only.** A slice's bounds were the whole area's; in a 300 m area every
  member walked the whole of it (0.5 s a tick on `st1`). The bounds are now the part of the area in the slice.
- **A member walks to its position upright.** A member that crouched in an earlier position (or held without one)
  crept to the new one at about 0.6 m/s, three minutes for 100 m. The leader places the squad only when it knows of
  no enemy, so the member stands up for the walk and crouches again on arrival.
- **On flat open ground a squad that sees the whole sector scores 0.7** (combined 0.2, sight 1). The threshold of 0.6
  therefore asks for a mean sight of 0.8 there: a place where the squad sees less than four fifths of the sector is
  not good enough, unless cover, forest or height make up for it. Worth a look with real terrain.
- **The estimate and the achieved score use the full look** (30 sample points both ways), so they can be compared.
- **Review of D3 (2026-12-06), handled:**
  - the leader does not reconsider (or move the squad) while it knows of an enemy in action, and a member stands up
    for the walk only if it knows of none;
  - a leader that stood in the area when the order came finishes looking at it whatever it knows of, as it places the
    squad at once in an area of one place; a squad that walked there is placed only out of contact (D1);
  - a place that shares more than half its ground with a tried one is not tried: in an area little larger than a
    place the candidates overlap;
  - the leader reconsiders only when every member in action has acted on the assignment to the present place, not
    while one still holds its position in the old one;
  - `SquadDefendAreaPlaceEdgeTests` (a threat to the east, a large circle with a threat to the north-east) and
    `EventLogSquadDefenceTests` (an older `SquadDefenceAssigned` line reads without the new fields, ADR 0014 rule 5).
- **Known limits of D3, for D4:** a member the command never reaches (in the contact drill, or with no team leader to
  pass it on) keeps the leader from reconsidering at all; the achieved score is taken the moment the last member
  holds, before any calm improvement; a sample spot outside the area or one nobody can stand on scores 0, though a
  real spot can score a little under 0; the speed test times the first 20 s only, not a later move.
- **Not tested:** a place not good enough with a better estimate nowhere but in a second place; the rule of one
  member in three seeing nothing with a total of 0.6 or more; ties going to the nearest place; the machine gunner's
  weight in the estimate (it is tested in the achieved score); the two contact rules above.

## Stage D3b: the squad takes a good position as a squad
Seen in the `st3-squad` replay (2026-12-06): on the second order five of nine members never moved toward the new
place. Their slices lay mostly outside the area, so they found no reachable point and held 150 m away. The leader had
rated that place best, because a sample spot outside the area scores 0. It then found the result good enough (0.70,
with 29 % of the sector seen). The spacing ignored the size of the area.

**Decided (2026-12-06, developer):** the leader still only chooses the place and the slices, never a fighter's spot
("no real leader in a realistic situation would choose the exact spot of the soldier"). Accepted:
1. **Candidate places lie in the area:** every slice's centre line at the place's middle depth is in the area and can
   be stood on.
2. **A member with no field of fire in its slice walks into its slice** (to the reachable point nearest the slice's
   centre), then holds and keeps looking. With no reachable point it holds where it stands and counts as not in the
   place.
3. **The squad's score is led by sight.**
   - *Coverage:* each sample point of the threat sector counts `min(1, weight of the members who see it / 2)`, the
     machine gunner weighing 3.
   - `total = 0.5 x combined + sight`.
   - A member outside the place (beyond 0008's free margin) scores 0.
   - *Good enough:* total of at least 0.6 and every member in action in the place with a field of fire.
4. **Spacing follows the area.**
   - Place width: members x 30 m, no wider than the area and no narrower than members x 5 m.
   - Best distance between neighbours: place width / members, in forest and in the open. Only for a placed squad.
5. **The leader looks harder, the fighters choose with the squad in mind.**
   - The leader estimates a place from a 3 x 2 lattice of spots per member in each slice: the best spaced spots, not
     ordered to anyone.
   - A fighter's score has a small *overlap* term: a sample point of its team's share that a teammate in position
     already sees counts half.

### Findings while implementing D3b (2026-12-06)
- **Coverage is counted per member's ground,** not pooled over the whole sector. With one pool, a single member well
  placed made up for blind ones and every place in the demo's square scored the maximum (1.1), so the leader could not
  tell places apart. Now each member's ground (the sample points in front of its spot) counts as seen by the member
  itself and its neighbours on either side along the line; sight is the weighted mean of those coverages.
- **A candidate counts if its middle line lies in the area:** the middle of the leftmost and of the rightmost member's
  share, at the place's middle depth. Standing room is judged by the lattice: a member with no spot it can stand on
  brings nothing to the estimate.
- **The leader estimates one place a tick,** every member's lattice at once. Splitting it further made the squad wait
  several seconds at 2 Hz before anyone chose (PE1, SD4). A full look at all six lattice spots of every member (54
  full looks) took up to 0.5 s a tick on `st1` and over 1 s with the test suite running beside it; the leader now
  takes a quick look at each spot and a full look only at the most promising one per member, as a fighter's own
  search does (up to 0.22 s). The slowest tick in C17 is now three members choosing their positions at once (0.44 s).
- **A squad member takes only spots seeing at least half as much as its best-seeing spot.** A fighter's own score
  (0008) weighs cover as much as field of fire; behind a wall it took a spot seeing a fifth of its sector over one
  seeing all of it, and the squad stood mostly blind in a good place. Lone fighters keep 0008's choice.
- **A holder with no field of fire takes any spot it can fire from** in 0008's improvement loop, without the minimum
  gain: a cover-only blind spot scored as high as a seeing one and the member never moved (KL1). Only a squad member
  is ever held without a field of fire, but the rule sits in the shared loop.
- **Test corrections (approved in the `test:` commit):** PE3's nearest equal place is the left one (the leader stands
  10 m left of the centre); PL4/SB3's middle place is made to look poor with two walls in front of most of the
  leader's lattice, as one short wall no longer misleads a leader that looks at several spots.
- **The demo (`st3-squad`) showed two more faults, fixed with `SquadDefendAreaFitTests`:**
  - With the threat at an angle to the square, every place 270 m wide reached outside it near the corners and the
    leader had one place only. At each depth a place is now as wide as the area is there (at its middle depth), up to
    30 m a member; where that leaves room for one place only, there is one.
  - The leader held its first position 6 m outside the square (0008's free margin). The second order, for the same
    area, sent the whole squad bounding to the centre (650 s) before it was placed. A leader no farther outside the
    area than the free margin (30 m) is at the area.
- **The forest demo (`./dev replay st3-forest`, 2026-12-06):** the squad defends a forest block east of the K2 field,
  is ordered to a second block north-west of it, and a red squad of nine attacks it there across the field north of
  K2 (`Attack`, 0006). It showed one more fault, fixed with `SquadDefendAreaMoveOnTests`: a squad leaving its
  positions for a new area crept there crouching, as its members had settled (13 minutes for 150 m of forest). Knowing
  of no enemy, the leader and each member as it hears the move now stand up for the walk, as on the way to a position.
- **Seen in the demo, not fixed (for the developer):**
  - A squad holding at a forest edge cannot reach a place in the open: leaving forest needs a crossing permit (ADR
    0009). Every member reported `NoReachablePoint`; the leader found the place not good enough (0) and moved the
    squad to the next best place, which it reached (0.69, good enough). The estimate does not ask whether a place can
    be reached.
  - A member's improvement (0008) may take it up to 30 m outside its slice before the area counts against it, the
    same distance at which the leader counts it out of the place. One member ended 32 m outside and scored 0, so the
    place was not good enough at 0.78.
  - C17 times wall clock on `st1`. Its slowest tick, three members choosing their positions at once (0.45 s, each
    search capped at 1,500 sight lines by 0007), went over 1 s twice in five runs of `./dev test`, with the scenario
    tests running on every core beside it. (Since #139, C17 times the test thread's CPU time, which waiting for a
    core does not count.)
- **Not tested:** the overlap term (its weight of 0.1 barely moves a choice; the fighters spread mostly through the
  spacing); that members' fields of fire overlap less; the speed of a later move (C17 times the first order only).

## Stages (each a small pull request, tests first)
| Stage | Content |
|---|---|
| **D1** | The order, the slices, the delivery; members choose and occupy; `SquadDefenceAssigned` |
| **D2** | The fallback direction: stored, defaulted, reported |
| **D3** | The leader chooses the place in the area, reconsiders it when the squad is placed and moves the squad if it is not good enough (`SquadDefenceReady`) |
| **D4** | Contact and succession: a successor delivers or carries on the assignment; the squad re-occupies after a contact |
| **D5** | A demo and an acceptance test on `st1` against a real enemy at a stated distance |
| **D6** | Roles: the machine gunner's place |

**Status (2026-12-07, after pull request 68):** D1, D3 and D3b are in `main`. D2 (the fallback direction) and D4
(contact and succession) are not: there is no `Fallback` field on `DefendArea`, `SquadDefence` or
`SquadDefenceAssigned`, and no test for criteria 10, 11, 19 and 20. D5 and D6 have not been started. When D2 lands, the
fallback goes into `SquadDefenceAssigned` as an optional trailing field (ADR 0014).

## Acceptance criteria (draft)
D1:
1. A squad ordered to defend an area with the threat to the east: every member in action ends in the area (within
   0008's free margin), occupying a position and observing its team's share of the threat sector.
2. The members stand across the threat direction, not in depth, and no team's members stand between another team's.
3. Turning the threat sector turns the line.
4. A member chooses its position only when the command reaches it: an experienced member after its reaction time, an
   inexperienced one after its team leader's reaction, the relay and its own reaction.
5. A squad away from the area goes there first, then is placed.
6. Only a squad leader may take the order; the area's limits are 0007's.
7. Determinism: the same run twice gives the same events and state hash.
8. Event log: `SquadDefenceAssigned` round-trips; a golden v1 line is appended.
9. Performance: placing an eight-member squad never holds one tick longer than **[PROPOSAL]** 1 s on `st1`.

D2:
10. With no fallback direction assigned, the squad's fallback direction is the opposite of the threat's centre.
11. An assigned fallback direction is kept when the threat direction is given, and is in the event.

D3 **[PROPOSAL]**:
12. In an area with good ground in one part and blind ground in the rest, the leader places the squad in the good
    part: every member's first position lies in the chosen place, and the event names it with its estimate.
13. An area no larger than one place: the squad is placed as in D1.
14. `SquadDefenceReady` is logged once per placement, after the last member in action holds its position, with the
    achieved score and sight.
15. A place that turns out not good enough (the members find no field of fire where the estimate promised one): the
    leader places the squad again in the next best place, and every member chooses a new position there.
16. A place that is good enough, or no better place left: the squad stays; at most two moves per order.
17. Performance: the leader's choice never holds one tick longer than 1 s on `st1`.

D6:
18. The machine gunner's position has the widest field of fire of its team's slice **[PROPOSAL]**.

D4:
19. A leader out of action before the assignment is delivered: its successor delivers it after the takeover time.
20. After a contact ends, the members that the contact drill moved are sent back to their slices.

D5:
21. On `st1`, with a red squad coming from the threat direction at a stated distance: most of the blue squad sees red
    while hidden from it lying prone (0007's lesson: a real enemy, not the search's own convention).

Follow-ups from the review of pull request 68 (2026-12-07) **[PROPOSAL]**, a small pull request of their own, tests
first:
22. A member given its own order (for example `MoveTo`) while the defence stands is detached from the squad: it no
    longer keeps the leader from reconsidering, and `SquadDefenceReady` is logged once the members that follow the
    squad hold their positions. (`Reconsider` in `SquadDefending.cs` checks every member in action; `Chain` already
    filters on `IsFollowing`.)
23. An assignment that is still in flight (reaction time, relay) when a member is detached does not replace the
    member's own order: `TakePosition` checks `squad.IsFollowing`.
24. The leader's estimate of a place uses one snapshot of the line-up and the member count, taken when the estimate
    starts, so it does not pick a place with one team order and assign the teams in another.
25. The two tick-time tests (`SquadDefendAreaPerformanceTests` C9, `SquadDefendAreaPlacePerformanceTests` C17) do not
    fail at random on a busy runner. Their wall-clock limit is 1 s, the same kind of limit that C8 of 0007 had (raised
    to 3 s on 2026-12-04 after the Windows runner took 1.02 s). On the Windows job of #67, which changed no code, C17
    failed once at 1.46 s and C9 once at 1.29 s, each on the same tree, and the third attempt passed. Options: (a) keep
    1 s for `./dev smoke` and run these two only on Linux in CI; (b) a looser limit in CI and 1 s as the target on a
    developer machine; (c) assert something that does not depend on the machine (the sight lines of the slowest tick, as
    0007's cap does) and keep the timed check out of CI. Changing a test limit needs a `Test-change-approved-by` line.

## Risks and known limits
- **Cost.** Each member's choice costs up to 1500 sight lines (0.1 to 0.2 s on `st1`, 0007). The command delays spread
  the choices over several ticks; criterion 9 guards it.
- **Voice range.** Eight members 10 m apart make a line about 70 m long; the placeholder voice range is 30 m
  (`SquadDoctrine.VoiceRangeMeters`). Members on the flanks hear the leader only through their team leaders.
- **Contact drops the order.** 0003's drill ends a fighter's `DefendPosition` and does not give it back (0007). Until
  D4 a squad that has been in contact is not placed again.
- **Docker limit.** The core suite takes 65 to 68 s in Docker with 0008's and 0009's tests. The limit of Smoke test I
  (criterion 4) and the CI timeout were raised from 60 s to 120 s on 2026-12-06 as a stopgap; ticket 0010 tracks making
  the suite cheaper again.
- **Flaky tick-time tests in CI.** C9 and C17 time the slowest tick against 1 s and fail at random on the shared Windows
  runner (see criterion 25). Until they are fixed, a red Windows job with one of these two failing is a reason to
  re-run it, and every open pull request can turn red without a cause of its own.
- **Spacing against terrain.** Where good ground is narrow, 0008's spacing and line-of-fire terms pull against each
  other; narrower slices may make that worse.

## Open questions
- **How is the fallback direction assigned?** An order of its own, or a field of a later mission order? The withdrawal
  ticket asks the same about the fallback area (its Q3); the two should agree. A direction, an area, or both?
- **The leader's own place:** in the middle of its team's slice like any member, or behind the line where its voice
  reaches most of the squad?
- **Slice widths:** by the doctrine's interval (10 m in forest, 20 m in the open) when the area is wider than the squad
  needs, or always the whole area?
- **A threat from another direction.** If the leader learns of an enemy well outside the threat sector while the
  squad is calm, does it turn the line? Not in this ticket.
- **`Defend(point)`:** should it later place the squad the same way, with a default circle around its point?
- **Ticket numbers.** The withdrawal ticket on `claude/backlog-withdrawal-q17` is numbered 0008, the same as
  [0008](0008-improving-a-defensive-position.md) here. One of them needs a new number before both are merged.

## Notes
- The order in `src/Twin.Sim/Orders`; the slices and the assignment next to `SquadWatch` in `src/Twin.Sim/Systems`.
- Scenario tests in `tests/Twin.Scenarios.Tests/Positions/` (for example `SquadDefendAreaTests`), built with the
  scenario kit; missing vocabulary goes into `tests/Twin.Testing` in the spec phase.
- New events add golden lines to `tests/Twin.Sim.Tests/Core/Data/event-log-v1.jsonl`; other open branches append
  there too, so expect a merge conflict.

## Done when
Definition of done in AGENTS.md is met, the difficulty log of 0007 has this ticket's findings, and another fireteam
has reviewed the design and tests.
