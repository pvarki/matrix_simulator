# 0016. Direction fire: suppressing an enemy the shooter cannot see

**Status:** parts D0 and D1 decided by the developer (2026-12-14), specified in tests, reviewed and implemented. The
open questions at the end are the product owner's. Source: the developer, watching `./dev replay st3-hilltop`.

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
| direction fire | to confirm | a burst at a point, not at a unit; 0003 calls it area fire |
| cover fire | to confirm | the machine gunner's direction fire while another team of its squad bounds |
| cover zone | to confirm | the strip across the enemy that the cover fire walks over |
| aim point | to confirm | the point one direction burst is aimed at |

## Decisions (developer, 2026-12-14)
Parts D0 and D1 are built now. The PO may change any of this; the values are starting values.
1. **The zone is fitted to the known enemies** (CF3). It takes in the known enemies near the enemy closest to both the
   bounding team and the gunner, plus a margin. A hook from the gunner's right is covered at the enemy's right edge.
2. **Return fire first** (CF2). The gunner's own attacker and its contact drill go before the cover fire, as today.
3. **Two rates** (CF8): a burst every 2 s while another team bounds, every 5 s otherwise. The 20 % reserve stands. The
   drill's first snap shots and fire on an order keep the weapon's own rate.
4. **The squad leader commands the zone** (CF4). With each bound the RJ gives the gunner a cover command, delivered
   with the usual delays (0004 S1). Until it arrives the gunner works out the zone from its own knowledge.
5. **No age limit yet** on known positions. It comes with the contacts of 0015 B2 (PR 91).
6. **Shift fire, then step aside** (CF5). When own troops block the zone, fire shifts to the rest of the enemy group.
   When they block the whole group, the gunner steps aside if a place there lets it fire at the group, and its team
   bounds next, unless that place lets it fire better than any place ahead. Simple tests need not pin down the place.
7. **Aimed bursts** (CF11). With an enemy in sight in the strip it covers, half of the gunner's bursts are aimed at it.
8. **Fire behind low cover** (CF6). Cover fire suppresses a fighter behind a low bank. The same for fire at a unit
   (0003 SU12, which now needs a clear sight line to each bystander) is a ticket of its own.

## Model
- **CF1 When.** While another team of the squad bounds: from the tick the RJ orders the bound until that team is ready
  to fire (0006 AD2). Not for the gunner's own team's bound, and not while the squad only holds. During a bound the
  cover fire takes the place of the gunner's free fire (fire without an order at enemies it sees, 0004 S5b).
- **CF2 What comes first.** An order (`FireAt`), then the contact drill and return fire at its own attacker, then hold
  fire and the reserve, then the cover fire.
- **CF3 The zone.** The anchor is the known enemy with the smallest sum of its distance to the nearest member of the
  bounding team and its distance to the gunner. The zone is a strip across the line from the gunner to the anchor, at
  the anchor. It takes in the known enemies within 25 m of the anchor and reaches 5 m beyond the outermost on each side,
  so a lone enemy gets 10 m. The strip is cut into equal parts of at most 5 m; the aim points are their middles. The
  gunner walks its bursts across them from the end nearer the bounding team, and starts again from that end.
- **CF3b The rest of the group.** The known enemies beyond the zone's far end, linked to its enemies by steps of at most
  25 m. Their strip lies along the zone's, from 5 m short of the nearest to 5 m beyond the farthest, cut the same way,
  starting at the end nearer the zone. The gunner works it out from what it knows when it fires, along the zone it
  walks (its own or the commanded one). Enemies beyond the zone's near
  end are left out: that side is where own troops are.
- **CF4 The command.** At the bound's tick the RJ logs `CoverBound <gunner> <team> (<x>, <y>) (<x>, <y>)` (the zone's
  ends, the end nearer the team first), worked out from its own knowledge and the gunner's position. The gunner acts
  on it from the tick it is due (`CommandReceived`), before it fires in that tick, and starts from the first aim point.
  Before that it covers the zone it works out from its own knowledge, once, when the bound begins. Each machine gunner
  not in the bounding team gets its own.
- **CF5 Line of fire.** A burst goes only to an aim point the terrain does not hide from the gunner, at a crouching
  fighter's eye height above the ground there, and in range. 0003's fire sector rule (LF) stands: no burst into a
  sector with own troops in it. An aim point that fails is skipped. When own troops block every aim point of the zone
  that the terrain leaves open, the gunner walks the rest of the group instead (CF3b). A zone the terrain hides
  entirely is not shifted.
- **CF5b Stepping aside.** When own troops block the whole group (zone and rest), the gunner looks once for the nearest
  place up to 10 m to either side, in steps of 1 m across its line of fire to the zone's middle, from which at least
  one aim point is clear (for a crouching fighter there) and which it can reach as a bound's spot: no cliff, slope too
  steep, unpermitted hard boundary or edge of the advance's corridor on the way (review of PR #99). The side away from
  the bounding team comes first. It moves there and fires from there. Whether or not it found one, its team bounds next,
  unless more aim points are clear from that place than from its spot in its team's next bound. It does not step aside
  for terrain that hides the zone. Coming level comes first (0006 A2g; developer, 2026-12-16): when a team comes level
  after the bound, as one blocked by a fighter outside the squad does (CL4), the turns then go on as A2g says.
- **CF6 The effect, against the truth.** The rounds fly to the aim point. Every enemy within the pressure cutoff of the
  aim point gets 0003's bystander pressure at `√(m² + b²)`: `m` is the snap miss distance at that range, `b` its
  distance from the aim point. Forest on the way to the aim point weakens it by its transmission. Unlike fire at a unit,
  an enemy that the terrain hides from the gunner still gets this pressure: rounds aimed at the ground just in front of
  it crack over it. An enemy within 5 m of the aim point that the gunner can see may be hit, with the snap hit chance
  times 0.1. Own rounds have no effect (decision of 2026-11-17).
- **CF7 It gives the gunner away** as any burst does: muzzle flash, and heard (`ShotHeard`). It uses rounds like any
  burst and never dips into the reserve.
- **CF8 Rates (part D0).** Without an order a squad's machine gunner fires a burst at most every 2 s while another team
  bounds, at most every 5 s otherwise, whatever the kind of burst. The drill's snap shots and fire on an order keep the
  weapon's rate. Riflemen are not changed.
- **CF9 Event.** `DirectionFired(time, agent, aimPoint, rounds)`. A new type, so no version bump (ADR 0014). Hits are
  logged as for any fire.
- **CF10 Client.** The replay draws a direction burst as a line to its aim point, styled apart from fire at a unit.
- **CF11 Aimed bursts.** With an enemy in sight in the strip it covers (the zone, or the rest after a shift: within the
  5 m margin of the strip) that it can fire at, every other burst is an aimed burst (`ShotFired`, aimed) at that enemy,
  starting with a direction burst. Of several, the one nearest the strip's end nearer the bounding team. An aimed burst does not
  move the walk on. With nobody in sight, every burst is direction fire.

Notes for the developers:
- Cover fire is chosen in `FireSystem` (ADR 0013 row 10), which then also reads the squad's advance and the gunner's
  cover command. The command is delivered in `SquadSystem` (row 11); `FireSystem` takes a command due in the same tick
  first, so the gunner fires at the commanded zone from the tick it is due. The bound's
  turn (CF5b) is decided in `SquadAdvanceSystem` (row 12), which then reads whether the gunner could cover. The rows of
  the table are updated.
- The hit roll uses the shooter's `Fire` stream (ADR 0018); the pressure needs no draw.
- Choosing the zone is a decision on belief (ADR 0019); it moves behind `IAgentView` with 0015 B5.
- The rules live in `SquadDoctrine.CoverFire`. Off (`null`) by default in this part, so existing fights and demos do not
  change; turning it on for the demos and `st3-hilltop` is D5.

## Parts
| Part | Content |
|---|---|
| **D0** | The gunner's two rates (CF8). Now |
| **D1** | Cover fire: zone, command, shift and stepping aside, aimed bursts, effect, event, replay line (CF1–CF7, CF9–CF11). Now |
| D2 | Riflemen of the holding teams also give cover fire (only if wanted) |
| D3 | Ordered direction fire at a point; the RJ's "fire harder" of 0006 A4 |
| D4 | Fire at a heard position, once ADR 0019 Q3 is decided |
| D5 | Cover fire on in the demos; `st3-hilltop` shows red's gun covering its bounds |
| D6 | Stepping aside in harder places: a fuller search, and terrain as well as own troops |

## Acceptance criteria (spec tests)
| Test | Covers |
|---|---|
| `CoverZoneTests` (10 tests, pure geometry) | CF3, CF3b: hook right and left, reach and margin, lone enemy, aim points and their order, oblique line of fire, no enemy, the rest of the group |
| `During_a_bound_the_machine_gunner_fires_direction_bursts_across_the_cover_zone` | CF1, CF3 |
| `With_an_enemy_in_sight_in_the_zone_every_other_burst_is_aimed_at_it` | CF11 |
| `The_machine_gunner_fires_no_direction_fire_while_no_team_bounds` | CF1 |
| `With_a_bound_the_squad_leader_commands_the_machine_gunner_to_cover_it` | CF4 |
| `The_commanded_zone_lies_around_the_enemy_nearest_the_bounding_team_and_the_gunner` | CF3, CF4 |
| `Once_the_command_arrives_the_machine_gunner_walks_its_bursts_across_the_commanded_zone` | CF3, CF4 |
| `Before_the_command_arrives_the_machine_gunner_covers_the_zone_it_works_out_itself` | CF4 |
| `No_cover_command_comes_with_the_machine_gunners_own_teams_bound` | CF1, CF4 |
| `Direction_fire_suppresses_a_hidden_enemy_near_its_aim_point_and_nobody_farther_off` | CF6, CF11 (none aimed) |
| `The_machine_gunner_returns_fire_at_its_own_attacker_before_covering_the_bound` | CF2 |
| `With_no_place_nearby_clear_of_own_troops_the_machine_gunner_holds_its_fire_and_its_team_comes_level` | CF5, CF5b (LF at 30°) |
| `When_own_troops_block_the_zone_the_machine_gunner_shifts_its_fire_to_the_rest_of_the_group` | CF3b, CF5 |
| `When_own_troops_block_the_whole_group_the_machine_gunner_steps_aside_and_its_team_comes_level` | CF5b |
| `When_the_bounding_team_blocks_the_whole_group_the_machine_gunner_steps_aside_and_its_team_bounds_next` | CF5b |
| `CoverFireSideStepTests` (2): no step aside across a cliff; with a cliff on one side, to the other | CF5b |
| `CoverFireEffectTests` (5): a burst may hit an enemy in sight and puts one near it under fire, forest weakens it; none out of range; none after a cease fire | CF1, CF5, CF6 |
| `No_direction_fire_at_a_zone_the_terrain_hides_from_the_machine_gunner` | CF5 |
| `Cover_fire_at_a_far_zone_stops_before_the_last_rounds` | CF7 (0024: was `Cover_fire_keeps_the_reserve`, then `Cover_fire_keeps_no_fixed_reserve`) |
| `Direction_fire_is_heard_like_any_burst` | CF7 |
| `A_squad_holding_fire_gives_no_cover_fire` | CF2 |
| `CoverFireRateTests` (4 tests) | CF8: 5 s while holding, 2 s in a bound, ordered fire and riflemen unchanged |
| Golden event log line | CF9 |

The scenario tests narrow LF to 10° so that the bounding team does not hide the cover fire; LF itself is tested at 30°.
The case where the place aside is better than any place ahead (the turns go on) has no test yet.

## Open questions (for the PO)
1. **Own troops in front.** LF stays at 30°; CF3b and CF5b soften it. Is 30° right?
2. **Fire superiority** (0005 FP9) and the end of a run (`RunEnd`) count only `ShotFired`. Should direction fire count?
3. **Age of a position**: how old may a known position be (after 0015 B2)? Proposal: 120 s.
4. **Riflemen** (D2), **ordered direction fire** (D3), **heard positions** (D4): wanted, and when?
5. **Finnish terms** for direction fire, cover fire, the zone and the aim point.
6. **No cover fire to give** (review of PR #99; left for later by the developer, 2026-12-15). During a bound cover fire
   takes the place of free fire (CF1). When the gunner cannot give it (the terrain hides the whole zone, CF5, or own
   troops block it and no place aside is found, CF5b), it now fires nothing for the rest of the bound, also not at an
   enemy it sees outside the zone. The alternative: free fire at an enemy it sees until it can cover again.

## Values
| Value | Start | Used by |
|---|---|---|
| `CoverSecondsPerBurst` | 2 s | CF8 |
| `SustainedSecondsPerBurst` | 5 s | CF8 |
| `ZoneReachMeters` | 25 m | CF3 |
| `ZoneMarginMeters` | 5 m | CF3 |
| `BurstSpacingMeters` | 5 m | CF3 |
| `HitRadiusMeters` | 5 m | CF6 |
| `HitFactor` | 0.1 | CF6, times the snap hit chance |
| `AimedShare` | 0.5 | CF11 |
| `SidestepMeters` | 10 m | CF5b |

## Out of scope
- Bounds across open ground: 0006 A2g (PR 70).
- Whether a team may bound at all under fire: 0006 A4.
- Fire areas kept while the squad moves: 0004 S5b's follow-ups.
- The gunner moving to a flank to cover better (0006 CL2), beyond the short step aside of CF5b.
- Fire at a unit suppressing behind low cover (0003 SU12): a ticket of its own.
- Indirect fire.

## Risks
- 0015 B2 and B3 (PRs 91, 93) change `KnownEnemies` into contacts; `FireSystem` will conflict with them.
- With cover fire on (D5), seeded results change in every advance with a machine gunner. Each changed test is listed in
  that pull request.

## Done when
- [ ] D0's and D1's tests were reviewed by a person before implementation, and pass; `./dev check` passes.
- [ ] ADR 0013 rows 10 and 11 are updated; ADR 0019 Q4 points here.
- [ ] The replay draws direction bursts.
