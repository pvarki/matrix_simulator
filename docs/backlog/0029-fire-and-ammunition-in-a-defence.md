# 0029. Fire and ammunition in a defence

**Status:** draft, tests written for review (2026-12-30). Nothing is implemented. Values marked **[PROPOSAL]** are
starting values to confirm with someone who knows the subject. Builds on [0024 target scoring](0024-target-scoring.md),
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

## Part 1: fire density
- **FD1** The better the chance to hit, the more shots in the same time. The chance counts range, posture, pit and the
  forest on the sight line.
- **FD2** At a standing enemy 50 m off a soldier fires at 80 % **[PROPOSAL]** of its weapon's rate or more.
- **FD3** Once the fire fight has begun, a soldier fires 3 to 10 rounds **[PROPOSAL]** in ten minutes at an enemy
  standing 300 m off.
- **FD4** Before the fire fight has begun, it does not fire at an enemy 300 m off. At 150 m it opens fire.
- **FD5** On a `FireAt` order it fires at its weapon's full rate at any range.
- **FD6** Ten minutes against an enemy crouching 200 m off leave a rifleman at least half its rounds **[PROPOSAL]**.

Replaces 0024 D5 (full rate for 10 s, then a fifth).

## Part 2: ammunition
- **AM1** A dug-in pit (0014: marked, protection 50 % or more) holds two extra loads **[PROPOSAL]** for the soldier in it.
- **AM2** The stock stays in the pit: a soldier that leaves takes no more than its full load.
- **AM3** A shallower pit holds none.
- **AM4** In a lull a member short of rounds gets some from team mates beside it. No round is lost or made.
- **AM5** Rifles and the machine gun do not share rounds.
- **AM6** A member short of rounds takes those of a fallen team mate beside it.

## Part 3: an attack breaks off
Follows 0012: the squad leader asks the platoon leader, and withdraws on its leave.
- **BO1** An attacking squad with a third **[PROPOSAL]** of its members out of action asks to break off. Granted, it breaks
  contact (0006 BC) away from the enemy.
- **BO2** With one member out of action it goes on.
- **BO3** Refused, it goes on.

Changes 0006 AW11 ("no breaking off"), which otherwise stands.

## Part 4: staying in the pit
- **SP1** A soldier fired upon in a dug-in pit from which it can fire stays in it and fires back from there.
- **SP2** If its own block its fire from the pit, it moves to a firing position, as today.
- **SP3** From a shallower pit it moves, as today.

## Acceptance, after the parts
One dug-in squad against a platoon, over several seeds, holds or costs the platoon at least a third of its strength
**[PROPOSAL]**. Not written as a test yet: it runs on the real map.

## Existing tests this changes
Not touched yet. Each needs approval:
- `FireRateAfterContactTests`: specifies D5, which part 1 replaces.
- `TargetScoringFollowUpTests.A_soldier_with_all_its_rounds_fires_at_an_enemy_three_hundred_meters_away`: says the
  opposite of FD4.

## Open questions
- **Q1** Which squad order asks for more fire? FD5 uses `FireAt`, given to one member. A squad order does not exist.
- **Q2** BO1 counts a third out of action. 0012 WT1 has 2 members wounded or out of action **[PROPOSAL]**. One rule for
  both, or a higher one for an attack? The tests hold for either.
- **Q3** Who brings the stock to the pit, and when? AM1 has it there once the pit is dug in.
- **Q4** Does the machine gun follow FD1, or keep the rates of 0016 (CF8)?
