# 0024. Target scoring

**Status:** spec (tests written, not implemented); decided by the user 2026-12-17.

## Story
A soldier picks what to shoot at the way a soldier would: a close enemy before a far one, its own fire area first but
not only, fewer long shots as its rounds run low, and never a shot past a living team-mate on the line of fire. Today it
picks the nearest enemy, fires only inside its fire area, stops dead at a 20 % reserve, and holds fire with any own
fighter, alive or fallen, within 30° of the muzzle.

## Rule
For free fire, fire-area fire, return fire and machine-gun cover fire the soldier scores every enemy it may engage:

`score = hitChance × closeness × ammunition × friendlyFactor × sectorBonus`

It fires at the highest score if that reaches the firing threshold; otherwise it holds fire. Its own attackers still
come first, and a `FireAt` order still picks its own target.

| Factor | Value |
|---|---|
| hitChance | the shot's hit probability, as today |
| closeness | 50 m / max(distance, 5 m) |
| ammunition | rounds left / rounds carried (replaces the 20 % reserve) |
| sectorBonus | 3 inside the soldier's fire area, 1 outside it: an enemy outside can be shot |
| friendlyFactor | only living own soldiers in front count; 0 with one on the line of fire, rising to 1 at 2 m or more to its side; an enemy closer than 10 m is shot regardless |
| threshold | one tunable value; the tests pin behaviour, not the number |

## Decisions (2026-12-17)
1. The friendly rule above replaces the 30° fire sector for shots, `FireAt` orders included. Fallen team-mates never
   block.
2. The 20 % reserve is gone everywhere for fire without an order (return fire, free fire, fire-area fire, cover fire).
   The ammunition factor takes its place.
3. Enemies outside the assigned fire area can be shot, scored a third as high.
4. Kept for now: the 30° rule in the searches for cover, firing positions and a cover-fire place.

The tests imply a threshold between about 0.0014 (300 m, 10 % rounds: no shot) and 0.13 (20 m, 10 % rounds, outside
the fire area: shot).

## Tests
New, `TargetScoringTests.cs`:

| Test | Expected |
|---|---|
| `A_soldier_low_on_ammunition_still_fires_at_a_close_enemy_outside_its_fire_area` | 15 of 150 rounds, enemy 20 m off, outside the area → shot |
| `A_soldier_low_on_ammunition_does_not_fire_at_a_far_enemy` | 15 of 150 rounds, enemy 300 m off → no shot |
| `Of_two_enemies_at_the_same_distance_a_soldier_fires_first_at_the_one_in_its_fire_area` | 100 m each → the one inside first |
| `A_much_closer_enemy_outside_the_fire_area_beats_a_far_one_inside_it` | 20 m outside vs 300 m inside → the close one |
| `A_living_team_mate_just_in_front_on_the_line_of_fire_stops_a_shot_at_an_enemy_fifty_meters_away` | mate 1 m ahead on the line → no shot |
| `An_enemy_closer_than_ten_meters_is_shot_past_a_living_team_mate_on_the_line_of_fire` | same mate, enemy 8 m off → shot |
| `A_dead_team_mate_on_the_line_of_fire_does_not_stop_the_shot` | mate out of action on the line → shot |
| `A_living_team_mate_fifteen_degrees_off_the_line_at_fifty_meters_does_not_change_the_fire` | same shots as with nobody there |

Changed to the new rule: `FireSectorTests` (LF1–LF4), `KnownAttackerTests.A_fallen_team_mate_on_the_line_of_fire_does_not_stop_a_fire_at_order`,
`ContactDrillTests.DR15_return_fire_at_a_close_attacker_spends_the_last_rounds`,
`FireControlTests` (fire outside the fire area), `CoverFireTests.Cover_fire_keeps_no_fixed_reserve`.

Test kit: `Scenario.WithRoundsLeft` and `Scenario.WithFireArea` set a lone fighter's rounds and fire area.
