# 0028. No own strike under a platoon mission

**Status:** draft, 2026-12-29. The principle is decided ([ADR 0020](../adr/0020-hybrid-decision-model.md) section 1,
PR #133); the rules below marked **[PROPOSAL]** are not. Belongs to ADR 0020 step 4 (replanning): before that, nobody
would decide on the strike instead. Needs the leader's picture (0024), its orders (0025) and the planner frame (0026).

## Story
As the platoon leader (JJ), I decide whether a squad carrying out my plan strikes an enemy it meets, so that one squad
does not leave the plan on its own. As a squad leader (RJ), I still act when no order reaches me.

## What exists (on `main`, 2026-12-29)
- On a new enemy the squad halts, and its leader decides after its reaction time (ADR 0017 P5,
  `SquadAdvancing.Decide`). It strikes a weak enemy: with no order, on or near the route of a movement order, and on
  the way to an objective (`docs/squad-behaviour.md`, "On a new enemy").
- A platoon order that arrives before the decision calls it off (P6). A hold order or `HoldFire` blocks it (P7, P12).
- A squad does not know where its order came from. 0025 adds the sender and the order id.

## Rules
- **NS1 When it applies.** The squad's current order came from its platoon leader's plan. A squad with no order, or with
  one from a person or a scenario file, keeps today's rules.
- **NS2 What an own strike is [PROPOSAL].** The strike the squad leader starts itself against a weak enemy (AW1, AW15,
  AW17). A strike that the order prescribes (`Attack`) is not one. Return fire, fire distribution and going on by
  bounds past an enemy are not strikes either.
- **NS3 What the squad does instead [PROPOSAL].** It halts and reports as today. Then it does what the decision table
  says for a strong enemy: on a movement order with the enemy near the route it holds and fires; on `TakeObjective` it
  goes on by bounds.
- **NS4 P9 stays [PROPOSAL].** A reconnoitring squad fired on by a strong enemy still breaks contact on its own. That
  protects the squad and is not a strike. Fired on by a weak enemy, it does not break contact as NS3 would have it: it
  holds and fires until the order comes, since a weak enemy is no reason to fall back.
- **NS5 When no order comes [PROPOSAL].** The squad leader waits a set time from the halt, then decides as today. A
  report may be lost, an order takes 15 s on the air (0027), and the platoon leader may have fallen. The time is a
  doctrine value. It must be longer than a report, the planning delay and an order together; first value 60 s. A new
  enemy during the wait does not start it again, or repeated contacts could hold the squad still for ever. (Today each
  new enemy restarts the reaction time.)
- **NS6 An order that waits for a drill stops the clock [PROPOSAL].** The order has reached the squad (0025), so the
  squad leader does not decide past it. If it lapses, the squad leader decides as today.
- **NS7 The restriction ends when the plan ends** (muzard, PR #133). The squad cannot see that the plan has ended: the
  plan is the platoon leader's own state. **[PROPOSAL]** NS5 covers this too, with no message of its own.
- **NS8 The log shows the wait [PROPOSAL].** An event says that the squad leader held back a strike and waits for the
  platoon leader, so a replay shows why the squad stands still (ADR 0014: a new event type, one golden line).

## Acceptance criteria (sketch)
1. A squad on a `MoveTo` from the plan meets a weak enemy near its route: it halts, reports and fires, and does not
   strike.
2. The same squad on the same `MoveTo` from a person strikes, as today (AW15).
3. On `TakeObjective` from the plan the squad goes on by bounds past a weak enemy near its route.
4. On `Attack` from the plan the squad strikes (AW11).
5. An `Attack` from the platoon leader during the wait takes effect, and the squad makes no decision of its own.
6. With no new order the squad leader decides when the time is up: it strikes a weak enemy near the route.
7. The same happens when the platoon leader has fallen.
8. An order waiting for a drill keeps the squad leader from deciding; when it lapses, the squad leader decides.
9. A reconnoitring squad fired on by a strong enemy breaks contact (BC5); by a weak one, it holds and fires.
10. A new enemy during the wait does not move the time at which the squad leader decides.
11. The log shows when a squad leader held back a strike.
12. The wait is in the state hash. Existing tests and event logs do not change.

The same pull request updates ADR 0017 (P5 and, if needed, P9) and the table in `docs/squad-behaviour.md`.

## Open questions
- **The time in NS5.** 60 s is a guess. Measure it with the net of 0027 and the planning delay of 0026.

## Out of scope
- How the platoon leader decides on the strike: the methods (pm#111) and replanning (ADR 0020 step 4).
- The platoon leader's own permission to strike, given in advance with the order.
