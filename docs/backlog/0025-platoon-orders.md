# 0025. The platoon leader's orders (what it can command, not how it decides)

**Status:** reviewed on PR #123; the order's trip over the net, its wait for a drill, a plan of orders and
the rules on late orders are built (2026-12-30). A task of its own in ADR 0020 step 3, beside the leader's
picture (backlog 0024). The planner engine (backlog 0023, PR #120) leaves the step type open (`PlanStep<TStep>`); this
item fills it. The decision logic (methods, the situation estimate, the execution monitor) stays in the step 3 item.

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
- ADR 0020: a plan is "a list of today's orders, each for one unit", given through the existing order path. A new
  squad order is added like any other, with its own backlog item (section 1, clause added in PR #123).

## What is missing
1. **The step type.** What a plan step holds: the receiving squad, the order, its id.
2. **The platoon leader's order set.** Which squad orders a platoon leader may give, and which it may not (a squad
   leader's own commands).
3. **Support by fire,** an order an attack needs that does not exist: take a firing position and keep an enemy or an
   area under fire until told otherwise. `Defend` plus `DirectSquadFire` fires only at an enemy the squad sees, so the
   fire stops when the enemy goes to ground, just when the other squad crosses. **Its own backlog item, not this
   one:** a behaviour change with its own scenario tests and doctrine values (how long, when fire shifts or lifts,
   ammunition).
4. **The order id.** Backlog 0024 ties a squad's reports to an order by id; orders have none today.
5. **Handing an order to the net.** The radio itself (who carries it, the queue, the time on the air) is backlog
   0027. This item only gives a platoon leader's order to the net and takes it into effect when it arrives. Today an
   order arrives at the next tick.
6. **The sender.** An order from a platoon leader to a squad that is not its own is a fault; the log should show who
   gave an order.
7. **A refusal back to the leader.** An order a squad cannot take must reach the platoon leader, with its id and
   reason, so the planner can plan again (ADR 0020 section 5). Today a rejection goes only to whoever called
   `TryIssue`.
8. **Waiting for a drill.** Under P2 (ADR 0017) an order that reaches a squad in a drill under fire ends the drill. A
   platoon leader's order must wait instead (ADR 0020, open point 9).

## Decisions to make (developer, with the PO where marked)
- **The order id.** Who gives it (the simulation, at `Issue`), its form (a counter per run, so a replay stays the
  same), and whether orders from a person also get an id in the log.
- **Validation on arrival.** An order is validated when it arrives from the net (0027), so a squad that went out of
  action meanwhile drops it as ADR 0020 section 5 describes ("an accepted order dropped before it takes effect"). An
  order that waited for a drill is validated again when it takes effect (below).
- **The sender.** Whether `Issue` gets an optional sender, or the platoon leader gives orders through a call of its
  own that checks the receiver is one of its squads (a new rejection reason, for example `NotSubordinate`). Either
  way the order path must know the sender: only a platoon leader's order waits for a drill (below).
- **The wait's time limit.** 120 s **[PROPOSAL]** (`SquadDoctrine.PlatoonOrderWaitSeconds`), see "Built second" below.

## Decided (developer, after Hugo's review on PR #123, 2026-12-17)
- **A new squad order is allowed.** ADR 0020 section 1 gets a clause (in this PR, #123): no new order path and no back door
  into unit or squad state; a new squad order is added like any other, an `Order` record validated in
  `OrderValidator`, with its own backlog item and scenario tests.
- **Support by fire is its own backlog item** (not written yet). This item adds no new squad order.
- **"Move to a line and wait" is `Defend(L)` in the first version.** `Defend` goes to the point and holds it, and the
  squad leader neither strikes on its own nor chases; the difference is that the squad fires at an enemy it sees. The
  first attack replay shows whether that matters; if it does, a new order goes beside `Defend`. `Defend` stays as its
  tests pin it.
- **The first order set is today's squad orders,** plus support by fire when its item lands.
- **The radio stays in 0027.** This item hands orders to the net and takes them off it; it builds no radio.
- **Id, sender and delivery go on the wrapper, not on each order** (Hugo, PR #123). The step type is
  `PlatoonOrder(string SquadId, Order Order)`: it carries the id, the sender and the trip over the net. The `Order`
  records get no new fields, so a later squad order (support by fire) gets all three with no extra work, and its item
  only tests what the squad does. The id is given when the order is sent, not when it is planned, so a plan that is
  never carried out uses no ids. A plain `Issue` from a person, a scenario file or a test stays as today
  (criterion 6).

## Decided: an order waits for the drill (developer, 2026-12-29, Hugo's proposal on PR #126)
The rule is ADR 0020 open point 9. The mechanism belongs to the order path, so it is built here and backlog 0026 uses it.
- **The order waits at the squad.** A platoon leader's order that arrives while any unit it reaches is in a drill under
  fire before `ReturningFire` is held there. It takes effect when every such unit is at `ReturningFire` or out of the
  drill.
- **Every order waits** in the first version, also those P2 lets through. A squad posture given in a drill is taken
  only after it anyway (ADR 0017, P3); the squad fire commands start later than P2 would let them.
- **The wait has a time limit.** After it the order lapses, and the platoon leader is told with the order's id and a
  reason, the way a rejected order returns.
- **Only a new mission order replaces a waiting mission order** (2026-12-30, Hugo, PR #123). A mission order is one that
  ends a squad's defence today (ADR 0017, P15), `Stop` included: a `Stop` must not leave an `Attack` waiting behind it.
  `SetSquadPosture`, `SetSquadFormation` and `ResumeMovement` are not mission orders: they are not replaced, and the first
  two replace nothing. What waits takes effect in the order it arrived, as orders given through `Issue` do.
- **`ResumeMovement` replaces a waiting mission order that is not a movement** (2026-12-30, Hugo, PR #175; which orders:
  developer). It would otherwise end the attack in the tick it starts, and leave the squad with neither. A waiting `MoveTo`,
  `MoveThroughCorridor` or `Reconnoitre` stands: it is the movement the squad then takes up.
- **An order that comes late does not override a newer one** (2026-12-30, Hugo, PR #130). A relay can bring an old `Attack`
  after a newer `Stop`. A squad ignores a mission order or `ResumeMovement` with a lower id than the last one it took up.
  An order refused on arrival, a posture, a formation and an order to another squad do not count; one that then waited and
  lapsed, was cancelled or was refused does. A late movement order after a newer `ResumeMovement` is carried out
  (developer): in the order they were given, the two would send the squad to the new place.
- **A waiting order passes to the successor** (2026-12-30, Hugo, PR #123). It waits at the squad, not with its leader, so
  a successor takes it up without asking for it again, unlike a movement order it never heard (0004, SU3). If the
  leader's place is empty when the drill is over, the order waits until the successor has taken command. The time limit
  runs from the order's arrival and does not start again. The order is validated again when it takes effect, against
  whoever leads the squad then.
- **A person's mission order cancels every waiting order** (2026-12-30, Hugo, PR #123). It ends the drill (P2), so a
  waiting order would otherwise take effect right after it and override it. The same goes for an order from a scenario
  file. The cancelled order lapses, and the platoon leader is told with its id and a reason of its own, not the time
  limit's. Any other order from a person cancels nothing, except `ResumeMovement`:
- **A person's `ResumeMovement` cancels every waiting order too** (2026-12-30, Hugo, PR #169). It is not a mission order,
  but it ends the leader's drill (P2) and sends the squad on, and a waiting `Attack` would override it at once. It does so
  also when the squad is not halted. From the platoon leader it waits in its turn, and replaces as above.
- **If no one in the squad has a working radio,** the platoon leader is not told of a lapsed order. The step's time
  limit (0026) covers that until pm#113 lets a radio change hands.
- **The squad does not report that an order is waiting.** The monitor has the step's time limit, and the net carries
  less traffic.
- **Orders from a person keep P2.**

## Agreed with Hugo (PR #120, 2026-12-17)
- An order id is enough to tie a squad's reports to a plan step: the execution monitor keeps the table from order id
  to step number; the engine knows only step numbers.
- The id is in the squad's `Starting` report (0024), since the monitor reads "active" from it.
- An order rejected when it arrives also reaches the platoon leader, with its id and reason.

## Acceptance criteria (sketch, for the spec phase)
1. A platoon leader's order to one of its squads reaches the squad's leader when its time on the net ends (0027),
   and takes effect then, as the same order given through `Issue` would (unless it waits for a drill, criterion 7).
2. Every order a platoon leader sends gets an id; the event log shows the id, the sender, the receiver and the order's
   type when it is sent and when it arrives.
3. An order to a squad outside the platoon, or one of a squad leader's own commands, is rejected with a reason.
4. An order the squad cannot take when it arrives is refused, and the refusal reaches the platoon leader over the net
   with the order's id and the reason.
5. A plan step of the engine (backlog 0023) can hold a platoon order, and a hand-built plan of platoon orders is
   carried out by a scripted leader in a scenario test.
6. Nothing changes for orders given by a person, a scenario file or a test: they arrive at the next tick as today
   (golden event logs unchanged, unless the log format change of criterion 2 is decided to touch them).
7. A platoon leader's order that arrives during a drill under fire takes effect only when every unit it reaches is at
   `ReturningFire` or out of the drill. The same order given through `Issue` ends the drill as today (P2).
8. An order still waiting at its time limit lapses: it never takes effect, and the platoon leader gets its id and the
   reason.
9. A newer mission order or `Stop` from the platoon leader replaces a waiting mission order, which then never takes
   effect. A `SetSquadPosture` that arrives while an `Attack` waits does not: both take effect, in the order they
   arrived. `ResumeMovement` replaces a waiting mission order that is not a movement.
10. The squad leader falls while an order waits: the successor carries the order out once it has taken command and the
    drill is over, without asking for it again. The time limit still runs from the order's arrival.
11. A person's mission order, `Stop` or `ResumeMovement` during the wait takes effect at once, and the waiting order never
    does; the platoon leader gets its id and the reason. A person's `SetSquadPosture` leaves it waiting.
12. A mission order that a relay brings after a newer one is not carried out.

## Out of scope
- How the platoon leader chooses its orders: methods, the situation estimate, the execution monitor (ADR 0020 step 3).
- Replanning (step 4) and more missions (step 5).
- The squad leader planning its own orders (ADR 0020 Q3).
- Orders from the company commander to the platoon leader.
- The radio net (0027); radio failure, range and runners (pm#113).
- Support by fire, a new squad order: its own backlog item.

## Built first: the order's trip (2026-12-30)
Criteria 1, 2, 4 and 6, and of 3 what needs no platoon. The spec is `PlatoonOrderTripTests`
(`tests/Twin.Scenarios.Tests/PlatoonOrders`) and `PlatoonOrderSetTests` (`tests/Twin.Sim.Tests/Orders`). It settles
(developer, test review 2026-12-30):
- `Simulation.TrySendOrder(senderId, PlatoonOrder)` sends an order; `Issue` stays as it is. The id is an `int` counting
  from 1; an order that is not sent uses none.
- **The order is for the squad, not its leader.** It arrives when any working radio of the squad receives it, and is
  given to whoever leads the squad then. So the sender need not know that a leader has fallen (0024, `LeaderId`).
- **What can be given:** `MoveTo`, `MoveThroughCorridor`, `TakeObjective`, `Attack`, `Defend`, `DefendArea`,
  `Reconnoitre`, `BreakContact`, `ResumeMovement`, `Stop`, `SetSquadFormation`, `SetSquadPosture`. A new order must be
  placed in or out.
- Sending checks only the squad and the kind of order. Everything else is checked on arrival.
- A refusal goes back as an advance report with an `OrderRefusal`: the order's id, the squad, the reason. The leader
  sends it, or the member who heard the order if the leader has no radio.
- **Simplification: from the radio to the leader takes no time** (Hugo, PR #171). A member who hears the order gives it to
  the leader in the same tick, however far apart they are. A refusal goes back to the radio the same way.
- New events: `PlatoonOrderSent`, `PlatoonOrderArrived`, `PlatoonOrderRefused`.

Later: any radio carrier can send for now; that the sender is the squad's own platoon leader (criterion 3) waits for the
platoon (#132).

## Built second: waiting for the drill (2026-12-30)
Criteria 7 to 11. The spec is `PlatoonOrderWaitTests` (`tests/Twin.Scenarios.Tests/PlatoonOrders`). It settles (developer,
test review 2026-12-30):
- **The time limit is 120 s [PROPOSAL].** In the tests' scenario a fighter pinned on its way to cover returns fire 25 to
  31 s after the fire on it ends.
- An order the squad cannot take is refused on arrival, also during a drill. It does not wait and replaces nothing.
- A lapse goes back as an advance report with an `OrderLapse`: the order's id, the squad, the reason (`WaitTimedOut` or
  `CancelledByPerson`). The leader sends it, or another member with a working radio on the net the order came over.
- **An order that arrives while the squad has no leader waits for the successor,** with the same time limit. Lost, it
  could leave a countermanded order in force: a `Stop` would leave an `Attack` waiting behind it. The successor validates
  it on taking command, so a refusal comes only then. The log names the member who heard it.
- New event: `PlatoonOrderLapsed`.

## Built third: a plan of orders, and late orders (2026-12-30)
Criterion 5: the spec is `PlatoonOrderPlanTests`; a refused or lapsed order fails the scripted leader's run. The two rules on
`ResumeMovement` and late orders (criteria 9 and 12): `PlatoonOrderResumeTests` and `PlatoonOrderAgeTests`.

Still open:
- **An old posture or formation** that a relay brings late still overrides a newer one.
- **A person's order has no id,** so a platoon leader's older order that a relay brings after it still overrides it.
- **A newer order that lapses while nobody leads the squad** was never taken up, so an older one that still waits is carried
  out. It takes about two minutes without a leader.
- **A person's `FireAt` or `DefendPosition` to the squad leader** ends the drill and cancels nothing, so a waiting mission
  order overrides it a tick later.
- **A person's mission order to the successor before it has taken command** is an order to one member, so it cancels
  nothing, and a waiting order overrides it once the successor leads.
- **A replaced or ignored order** is not reported and leaves no event of its own. The platoon leader itself gave the newer
  one, but the log does not show it.

## Doctrine
To be filled from *Jääkärijoukkueen ja -ryhmän käsikirja* (2018) and *Johtajan käsikirja* (2022), as in backlog
0024: what today's squad orders mean as tasks a platoon leader gives in attack and defence, and what the squad reports
on each. Not filled yet: nothing above is taken from the manuals.
