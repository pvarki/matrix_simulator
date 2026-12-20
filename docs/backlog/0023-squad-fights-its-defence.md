# 0023. A defending squad fights from its prepared positions, and withdraws to its backup positions when outnumbered

**Status:** implemented (2026-12-17). The points under "Decided" were confirmed by the developer. Everything marked
**[PROPOSAL]** is a starting value or a design to confirm. Builds on
[0009](0009-squad-defensive-position.md) (D4), [0013](0013-exchange-and-backup-positions.md) and
[0012](0012-squad-withdrawal.md).

## How it works before this ticket
- `DefendArea` places the squad (0009). With preparation on, the squad then takes and remembers left and right
  exchange positions (threat turned 60°) and backup positions 100–200 m behind (0013).
- An enemy seen stops the preparation for good. The squad fights where it stands. It never uses the positions it
  remembered.
- The only withdrawal is `BreakContact` (0006 BC): the teams bound back, the others firing. Rushes run at 2.5× walking
  speed. 0012's automatic withdrawal is only a design.

## Story
As an operator I see a prepared squad meet an enemy. The leader moves teams to the exchange positions that face the
enemy, and splits the squad when enemies come from more than one side. When the enemy is too strong for how close it
is, the leader withdraws the squad to its backup positions, and the squad defends from there.

## Decided (2026-12-17, developer)
- **Sectors.** The leader sorts the enemies it knows of into three sectors: left, front and right. The flank sectors
  are the exchange positions' directions: the threat turned 60° each way (0013's value is kept).
- **Teams follow the enemy.** Enemies from one flank only: the whole squad takes that flank's exchange positions. From
  a flank and the front: the team on that flank takes the flank, and the other two hold the front. Or two teams go to the
  side with clearly more enemies. From all three: one team per sector, the nearest team to each. Every sector with
  even one enemy gets at least one team.
- **Changing places costs.** The leader scores each way of putting the teams on sectors. A team that changes position
  costs a penalty, since the move takes time. The leader changes the assignment only when the new one beats the
  current one by more than that penalty. So teams do not swap places for a small gain.
- **Attack and defence points.** Each enemy the leader knows of scores attack points by how close it is, whether it
  stands in forest or in the open, how high it stands, and how many there are. Each defender in action scores defence
  points by the same terms for its own place.
- **When to withdraw.** The leader compares the attack points of the enemies within a distance with the squad's
  defence points. The limit runs smoothly through these values:
  - 1.5 : 1 at 50 m
  - 3 : 1 at 100 m
  - 5 : 1 at 200 m
  - 10 : 1 at 300 m
  Beyond 300 m the squad never withdraws on its own.
- **Who decides.**
  - The squad leader decides on its own, without asking.
  - A platoon leader's withdraw order is always obeyed, even over the squad leader's "no retreat".
  - With "no retreat" set (an absolute hold), the squad leader never withdraws on its own decision.
- **Where to.** The squad withdraws to its remembered backup positions. There it defends as from primary positions,
  but prepares no new exchange or backup positions.
- **Faster.** In contact, moves to exchange or backup positions are faster than a walk.

## Model **[PROPOSAL]**
- `DefenceFightRules`, kept in `SquadDoctrine.DefenceFight`. The test kit's reference doctrine switches it off, as it
  does preparation.
- **Retreat limit:**
  - linear between the decided points
  - 1.5 below 50 m
  - none beyond 300 m
- **A withdrawal check.** For each enemy, sorted by distance d, the leader sums the attack points of every enemy
  within d. The squad withdraws if that sum is more than the defence points × the limit at d. The limit must be
  passed, not just reached. At exactly 300 m the limit is still 10. Only enemies in action count.
- **Height counts continuously:** 5 m higher adds 0.1, not nothing.
- **Attack points of one enemy:**
  - **closeness:** 2.0 at 0 m, falling linearly to 1.0 at 300 m and beyond
  - **ground:** × 1.5 in forest, × 1.0 in the open
  - **height:** × (1 + 0.2 per 10 m above the defenders' mean ground), clamped to 0.5–2.0
- **Defence points of one member in action:**
  - **ground:** × 1.5 in forest, × 1.0 in the open
  - **height:** × (1 + 0.2 per 10 m above the enemies' mean ground), clamped to 0.5–2.0
  - **position:** × 1.5 in a remembered position it holds
- **Sectors:**
  - Front: within ±30° of the threat centre.
  - Left and right: beyond that. An enemy behind counts in the nearer flank.
  - A flank skipped in preparation (held by friendly troops) gets no team.
- **Switch penalty:** 1 attack point per member of the full strength of each team that changes position (per team,
  decided after the implementation review). The hurry factor is 1.5× walking speed,
  crouched. Bounds under fire keep their rushes.
- **Orders:**
  - `DefendArea` gets `NoRetreat` (default false).
  - The new order `Withdraw` is for a squad leader whose squad holds remembered backup positions. Otherwise it is
    rejected.
- **Events (v1 log, ADR 0014):**
  - `SquadSectorsAssigned(Time, AgentId, SquadId, Teams)`: each team's sector
  - `SquadWithdrawalDecided(Time, AgentId, SquadId, Reason, AttackPoints, DefencePoints, DistanceMeters, Limit)`: the
    reason is `Ordered` or `Outnumbered`

## Acceptance criteria
Points:
1. The retreat limit is 1.5, 3, 5 and 10 at 50, 100, 200 and 300 m, linear between them, 1.5 below 50 m and none beyond
   300 m.
2. An enemy scores more attack points when it is closer, in forest or higher. Enemies' points add up.
3. A defender scores more defence points in forest, higher, or in a remembered position.
4. The withdrawal check is true only when the points within some distance pass that distance's limit.

Sectors:
5. Enemies from the right only: the whole squad takes its right exchange positions.
6. Enemies from the front and the right, about as many: the right team takes the right flank; the other two hold the
   front.
7. Clearly more enemies on the right than in front: two teams on the right, one in front.
8. Enemies from all three sectors: one team per sector, the nearest to each.
9. One enemy seen on a flank is enough for a team to cover that flank.
10. A small change in the enemy counts does not make teams swap places.
11. In contact, members move to exchange positions faster than they walk.

Withdrawal:
12. Many enemies close: the squad withdraws to its backup positions, and `SquadWithdrawalDecided` says `Outnumbered`.
13. The same enemies beyond 300 m: no withdrawal.
14. `NoRetreat`: no withdrawal in the situation of 12.
15. A platoon leader's `Withdraw` takes the squad to its backup positions, even with `NoRetreat`.
16. `Withdraw` to a squad with no backup positions is rejected.
17. After a withdrawal every member in action occupies its remembered backup spot and defends. No new preparation
    starts.
18. A withdrawal moves faster than a walk.

General:
19. Determinism: the same run twice gives the same events and state hash.
20. Both events round-trip in the v1 event log, with a golden line each.

## Spec decisions (2026-12-17, to confirm in the test review)
- **Angles and distances.** Sector angles are measured from the area's centre. The tests place enemies so that it
  makes no difference.
- **Withdrawal distance.** The withdrawal distance is from the nearest defender in action **[PROPOSAL]**. The tests
  size the red force to pass the limit for any reading.
- **Hurry speed.** "Hurry" is 1.5 × the member's upright walking speed on that ground, like a rush (0006 BF2). The
  crouch does not slow it. Tested within ±10 %, as BF2 is.
- **`Withdraw` acceptance.** `Withdraw` is accepted only when every member remembers a backup spot. A squad still
  preparing, or one not defending, is rejected. So is an order to a member who is not the leader.
- **No new preparation.** After a withdrawal there is no remembering, no exchange placement and no second
  `SquadDefencePrepared`.
- **Switch-penalty test.** Criterion 10 uses 3 enemies in front and then 4 on the right. One more enemy in front would
  only make the current split better, and would pass without any penalty.
- **Log fields:**
  - `squad`
  - `teams: [{team, sector}]`, with the sector by name
  - `reason`, `attackPoints`, `defencePoints`, `distance`, `limit`

## Decisions from the test review (2026-12-17, to confirm)
- **On by default.** The simulation's doctrine fights the defence unasked, as it prepares it (0013). The test kit's
  reference doctrine keeps it off.
- **`DefenceFightRules.Default` holds the ticket's values.** Its rules compare the retreat limits item by item.
- **The second team.** When two teams take the busier flank, the second is the team nearest that flank: the middle
  team. This is the same "nearest" rule as with three sectors.
- **A flank held by friendly troops** has no exchange positions, so it gets no team, even when an enemy is seen there.
  This is not tested yet.
- **An enemy behind** counts in the nearer flank. This is not tested yet.
- **An ordered withdrawal with no enemy in reach** logs finite numbers **[PROPOSAL]**:
  - 0 attack points
  - the squad's defence points
  - 0 m
  - limit 0
- **A sector assignment may be logged before contact.** For example, every team on the front when the squad is
  prepared. The tests read only the assignments made after the enemy appears.
- **Out of contact, no hurry.** Moves out of contact stay at walking speed. HU3 checks the walk back from the backup
  positions in 0013's preparation.

## Implementation decisions (2026-12-17, to confirm)
- **Where it runs.** No new system: `SquadSystem` runs `DefenceWithdrawal` and then `DefenceFighting` each tick, after
  `SquadDefending`. A squad that withdraws in a tick gets no sector move in it.
- **Sectors** **[PROPOSAL]**:
  - The leader re-scores every tick once the preparation is done or stopped.
  - Cost: half the sum over sectors of |attack points − the squad's share there|, plus the switch penalty.
  - Ties go to the nearest team.
  - With no enemy known, the assignment stays.
  - The first all-front assignment is logged without a command.
- **Hurry** **[PROPOSAL]**:
  - The leader decides it once, when it commands.
  - In contact means the leader or any member in action knows of an enemy in action.
  - It covers every move the command gives, a team's move back to the front included.
  - A hurried member crouches and moves at 1.5 × its upright walk (× the wounded factor).
- **Withdrawal check** **[PROPOSAL]**:
  - It runs every tick once every member in action remembers a backup spot, even before the preparation is done.
  - A defender holds a remembered position within 1 m of a remembered spot, its position taken.
  - Defence height is against the mean ground of the enemies the leader knows of.
- **An ordered withdrawal with enemies known** logs, from the nearest enemy, **[PROPOSAL]**:
  - the attack points at that distance
  - the distance
  - the limit there (0 beyond 300 m)
- **`Withdraw`** **[PROPOSAL]**:
  - It is accepted with the fight switched off.
  - A second one is accepted and ignored.
- **After a withdrawal:**
  - The preparation is over for good. Commands still on their way are dropped.
  - The squad keeps its sectors as they were and assigns none.

## Decisions from the implementation review (2026-12-17, developer)
- **The switch penalty is per team**, by the team's full strength. A team that lost a member is no cheaper to move, so
  the leader no longer sends a weakened middle team to a flank in place of the team nearest it. With equal penalties,
  the strength match decides, and the nearest team wins a tie.
- **An enemy during the backup step** stays as it is for now (see below).

## Not covered yet
- **A detached member that rejoins after a withdrawal** only stands down: nothing sends it to its backup spot, so it
  stays forward with the squad gone. The same goes for a sector command it missed. Bounds treat detached members alike.
- **An enemy seen during the backup step.** The preparation stops with the squad in or near its backup positions, but
  the leader counts every team as on the front: it logs them there and may later send them 100–200 m forward without a
  switch penalty.
- Hurrying on an ordered withdrawal with no enemy known. Criterion 18 is tested in contact only.
- A second withdrawal from the backup positions, where there is nowhere further back.
- Enemies out of action not counting, in a scenario. The unit tests leave that to the caller.

## Spec after the implementation review (2026-12-19)
Tests for three gaps the review and the st3-fight demo found. Reviewed and implemented:
- The withdrawal and sector commands end the member's contact drill, as a bound's command does (0006).
- A member detached by a direct order does not follow them.
- A squad that has withdrawn keeps the forest-edge permit on its way to the backup spots and while it holds them.

The tests:
- **Members in the contact drill** (`SquadDefenceUnderFireTests`, `SquadDefenceSectorsUnderFireTests`). Nine shooters
  in front fire blanks until every member is in the drill. Then a platoon leader's `Withdraw`, the leader's own
  Outnumbered decision, or three reds on the right flank. Every member concerned must reach its backup or right
  exchange spot. The shooters cease fire once the leader has decided, so ongoing suppression is not what is tested.
- **Where the reds stand.** The shooters stand about 270 m ahead, 17° left. The right group stands 250 m out, 60° right.
  The shooters must not see a friend within 30° of their aim (0003), or they hold fire.
- **A detached member** (same classes). A `Stop` order detaches `k1`. Neither the withdrawal nor a sector move may move
  it. A guard test checks that the other members still withdraw.
- **The forest-edge permit on a withdrawal** (`SquadDefenceWithdrawalPermitTests`). 0013's forest, with both flanks
  held: primary spots in the forest, backup spots in the open south of its edge. On `Withdraw` and on an Outnumbered
  decision (30 reds walking into the forest), every member must reach its backup spot.
- The runs end when the members reach their spots or a time limit passes. So a squad that stays put fails on where
  its members stand, not on a timeout.

## Ammunition (2026-12-19, developer)
The squad's ammunition is the share of its rounds left: what its members in action have left over what their weapons
carry full.
- **Below half** it weakens the squad in the retreat check: the defence points are multiplied by a factor that falls
  linearly from 1 at half to 0 at a fifth.
- **At or below a fifth** the leader withdraws as soon as it knows of an enemy, at any distance. The reason it logs is
  `LowAmmunition`. With no enemy known it stays. "At or below": the contact drill stops firing without an order at a
  fifth of the rounds (0006), so a squad that has fired down sits exactly there.
- **"No retreat" still holds.** Only a platoon leader's `Withdraw` moves such a squad.
- **What gets logged.** `SquadWithdrawalDecided` logs the squad's ammunition. A squad with full ammunition writes none,
  so v1 logs stay byte-identical.
- **Setup.** A fighter can start with fewer rounds than a full load (`Combatant.RoundsCarried`).

Tests: `DefenceAmmunitionTests` (the factor, the threshold, the setup) and `SquadAmmunitionWithdrawalTests`:
- A squad at a tenth of its rounds stays with no enemy known. Once it sees an enemy 350 m away it withdraws for
  `LowAmmunition`, and with "no retreat" it does not.
- A squad at three tenths does not withdraw from enemies beyond 300 m. Eight reds walking in make it withdraw, though
  they never make a squad with full ammunition withdraw. Its defence points are a third of the full squad's.
- `SquadAmmunitionCountTests`, from the implementation review. A full machine gun keeps a squad of empty rifles
  above a fifth. A member out of action does not count. Exactly a fifth already withdraws. The golden log has a
  `LowAmmunition` line (80).

## Open questions
- Points: are the starting weights right? We tune them against a replay before D5's acceptance test.
- Moving teams: does a team on an exchange flank go back to the front when that flank's enemies are out of action?
  **[PROPOSAL]** Yes, by the same scoring.
