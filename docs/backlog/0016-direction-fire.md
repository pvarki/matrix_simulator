# 0016. Direction fire: suppressing an enemy the shooter cannot see

**Status:** draft for the product owner (2026-12-14). Nothing is decided or specified. Every rule and value here is
**[PROPOSAL]**; the questions at the end are the product owner's to answer. Source: the developer, watching
`./dev replay st3-hilltop`.

## Story
As a trainer watching a squad attack, I want its machine gunner to keep the enemy's heads down while a team bounds, even
when it cannot see the enemy fighters, by firing bursts at where it knows, last saw or was told they are. Then a bound
is covered as in the real drill, and I can see it in the replay.

## What was seen
In `st3-hilltop` a red squad attacks a blue squad that holds a wooded hilltop across a field (0013's demo, 0006 AW11):
1. While a red team bounds, red's machine gunner (kk) does not fire.
2. One red team bounds across the open field.

Item 2 is 0006 A2g (EW1–EW4, decided in PR 70, not yet specified) and is not part of this ticket. Item 1 is.

The event log (`main` at `cde4a5b`, seed 1) shows two causes for item 1. Red's teams bound at 2097 s (point), 2121.5 s
(command), 2154 s (support), 2269.5 s, 2304 s, 2430 s, 2595.5 s, 2609.5 s and 2960.5 s:
1. **It cannot see the enemy.** During the first two bounds red's kk knows of blue fighters (`j1` spotted at 2096 s,
   `rj` at 2121.5 s) but fires nothing. At 2160 s it sets off for a firing position (0005), which a member does when it
   cannot fire at an enemy it should.
2. **It empties its gun.** On its way to the firing position and there, it fires 80 bursts, 400 rounds, between
   2225.5 s and 2341 s, 70 of them snap bursts at blue's machine gunner. That leaves the 20 % reserve, which fire
   without an order never touches (0003). From 2341 s to the end, through the last four bounds, it fires nothing.
   Blue's machine gun also fires its 400 rounds.

Direction fire answers cause 1. Cause 2 is the gun's rate of fire. Direction fire would make it worse, so this ticket
takes it in as part D0.

## What exists (on `main`, 2026-12-14)
- **The machine gun fires only at what it can see.** In its fire area the kk fires snap bursts at a known enemy it has
  not spotted (0004 S5b), but only at one that is in range, with the fire sector clear, and in sight now
  (`FireSystem.Suppressible`, `CombatQueries.Sees`: seen, or by its muzzle flash). Riflemen fire only at enemies they
  have spotted. An enemy known only from a report, or seen once and now out of sight (deep in the forest, behind a
  crest, prone in a pit), gets no fire. 0004 calls fire at it "direction fire, a later ticket"; 0003 lists "ordered
  suppressive fire and area fire at a heard or last known position" among its later tickets.
- **Every shot has a target unit.** `ShotFired` names it. The hit roll and the pressure on the target use its true
  position; others near the rounds' path get pressure by their distance from it (0003 SU12).
- **The advance expects the others to cover.** 0006 AD2: while one team bounds, the others hold and fire "as they do
  today"; AD4: the machine gun supports while the point and command teams move. Against an enemy out of sight that
  support is nothing.
- **Fire areas stay as given.** A fire area is fixed when the command reaches a member and does not follow a squad
  that moves (0004 S5b, known limitation). After a few bounds the kk's area may no longer hold the enemy.
- **Ammunition.** The machine gun has 500 rounds, bursts of 5, a snap burst every second and an aimed one every 2 s.
  Fire without an order stops at the 20 % reserve (0003). At one burst a second the gun reaches its reserve in 80 s,
  whether a team is bounding or not.
- **Belief.** ADR 0019 decides fire at an unseen believed position as a concept: a decision picks it from a contact, and
  the engine resolves the rounds against the truth around that spot. When and how is its open question Q4; whether a
  heard shot makes a contact is Q3. Contacts with time and source come with 0015 B2 (PR 91), fired-upon contacts with
  an error with B3 (PR 93). Until then `Unit.KnownEnemies` holds a last known position with no age.
- **Fire superiority** (0005 FP9) counts the squad's rounds (`ShotFired.Rounds`). 0006 Q1 asks whether a team leader
  judges its bound by it, and suggests that the RJ "urges the others to fire harder" when it does not hold (part A4).

## Terms
| English | Finnish | Meaning here |
|---|---|---|
| direction fire | to confirm | bursts at a point, the believed position of an enemy the shooter does not see; 0003 calls it area fire |
| aim point | to confirm | the point direction fire is aimed at |
| suppressive fire | lamauttava tuli **[PROPOSAL]** | fire meant to keep the enemy down rather than to hit; aimed, snap and direction fire can all be suppressive |

## Model **[PROPOSAL]**
A point that needs a decision names its question below (Q*n*).
- **M1 The aim point** is where the shooter believes the enemy is: the contact's position (before 0015 B2, its
  `KnownEnemies` position). Only an enemy the shooter knows of but does not see; one it sees gets aimed or snap fire as
  today. A position not refreshed for `MaxAimAgeSeconds` is not fired at; after 0015 B3, neither is one whose radius is
  over `MaxAimRadiusMeters`. (Q1, Q4)
- **M2 Who:** the machine gunner first, at enemies in its fire area (0004 S5b). Riflemen later. (Q2, Q10)
- **M3 When, without an order:** while another team of its squad bounds (0006 AD2), from the time the bound command
  reaches that team until the team is ready to fire. Not while the squad only holds, so the gun keeps its rounds for
  the bounds. With an order: part D3. (Q3)
- **M4 The gun keeps rounds for the bounds (part D0).** Without an order the machine gun fires every kind of burst
  (aimed, snap, direction) at one of two rates: a burst every `CoverSecondsPerBurst` while another team of its squad
  bounds, otherwise one every `SustainedSecondsPerBurst`. 0003's reserve stands, and so do the drill's first snap
  shots. Direction fire comes only during a bound (M3), so it always has the cover rate. (Q5)
- **M5 Line of fire:** the terrain must not hide the aim point from the shooter (a crouching fighter's height above
  the ground there); forest does not stop the fire but weakens its effect by its transmission, as for any round. 0003's
  fire sector rule (LF) stands: no burst into a sector with own troops in it, the bounding team included. (Q7, Q8)
- **M6 The effect is resolved against the truth.** The burst is treated as snap fire at a fighter standing at the aim
  point. A unit there gets the target's pressure; every other unit, enemy or own, gets the bystander pressure of SU12 at
  its distance from the aim point. A unit within `AreaHitRadiusMeters` of the aim point may be hit, with the snap hit
  chance times `AreaHitFactor`. An enemy that has moved away gets almost nothing: the rounds are wasted. (Q6)
- **M7 It gives the shooter away** as any burst does: the muzzle flash and the sound (0002, 0004 S5a2).
- **M8 It counts for fire superiority** (0005 FP9). (Q9)
- **M9 Hold fire wins.** A fighter holding fire, one under a squad cease fire and a quiet squad (0006 A2d RC2) fire no
  direction fire.

Notes for the developers (not for the product owner):
- **Event log:** a new event, `DirectionFired(time, shooter, aimPoint, rounds, enemyId)` **[PROPOSAL: name]**. A new
  type needs no version bump (ADR 0014, rule 2), and `ShotFired` keeps its meaning (a shot at a unit). Hits are logged
  as for any fire. The golden log gets a line.
- **Tick order:** in `FireSystem` (ADR 0013, row 10), which then also reads the squad's advance. A bound command is
  delivered in `SquadSystem` (row 11), so the cover starts one tick after it reaches the team. Row 10 of the table is
  updated.
- **Random:** the hit roll uses the shooter's `Fire` stream (ADR 0018). No new purpose: the pressure needs no draw.
- **Belief:** choosing direction fire is a decision on belief (ADR 0019). When 0015 B5 moves target choice behind
  `IAgentView`, this choice goes with it.
- **Client:** the replay draws a direction burst as a line to the aim point, styled apart from aimed fire.

## Parts **[PROPOSAL]**
Each part is its own spec, review and implement cycle.

| Part | Content |
|---|---|
| **D0** | The machine gun keeps rounds for the bounds: a sustained rate, and the cover rate during a bound (M4). Needs no direction fire, so it can come first, or be a ticket of its own |
| **D1** | The machine gun covers a bound with direction fire (M1–M3, M5–M9), the event, the replay line |
| **D2** | Riflemen of the teams that hold also fire direction fire during a bound (only if Q2 says so) |
| **D3** | Ordered direction fire: an order to fire at a point, to a fighter or through the squad leader; the RJ's "fire harder" of 0006 A4 (Q1 there) |
| **D4** | Fire at a heard position, once ADR 0019 Q3 is decided |
| **D5** | `st3-hilltop`: red's machine gun covers its bounds, seen in Godot |

## Acceptance criteria for D0 and D1 (scenario-test candidates, draft)
A synthetic layout **[PROPOSAL]**: a blue squad advances on an objective; red fighters hold fire, prone in a forest block
about 200 m away across a field. Blue's kk knows of a red fighter it cannot see (reported by a squad mate, or seen once
and lost). Weapons never hit unless a test says so.

| # | Test | Checks |
|---|---|---|
| DR1 | `Machine_gunner_fires_at_the_sustained_rate_while_no_team_bounds` | the squad holds and the kk sees red: one burst every `SustainedSecondsPerBurst` |
| DR2 | `Machine_gunner_fires_at_the_cover_rate_while_a_team_bounds` | the point team bounds: one burst every `CoverSecondsPerBurst`, back to the sustained rate once the team is ready to fire |
| DR3 | `Machine_gunner_still_has_rounds_for_the_third_bound` | a fight with three bounds: the kk still fires during the third (in `st3-hilltop` it had nothing left for the last four) |
| DF1 | `Machine_gunner_fires_toward_a_known_enemy_out_of_sight_while_a_team_bounds` | the point team bounds; the kk logs `DirectionFired` at red's known position, a burst every `CoverSecondsPerBurst`, until the point team is ready to fire |
| DF2 | `Machine_gunner_keeps_its_rounds_while_no_team_bounds` | the squad holds; red known but out of sight; no `DirectionFired` |
| DF3 | `An_enemy_at_the_aim_point_is_suppressed` | red at its known position becomes suppressed |
| DF4 | `Fire_at_a_stale_position_suppresses_nobody` | red crawled 60 m away after it was last seen; the kk fires at the old spot; red does not become suppressed |
| DF5 | `Direction_fire_rarely_hits` | over 10 seeds a red at the aim point is hit far less often than by snap fire at the same range; one outside `AreaHitRadiusMeters` never |
| DF6 | `No_direction_fire_into_own_troops` | the bounding team crosses the kk's line to the aim point: no burst while it is in the fire sector; fire goes on after |
| DF7 | `No_direction_fire_at_a_point_behind_a_crest` | red's known position lies beyond a ridge the kk cannot see over: no fire |
| DF8 | `A_machine_gunner_that_sees_its_enemy_fires_snap_bursts_as_before` | the kk sees red without having spotted it: `ShotFired` at red, no `DirectionFired` (0004 S5b's test passes unchanged) |
| DF9 | `Direction_fire_stops_at_the_reserve` | at 20 % rounds left the kk stops |
| DF10 | `Direction_fire_gives_the_gunner_away` | red hears it (`ShotHeard`); the kk's muzzle flashes |
| DF11 | `A_squad_holding_fire_fires_no_direction_fire` | hold fire, a squad cease fire, a quiet squad: no `DirectionFired` |
| DF12 | `Direction_fire_counts_for_fire_superiority` | its rounds count in 0005's 10 s window (if Q9 says so) |
| DF13 | event log round trip | `DirectionFired` writes and reads back; the golden log has a line; an older log still reads |

## Questions for the product owner
Each has a proposed answer to agree to or change.
1. **What may be fired at?** A position the shooter was told of, last saw, was fired on from, or heard? *Proposal:* all
   but heard; heard positions wait for ADR 0019 Q3 (part D4).
2. **Who fires?** *Proposal:* the machine gunner in D1. Riflemen (D2) only if wanted: with 150 rounds they have little
   to spare.
3. **When, without an order?** (a) whenever its fire area holds a known enemy out of sight; (b) only while another team
   bounds; (c) only on an order. *Proposal:* (b), and (c) in D3; (a) would empty the gun in minutes. Is direction fire
   the "fire harder" that 0006 Q1 has the RJ urge, or a separate thing?
4. **How old may the position be?** *Proposal:* refreshed within the last 120 s; after 0015 B3 also a radius under 30 m.
5. **Rate and rounds.** In `st3-hilltop` red's gun fired its 400 rounds in under two minutes and then had nothing for
   the last four bounds. Should the gun fire slower while no team bounds, and faster while one does? May cover for a
   bound use the reserve? *Proposal:* yes to two rates: 6 s per burst while the squad holds, 3 s during a bound (today
   1 s snap, 2 s aimed); the 20 % reserve stands. At 3 s the gun reaches its reserve after 4 minutes of cover. Is this
   part of this ticket (D0) or a ticket of its own?
6. **What does it do?** *Proposal:* mostly suppression, with rare hits near the aim point (M6).
7. **Line of fire.** May the gun fire at a point the terrain hides from it, over a crest? Through forest? *Proposal:* not
   over terrain that hides the point; through forest yes, weakened.
8. **Own troops in front.** A bound often crosses the gun's line. 0003's 30° rule then stops the gun just when the
   bound passes in front. *Proposal:* keep the rule for now (safety first); the gun placing itself on a flank is a later
   matter (0006 CL2 puts the support team on the right).
9. **Fire superiority.** Do direction-fire rounds count (0005 FP9)? *Proposal:* yes.
10. **The fire area after bounds.** The kk's fire area is fixed when given and may miss the enemy after a few bounds.
    Should direction fire be limited to the fire area, or to the whole front, or should the RJ distribute fire again
    after each bound? *Proposal:* the fire area, as M2, and a redistribution after each bound as its own question for
    0006 A4.
11. **Order of work.** Start D1 on today's `KnownEnemies`, or after 0015 B2 (PR 91) gives contacts with a time?
    *Proposal:* after B2, so that the age limit (Q4) has something to read.
12. **The Finnish terms** for direction fire and the aim point.

## Values **[PROPOSAL]**
| Value | Start | Used by |
|---|---|---|
| `CoverSecondsPerBurst` | 3 s | M4, Q5: the machine gun's rate while another team bounds |
| `SustainedSecondsPerBurst` | 6 s | M4, Q5: its rate otherwise, without an order |
| `MaxAimAgeSeconds` | 120 s | M1, Q4 |
| `MaxAimRadiusMeters` | 30 m | M1, after 0015 B3 |
| `AreaHitRadiusMeters` | 5 m | M6 |
| `AreaHitFactor` | 0.1 | M6, times the snap hit chance |

## Out of scope
- Bounds across open ground: 0006 A2g, EW1–EW4 (PR 70).
- Whether a team may bound at all under fire: 0006 A4, Q1 and Q2.
- A fire area given as a piece of terrain between landmarks: 0006 FA1.
- Fire areas kept while the squad moves, and fire command acknowledgements: 0004 S5b's follow-ups.
- Indirect fire (mortars, artillery).

## Risks
- Seeded results change in every advance where a machine gunner knows of an enemy it cannot see. Each changed test is
  listed in the pull request and reviewed (golden rule 5).
- Direction fire empties the gun sooner. D0's rates and M3 (only during bounds) are meant to keep that in check; the
  reserve keeps 100 rounds. D0 also changes the machine gun's fire in every existing fight, so the demos change.
- Own troops near the aim point get its pressure too (M6), for example at assault distance; LF keeps most of it away.

## Done when
- [ ] The product owner has answered the questions, and this ticket records the answers.
- [ ] D0's and D1's acceptance criteria are covered by tests a person reviewed before implementation; `./dev check`
      passes.
- [ ] ADR 0013's row 10 is updated; ADR 0019 Q4 is answered or points here.
- [ ] The `st3-hilltop` replay shows red's machine gun covering a bound.
