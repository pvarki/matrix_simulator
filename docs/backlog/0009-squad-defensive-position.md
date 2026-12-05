# 0009. A squad takes a defensive position: the leader divides the area, the fighters choose (Smoke test III, part 2)

**Status:** draft (2026-12-05). The points under "Decided" were confirmed by the developer. Everything marked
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

## Stages (each a small pull request, tests first)
| Stage | Content |
|---|---|
| **D1** | The order, the slices, the delivery; members choose and occupy; `SquadDefenceAssigned` |
| **D2** | The fallback direction: stored, defaulted, reported |
| **D3** | Roles and the ready check: the machine gunner's place, `SquadDefenceReady` |
| **D4** | Contact and succession: a successor delivers or carries on the assignment; the squad re-occupies after a contact |
| **D5** | A demo and an acceptance test on `st1` against a real enemy at a stated distance |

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

D3:
12. The machine gunner's position has the widest field of fire of its team's slice **[PROPOSAL]**.
13. `SquadDefenceReady` is logged once, after the last member in action occupies its position, with the coverage.

D4:
14. A leader out of action before the assignment is delivered: its successor delivers it after the takeover time.
15. After a contact ends, the members that the contact drill moved are sent back to their slices.

D5:
16. On `st1`, with a red squad coming from the threat direction at a stated distance: most of the blue squad sees red
    while hidden from it lying prone (0007's lesson: a real enemy, not the search's own convention).

## Risks and known limits
- **Cost.** Each member's choice costs up to 1500 sight lines (0.1 to 0.2 s on `st1`, 0007). The command delays spread
  the choices over several ticks; criterion 9 guards it.
- **Voice range.** Eight members 10 m apart make a line about 70 m long; the placeholder voice range is 30 m
  (`SquadDoctrine.VoiceRangeMeters`). Members on the flanks hear the leader only through their team leaders.
- **Contact drops the order.** 0003's drill ends a fighter's `DefendPosition` and does not give it back (0007). Until
  D4 a squad that has been in contact is not placed again.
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
