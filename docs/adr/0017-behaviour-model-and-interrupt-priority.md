# 0017. Behaviour model: ordered rule systems, and how contact interrupts orders

- Status: Proposed
- Date: 2026-12-04

## Context
Agents already do a lot on their own: a fighter under fire drops to the ground and returns fire, a squad leader halts
the squad when it learns of an enemy and then decides whether to strike, hold or break contact, and a squad advances by
bounds. All of it was built ticket by ticket (backlog 0003–0007) as code in the systems, with the numbers in doctrine
records. The model behind it was never written down as a decision. Nor was the answer to the question each new ticket
raises: when an agent's order and what is happening around it disagree, which wins?

The next steps (natural-language orders, more squad behaviour, a second leader level) all build on this model, so the
team should agree on it explicitly, or replace it knowingly. This ADR records the model **as it is implemented** on
`main` (4d5fe08) and the open points. It changes no behaviour.

[`docs/squad-behaviour.md`](../squad-behaviour.md) is the catalogue of the behaviour itself (the order table, the
decision table "On a new enemy", the doctrine values). This ADR explains the structure and the priority rules, and
points there for the details.

## Decision

### 1. Behaviour is hand-written, deterministic rules in ordered systems
- Every behaviour is code in an `ISimSystem` (`src/Twin.Sim/Systems`), run once per tick in the fixed order of
  [ADR 0013](0013-system-order.md). There is no behaviour tree, state machine framework or planner. The state a rule
  needs between ticks lives on the unit or squad (`Unit.Drill`, `Squad.IsHalted`, `Squad.Advance`,
  `Squad.StrikeDecisionAt`, ...) and is part of the state hash.
- The numbers the rules use are data: doctrine records (`Doctrine`, `SquadDoctrine`, `AdvanceRules`,
  `ObservationRules`, `FiringPositionRules`, `ContactDrillRules`, `SuppressionRules`, `PermissionRules`), one set per
  simulation, reached from `SimulationConfig`.
- Rules are deterministic ([ADR 0005](0005-determinism.md)); any chance goes through `Simulation.Random`.
- The squad leader is an ordinary `Unit` with a squad role. Its decisions (halt, strike, hold, advance, distribute fire,
  report) live in the squad systems and helpers (`SquadSystem`, `SquadAdvanceSystem`/`SquadAdvancing`, `SquadAlerts` in
  `SpottingSystems.cs`, `SpotReportSystem`). The fighter's own reflexes (`ContactDrillSystem`, `FireSystem`,
  `MovementSystem`, `SpottingSystem`) apply to every unit, the leader included.

### 2. Four layers; a higher layer constrains a lower one
As in `docs/squad-behaviour.md`, "How behaviour is layered":

1. **The order** (mission), from the platoon leader or the scenario: `src/Twin.Sim/Orders/Order.cs`.
2. **Standing rules**: rules of engagement per fighter (`HoldFire`, `ReturnFire`, `FreeFire`) and the contact policy
   carried by the order (`Reconnoitre`).
3. **Decision rules**: the code in the systems.
4. **Doctrine values**: the numbers in the records above.

The product owner's principle (2026-12-02): **the platoon leader's orders stand over the squad leader's own ideas.**
Layers 1–2 constrain layer 3, never the other way round.

### 3. Interrupt and priority rules
These are the rules the code implements now. Each is pinned by scenario tests of the backlog item named.

| # | Situation | What wins | Where |
|---|---|---|---|
| P1 | A fighter on `ReturnFire` or `FreeFire`, with no `FireAt` order, comes under fire | **The drill under fire** interrupts the order: it is dropped (kept in `ContactDrill.SuspendedOrder` for its hard boundaries, and for the squad halt to take over, P4), the fighter goes prone, takes cover and returns fire, then waits for orders (0003) | `ContactDrillSystem` |
| P2 | A new order reaches a fighter in its drill | **The order**: any new order ends the drill and answers the fire, except a posture command, a squad fire distribution or cease fire, and a `Rejoin` by a member that already follows. So does a leader's bound to a member, and a new leader taking up the squad's order | `OrderSystem.cs:27-31`, `SquadSystem.cs:296-297`, `SquadSystem.cs:420-421` |
| P3 | A squad posture command reaches a member in its drill | **The drill**: the posture is kept in `PostureAfterDrill` and taken after the drill (0004 S5a2) | `SquadSystem.cs:255` |
| P4 | The leader learns of a new enemy while the squad moves | **The halt**: the squad stops, and the movement order (or the one the leader's drill dropped) is kept in `Squad.SuspendedOrder`; enemies in `HaltedFor` do not halt it again (0004 S5a1) | `SquadAlerts.Halt`, `SpottingSystems.cs:725` |
| P5 | The squad is halted | **The platoon leader's next order, or the leader's own decision after its reaction time** (`StrikeDecisionAt`), by the decision table "On a new enemy". `ResumeMovement` takes the suspended order back up (0004, 0006 A2) | `SquadAlerts.Resume`, `SpottingSystems.cs:564` |
| P6 | A platoon order reaches a squad whose leader is about to decide on its own | **The order**: it calls off `StrikeDecisionAt` (a movement order given in contact sets a new one) | `OrderSystem.cs:50`, `:80` |
| P7 | The squad's order is a hold (`Stop`, `Watch`, `Defend`, `BreakContact`, or a hold after an advance) | **The order**: `HoldsOnOrder` blocks the leader's own strike and chase; a mission on the move allows it (0006 AW8–AW10, BC3) | `OrderSystem.cs:51-57` |
| P8 | A squad is advancing by bounds and gets another movement order or a stop | **The new order** ends the advance (0006 AD8, reason `Order`) | `OrderSystem.cs:91-95`; a `BreakContact` order replaces an advance this way too |
| P9 | A squad on a `Reconnoitre` order is fired on by a strong enemy | **The leader breaks contact on its own**, by bounds away from the enemies it knows of; a weak enemy it strikes as in any contact (0006 A2e, BC5). This is the only break contact the leader starts itself (see open point 6) | `SquadAdvancing.cs:845-861` |
| P10 | A member gets a direct order from the platoon leader | **The direct order**: the member leaves the squad's control until `Rejoin` (0004 S2a) | `OrderSystem.cs:34-36` |
| P11 | A fighter with a `FireAt` order is fired on by another enemy, and its ordered target cannot be engaged now | **Return fire**, unless on `HoldFire` and while `Doctrine.ReturnFireOverridesFireAt` is true (the default) | `CombatSystems.cs:137-148`, `Command/Doctrine.cs:24` |
| P12 | Two rules change the same state in one tick | **The later system in the ADR 0013 order** sees the earlier one's write; an order is applied first in the tick | ADR 0013 |

In words: reflexes that keep a fighter alive (P1) interrupt the fighter's order; an explicit order from above ends a
reflex (P2), except posture and squad fire commands, which leave the drill running (a squad posture waits for it, P3);
the squad leader's own initiative (P4, P5, P9) fills only the room the platoon leader's order leaves (P6–P8).

### 4. How a new behaviour is added
A new behaviour is a rule in a system (a new one, placed in the ADR 0013 table, or an existing one), its numbers in a
doctrine record, its state on the unit or squad with the state hash, and its priority against the rules above stated in
its backlog item and pinned by a scenario test. If it changes one of P1–P12, this table is updated in the same pull
request.

## Alternatives considered
- **Behaviour trees** (a fixed tree of priority branches, for example "survive, react, tasks, mission, default", with
  rule leaves). They make priority explicit and visible in one place, which is their strength and the main gap in the
  current model (see Consequences). Not chosen so far because the behaviour grew one tested rule at a time, the squad
  (not only the unit) is the decision maker, and much of the behaviour is timed and shared between units (reaction
  times, fire distribution, bounds) that a per-unit tick-through tree does not express directly. Still the most likely
  structure if the rules are ever gathered into one arbitration layer (open point 1).
- **State machines or statecharts** per unit or squad. The model already has implicit states (drill stages, halted,
  advancing, holding), but they overlap: a squad can be halted and holding while a member is in its drill. A single
  explicit machine would need many combined states; hierarchical statecharts would help but add a framework for little
  gain at the current size.
- **Utility AI** (score each option, take the best). It makes behaviour harder to test as a specification: a scenario
  would assert on the outcome of a weighted sum, and small weight changes would move many tests at once. The doctrine
  for a squad leader is a decision table, not a trade-off curve, and the product owner states it that way.
- **Goal-oriented action planning (GOAP)** or other planners. Planning cost and search order make determinism and
  performance harder to guarantee, and the doctrine does not ask for plans longer than one decision.
- **A language model choosing behaviour at run time.** Not deterministic and not reproducible from the event log
  (ADR 0005, ADR 0014). A language model belongs outside the simulation, turning natural language into orders (see
  `docs/squad-behaviour.md`, "Toward natural-language control"), where its output is an order the simulation validates.

## Consequences
- Good: each rule is small, tested by scenario tests written before it, deterministic and visible in the event log. The
  four layers give natural-language control a clear target: words map to orders (layer 1) and standing rules
  (layer 2), never straight into layer 3.
- Good: doctrine values change without code changes and are pinned against the backlog's values (`SpecDefaultsTests`).
- Bad: priority is implicit. It is spread over flags (`IsHalted`, `HoldsOnOrder`, `StrikeDecisionAt`, `Quiet`,
  `FiredOn`, `MovingBack`, `Drill`, `Advance`) and over the system order. Knowing what wins in a new combination means
  reading several systems. The table in section 3 is the only overview and has to be kept up to date by hand.
- Bad: the squad leader's logic is spread over several systems and helpers, not one component that could be swapped
  for a different leader model (a human player, a scripted leader, a higher echelon).

## Open points
1. **An explicit arbitration layer.** Should the priority rules P1–P12 become one place in the code (a small priority
   list or behaviour tree per squad), so that a new rule states its place instead of adding a flag? Worth deciding
   before a second leader level (platoon) is added.
2. **The squad leader as one component.** Gather the leader's decisions behind one interface, so the leader can be a
   rule set, a human or a script. (`ScriptedLeader` in `Command/Leader.cs` already scripts the answers of the leader above the squad.)
3. **Doctrine per squad or per order.** `SquadDoctrine` is one set for the whole simulation and cannot be loaded from a
   scenario file (`ScenarioDefinition.cs:80-83`), unlike `Doctrine`. Different units or experience levels may need
   their own.
4. **One-tick lags.** ADR 0013's open questions Q1–Q3 are places where a rule sees another's write one tick late. They
   are part of the priority model and should be resolved or accepted there.
5. **Missing combinations.** P1–P12 cover what the backlog asked for. Combinations no ticket has asked about yet (for
   example a hold order given during a break-contact advance, or a direct order to the squad leader while the squad is
   halted) have no stated rule; each new ticket should name the ones it touches.
6. **The squad leader's own break contact.** Apart from a reconnoitring squad (P9), the leader never breaks contact on
   its own: backlog 0004 S6b (after casualties or a long fire fight) is not implemented. 0006 Q15 decided on 2026-12-04
   "not for now": a squad acting alone breaks contact on its own against a strong enemy, to be specified with the
   platoon-support rules (RC4). When it is, its priority against an advance and a hold order belongs in this table.
