# 0029. Fire and ammunition in a defence

**Status:** implemented (2026-12-30). Values marked **[PROPOSAL]** are starting values to confirm with someone who knows
the subject.
Builds on [0024 target scoring](0024-target-scoring.md),
[0014](0014-digging-in.md) and [0012](0012-squad-withdrawal.md).

## Why
A dug-in squad of 9 should cost an attacking platoon dearly. In the simulation it does not. Measured on the `st1`
hilltop, one squad against three (27), four seeds each, averages:

| Fire rules | Blue ammunition | Blue out of 9 | Red out of 27 |
|---|---|---|---|
| Before 0024 | normal | 6 | 3 |
| Before 0024 | 3 × | 5.5 | 13 |
| 0024 | normal | 8.5 | 2 |
| 0024 | 10 × | 8 | 2.5 |
| 0024 without D5 (slow fire) | normal | 5.5 | 4 |
| 0024 without D5 (slow fire) | 3 × | 3 | 13 |

- Before 0024 most riflemen fired most of their rounds in 3–5 minutes, mostly at 150–250 m, where little hits.
- 0024 D5 (a fifth of the rate after 10 s) saves the rounds, but the squad is overrun with most of them unused.
- The attackers never give up, and defenders leave their pits: about half the hits on them were outside a dug-in pit.

## Decided (developer, 2026-12-30)
- **The better the chance to hit, the denser the fire.**
- **Far off, fire only deters.** Once the fire fight has begun, a soldier still fires at an enemy too far to hit well, but
  so little that it hardly touches its ammunition, unless the squad leader orders more.
- **Holding fire until the enemy is in effective range follows from this:** before the fire fight has begun, nobody
  opens fire at an enemy that far off.
- **A platoon's attack on a squad takes about half a normal load** (later the same day; 0029 first took 28 %).

## Part 1: fire density
- **FD1** The better the chance to hit, the more shots in the same time. The chance counts range, posture, pit and the
  forest on the sight line.
- **FD2** At a standing enemy 50 m off a soldier fires at 80 % **[PROPOSAL]** of its weapon's rate or more.
- **FD3** Once the fire fight has begun, a soldier fires 3 to 10 rounds **[PROPOSAL]** in ten minutes at an enemy
  standing 300 m off.
- **FD4** Before the fire fight has begun, it does not fire at an enemy 300 m off. At 150 m it opens fire.
- **FD5** On a `FireAt` order it fires at its weapon's full rate at any range.
- **FD6** Ten minutes against an enemy crouching 200 m off leave a rifleman at least half its rounds **[PROPOSAL]**.
- **FD7** Cover thins out the fire less than distance does: 100 m off, an enemy behind 30 m of forest draws at least a
  third of the fire of one in the open **[PROPOSAL]**.
- **FD8** At a dug-in enemy 80 m off a soldier fires a round a minute or more **[PROPOSAL]**.

Replaces 0024 D5 (full rate for 10 s, then a fifth), except for cover fire (Q4).

As implemented (`TargetScoringRules.RateShare`, all values **[PROPOSAL]**):
- By range the rate follows a power of the hit chance in the open: full from 0.7 (50 m), a fifth at 0.37 (150 m).
- Posture, pit and forest multiply it by the share of the hit chance they leave, to the power 0.7 (`CoverExponent`).
- Never under 3 % (a rifle: a round every 67 s, also at a standing enemy 300 m off). Within 25 m always full.
- The chance is relative to a point-blank shot and leaves out the shooter's own state (suppressed, wounded, experience).
- "Too far off" to open fire is where a standing enemy in the open would draw under 5 % of the rate: about 235 m for a
  rifle. Posture, pits and forest thin out the fire but do not hold it back.
- Of several enemies a soldier picks the one with the best score (0024) times rate. An attacker still comes first, unless
  it draws under 5 % of the rate and another enemy more.
- The fire fight has begun once the soldier or its squad has fired or been fired on. It is over after 5 minutes without.
- Slow fire leaves pauses of over 30 s, in which a soldier may dig (0014) or share rounds (AM4).
- The drill's three snap shots keep the weapon's rate.
- `SlowFireShare = 1` means full rate at any enemy. The test kit uses it for tests that are not about fire density.

## Part 2: ammunition
- **AM1** A dug-in pit (0014: marked, protection 50 % or more) holds two extra loads **[PROPOSAL]** for the soldier in it.
- **AM2** The stock stays in the pit: a soldier that leaves takes no more than its full load.
- **AM3** A shallower pit holds none.
- **AM4** In a lull a member short of rounds gets some from team mates beside it. No round is lost or made.
- **AM5** Rifles and the machine gun do not share rounds.
- **AM6** A member short of rounds takes those of a fallen team mate beside it.

As implemented:
- The stock is made when a soldier is first in the pit once it is dug in, for that soldier's side and class of weapon. A
  soldier in the pit fills up from it at once.
- "Short" is under a fifth of a full load, "beside" within 10 m and "a lull" 30 s without firing or being fired on, for
  both soldiers, all **[PROPOSAL]** (`AmmunitionSharingRules`). Sharing is within the squad.
- A living team mate gives half the difference and keeps at least a fifth of its own load. If it is in a pit it fills up
  again, so rounds from a pit's stock can reach a team mate beside it.
- The event log does not show rounds taken from a pit or a team mate, so the replay's rounds left are too low after that.
  A new event needs a line in the golden log, which is an existing test file.

## Part 3: an attack breaks off
Follows 0012: the squad leader asks the platoon leader, and withdraws on its leave.
- **BO1** An attacking squad with a third **[PROPOSAL]** of its members out of action asks to break off. Granted, it breaks
  contact (0006 BC) away from the enemy.
- **BO2** With one member out of action it goes on.
- **BO3** Refused, it goes on.
- **BO4** Every member in action goes back to where the attack started, also once the squad is out of contact
  (decided 2026-12-30). It does not strike again on its way **[PROPOSAL]** (Q6).

Changes 0006 AW11 ("no breaking off"), which otherwise stands.

As implemented: the leader asks once per attack. While it waits, the squad finishes the bound under way, begins no other
and fires (0012 WT2). No answer in time counts as a refusal (Q5). The log shows the break-contact command, but not the
request or a refusal (a new event, as in part 2).

BO4 breaks contact *entirely* (0006 BC8). Until BO4 the squad held where it got out of contact (0006 BC5), so in forest part
of it stayed 40 m from the defenders.
- Out of contact each team goes back on its own. A squad in formation would not move, as an out-of-action member halts it
  (0004 SM9).
- The fallen are left behind until casualty care exists (0004 CC, 0012 WT4).
- Still in contact at the start, the squad goes on to the next point out of sight (0006 BC3b).
- If the leader is within 30 m of the start, or the start is no farther from the enemy, it goes up to 200 m straight away
  from the enemy instead. With the map edge behind it, it holds where it is.
- A member whose place at the start is in water or off the map takes the nearest usable one there.
- On its way back each member walks straight to its place, also across a drawn boundary, without asking leave (Q8).

## Part 4: staying in the pit
- **SP1** A soldier fired upon in a dug-in pit from which it can fire stays in it and fires back from there.
- **SP2** If its own block its fire from the pit, it moves to a firing position, as today.
- **SP3** From a shallower pit it moves, as today.
- **SP4** It also stays when no attacker can see it there (decided 2026-12-30).

As implemented: this holds for the drill under fire (0003). "Can fire" means that crouching in the pit it sees an attacker
in range and no living team mate is within 1 m of the line of fire (0024 D3).

SP4 counts only attackers in the soldier's sight. One out of sight must show itself to see the soldier, which can then fire
back from the pit. Without SP4 most soldiers on `st1` left their pits seconds into the fight, as the attackers in the
forest were in sight only for moments.

## Acceptance, after the parts
One dug-in squad against a platoon, over several seeds, holds or costs the platoon at least a third of its strength
**[PROPOSAL]**. Not written as a test yet: it runs on the real map.

Measured as in "Why" (one squad against 27), seeds 1 to 12, averages:

| Rules | Blue out of 9 | Red out of 27 | Rounds fired, blue / red | Hits on blue outside a pit |
|---|---|---|---|---|
| 0024 | 7.9 | 2.5 | 830 / 2570 | 62 % |
| 0029, first values (cover counts in full, at least 1 %) | 4.4 | 7.4 | 475 / 980 | 2 % |
| 0029, denser fire (FD7, FD8) | 5.8 | 7.5 | 910 / 1680 | 1 % |
| 0029, first values, but red keeps the rate of 0024 | 8.25 | 1.1 | 160 / 2160 | none |
| 0029, denser fire, after merging main | 5.3 | 6.1 | 960 / 1590 | 0 % |
| 0029, the same with BO4 | 5.0 | 6.1 | 1030 / 1750 | 0 % |

A normal load is 1700 rounds a squad, 5100 a platoon: the last row takes 61 % of blue's and 34 % of red's.

Blue lost fewer than half or red lost a third in 5 of the 12 runs, before the merge in 6, with the first values in 8, with
0024 in none. The row where red keeps its rate shows why: the squad holds because the attackers fire less too, not because
its own fire is better (Q7).

BO4 changes the losses little, but clears the ground: of the members of squads that broke off, none ended up nearer than
208 m to a defender. Without it 16 of 66 were within 110 m, the nearest at 23 m.

## Existing tests this changes
- `FireRateAfterContactTests` (approved 2026-12-30): the test of the full rate in the first 10 s now says the opposite. The
  other two stand.
- `TargetScoringFollowUpTests.A_soldier_with_all_its_rounds_fires_at_an_enemy_three_hundred_meters_away` stays as it is:
  it is about the ammunition factor and runs with the full rate at any enemy, where FD4 does not apply.

## Open questions
- **Q1** Which squad order asks for more fire? FD5 uses `FireAt`, given to one member. A squad order does not exist.
- **Q2** BO1 counts a third out of action. 0012 WT1 has 2 members wounded or out of action **[PROPOSAL]**. One rule for
  both, or a higher one for an attack? The tests hold for either.
- **Q3** Who brings the stock to the pit, and when? AM1 has it there once the pit is dug in. So every dug-in pit has its
  own, a soldier's exchange and backup pits too.
- **Q4** Does the machine gun follow FD1, or keep the rates of 0016 (CF8)? For now its fire at an enemy follows FD1, and
  its cover fire (off by default) keeps CF8 and 0024 D5.
- **Q5** No answer to the request to break off: 0012 Q2 proposes to withdraw anyway. Here the attack goes on.
- **Q6** After breaking off, may the squad strike a weak new enemy on its own? Since BO4 it does not: it breaks contact
  again. To confirm.
- **Q7** Should an attacker fire more densely than FD1 to keep the defenders' heads down? If so, a squad does not hold
  with these values.
- **Q8** Does a squad that breaks off need leave to cross a drawn boundary on its way back?
