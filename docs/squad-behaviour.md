# Squad behaviour: decisions and parameters

What a squad and its leader (RJ) decide on their own, what decides it, and which numbers steer it. Written to be the
starting point for the long-term goal below: describing a squad's behaviour in natural language and letting an LLM
turn it into the simulation's parameters. Kept up to date with backlogs 0004 (squad), 0005 (firing positions) and 0006
(advancing by bounds). Last updated 2026-12-03.

> **TODO (long-term goal, product owner 2026-12-03): natural language to parameters.** A user should be able to say how
> a squad behaves ("recon the crossing, stay hidden, report anything you see", "clear the wood, don't leave anyone
> behind you", "move to the farm and don't get stuck in fights on the way") and an LLM turns that into the orders, rules
> and numbers below. This document is the vocabulary that translation needs. See
> [Toward natural-language control](#toward-natural-language-control) for what is missing.

## How behaviour is layered

A squad's behaviour comes from four layers. Each lower layer only fills in what the one above leaves open.

| Layer | What it says | Where it lives now | Set by |
|---|---|---|---|
| 1. The order (mission) | What to achieve: move, take, defend, attack | `src/Twin.Sim/Orders/Order.cs` | The platoon leader (JJ), per order |
| 2. Standing rules | How to behave meanwhile: rules of engagement, contact policy | `RulesOfEngagement` per fighter; contact policy by order (`Reconnoitre`, 0006 A2d) | Scenario / the JJ |
| 3. Decision rules | What the RJ does in a situation (contact, a weak or strong enemy, a moving enemy) | Systems in `src/Twin.Sim/Systems` | Code (doctrine) |
| 4. Doctrine values | The numbers the rules use (distances, times, thresholds) | `SquadDoctrine`, `AdvanceRules`, `ObservationRules`, `FiringPositionRules`, ... | Simulation config, one set for the whole simulation |

The principle (recorded 2026-12-02; decided by the development team 2026-12-19, ADR 0017 open point 8): **the platoon
leader's orders stand over the RJ's own ideas.** Layers 1–2 constrain layer 3, never the other way. How the layers
interrupt one another (drill, halt, hold, advance) is listed in
[ADR 0017](adr/0017-behaviour-model-and-interrupt-priority.md).

## Layer 1: orders

| Order | Meaning | Contact behaviour today |
|---|---|---|
| `MoveTo(destination)` | Move there in formation | Halts on a new enemy (0004 S5a1); strikes a weak enemy on or near the route (0006 AW15); goes on by bounds past an enemy off the route, firing at it (AW15b) |
| `MoveThroughCorridor(corridor)` | Move along a corridor, respecting its boundaries | As `MoveTo`; the route is the rest of the centerline |
| `TakeObjective(point)` | Take a point; bounds (caterpillar) in contact | Goes on to the objective; strikes a weak enemy on or near the route first (AW17); ends at assault distance |
| `Defend(position)` | Hold or defend a point | Never strikes on its own, never chases (AW10) |
| `Attack(point)` | Attack toward a point, strike everything met | Strikes every enemy met, weak or strong, to the end (AW11, AW13), then goes on; with a third of the squad out of action, goes back to where the attack started, on the platoon leader's leave (0029 BO1, BO4) |
| `Reconnoitre(point)` | Go there and observe, staying quiet | A reconnaissance contact on any enemy: halt, no strike, no fire distribution, watch the main direction and the enemy's by team (0006 RC1–RC3) |
| `BreakContact(rally point)` | Break contact (*irti*) and go to the rally point | By bounds back, the others firing, until out of contact for 60 s; then to the rally point in formation, and hold; the contact is dropped (0006 A2e, BC1–BC4) |
| `Stop`, `Watch(direction)` | Hold where it is (and watch) | A hold: no strike until the next movement order (AW8) |
| `ResumeMovement` | Take up the halted movement order | As the movement order |
| `SetSquadPosture`, `SetSquadFormation` | Posture, formation | – |
| `DirectSquadFire`, `SquadCeaseFire` | Fire distribution on or off | – |

## Layer 2: standing rules

**Rules of engagement** (`RulesOfEngagement`, per fighter):

| Value | Meaning | Effect on the RJ |
|---|---|---|
| `HoldFire` | Fire only on a `FireAt` order | No own strike (AW18); no fire distribution (0004 S5b), so the squad's watch does not turn to new enemies |
| `ReturnFire` | Fire back at whoever fires at you | Normal |
| `FreeFire` | Also engage the nearest visible enemy | Normal |

**Contact policy (decided 2026-12-03, 0006 A2d).** By default an enemy the squad spots
is destroyed (*contact*). Only the platoon leader's separate order, `Reconnoitre`, makes it a *reconnaissance contact*:
the squad halts, does not strike, distribute fire or open fire, and watches both its main direction and the enemy's
(RC2, RC3). Fired on, it always returns fire, at the least to break contact (Q12); its leader then strikes a weak enemy
and breaks contact from a strong one on its own (BC5). A strong enemy or a transfer does not make an order quiet. Keeping the contact (tiedustelukosketus) and
reporting it on is out of scope; it may later mean moving with the enemy (heads-up, product owner).

**Recorded for later (product owner, 2026-12-03; RC4).** In a contact the RJ takes dominant terrain and opens the fire
fight. Against a strong enemy the rest of the platoon supports the squad by default; with no platoon, the squad opens
fire hard and breaks contact. Rules of engagement should be given in natural language too.

## Layer 3: decision rules

### Seeing and knowing (0004 S5a1, 0006 A2c)
- A fighter spots an enemy in its field of view after a spotting time that grows with distance, posture, forest and angle.
  A muzzle flash spots its shooter at once.
- A spotter reports a new enemy by voice after its reaction time; mates within voice range learn of it; the report is
  relayed until the RJ has this report or newer news, or sees the enemy itself. The spotter's report carries a report
  error (a few degrees and a share of the range). A mate that has only heard the report passes it on word for word; one
  that sees or has seen the enemy says its own sighting instead. A mate who sees the enemy ignores the report: seeing
  beats hearing (backlog 0015 B4).
- A report is a sighting or a guess from fire, and a sighting beats a guess: a member that only guesses where its
  attacker is takes a mate's sighting however new its guess is, and neither fire received nor a mate's guess replaces
  a sighting while the shot can have come from there (backlog 0015 B4).
- A fighter follows an enemy it has spotted while it sees it (ET1); a move of more than 10 m is reported and relayed
  like a spotting (ET2). Neither is a new contact (ET3). A mate that knew an enemy only from a report or from fire and
  then sees it reports its own sighting once, and after that only a move of more than 10 m from there (backlog 0015
  B4).
- When the RJ learns (seeing it or hearing it reported) that a known enemy has moved outside the squad's front, it
  distributes fire again its reaction time later, so the members turn to it (ET5). A move within the front changes
  nothing; a leader holding fire gives no fire distribution.

### Watching by direction (decided 2026-12-03, 0006 RC3, WD1; not yet specified)
Watch is given by direction (observation sectors), not by fire areas, so it works for a squad that does not fire.
- **Reconnaissance contact:** the team nearest the enemy watches the enemy; the team nearest the main direction watches
  it (if that is the team watching the enemy, the next one moves up alongside it); the remaining team the rest of the
  360° and the air; the machine gunner the enemy. Watching a direction means looking straight at it (±15°).
- **Bounding past an enemy:** the moving team watches forward for more enemies; the teams in place watch and fire at the
  enemy. When the moved team is ready and is the point, its foremost fighter watches straight forward and the rest the
  enemy; once the first fighter of another team has bounded past his level, he turns to the enemy too. A team that
  bounds past an enemy ends in a line along the direction of movement, at least 50° off the bearing to the enemy, so
  all of it can fire (WD2).
- **Breaking contact** (*irti*, decided 2026-12-03, 0006 A2e; implemented) is the platoon leader's
  order `BreakContact(rally point)`: the teams bound back one at a time, each behind the rearmost, the others firing,
  until no member has been in sight of an enemy or shot at for 60 s; then the squad moves to the rally point in
  formation and holds. Only it lets a squad in a fire fight move on normally afterwards (AW16b): the contact is dropped,
  and seeing those enemies again is a new contact. A movement order given in contact still goes by bounds; a move back
  by bounds never bounds toward the enemy (BC7). Objective orders given in contact bound as before (BC6).
  The order carries the platoon leader's intent (A2e2, BC8): *to the point* (the default) or *entirely*. Only members
  following the squad count for its contact (BC9), and in every advance only they take part in the bounds.
- **Moving concealed** (decided, 0006 A2f; not yet specified): a move back in contact (more than 90° off the enemy)
  breaks contact and moves by a mostly concealed route when one exists, otherwise by bounds. The platoon leader chooses
  how a move in contact is made: bound to the destination, or break contact and move concealed.
- **Spotting is symmetric** today: movement does not give a fighter away, so reconnaissance gains only from a low
  posture and from not firing (0006 Q14).
- **Fire areas** are direction sectors (angles) in the simulation today. Both forms, an angle and a piece of terrain,
  should be available (FA1).

### On a new enemy (0004 S5a1, 0006 A2)
1. The member who learns of it stops and crouches; when the RJ learns of it the whole squad halts, its movement order
   suspended.
2. The RJ distributes fire (unless it holds fire).
3. The RJ decides whether to strike, its reaction time later:

| The squad's situation | Weak enemy (≤ 3, no heavy MG) | Strong enemy |
|---|---|---|
| No order | Strike (AW9) | Hold and fire (AW5) |
| Movement order, enemy on or near the route (AW14) | Strike, then hold and wait for the JJ (AW15, AW4) | Hold and fire |
| Movement order, enemy off the route | Go on by bounds, firing at it (AW15b) | The same (AW15b) |
| `Reconnoitre` | Reconnaissance contact: halt and watch (RC2) | The same |
| `Reconnoitre`, fired on | Strike if on or near the route (RC2b, BC5, AW14), else go on by bounds | Break contact on its own, straight away from the enemy, then hold (BC5) |
| `BreakContact` | No strike: bound back, firing (BC2); at the rally point still in contact, by the platoon leader's intent: *to the point* hold and decide as in A2, *entirely* bound on to the next point out of sight (BC3b) | The same |
| `BreakContact`, a new contact on the way after breaking contact | Halt; *to the point*: the RJ decides as in A2; *entirely*: break contact again (BC4b); a new enemy from the direction of the enemy it broke contact with the RJ takes for that enemy, and judges it by what it knew of it | The same, without a strike |
| Movement order after a broken contact, the old enemies | Not a contact: move normally; seeing them again is a new contact (BC4) | The same |
| Movement order given while in contact | As above: strike if near the route, else bound past firing, a strong enemy near the route too (AW16b, AW16c) | Bound past firing |
| `TakeObjective` | Strike it if on or near the route, then go on (AW17) | Go on by bounds; end at assault distance |
| `Attack` | Strike to the end, then go on (AW11, AW13) | Strike to the end, then go on |
| `Defend`, `Stop`, `Watch`, a held objective | No strike (AW8, AW10, AW9) | No strike |
| Leader holds fire | No own strike (AW18) | No own strike |

4. A strike or an attack does not leave an enemy that can still fight in the positions it took: it stays and fights,
   and strikes an enemy that moved away where it now is (AW13).

### Advancing (0006 A1)
Teams bound past each other in turn (point, command, support), each to the best terrain it can fire from, the next
waiting until the last is ready to fire. Ends when the whole squad holds the objective, or at assault distance for an
objective near the enemy.

When the bounds start in contact, a team behind the front team whose members cannot all fire comes level first (0006
A2g, CL1): the RJ orders every such team `Level` at once and tells the front team to `Hold`. The teams take slices of the
line in the open line's order (from the left: support, command, point), each its members × the squad interval wide and
reaching `InLineDepthMeters` ahead and behind. Each member chooses its own place in its slice with 0007's search, one from
which it can fire, and logs `PositionChosen`; with none it looks one slice farther out. Members of the front team that can
fire stay. The turns begin once everyone is ready to fire. Not when breaking contact, moving back or at assault
distance.

The RJ looks again before every later bound (CL4), but then only a team with a member that cannot see an enemy, or reach
it, comes level: one masked by its own team in front bounds past it in its turn. A member that a new contact drill stops
on its way to its place goes on once it has reported (CL3). When two or more teams come level at once, each goes by rushes
as on a bound under fire, one member at a time, the one farthest from its place first (CL5). A team coming level alone
walks.

A bound's way keeps out of the known enemies' sight (0006 A2g): each member may be in sight for at most `ExposedShare`
of the bound's progress, and a team goes by a concealed route in file behind its team leader when the straight way is
too exposed. Open ground costs a bound's score, most of all in sight. With no concealed bound the RJ asks its platoon
leader (`ExposedBoundRequested`) and holds while it waits. A grant lets a route go round farther and then allows bounds
into sight; a denial, or no answer within the permission timeout, keeps the squad where it is. A squad with no
`ScriptedLeader` gets no answer, so it waits out the timeout (120 s by default) and then holds for the rest of the
advance. Breaking contact and moving back, each team bounds concealed if it can and otherwise as before, without asking.

A team under fire on its bound goes on by rushes, one member at a time (0006 A4): the one with the longest way left
first, the next when the last lies prone again. A rush lasts 3–5 s from getting up to lying down and runs at 2.5 × walking
speed; the member picks where it ends from its own picture of the enemy (cover, concealment, height, and a view of an
enemy to cover the next rush). A team none of whose members can rush stops and reports `BoundImpossible`, and gets no
bound until one can. When every team has reported, the RJ looks again after `RetrySeconds` and then reports
`SquadCannotMoveReported` to its platoon leader, once.

### Firing positions (0005)
Members and teams in contact look for better firing positions (cover, concealment, height), and the RJ grants a team's
move on fire superiority.

## Layer 4: doctrine values

All are **provisional starting values** unless marked accepted. They are set once per simulation, not per squad or
order.

### `AdvanceRules` (0006)
| Name | Value | Meaning |
|---|---|---|
| `BoundMinAheadMeters` | 10 | A bound ends at least this far ahead of the front |
| `BoundMaxMeters` | 100 | ... and at most this far from the team |
| `InLineDepthMeters` | 10 | Teams this close in progress are in line |
| `ObjectiveRadiusMeters` | 30 | The objective is held when the whole squad is this near |
| `AssaultDistanceMeters` | 50 | No bound ends nearer a known enemy (unless striking) |
| `SearchGridMeters` | 4 | Spacing of the points looked at for a bound |
| `RetrySeconds` | 5 | With nowhere to bound, look again after this |
| `NearRouteFraction` | 0.5 | An enemy is near the route within this share of the remaining route... |
| `NearRouteMaxMeters` | 100 | ... but never farther (to be honed, 0006 Q8) |
| `OutOfContactSeconds` | 60 | A squad breaking contact is out of contact once no member has been in sight of an enemy, nor under fire, this long (0006 A2e, BC3) |
| `SameEnemyDegrees` | 45 | After a broken contact, an enemy seen within this angle of the bearing to the old enemy is taken for it (0006 A2e2, BC4b) |
| `ExposedShare` | 0.2 | A member's way to its bound's spot may be in a known enemy's sight for at most this share of the bound's progress (0006 A2g, EW1) |
| `ExposedWayWeightPerMeter` | 10 | A bound's score loses this per metre of a member's way over open ground in sight (EW3) |
| `OpenWayWeightPerMeter` | 3 | ... and this per metre of open ground out of sight (EW3) |
| `DetourMaxMeters` | 200 | With the platoon leader's leave, a concealed route may reach this far from the team's place (EW5) |
| `RushMinSeconds` | 3 | A rush of a bound under fire lasts at least this long, getting up and lying down included (0006 A4, BF2) |
| `RushMaxSeconds` | 5 | ... and at most this long |
| `RushSpeedFactor` | 2.5 | A rush runs at this times walking speed (BF2) |
| `BreakOffShare` | 1/3 | An attacking squad with this share out of action asks to break off (0029 BO1) |

### `ObservationRules` (0004 S5a1, accepted starting values)
| Name | Value | Meaning |
|---|---|---|
| `ConscriptSeconds` / `RegularSeconds` / `SpecialForcesSeconds` | 1.5 / 1.25 / 1.0 | Base spotting time |
| `ReferenceDistanceMeters` | 100 | Spotting time doubles at this distance |
| `FocusHalfAngleDegrees` | 15 | Focus cone |
| `FieldOfViewHalfAngleDegrees` | 90 | Field of view |
| `FieldOfViewFactor` | 3 | Outside the focus spotting takes this many times longer |
| `TrackStepMeters` | 2 | A followed enemy's known position updates after this move (ET1) |

### `SquadDoctrine` (0004)
| Name | Value | Meaning |
|---|---|---|
| `ExperiencedReactionSeconds` / `InexperiencedReactionSeconds` | 1 / 3 | Reaction time to a command or a sighting |
| `RelaySeconds` | 2 | A relayed report or command takes this long |
| `TakeoverSeconds` | 5 | A successor takes command after this |
| `IntervalMeters` | 10 | Distance between members |
| `VoiceRangeMeters` | 30 | A spoken report carries this far (a placeholder) |
| `TrackReportMeters` | 10 | A known enemy's move this large is reported (ET2) |
| `FrontMarginDegrees` | 10 | The squad's front reaches this far past the outermost enemies |
| `TeamShareWidening` | 0.5 | Each team's share of the front is widened by this fraction |
| `SectorWidthDegrees` | 90 | Observation sector width |
| `SuppressedDelayFactor` / `HeavilySuppressedDelayFactor` | 1.5 / 3 | A suppressed member is this much slower to react |
| Weak enemy | ≤ 3 fighters, no heavy MG | 0004 UF8 (in code, not a parameter yet) |

Others: `FiringPositionRules` (0005: search distances, cover and concealment weights, fire superiority),
`ContactDrillRules` (the drill under fire), `SuppressionRules` (0002/0003), `PermissionRules` (crossing a boundary),
`CoverFireRules` (0016: the machine gunner's cover fire during a bound and its two rates; off by default),
`AmmunitionSharingRules` (0029: who is short of rounds, how near a team mate must be, how long a lull is).

## Open questions

| Question | Where |
|---|---|
| May a team bound under fire, and does fire superiority decide it? | 0006 Q1 |
| 0005's team logic and a bound should follow one logic | 0006 Q2 |
| The assault: when to close in, when to stay on dominant ground | 0006 Q3 |
| How near is "near the route"? | 0006 Q8 |
| Is suppression too strong? (a withdrawal under fire took ~400 s for ~110 m; the squad's own bounds ~40 m in 20 min) | 0006 Q9 |
| Does the RJ break contact on its own (after casualties or long fire; against a strong enemy with no platoon)? | 0006 Q15 |

### Decided: contact or reconnaissance contact (0006 Q11, 2026-12-03)
The three conflicts the principle met were settled by the product owner:
1. **A strong enemy (AW5, AW7)** does not make an order quiet; only `Reconnoitre` does. The squad still holds and fires
   until the platoon-support and break-contact rules come (RC4).
2. **An enemy off the route on a transfer (AW15)** is destroyed on the move (AW15b): the squad bounds on to its
   destination, firing at it, unless the JJ decides otherwise.
3. **The watch of a squad that does not fire (S5b, ET5)** is given by direction, by team, without fire areas (RC3).

## Toward natural-language control

What the translation needs, and what is missing today:
- **A closed vocabulary.** Every behaviour an instruction can ask for must be an order, a standing rule or a value
  above. The LLM picks among them; it never writes rules. Anything it cannot map, it should say so rather than guess.
- **Per-order and per-squad values.** Today the doctrine values are one set for the whole simulation. "Don't get stuck in
  fights on the way" or "stay hidden" are per order: the contact policy, the near-route band, whether to strike a weak
  enemy, rules of engagement. These need to move onto the order (or a mission profile attached to it).
- **A contact policy** (contact / reconnaissance contact) as a standing rule of an order. Decided: today only
  `Reconnoitre` carries *reconnaissance*; the natural-language layer may later attach it to other orders.
- **The reaction to contact as a pre-mission setting** (developer, 2026-12-03, 0006 BC5). What a squad does when it
  is fired on or meets an enemy must be definable before the mission: a long-range reconnaissance patrol might break
  from any contact; a forward patrol of an infantry platoon or company might fight. Today there is one default (a
  reconnoitring squad strikes a weak enemy and breaks contact from a strong one); it is to become a per-order setting.
- **How to move in contact** as an order option (0006 A2f, CM3): bound to the destination, or break contact and move
  concealed ("get round to the flank unseen").
- **Watch assignments by direction** (main direction, enemy, forward, 360° and air) as vocabulary the user can name
  ("keep an eye on the river", "watch the sky").
- **Fire areas as an angle or a terrain area** (FA1).
- **Named thresholds** for what is now hard-coded: what counts as a weak enemy (UF8), when an enemy is a threat to the
  route.
- **Validation.** The translated parameters go through `Simulation.Issue` and the order validator like any order;
  impossible or conflicting values are rejected with a message the user can read.
- **Determinism (ADR 0005).** The LLM runs outside the simulation. Its output (orders and values) is recorded in the
  scenario or the event log, so a replay never calls it again.
- **Data rules (ADR 0008).** What a user types may go to a cloud LLM; no classified or personal data in it.
- **Examples to collect** (instruction → parameters), to test the translation against, such as:
  - "Recon the crossing, stay hidden" → `Reconnoitre(crossing)` (contact policy *reconnaissance*).
  - "Clear the wood, leave no one behind you" → `Attack`, contact policy *contact* (AW13 already finishes the enemy).
  - "Get to the farm, don't get stuck on the way" → `MoveTo`: strike only near the route (AW15), a narrow band; bound
    past the rest, firing (AW15b).
  - "Get to the farm, don't stop to fight" → `MoveTo` with the JJ's override of AW15b (not yet modelled).
