# 0028. No own strike under a platoon mission

**Status:** draft, 2026-12-30, after muzard's review on PR #168. The principle is decided
([ADR 0020](../adr/0020-hybrid-decision-model.md) section 1, PR #133); the rules below marked **[PROPOSAL]** are not.
Belongs to ADR 0020 step 4 (replanning): before that, nobody would decide on the strike instead. Needs the leader's
picture (0024), its orders (0025) and the planner frame (0026).

## Story
As the platoon leader (JJ), I decide whether a squad carrying out my plan strikes an enemy it meets, so that one squad
does not leave the plan on its own. As a squad leader (RJ), I still act when no order reaches me.

## What exists (on `main`, 2026-12-29)
- On a new enemy the squad halts, and its leader decides after its reaction time (ADR 0017 P5,
  `SquadAdvancing.Decide`). It strikes a weak enemy: with no order, on or near the route of a movement order, and on
  the way to an objective (`docs/squad-behaviour.md`, "On a new enemy").
- The strike comes from two places: `SquadAdvancing.Decide` (no order, a movement order), and on `TakeObjective` the
  advance itself, which picks its targets as it goes (`Targets`, AW17).
- When a `MoveTo` is done the squad has no order, so its leader strikes a weak enemy wherever it is (AW9).
- A `MoveTo` given in contact passes even a strong enemy near the route by bounds (AW16b, AW16c).
- A successor decides its reaction time after taking over (`SquadSystem.FillLeader`).
- A platoon order that arrives before the decision calls it off (P6). A hold order or `HoldFire` blocks it (P7, P12).
- A squad does not know where its order came from. 0025 adds the sender and the order id.

## Rules
- **NS1 When it applies.** From an order of its platoon leader's plan until someone else (a person or a scenario file)
  gives the squad a mission order or a `Stop`. It holds between two steps of the plan too: a squad whose `MoveTo` is done
  waits for its next step and does not leave the plan on its own. NS5 is the way out. Any other squad keeps today's
  rules.
- **NS2 What an own strike is [PROPOSAL].** The strike the squad leader starts itself against a weak enemy (AW1, AW9,
  AW15, AW17). A strike that the order prescribes (`Attack`) is not one. Return fire, fire distribution and going on by
  bounds past an enemy are not strikes either.
- **NS3 What the squad does instead [PROPOSAL].** It halts and reports as today. Then it does what the decision table
  says for a strong enemy:
  - on a movement order, met on the move near the route: it holds and fires;
  - on a movement order given in contact: it goes on by bounds past the enemy (AW16c), so the platoon leader can move a
    halted squad past a weak enemy;
  - on `TakeObjective`: it goes on by bounds;
  - with no order, between two steps: it holds and fires.
- **NS4 P9 stays [PROPOSAL].** A reconnoitring squad fired on by a strong enemy still breaks contact on its own. That
  protects the squad and is not a strike. A weak enemy is no reason to fall back: fired on by one on or near its route,
  the squad holds and fires until the order comes or the time in NS5 is up. Off its route it goes on by bounds, as today.
- **NS5 When no order comes [PROPOSAL].** The squad leader waits a set time from the halt, then decides as today.
  - *Why:* a report may be lost, an order takes 15 s on the air (0027), and the platoon leader may have fallen.
  - *How long:* a doctrine value, longer than a report, the planning delay and an order together; first value 60 s.
  - *A new enemy during the wait* does not start it again, or repeated contacts could hold the squad still for ever.
    (Today each new enemy restarts the reaction time.)
  - *The squad leader falls:* the wait passes to the successor and keeps its end time. If that has passed when the
    successor takes command, it decides its reaction time later, as today.
  - *On `TakeObjective`* there is no time limit: the squad goes on to its objective and does not turn back to strike.
  - *After the time is up* the squad leader decides as today until the platoon leader's next mission order. Otherwise a
    squad whose platoon leader has fallen would stand still at every contact. The cost: if only one report was lost, it
    strikes the next enemy without asking.
- **NS6 An order that waits for a drill stops the clock [PROPOSAL].** The order has reached the squad and takes effect as
  soon as the drill allows it (0025), so the squad leader does not decide past it. Only a waiting mission order (or
  `Stop`) stops the clock, not a posture or formation command. An order that lapses is the exception, for a drill that
  does not end: the clock then starts again from the full time, since the platoon leader, told of the lapse, needs that
  long to send a new one. This cannot go on for ever: each new start takes a new order from the platoon leader.
- **NS7 The restriction ends when the plan ends** (muzard, PR #133). The squad cannot see that the plan has ended: the
  plan is the platoon leader's own state. **[PROPOSAL]** NS5 covers this too, with no message of its own. The cost: after
  the plan has ended, a contact with a weak enemy can still hold the squad for the time in NS5, once.
- **NS8 The log shows the wait [PROPOSAL].** An event says that the squad leader held back a strike and waits for the
  platoon leader, so a replay shows why the squad stands still (ADR 0014: a new event type, one golden line).

## Acceptance criteria (sketch)
1. A squad on a `MoveTo` from the plan meets a weak enemy near its route: it halts, reports and fires, and does not
   strike.
2. The same squad on the same `MoveTo` from a person strikes, as today (AW15).
3. A squad whose `MoveTo` from the plan is done meets a weak enemy: it holds and fires, and does not strike.
4. A squad halted on a weak enemy near its route gets a new `MoveTo` from the platoon leader: it goes on by bounds past
   the enemy.
5. On `TakeObjective` from the plan the squad goes on by bounds past a weak enemy near its route, and does not turn back
   to strike when the time in NS5 is up.
6. On `Attack` from the plan the squad strikes (AW11).
7. An `Attack` from the platoon leader during the wait takes effect, and the squad makes no decision of its own.
8. With no new order the squad leader decides when the time is up: it strikes a weak enemy near the route. The same
   happens when the platoon leader has fallen.
9. After that it decides on the next new enemy after its reaction time, without the wait. A new mission order from the
   platoon leader brings the wait back.
10. The squad leader falls during the wait: the successor does not strike before the wait's end time.
11. An `Attack` that waits for a drill keeps the squad leader from deciding, and takes effect as soon as the drill allows
    it. A waiting `SetSquadPosture` does not keep the squad leader from deciding.
12. When a waiting order lapses, the squad leader decides only after the full time in NS5 from the lapse.
13. A reconnoitring squad fired on by a strong enemy breaks contact (BC5); by a weak one near its route, it holds and
    fires; by a weak one off its route, it goes on by bounds.
14. A new enemy during the wait does not move the time at which the squad leader decides.
15. The log shows when a squad leader held back a strike.
16. The wait is in the state hash. Existing tests and event logs do not change.

The same pull request updates ADR 0017 (P5 and, if needed, P9) and the table in `docs/squad-behaviour.md`.

## Open questions
- **The time in NS5.** 60 s is a guess, and tight with relaying (0027 task 2): a relayed report takes 15 s and a relayed
  order 35 s, which leaves 10 s for planning and the queue. Measure it with relaying on and the planning delay of 0026.
- **The wait's time limit in 0025.** It must be clearly longer than an ordinary move into cover, so that an order lapses
  only when a drill does not end. Measure it in scenarios.

## Out of scope
- How the platoon leader decides on the strike: the methods (pm#111) and replanning (ADR 0020 step 4).
- The platoon leader's own permission to strike, given in advance with the order.
