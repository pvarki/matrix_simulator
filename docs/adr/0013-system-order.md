# 0013. The order the systems run in is behaviour

- Status: Accepted
- Date: 2026-11-22

## Context
`Simulation.Step` runs a fixed list of systems (`src/Twin.Sim/Systems`) once per tick. Each system reads state that
earlier systems in the same tick have already written, so swapping two systems changes what agents do and what the event
log records, without any single system's code changing. The order was only stated in a constructor comment and in
scattered "runs after/before" sentences in each system's doc comment. Orders were applied by hand-written code inside
`Step`, outside the list.

[ADR 0005](0005-determinism.md) (Decision, second bullet) still holds: orders are validated when issued and applied at
the start of the next tick, in issue order.

## Decision
The order of the systems is part of the simulation's behaviour. It is the table below, it is pinned by
`tests/Twin.Sim.Tests/Core/SystemOrderTests.cs` (`Systems_run_in_the_documented_order`), and changing it means updating
that test and this table in the same pull request, with the reason.

Order handling is a system too: `OrderSystem` runs first. `Simulation.Issue` validates an order (`OrderValidator`) and
queues it on that same `OrderSystem` instance, which applies the queue after `Tick++` and before every other system.

Each tick: `Tick++`, then the systems in this order, then the state-change events are logged.

| # | System | Reads | Writes | Runs after / why |
|---|---|---|---|---|
| 1 | `OrderSystem` | orders queued by `Issue`; the unit's current order, squad membership | `CurrentOrder`, posture wanted, drill end/answer, watch and alert state, squad detach/rejoin, squad command state (`MovementOrder`, `OrderRequestedAt`, halt, brief); a squad fire distribution or cease fire (S5b: `squad.Front`, command deliveries), and moving on ends one (members' `FireArea` and `CeasedFire`, `squad.FireCommandDue`); the squad advance (backlog 0006: starts and ends `squad.Advance`; taking an objective starts the squad afresh (permits, refusals, a pending member request) and gives it a forest-edge permit, `AdvanceEnded`, the members alerted); the squad's stance toward its own strike (`squad.HoldsOnOrder`, `squad.StrikeDecisionAt` called off, or set for a movement order given in contact, AW16b; backlog 0006 A2); a reconnaissance order (`squad.Quiet` set or cleared, `squad.FiredOn` cleared, `squad.WatchAssignmentDue` called off, members' `AssignedWatch` taken back; 0006 A2d); a break-contact order starts a `BreakContact` advance, and a movement order given in contact whose way lies 90° or more off the enemy sets `squad.MovingBack` (0006 A2e, BC7); a `DefendPosition` order chooses the fighter's position (`Defence` state and the `PositionChosen` event, backlog 0007), and any other order clears `Defence` | First, so every other system sees this tick's orders (ADR 0005). |
| 2 | `CombatStatusSystem` | pin and suppression timers, fire pressure, posture wanted | health (pin ends wounded), fire pressure, suppression, posture | Before movement, so an agent that may move again does so in the same tick. |
| 3 | `SquadFollowSystem` | leader position, `squad.MovementStarted`, `squad.Corridor`, `squad.TrailLeaderId`, slots, member state | member positions and velocity, leader trail | Before the leader moves: members head for slots around where the leader is at the start of the tick. |
| 4 | `SquadCohesionSystem` | leader's current order, `squad.MovementOrder`, member distances to slots, member permission requests | `squad.MovementStarted`, `squad.Corridor`, `LeaderHeld`; every member's `HeldBySquad` and `SquadSpeedFactor`; leader trail reset and `TrailLeaderId`; clears a finished `MovementOrder`; answers member permission requests (squad permits) | After the members have moved, before the leader moves, so it judges where the members are now. |
| 5 | `MovementSystem` | `MoveTo` and `DefendPosition` orders (the route in `Defence`), `HeldBySquad`, `SpeedFactor` (includes `SquadSpeedFactor`) | position, velocity, activity, `Arrived` (backlog 0006); for `DefendPosition` also the posture wanted on arrival and clearing `Defence` when the order is gone (backlog 0007) | After cohesion, so a held leader does not move. |
| 6 | `CorridorMovementSystem` | `MoveThroughCorridor` orders, terrain, permits, `HeldBySquad`, `SpeedFactor` (includes `SquadSpeedFactor`) | route, position, velocity, permission requests, edge deployment | After cohesion, as `MovementSystem`. |
| 7 | `ContactDrillSystem` | fire received, attackers, cover | drill stage, posture, drill moves, contact reports; through `SquadAlerts.Learn`, a leader learning of a new enemy ends its squad's hold after an advance (`squad.Advance`, backlog 0006), or after a broken contact takes up the break-contact advance again or ends it (`SquadAdvancing.ContactAgain`, A2e2 BC4b), and schedules the leader's strike decision (`squad.StrikeDecisionAt`, A2) | After movement and before `FireSystem`. |
| 8 | `SpottingSystem` | positions, `WatchDirection`, `ObservationSectors`, `FireArea` (S5b), `AssignedWatch` and the squad advance's forward watch (0006 A2d, RC3, WD1), muzzle flashes, `squad.Front` | `WatchDirection`, `WatchesSectors`, spot progress, spotted/known enemies (followed while in sight, backlog 0006 A2c), pending reports of a move; `squad.FireCommandDue` (S5b: the leader learns of a new enemy, or that a known enemy moved outside `squad.Front`, ET5; not for a quiet squad, `squad.Quiet`, A2d); through `SquadAlerts.Learn`, a leader learning of a new enemy ends its squad's hold after an advance (`squad.Advance`, backlog 0006), or after a broken contact takes up the break-contact advance again or ends it (`SquadAdvancing.ContactAgain`, A2e2 BC4b), and schedules the leader's strike decision (`squad.StrikeDecisionAt`, A2), or, for a quiet squad, its watch assignment (`squad.WatchAssignmentDue`, A2d RC3) | After movement and the drill, before firing. |
| 9 | `SpotReportSystem` | spotted enemies, contact reports, squad mates in voice range, `squad.Front` | pending reports, known enemies, squad halt, `EnemyEstimate` (a known enemy from the direction of the enemy of a broken contact, `squad.LastBrokenContact`, is judged by what the leader knew of it; 0006 A2e2 BC4b), `squad.FireCommandDue` (S5b: the leader learns of a new enemy, or that a known enemy moved outside `squad.Front`, backlog 0006 ET5; not for a quiet squad, `squad.Quiet`, A2d); through `SquadAlerts.Learn`, a leader learning of a new enemy ends its squad's hold after an advance (`squad.Advance`, backlog 0006), or after a broken contact takes up the break-contact advance again or ends it (`SquadAdvancing.ContactAgain`, A2e2 BC4b), and schedules the leader's strike decision (`squad.StrikeDecisionAt`, A2) | After spotting, before firing. |
| 10 | `FireSystem` | targets, known enemies, rules of engagement, line of sight, `FireArea` and `CeasedFire` (S5b), `squad.Quiet` (a quiet squad fires only back, 0006 A2d RC2) | shots, rounds, fire pressure, hits (pin, out of action), drill start, muzzle flash, the time a unit last came under fire (`UnderFireAt`, 0006 A2e) | After spotting and reports, so only known enemies are targets. |
| 11 | `SquadSystem` | command deliveries, health of leaders, suppression, `squad.FireCommandDue`, `squad.WatchAssignmentDue`, `squad.Quiet`, members' attackers, the leader's known enemies | members act on commands (S5b: their `FireArea` and `CeasedFire`), team and squad takeovers; the leader distributes fire when `squad.FireCommandDue` is reached (`squad.Front`), and a successor leader sets a new `FireCommandDue`; a bound (backlog 0006) sets its members' `FiringRoute` and turns their watch forward (A2d WD1); the leader's watch assignment when `squad.WatchAssignmentDue` is reached, and members act on it (`AssignedWatch`, `WatchTarget` cleared, a move alongside sets `FiringRoute`; A2d RC3); a quiet squad fired on becomes a contact (`squad.Quiet` ends, `squad.FiredOn`, the watch taken back, `squad.FireCommandDue` and `squad.StrikeDecisionAt` set; A2d RC2b) | After firing, so a leader shot out of action leaves its place in the same tick. |
| 12 | `SquadAdvanceSystem` | `squad.Advance`, the squad leader's known enemies, team places, whether the team that bounded is ready to fire, the corridor it keeps, squad permits and refusals, the platoon leader and permission rules (`Config.Leader`, `Config.Permission`); breaking contact, members' line of sight to every enemy in action and their `UnderFireAt` (0006 A2e); breaking contact entirely, terrain and sight lines from the leader's known enemy positions to the points past the rally point (A2e2 BC3b) | bound commands (`BoundToPosition`), `squad.Advance` and `AdvanceEnded` (backlog 0006); before contact the leader's formation move (`MoveTo`, or `MoveThroughCorridor` in a kept corridor); the leader's permission requests to cross a drawn boundary (`PermissionRequested`, `PermissionAnswered`, `PermissionTimedOut`, squad permits and refusals); first the leader's own strike decision (backlog 0006 A2: `squad.StrikeDecisionAt`, `squad.HoldsOnOrder`, `squad.Quiet`, `squad.FiredOn`, `squad.MovingBack`, the enemy estimate; on a movement order a pass by bounds to its destination, A2d AW15b; a move back by bounds, A2e BC7; a reconnoitring squad fired on by a strong enemy breaks contact on its own, BC5), and an attack's retargeting; breaking contact (A2e): out of contact, `AdvanceEnded` (`ContactBroken`) and the contact dropped (`SquadAlerts.DropContact`: members' known and spotted enemies, spot progress, reports, `Attackers`, `KnownAttackers`, `KnowsHeavyMachineGun`, `WatchTarget`; the squad's `HaltedFor`, pending reports, `StrikeDecisionAt`, `FiredOn` and fire distribution; what the leader knew of the enemy dropped is kept as `LastBrokenContact`: its last known positions, fighters and heavy machine gun, A2e2 BC4b), after the contact was broken, fresh fire takes up the break-contact advance again or ends it (`ContactAgain`: `squad.Advance`, `HoldsOnOrder`, the leader's `CurrentOrder` and `SuspendedOrder`, members alerted; A2e2 BC4b); at a rally point still in contact the leader's decision is scheduled (`StrikeDecisionAt`, `HoldsOnOrder`; BC3b); breaking contact entirely (BC3b): the next point as the advance's objective, and `Arrived` for the leader once closed up there. Every advance takes only members following the squad (BC9) | After `SquadSystem`, so a bound delivered this tick has set its members on their way; before `FiringPositionSystem`, which moves them. |
| 13 | `FiringPositionSystem` | members in contact who cannot fire at an enemy they should (fire area, known enemies, sight lines, range), suppression, `squad.TeamFiring`, command deliveries | `FiringRoute`, `HoldsFiringPosition`, `CannotFireSince`, `ReportedCannotFire`; `CannotFireReported`, `TeamMoveRequested`, `TeamMoveAnswered`; team move commands (`MoveTeamToFiringPosition`) and `squad.TeamFiring` (backlog 0005); and it moves members along `FiringRoute`: position, velocity, posture wanted (crouching, or prone to crawl when lightly suppressed) and activity (`MovingToFiringPosition`, then idle), including members' moves to their bound spots (backlog 0006; 0005's own moves stand aside while a squad advances or holds after it, or is quiet, A2d) | After `SquadSystem` and `SquadAdvanceSystem`, so a member acts on its fire area, or a bound, in the tick it reaches it. It is a mover late in the tick, after spotting and firing: a member spots and fires from its new position only on the next tick (see Q3). |
| 14 | `ObservationSystem` | velocity, squad formation and deployment, `AssignedWatch` (0006 A2d, RC3), `Defence` (a fighter that has occupied its position, backlog 0007) | `Heading`, `ObservationSectors`, `WatchesAir` | Last, after everyone has moved. |

The reads and writes are summarised from each system's own `<summary>`; that comment stays the detailed description.

## Open questions
Recorded only; this ADR changes nothing about them.

- **Q1: followers lag their leader's movement order by one tick.** `SquadFollowSystem` reads `squad.MovementStarted`
  (`SquadMovementSystems.cs:212`) and `squad.Corridor` (`:293`) before `SquadCohesionSystem` sets them from the leader's
  order (`:44–51`). `Squad.NewMovementOrder` (`Squad.cs:113`), called by `OrderSystem`, sets `MovementOrder` but not
  `MovementStarted`, and nothing sets `MovementStarted` back to false (`:46` and `:50` are its only writes). So:
  - on a squad's **first** movement order, its members do not follow at all on the tick the order is applied;
  - on every **later** movement order, they follow on that tick but with the previous order's `squad.Corridor` (none
    after a `MoveTo`), and use the new corridor from the next tick.
- **Q2: spotting uses the previous tick's sectors.** `SpottingSystem` reads `ObservationSectors`
  (`SpottingSystems.cs:66`, `:161–164`), which `ObservationSystem` writes last in the tick.
- **Q3: a member moving to a firing position spots and fires from the previous tick's position.** `FiringPositionSystem`
  (row 13) moves members after `SpottingSystem` (row 8) and `FireSystem` (row 10), so both see where the member stood at
  the start of the tick. The lag is one tick (PR 24 review).

## Alternatives considered
- Call `OrderSystem` explicitly from `Step` before the loop: works the same, but the pin test would not cover it and
  order handling would stay a special case outside "behaviour goes in a system".
- Document the table in a doc comment on `Simulation`: it is long, and it records a decision plus open questions, which
  is what ADRs are for.
- Let each system declare its dependencies and sort them: more machinery than fourteen systems need, and the order would
  still have to be reviewed as behaviour.

## Consequences
- A change to the order fails `SystemOrderTests` until the test and this table are updated together, so it is visible in
  review.
- `Simulation` holds world state, `Issue`, `Step`, queries and the state hash; order rules live in `OrderSystem`,
  `OrderValidator` and `SquadValidator`.
- Renaming, splitting or adding a system means a one-line update here and in the pin test.
- Q1, Q2 and Q3 stay one-tick lags until someone decides whether they are intended.
