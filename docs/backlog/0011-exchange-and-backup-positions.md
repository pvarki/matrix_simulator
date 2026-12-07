# 0011. A defending squad prepares exchange and backup positions (Smoke test III, part 3)

**Status:** E1 and E2 specified, reviewed and implemented (2026-12-07); E3's client markers and a hilltop demo done
early; the rest of E3 (the st3-forest demo) to come. The points under "Decided" were confirmed by the developer.
Everything marked **[PROPOSAL]** is a starting value or a design to confirm. Builds on
[0009](0009-squad-defensive-position.md) and, through it, on [0007](0007-defensive-position-single-fighter.md) and [0008](0008-improving-a-defensive-position.md).

Source: the developer, 2026-12-07.

## Story
As an operator, I give a squad leader an area and a threat direction (`DefendArea`, 0009). After the squad has taken
its positions in peacetime and the leader is happy with them, the leader tells every member to remember their
position. It then plans exchange positions on the left and right flanks: the same area, but with the threat turned
about 60° toward that flank. The squad takes them the same way it took the first positions. When the leader is happy,
the members remember them and go back to their first positions. A flank already held by other troops of the same side
is skipped. Last come backup positions 100 to 200 m behind the first ones. After that the squad is ready to defend. I
can see in the replay which positions each fighter remembers.

## Decided (2026-12-07, developer)
- **Automatic.** Every `DefendArea` prepares the defence once the squad holds its first positions. No extra order is
  needed. The preparation can be switched off in the doctrine. The test kit's reference doctrine switches it off, so
  0009's tests keep their meaning; this ticket's tests switch it on.
- **A flank is held** when a unit of the same side is in action within 300 m of the area's centre and within 45° of
  the flank's direction, taking the threat as straight ahead, and that unit is not in the squad. Units behind or in
  front of the squad do not count. The leader is taken to know where friendly troops are (ground truth).
- **Contact stops the preparation.** While the leader knows of an enemy in action, the preparation does not go on. It
  stops for good and the squad fights where it stands, as in 0009 D3 (no reconsidering in contact). Positions
  remembered so far are kept. 0009's D4 ("the squad re-occupies after a contact") may later use the remembered first
  positions.
- **Exchange positions are a new placement in the same area.** The leader runs 0009's whole placement again: it
  estimates the candidate places, chooses one, cuts the slices, and the fighters choose their own spots. It
  reconsiders and may move the squad up to twice. All of this happens in the ordered area, with the threat sector
  turned 60° toward the flank and its width unchanged. The chosen place may lie in another part of the area.
- **Backup positions** (2026-12-07). They come last, after both flanks, in the same steps as an exchange: the leader
  places the squad 100 to 200 m behind the primary positions, facing the same threat. When it is happy, the members
  remember the backup positions and the squad goes back to its primary positions. Then the squad is ready to defend.
- **The order covers the forest edge for the backup positions** (2026-12-07). From the backup placement until the squad
  is back in its primary positions, the members may leave the forest: in their search for a spot, in their calm
  improvement and on their ways to the band and back. This is as on an objective order (0006 AB3). The other steps
  stay as they are: a fighter's search does not leave the forest (ADR 0009).

## Terms
| English | Finnish | Meaning here |
|---|---|---|
| primary position | pääasema **[PROPOSAL]** | the position the squad takes on `DefendArea` (0009) |
| exchange position | vaihtoasema | the same area, the threat turned toward one flank |
| backup position | varaasema **[PROPOSAL]** | 100 to 200 m behind the primary positions, the same threat |

## What already exists and is reused
- **0009 D1–D3b:** the leader's estimate of a place, the choice and the slices (`SquadDefending.Candidates`,
  `Estimated`, `Place`, `LineUp`, `Chain`), and `SquadDefenceAssigned` and `SquadDefenceReady`. Also the reconsidering
  after the last member holds, with at most two moves.
- **0007/0008:** a fighter's own search (`DefendPositionSearch.Choose`) and its calm improvement, which settles after a
  good-enough score or four failed looks (`DefenceState.Settled`).
- **0004:** squad commands reach the members with the doctrine's delays (`SquadSystem.Command`).
- `SquadSystem.Rotated` turns a direction. `Left(threat)` gives the left of a threat.

## Model **[PROPOSAL]**
- **The steps.** The squad's defence keeps a step:
  `Primary → (LeftExchange → back to Primary) → (RightExchange → back to Primary) → Backup → back to Primary → Prepared`.
  Every step except the returns ends with the members remembering their positions. A flank step is skipped when the
  flank is held. The left flank comes first **[PROPOSAL]**.
- **The leader is happy** with a step when two things hold:
  - its final `SquadDefenceReady` has been logged: good enough, no better place, or two moves used;
  - every member in action has settled in 0008's calm improvement, or 120 s have passed since that report.

  The remembered spot is then the improved one, and no later improvement moves away from it.
- **Remembering.** The leader gives an internal squad command, `SquadRememberPositions(Kind)`, through
  `SquadSystem.Command`, and logs `SquadPositionsRemembered` with every member's spot and sector. A member stores its
  spot and its sector under the kind when the command reaches it (`Unit.RememberedPositions`, state hash). The leader
  starts the next step once the command has reached every member in action.
- **Going back to the primary positions.** The leader gives an internal squad command,
  `SquadReturnToPositions(Primary)`. When it reaches a member, the member walks upright to its remembered spot. That
  route is a path to a point, not 0007's search. On arrival the member crouches and observes its remembered sector, and
  is settled at once (no 0008 improvement). The next step starts when every member in action is back.
- **An exchange step.** The leader places the squad for the order `DefendArea(the same area, the turned threat)`. Left
  turns the threat's centre +60° (counter-clockwise, as `SquadSystem.Rotated`), right −60°. The candidates, tries and
  reconsidering start afresh for each step.
- **The backup step.** It follows the right exchange step, whether that step ran or was skipped. It is never skipped
  itself.
  - **The band.** It lies across the primary threat, as wide as the ordered area across it and centred behind the
    area's centre. Along the threat it runs from 200 m to 100 m behind the primary line. Each member's first choice lies
    in it; its calm improvement (0008) may then take the spot up to the free margin outside it (E2 findings).
  - **The primary line** is the mean position, along the threat, of the primary spots the leader listed when the squad
    remembered them. It is measured from the area's centre and kept with the squad's defence.
  - **The area type.** The band is an internal area of its own, an oriented rectangle, clipped neither to the ordered
    area nor to the map.
  - **The places.** The threat is the primary threat. D3 gives one place deep in the band, since the band is as deep
    as a place (100 m), and up to three across it (30 m a member).
  - **The forest edge.** While the squad places itself in the band and walks back from it, the squad's defence holds a
    forest-edge permit, which is unlimited (decided). It covers the members' searches, their calm improvement and their
    ways. The permit is the defence's own: neither 0009's placements nor a member's own `DefendPosition` sees it, and
    neither does the squad's permit from an advance to the area (0006 AB3), which 0005's firing positions use.
- **The end.** The squad is back in its primary positions after the backup step when every member in action has acted
  on the command to go back and holds its spot. The leader then logs `SquadDefencePrepared` once, with the kinds the
  squad remembered in the order it remembered them. The squad stays in its primary positions; nothing else changes.
- **The end of the order.** Anything that ends the defence also ends the preparation and clears the remembered
  positions: another mission order, or `Stop` (0009).
- **Doctrine.** A new `DefencePreparationRules` on `SquadDoctrine`:
  - `Enabled` (true)
  - `ExchangeTurnDegrees` (60)
  - `BackupNearMeters` (100), `BackupFarMeters` (200)
  - `FlankRadiusMeters` (300), `FlankHalfAngleDegrees` (45)
  - `SettleWaitSeconds` (120)
- **Events** (appended to the v1 log, ADR 0014: a new field is written only when it is not its default):
  - `SquadDefenceAssigned` and `SquadDefenceReady` get an optional `Kind`: `Primary` (the default), `LeftExchange`,
    `RightExchange` or `Backup`.
  - `SquadPositionsRemembered(Time, AgentId, SquadId, Kind, Members)`, where a member is `(UnitId, Spot, Sector)`.
  - `SquadExchangeSkipped(Time, AgentId, SquadId, Kind, HeldBy)`, where `HeldBy` is the nearest unit holding the flank.
  - `SquadDefencePrepared(Time, AgentId, SquadId, Kinds)`, the kinds the squad remembers.
  - The commands appear as `CommandIssued` and `CommandReceived` with `RememberPositions` and `ReturnToPositions`.
- **The log's form** (spec decisions, E1): `"kind"` is the last field of `SquadDefenceAssigned` and `SquadDefenceReady`,
  written only when it is not `Primary`. `SquadPositionsRemembered` writes
  `"kind"` and `"members":[{"agent","spot":[x,y],"sector":[x,y,width]}]`. `SquadExchangeSkipped` writes `"kind"` and
  `"heldBy"`. `SquadDefencePrepared` (E2) writes `"kinds":["Primary",...]`, in the order remembered.
- **The replay client** draws each member's remembered spots as small letters (P, L, R, B) and names the step in the
  defence's shield label.

## Findings while implementing E1 (2026-12-07)
- **Knowing of an enemy with observation off.** The scenario tests run without observation (`SpecShooting.Rules`): a
  fighter knows every enemy it sees, and `KnownEnemies` stays empty. 0009's `SquadDefending.KnowsOfAnEnemy` reads only
  `KnownEnemies`, so in those tests a leader that sees an enemy knows of none for 0009's contact rules. The preparation
  asks `CombatQueries.Knows`, as the rest of the simulation does; with observation on (the default) the two agree.
  0009's helper is left as it is: worth fixing with its D4.
- **The walk back** goes through 0007's walk to the reachable point nearest the remembered spot, then onto the spot. A
  member that can reach no point near it holds where it stands; it counts as back.
- **Back in the primary positions the defence stands in its primary place again:** the slices and the place of the
  primary positions are kept when they are remembered, and restored on the command to go back. 0008's spacing chain
  then follows the primary slices.
- **On the open field of the tests** (a 50 m circle, nine members) the squad remembers its primary positions about 40 s
  after the leader's report (the members settle), and the two exchange steps with their walks back take about two and a
  half minutes more.
- **The demos prepare nothing for now.** `st3-forest` and `st3-squad` run with the preparation switched off until E3.
  With it on, the forest demo moved the squad on from its first area 60 s after the leader's report, before the members
  had settled (52 s in the second area), so it prepared nothing there; in the second area red appeared as the squad left
  for its left exchange positions. E3 makes the demo wait for `SquadDefencePrepared` (E2).
- **A demo of E1 on a hill: `./dev replay st3-hilltop`** (2026-12-07). With the default doctrine, a squad defends the
  wooded hilltop east of the K2 field on `st1` (a 60 m circle around the top, some 18 m above the field) against a
  threat from the west. It remembers its primary positions at 278 s, then its left exchange positions; it is ordered
  back at 632 s and is placed for the right ones at 827 s, because the walk back through the forest and up the hill
  takes about three minutes. It is ordered back from the right ones at 1044 s and stands in its primary positions
  again at 1130 s (the script waits for every member to stand idle at its remembered primary spot); red appears 60 s
  later. From the far side of the open field red halted about 400 m off, and neither side hit anybody in 1203 shots, so
  red comes through the forest strip along the field's south side, inside the threat sector. The fight lasts about 40 minutes: blue loses its leader and one more (its second-in-command
  takes over), and red loses three, its leader among them.
- **The replay client's part of E3 came early, with that demo.** It marks each member's remembered spots with P, L or
  R and a tick toward the sector it watched there, and names the rehearsal under the shield. A second line lists what
  the squad has remembered. When the squad is ordered back, it draws the primary placement again. It does not yet
  notice the preparation stopping in contact during a rehearsal (no event says so); it keeps drawing that rehearsal's
  placement.

## Findings while implementing E2 (2026-12-07)
- **The primary line** is the mean distance along the threat of the remembered primary spots from the area's centre.
  It is fixed when the primary positions are remembered. The backup band is as wide across the threat as the ordered
  area, and it runs from 200 m to 100 m behind that line. Its 100 m depth leaves room for one place along the threat;
  on the hilltop the band is no wider than a place either, so the leader had no other place to move the squad to.
- **"Back" now means holding the spot:** occupied, idle and in the posture the member wants there (crouching, unless
  the squad was told otherwise). Before E2, the leader moved on as soon as every member had occupied its spot. With E2
  that was too early: the E1 runs went on into the backup step while members were still getting down. EX4 and EX5
  failed until the leader also waited for every member to be idle and down. This applies to every walk back, so E1's
  figures above now include those few seconds. Waiting for crouching as such would keep the leader waiting for ever if
  the squad is told to go prone after a member is back, so the leader waits for the posture the member wants.
- **0008 may move a backup spot out of the band.** Every member's first choice lies in the band (criterion 9). Its
  calm improvement treats the area as a penalty, not a limit, and may then move the spot up to 0008's free margin
  outside it (30 m in the open, 20 m in forest). BU4 first asked for every remembered spot to lie in the band, and one
  member was 1.6 m out. The test now allows the free margin, with the developer's approval.
- **The forest-edge permit belongs to the defence.** A squad's permit from its advance (0006 AB3) is unlimited and
  outlives the advance, so the backup step does not reuse it. `DefencePreparation.Permits` gives a following member the
  permit only while the squad is placed for its backup positions or walks back from them. The members' search (0007)
  and its calm improvement (0008) both ask for it, but only for a position the squad gave (`DefenceState.FromSquad`).
  An order of the operator's takes none: a member given one is detached, and the leader, which stays in the squad,
  searches for its own `DefendPosition` without the permit (found in review; `SquadDefenceBackupPermitTests`).
- **The hilltop demo with the backup step** (`./dev replay st3-hilltop`): the squad is placed for its backup positions
  at 1134 s, in the open field east of the hill: the band's centre is 150 m behind the primary line, at x ≈ 839. The
  leader rates the step 0.54 (not good enough), and the members remember spots 189 to 217 m behind the line. Seven of
  them are past the band's far edge, within 0008's free margin. The squad is ordered back at 1626 s and logs
  `SquadDefencePrepared` (all four kinds) at 1967 s, after a walk of almost six minutes up the hill. The script now
  waits for that event; red appears 60 s later. Blue loses two, red three; the run ends at 4471 s.

## Stages (each a small pull request, tests first)
| Stage | Content |
|---|---|
| **E1** | Remembering; the left and right exchange positions with the return; a held flank is skipped |
| **E2** | The backup positions; `SquadDefencePrepared` |
| **E3** | The replay client's markers (done early with `st3-hilltop`); the `st3-forest` demo prepares its defence before red attacks |

## Acceptance criteria (draft)
E1:
1. A squad holding its primary positions remembers them once the leader is happy: the leader logs
   `SquadPositionsRemembered` (Primary). Each member stores its spot when the command reaches it, with the squad's
   delays.
2. The squad is then placed for the left exchange positions: `SquadDefenceAssigned` (LeftExchange) with the threat
   turned 60° to the left, its slices in the ordered area, and every member choosing a new position.
3. Once the leader is happy with them, the members remember them, walk back to their remembered primary spots, and
   observe their primary sectors there.
4. The right exchange positions follow in the same way, with the threat turned 60° to the right.
5. A blue fighter 150 m to the left of the area: the left step is skipped (`SquadExchangeSkipped` names it), and the
   right step runs. A blue fighter 150 m behind the area skips nothing.
6. An enemy known to the leader stops the preparation: no further `SquadDefenceAssigned` and no command to go back.
7. `Stop` ends the preparation, and the members forget their remembered positions.
8. Determinism: the same run twice gives the same events and state hash. The new events and fields round-trip through
   the log, and golden v1 lines are appended.

E2:

9. After the right exchange positions the leader places the squad for its backup positions: `SquadDefenceAssigned`
   (Backup) against the primary threat. The place lies 100 to 200 m behind the primary line and within the ordered
   area's width across the threat. Every member's first choice there lies in the band.
10. Once the leader is happy with them, the members remember the backup positions and the squad goes back to its primary
    positions. Back there, the leader logs `SquadDefencePrepared` once, with the kinds in the order remembered (Primary,
    LeftExchange, RightExchange, Backup). Nothing further follows.
11. With both flanks held, only the backup step follows the primary positions, and `SquadDefencePrepared` lists Primary
    and Backup.
12. Backup positions in the open behind a forest: the members walk out of the forest to the band and remember spots in
    the open. Then they walk back into the forest to their primary spots.
13. Determinism: the same run twice gives the same events and state hash. `SquadDefencePrepared` round-trips through the
    log, and a golden v1 line is appended.

E3:

14. `./dev replay st3-forest --godot` shows the steps, and red attacks a squad that has logged `SquadDefencePrepared`.

## Risks and known limits
- **Backup positions in the open behind a forest.** A fighter's search never leaves the forest without a crossing permit
  (ADR 0009; seen in 0009 D3b), so a backup band in the open behind a forest block would be unreachable. Decided: the
  order covers the forest edge for the backup step (see "Decided").
- **A band off the map.** Near the map's edge the band may lie partly or wholly off the map. The members choose spots
  in the part that is on the map. With none, they find no position and hold where they stand, so their backup spots
  are their primary spots. Not handled further in E2.
- **Time.** Each step is a whole placement plus a walk back: minutes in forest. Tests and the demo wait on events, not
  on fixed times.
- **Cost.** Three more placements per order. 0009's limit of 1 s for the slowest tick (C17) still holds for each. The
  scenario tests share their runs between facts (0010).
- **Ground truth.** A held flank is read from where friendly units really are, not from what the leader has been
  told.
- **A member that never acts keeps the leader waiting** (as in 0009, for its D4): a member the command to remember or
  go back never reaches (no team leader to pass it on), one in the contact drill when the command to go back comes, or
  one detached by an order of its own. Without contact or an order of the operator's this does not happen.

## Open questions
- Should the leader look at the flanks again if friendly troops arrive or leave during the preparation? Not in this
  ticket: each flank is judged once, when its step would start.
- Should the backup positions face the primary threat, or a threat the leader expects after a breakthrough? This
  ticket uses the primary threat.
- How does the squad use the remembered positions in a fight ("to the left exchange positions!")? That is a later
  ticket, alongside 0009's D4 and the withdrawal ticket.

## Notes
- The step machine goes next to `SquadDefending` in `src/Twin.Sim/Systems` (for example, `DefencePreparation`). The
  squad's state goes in `SquadDefence`, and each member's remembered positions go on `Unit`. The new reads and writes
  go into ADR 0013's rows.
- Scenario tests go in `tests/Twin.Scenarios.Tests/Positions/` (`SquadDefencePreparationTests`), with shared runs.
- New events add golden lines to `tests/Twin.Sim.Tests/Core/Data/event-log-v1.jsonl`.

## Done when
The definition of done in AGENTS.md is met, and the developer has watched the prepared defence in the `st3-forest`
replay.
