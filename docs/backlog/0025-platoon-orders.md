# 0025. The platoon leader's orders (what it can command, not how it decides)

**Status:** draft, 2026-12-17. A task of its own in ADR 0020 step 3, beside the leader's picture (backlog 0024). The
planner engine (backlog 0023, PR #120) leaves the step type open (`PlanStep<TStep>`); this item fills it. The decision
logic (methods, the situation estimate, the execution monitor) stays in the step 3 item.

## Story
As the platoon leader (JJ), I can give each of my squads an order the simulation understands, and know it reached the
squad, so that a plan (from the planner, a script or a person) can be carried out. As a developer writing methods, I
know which orders exist and what each one asks of a squad.

## What exists (on `main`, 2026-12-17)
- Squad orders, accepted only by a squad's leader: `MoveTo`, `TakeObjective`, `Attack`, `Defend`, `DefendArea`,
  `Reconnoitre` ("stands until the platoon leader's next order"), `BreakContact`, `MoveThroughCorridor`,
  `ResumeMovement`, `Stop`, `SetSquadFormation`, `SetSquadPosture`. `DirectSquadFire` and `SquadCeaseFire` are the
  squad leader's own commands to its squad.
- Every order is given through `Simulation.Issue` (or `TryIssue`, PR #109) and takes effect at the next tick. It has
  no sender, no id and no delay, and the event log has no event for an order given (only for one rejected).
- `ScriptedLeader` only answers requests (PR #110 `ILeader.Reply`); it gives no orders.
- ADR 0020: a plan is "a list of today's orders, each for one unit", given through the existing order path, and
  "no new kind of order".

## What is missing
1. **The step type.** What a plan step holds: the receiving squad, the order, its id.
2. **The platoon leader's order set.** Which squad orders a platoon leader may give, and which it may not (a squad
   leader's own commands).
3. **Orders an attack needs that do not exist.** The ADR's example plan has `support(s1)`, `move(s2, right)`,
   `fire(s3)`, `close(s3)`. Today there is no squad order to **support by fire** (take a firing position and keep an
   enemy or an area under fire until told otherwise), and none to **move to a line and wait there** (an assembly area
   or a release line) without a squad's own contact rules taking over.
4. **The order id.** Backlog 0024 ties a squad's reports to an order by id; orders have none today.
5. **Delivery.** An order from the platoon leader goes over the platoon radio net (backlog 0027), like the reports
   of 0024. Today an order arrives at the next tick.
6. **The sender.** An order from a platoon leader to a squad that is not its own is a fault; the log should show who
   gave an order.
7. **A refusal back to the leader.** An order a squad cannot take must reach the platoon leader, with its id and
   reason, so the planner can plan again (ADR 0020 section 5). Today a rejection goes only to whoever called
   `TryIssue`.

## Decisions to make (developer, with the PO where marked)
- **The step type.** Proposal: `PlatoonOrder(string SquadId, Order Order)`; the id is given when the order is sent,
  not when it is planned, so a plan that is never carried out uses no ids. **[PROPOSAL]**
- **New squad orders against "no new kind of order" (ADR 0020).** Support by fire and "move to a line and wait" are new
  squad orders, not a back door: they go through `Issue` and `OrderValidator` like any other. The ADR's sentence then
  needs a clause, or the methods must make do with today's orders (`Defend` at a firing position plus
  `DirectSquadFire` comes close to support by fire, but `Defend` holds and fires only at what it sees). Decide which,
  before the spec.
- **Which doctrine tasks are in the first set.** Proposal for one attack mission: move (to a line, in formation),
  support by fire, attack (today's `Attack`), take an objective, defend an area, break contact. Reconnoitre is already
  there. Each new one gets doctrine values marked **[PROPOSAL]** until a military expert checks them (PO).
- **The order id.** Who gives it (the simulation, at `Issue`), its form (a counter per run, so a replay stays the
  same), and whether every order gets one or only orders from a leader.
- **Delivery.** Over the platoon radio net of backlog 0027, as backlog 0024's reports, in the same version (radio
  always works; pm#113 adds failure). An order is validated when it arrives, so a squad that went out of action
  meanwhile drops it as ADR 0020 section 5 describes ("an accepted order dropped before it takes effect").
- **The sender.** Whether `Issue` gets an optional sender, or the platoon leader gives orders through a call of its
  own that checks the receiver is one of its squads (a new rejection reason, for example `NotSubordinate`).

## Agreed with Hugo (PR #120, 2026-12-17)
- An order id is enough to tie a squad's reports to a plan step: the execution monitor keeps the table from order id
  to step number; the engine knows only step numbers.
- The id is in the squad's `Starting` report (0024), since the monitor reads "active" from it.
- An order the squad refuses also reaches the platoon leader, with its id and reason.

## Acceptance criteria (sketch, for the spec phase)
1. A platoon leader's order to one of its squads reaches the squad's leader when its time on the net ends (0027),
   and takes effect then, as the same order given through `Issue` would.
2. Every order a platoon leader sends gets an id; the event log shows the id, the sender, the receiver and the order's
   type when it is sent and when it arrives.
3. An order to a squad outside the platoon, or one of a squad leader's own commands, is rejected with a reason.
4. An order the squad cannot take when it arrives is refused, and the refusal reaches the platoon leader over the net
   with the order's id and the reason.
5. Each new squad order (support by fire, move to a line) has scenario tests of its own, given by a script, without a
   planner: what the squad does, when it is done, and how it ends.
6. A plan step of the engine (backlog 0023) can hold a platoon order, and a hand-built plan of platoon orders is
   carried out by a scripted leader in a scenario test.
7. Nothing changes for orders given by a person, a scenario file or a test: they arrive at the next tick as today
   (golden event logs unchanged, unless the log format change of criterion 2 is decided to touch them).

## Out of scope
- How the platoon leader chooses its orders: methods, the situation estimate, the execution monitor (ADR 0020 step 3).
- Replanning (step 4) and more missions (step 5).
- The squad leader planning its own orders (ADR 0020 Q3).
- Orders from the company commander to the platoon leader.
- Radio failure, range and runners (pm#113).

## Doctrine
To be filled from *Jääkärijoukkueen ja -ryhmän käsikirja* (2018) and *Johtajan käsikirja* (2022), as in backlog
0024: the tasks a platoon leader gives its squads in attack and defence, what each one means for a squad, and what the
squad reports on it. Not filled yet: nothing above is taken from the manuals.
