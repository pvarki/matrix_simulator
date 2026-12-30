# 0024. Target scoring

**Status:** D1–D4 implemented; two tests open (see Open).
Decided by the user 2026-12-17.

## Story
A soldier picks what to shoot at the way a soldier would: a close enemy before a far one, its own fire area first but
not only, fewer long shots as its rounds run low, and never a shot past a living team-mate on the line of fire. Today it
picks the nearest enemy, fires only inside its fire area, stops dead at a 20 % reserve, and holds fire with any own
fighter, alive or fallen, within 30° of the muzzle.

## Rule
For free fire, fire-area fire, return fire (the drill's snap shots included) and machine-gun cover fire (aimed and
direction bursts) the soldier scores every enemy it may engage:

`score = hitChance × closeness × ammunition × friendlyFactor × sectorBonus`

It fires at the highest score if that reaches the firing threshold; otherwise it holds fire. Return fire and cover fire
use a bar a tenth as high. Its own attackers come first if one clears that bar, and a `FireAt` order still picks its own
target (not scored; it fires whenever the friendly factor is above 0).

| Factor | Value |
|---|---|
| hitChance | the shot's hit probability, as today |
| closeness | 50 m / max(distance, 5 m) |
| ammunition | (rounds left / rounds carried)³; 1 for an enemy within 25 m (replaces the 20 % reserve) |
| sectorBonus | 3 inside the soldier's fire area, 1 outside it: an enemy outside can be shot |
| friendlyFactor | only living own soldiers in front count; 0 with one less than 1 m to the side of the line of fire, rising linearly from 0 at 1 m to 1 at 2 m; an enemy closer than 10 m is shot regardless |
| threshold | 0.008 (`TargetScoringRules.Threshold`) |
| return-fire and cover-fire bar | about a tenth of the threshold |

## Decisions (2026-12-17)
1. The friendly rule above replaces the 30° fire sector for shots, `FireAt` orders included. Fallen team-mates never
   block.
2. The 20 % reserve is gone everywhere for fire without an order (return fire, free fire, fire-area fire, cover fire).
   The ammunition factor takes its place.
3. Enemies outside the assigned fire area can be shot, scored a third as high.
4. Kept for now: the 30° rule in the searches for cover, firing positions and a cover-fire place.

## Follow-up decisions (2026-12-17)
These replace the decisions above where they differ.

- **D1** The ammunition factor is (rounds left / rounds carried)³. An enemy within 25 m ignores it: it is shot down to
  the last round. No hard reserve anywhere.
- **D2** Return fire (the drill's snap shots and returning fire, `ReturnFireOverridesFireAt`) and machine-gun cover fire
  (aimed and direction bursts) are scored the same way, against a bar about a tenth of the threshold. With rounds to
  spare a far attacker still gets snap shots; the last rounds are kept for close enemies. Attackers come first if any
  clears that bar.
- **D3** The friendly factor is the same for all fire, `FireAt` orders, return fire and cover-fire shots included: a
  living own fighter in front less than 1 m to the side of the line of fire blocks the shot; from 1 m to 2 m the factor
  rises linearly from 0 to 1. Dead fighters never count. An enemy closer than 10 m is shot regardless. Scored fire
  multiplies the factor in; a `FireAt` order fires whenever it is above 0. The searches for cover, firing positions and
  a cover-fire place, and cover fire's check of its aim points for own troops, keep the 30° rule.
- **D4** The FireControl test's timing and FP2's layout are rewritten to test the same intent under the new rules.

What the numbers mean for a rifle (150 rounds, standing target, threshold 0.008): with all its rounds it fires out to
about 400 m; with half of them (factor 1/8) out to about 200 m, so not at 300 m; with a tenth (1/1000) only at an enemy
within 25 m. Return fire at the tenth bar: an attacker 500 m off with all rounds is answered; one 300 m off with a tenth
of the rounds is not. A machine gun (30 rounds) covering a zone about 245 m off stops with 5–10 rounds left.

## Follow-up decisions (2026-12-20)
- **D5** *Replaced by [0029](0029-fire-and-ammunition-in-a-defence.md) part 1, except for cover fire.*
  Fire slows after the opening of a contact. For 10 s after a soldier first sees an enemy it fires at its weapon's
  rate; after that its time between shots is five times as long (a fifth of the rate). An enemy within 25 m is still
  fired at at the full rate. A soldier that has seen no enemy for 5 minutes gets a new 10 s of full fire. Cover fire
  slows too (its distance is to the aim point). Why: soldiers spent 80 % of their rounds in the first 4 minutes, at
  150–240 m, where little hits. In `st3-dug-in` it is now 23 %.
- **D6** `AgentPlaced` carries the rounds a fighter has when placed (an optional `rounds` field, ADR 0014 rule 2), and
  the replay shows each fighter's share of rounds left under its name.

## Implementation
The numbers live in `Doctrine.Targeting` (`TargetScoringRules`). Choices the rule left open:

- **Hit chance** is an aimed shot's chance relative to a point-blank shot (the weapon's chance at 0 m is left out), and
  without the forest on the sight line. Without that, a weapon a test makes never hit scores 0 and never fires, and
  `EngagementTests.R5` (a muzzle flash seen through 90 m of forest) could not fire under any threshold the tests allow.
- **Threshold 0.008, return-fire bar 0.0008** (`ReturnFireShare` 0.1), kept after D1–D2. For a rifle (150 rounds,
  standing target) the tests put the threshold above 0.0028 (300 m, half the rounds: 0.135 × 50/300 × 1/8) and below
  0.011 (`FireFightBudgetTests`: two lines 375 m apart must engage), and the bar above 0.00002 (an attacker 300 m off,
  a tenth of the rounds) and below 0.0036 (an attacker 500 m off, all rounds). 0.008 and 0.0008 sit well inside both.
- **Attackers and `FireAt`** are not scored: the nearest attacker is answered down to the last round. Scoring them broke
  the drill's snap shots at an attacker 500 m off (DR1, M4, X3, SU14). Both fire only with the friendly factor at 1.
  *Replaced by D2 and D3:* attackers are scored against the tenth bar; `FireAt` fires with the factor above 0.
- **Cover-fire direction bursts** are not scored either; they just lost the reserve. *Replaced by D2.*
- **Return fire** scores the attackers it may engage against the bar; if none clears it, the drill's snap shots are
  skipped and returning fire falls back to free fire. Direction bursts are scored as a shot at a crouching fighter at
  the aim point, in the open; aimed bursts score the enemy in the strip.
- **Can a member fire where it stands** (the firing-position check and the team leader's count of who is firing) uses
  the friendly factor too (above 0), like free fire. The search for a firing position keeps the 30° rule.

## Open
Nothing. The two tests that failed after D1–D4 were rewritten for the same intent (approved 2026-12-20):

- `TargetScoringFollowUpTests...blocks_the_shot(ReturnFire)`: the friend blocks the shot, so the drill walks blue to a
  clear firing position and it fires from there. The test now checks that every shot blue fires is fired with the
  friend at least 1 m off its line of fire.
- `FireControlEdgeCaseTests.A_team_with_everyone_out_of_action_gets_no_share_of_the_front`: the squad now closes to
  about 40 m of red-right, so from j2 at the team's flank red-right lies just outside the team's share. The share is
  the team's, so the test measures it from the team leader rj.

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

New for the follow-up, `TargetScoringFollowUpTests.cs` (rifle, blue alone, reds holding fire unless they attack):

| Test | Expected |
|---|---|
| `A_soldier_with_all_its_rounds_fires_at_an_enemy_three_hundred_meters_away` | 150 of 150 rounds, 300 m → shot |
| `A_soldier_with_half_its_rounds_does_not_fire_at_an_enemy_three_hundred_meters_away` | 75 of 150, 300 m → no shot (D1) |
| `An_enemy_within_twenty_five_meters_is_shot_down_to_the_last_round` | 3 of 150, 20 m → all 3 fired (D1) |
| `Beyond_twenty_five_meters_a_soldier_keeps_its_last_rounds` | 3 of 150, 30 m → no shot (D1) |
| `With_its_rounds_to_spare_a_soldier_answers_an_attacker_five_hundred_meters_away` | full rounds, attacker 500 m → answered (D2) |
| `Low_on_rounds_a_soldier_does_not_answer_an_attacker_three_hundred_meters_away` | 15 of 150, attacker 300 m → no shot (D2) |
| `Low_on_rounds_a_soldier_answers_an_attacker_twenty_meters_away` | 15 of 150, attacker 20 m → answered (D2) |
| `Low_on_rounds_a_soldier_fires_at_a_close_enemy_rather_than_at_a_far_attacker_it_does_not_answer` | 15 of 150, attacker 300 m, free enemy 20 m → the free one, never the attacker (D2) |
| `A_living_friend_half_a_meter_off_the_line_twenty_meters_in_front_blocks_the_shot` | free fire, `FireAt`, return fire → no shot (D3) |
| `A_living_friend_one_and_a_half_meters_off_the_line_twenty_meters_in_front_lets_the_shot_go` | free fire, `FireAt`, return fire → shot (D3) |
| `An_enemy_eight_meters_away_is_shot_past_a_living_friend_on_the_line` | friend 4 m out on the line; free fire and `FireAt` → shot (D3) |

Changed for the follow-up: `FireSectorTests.LF4_the_shooter_fires_once_the_friend_is_one_meter_off_the_line` (the friend
crawls off; the first shot comes before it is 2 m off), `CoverFireTests.Cover_fire_at_a_far_zone_stops_before_the_last_rounds`
(was `Cover_fire_keeps_no_fixed_reserve`: kk, 30 rounds, zone about 245 m off, keeps some rounds), the FireControl test and
FP2 (D4, see Open), and DR15's comment (20 m is within 25 m).

Changed to the first rule: `FireSectorTests` (LF1–LF4), `KnownAttackerTests.A_fallen_team_mate_on_the_line_of_fire_does_not_stop_a_fire_at_order`,
`ContactDrillTests.DR15_return_fire_at_a_close_attacker_spends_the_last_rounds`,
`FireControlTests` (fire outside the fire area), `CoverFireTests.Cover_fire_keeps_no_fixed_reserve`.
Checked and kept as they are: `TargetScoringTests`, LF1–LF3, `KnownAttackerTests`, the other `FireControlTests`.

Test kit: `Scenario.WithRoundsLeft` and `Scenario.WithFireArea` set a lone fighter's rounds and fire area.

New for D5, `FireRateAfterContactTests.cs` (rifle that never hits, red 150 m or 20 m off, holding fire):

| Test | Expected |
|---|---|
| `The_first_ten_seconds_of_contact_are_no_denser_than_the_rest` | 1–2 shots in 0–10 s (0029; was 4–6, the full rate) |
| `After_ten_seconds_a_soldier_fires_at_a_far_enemy_at_a_fifth_of_the_rate` | 5–8 shots in 10–70 s, not 30 |
| `After_ten_seconds_a_soldier_still_fires_at_an_enemy_within_25_m_at_the_full_rate` | 28–31 shots in 10–70 s |

The spec rules (`SpecShooting.Rules`) keep the full rate, so tests of a weapon's rate are not slowed;
`SpecShooting.SlowingTargeting` holds the default with the slowing, used by these tests, by `DoctrineTests` (kept at the
full rate) and by `SpecDefaultsTests`.

New for D6: `AgentPlacedRoundsEventLogTests.cs` (the field written, read back, left out without rounds, an older line
reads with none), `AgentPlacedRoundsTests.cs` (a fighter is placed with its weapon's rounds, a walker with none), and a
golden-log line `AgentPlaced` with `rounds` at 129 s.
