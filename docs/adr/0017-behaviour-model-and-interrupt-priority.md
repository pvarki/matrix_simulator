# 0017. Behaviour model: ordered rule systems, and how contact interrupts orders

- Status: Proposed (until the team has reviewed it). The principle in section 2 is decided (open point 8).
- Date: 2026-12-04

## Context
Agents already do a lot on their own: a fighter under fire drops to the ground and returns fire, a squad leader halts
the squad when it learns of an enemy and then decides whether to strike, hold or break contact, and a squad advances by
bounds or defends an area. All of it was built ticket by ticket (backlog 0003–0009) as code in the systems, with the
numbers in doctrine records. The model behind it was never written down as a decision. Nor was the answer to the
question each new ticket raises: when an agent's order and what is happening around it disagree, which wins?

The next steps (natural-language orders, more squad behaviour, a second leader level) all build on this model, so the
team should agree on it explicitly, or replace it knowingly. This ADR records the model **as it is implemented** on
`main` (599d9c9) and the open points. It changes no behaviour.

**What this ADR does not decide.** Two questions are left to ADRs of their own:
- whether agents should decide on what they *believe* rather than on the true state (today some decision rules read
  the true positions of enemies; see Consequences), and how randomness is split into streams: decided in
  [ADR 0019](0019-agents-decide-on-belief.md) and [ADR 0018](0018-keyed-random-streams.md);
- what decides behaviour in future: hand-written rules only (today), a **hybrid** (rules for the fighter's reflexes, a
  planner for the squad leader's goals that gives orders through the existing order path), or a planner for
  everything. Proposed in [ADR 0020](0020-hybrid-decision-model.md): the hybrid, with an HTN planner for leaders,
  the platoon leader first.

Whatever is chosen, the priority rules in section 3 are today's behaviour, pinned by scenario tests. A new model keeps
each of them or changes it knowingly, with its changed tests reviewed by a person (golden rule 5).

[`docs/squad-behaviour.md`](../squad-behaviour.md) is the catalogue of the behaviour itself (the order table, the
decision table "On a new enemy", the doctrine values). This ADR explains the structure and the priority rules, and
points there for the details.

## Decision

### 1. Today, behaviour is hand-written, deterministic rules in ordered systems
- Every behaviour is code in an `ISimSystem` (`src/Twin.Sim/Systems`), run once per tick in the fixed order of
  [ADR 0013](0013-system-order.md). There is no behaviour tree, state machine framework or planner. The state a rule
  needs between ticks lives on the unit or squad (`Unit.Drill`, `Squad.IsHalted`, `Squad.Advance`,
  `Squad.StrikeDecisionAt`, `Squad.Defence`, ...) and is part of the state hash.
- The numbers the rules use are data: doctrine records (`Doctrine`, `SquadDoctrine`, `AdvanceRules`,
  `ObservationRules`, `FiringPositionRules`, `ContactDrillRules`, `SuppressionRules`, `PermissionRules`), one set per
  simulation, reached from `SimulationConfig`.
- Rules are deterministic ([ADR 0005](0005-determinism.md)); any chance goes through a stream keyed by entity and
  purpose, `Simulation.RandomFor` ([ADR 0018](0018-keyed-random-streams.md); until backlog 0015 R1, one shared
  `Simulation.Random`). Today the only draw is the hit roll (`FireSystem`, the shooter's `Fire` stream); no decision
  rule draws.
- The squad leader is an ordinary `Unit` with a squad role. Its decisions (halt, strike, hold, advance, place the squad
  in an area, distribute fire, report) live in the squad systems and helpers (`SquadSystem`,
  `SquadAdvanceSystem`/`SquadAdvancing`, `SquadDefending`, `SquadAlerts` in `SpottingSystems.cs`, `SpotReportSystem`).
  The fighter's own reflexes (`ContactDrillSystem`, `FireSystem`, `MovementSystem`, `SpottingSystem`) apply to every
  unit, the leader included.

### 2. Four layers; a higher layer constrains a lower one
As in `docs/squad-behaviour.md`, "How behaviour is layered":

1. **The order** (mission), from the platoon leader or the scenario: `src/Twin.Sim/Orders/Order.cs`.
2. **Standing rules**: rules of engagement per fighter (`HoldFire`, `ReturnFire`, `FreeFire`) and the contact policy
   carried by the order (`Reconnoitre`).
3. **Decision rules**: the code in the systems.
4. **Doctrine values**: the numbers in the records above.

The principle, recorded in `docs/squad-behaviour.md` (2026-12-02): **the platoon leader's orders stand over the squad
leader's own ideas.** Layers 1–2 constrain layer 3, never the other way round. Decided by the development team
(2026-12-19, open point 8); the earlier mark "product owner" was never confirmed.

### 3. Interrupt and priority rules
These are the rules the code implements now. Each is pinned by scenario tests of the backlog item named. The "Where"
column names members, not lines, as of commit `599d9c9`.

| # | Situation | What wins | Where |
|---|---|---|---|
| P1 | A fighter on `ReturnFire` or `FreeFire`, with no `FireAt` order, comes under fire | **The drill under fire** interrupts the order: it is dropped (kept in `ContactDrill.SuspendedOrder` for its hard boundaries, and for the squad halt to take over, P4), the fighter goes prone, takes cover and returns fire, then waits for orders (0003). On its team's bound under fire (0006 A4, BF1), or coming level (0006 A2g, CL3), a member drops and fires its snap shots only: once it has reported contact, the order answers the fire and the member goes on (on a bound or by rushes, rush by rush), without the move to cover or the wait. In a dug-in pit from which it can fire at an attacker, or in which no attacker sees it, it stays there and returns fire (0029 SP1, SP4) | `ContactDrillSystem`; `FiringPositionSystem` (bound under fire, coming level) |
| P2 | A new order reaches a fighter in its drill | **The order** ends the drill and answers the fire; `DefendArea` and `DefendPosition` do so like any other order. The exceptions are `SetPosture`, `SetSquadPosture`, `DirectSquadFire`, `SquadCeaseFire`, a machine gunner's cover command (`CoverBound`, 0016), and a `Rejoin` by a member that already follows; these leave the drill running. `SetSquadFormation` and a unit `CeaseFire` are not exceptions: they end the drill (open point 7). A leader's bound to a member, and a new leader taking up the squad's order, end it too | `OrderSystem.Update`; `SquadSystem.CarryOut` (bound); `SquadSystem.GiveOrder` |
| P3 | A squad posture command reaches a member in its drill | **The drill**: the posture is kept in `PostureAfterDrill` and taken after the drill (0004 S5a2) | `SquadSystem.CarryOut` |
| P4 | The leader learns of a new enemy | **The halt**: the squad is halted (`IsHalted`), moving or not; if it was moving, the movement order (or the one the leader's drill dropped) is kept in `Squad.SuspendedOrder`. Enemies in `HaltedFor` do not halt it again (0004 S5a1) | `SquadAlerts.Halt` (`SpottingSystems.cs`) |
| P5 | The squad is halted | **The platoon leader's next order, or the leader's own decision after its reaction time** (`StrikeDecisionAt`), by the decision table "On a new enemy". `ResumeMovement` takes the suspended order back up (0004, 0006 A2) | `SquadAlerts.Resume`; `SquadAdvancing.Decide` |
| P6 | A platoon order reaches a squad whose leader is about to decide on its own | **The order**: it calls off `StrikeDecisionAt` (a movement order given in contact sets a new one) | `OrderSystem.Update` |
| P7 | The squad's order is a hold (`Stop`, `Watch`, `Defend`, `BreakContact`, `DefendArea`, or a hold after an advance) | **The order**: `HoldsOnOrder` blocks the leader's own strike and chase; a mission on the move allows it (0006 AW8–AW10, BC3; for `DefendArea`, 0009, not pinned by a test yet) | `OrderSystem.Update`; `SquadAdvancing.Decide` |
| P8 | A squad is advancing by bounds and gets another movement order or a stop | **The new order** ends the advance (0006 AD8, reason `Order`); a `BreakContact` or `DefendArea` order replaces an advance this way too | `OrderSystem.Update` |
| P9 | A squad on a `Reconnoitre` order is fired on by a strong enemy | **The leader breaks contact on its own**, by bounds away from the enemies it knows of; a weak enemy it strikes as in any contact (0006 A2e, BC5). This is the only break contact the leader starts itself (open point 6) | `SquadAdvancing.Decide` |
| P10 | A member gets a direct order from the platoon leader | **The direct order**: the member leaves the squad's control until `Rejoin` (0004 S2a) | `OrderSystem.Update` |
| P11 | A fighter with a `FireAt` order is fired on by another enemy, and its ordered target cannot be engaged now | **Return fire** at the nearest attacker, if the fighter is not on `HoldFire` and `Doctrine.ReturnFireOverridesFireAt` is true (the default); otherwise it waits for its ordered target. While the ordered target can be engaged, the order wins | `FireSystem.ChooseTarget`; `Doctrine.ReturnFireOverridesFireAt` |
| P12 | The squad leader is on `HoldFire` | **The rules of engagement**: no own strike; the platoon leader's `Attack` still applies (0006 AW18) | `SquadAdvancing.Decide` |
| P13 | The squad is reconnoitring and has not been fired on (`Quiet`), or is advancing and not holding | **The order**: no own strike decision (0006 A2d; A1) | `SquadAdvancing.Decide` |
| P14 | Two rules change the same state in one tick | **The later system in the ADR 0013 order** sees the earlier one's write; an order is applied first in the tick | ADR 0013 |
| P15 | A squad defending an area (`DefendArea`) gets another order | **Another mission order or a `Stop` to the leader** ends the defence: an assignment on its way is called off and the members leave their positions; a new `DefendArea` replaces it. Any other order to the leader (a posture, formation or fire command, `ResumeMovement`, or an order for the leader alone: `FireAt`, its own `DefendPosition`) leaves the defence standing (0009 SO1–SO3; only the posture command is pinned by a test) | `OrderSystem.Update`; `SquadDefending.End` |
| P16 | Another team of the squad bounds and the machine gunner has no target of its own (cover fire on, 0016) | **In this order:** a `FireAt` order, the drill and return fire at its own attacker, hold fire, the reserve and a squad cease fire, then **the cover fire**, which takes the place of free fire during the bound (CF2) | `FireSystem.ChooseTarget`, `FireSystem.Free` |
| P17 | Own troops blocked a machine gunner's cover fire during the bound just over (0016) | **The gunner's team bounds next**, ahead of the turn order, unless the place it stepped aside to lets it fire at more aim points than its spot in that bound (CF5b) | `SquadAdvancing.GunnerBoundsNext` |
| P18 | An attacking squad has a third of its members out of action (0029) | **The attack**, until the platoon leader gives leave to break off; then the squad breaks contact and goes back to where the attack started (BO1–BO4) | `SquadAdvancing.BreaksOff` |

In words: reflexes that keep a fighter alive (P1) interrupt the fighter's order; an explicit order from above ends a
reflex (P2), except posture and squad fire commands, which leave the drill running (a squad posture waits for it, P3);
the squad leader's own initiative (P4, P5, P9) fills only the room the platoon leader's order and rules of engagement
leave (P6–P8, P12, P13, P15).

### 4. How a new behaviour is added
A new behaviour is a rule in a system (a new one, placed in the ADR 0013 table, or an existing one), its numbers in a
doctrine record, its state on the unit or squad with the state hash, and its priority against the rules above stated in
its backlog item and pinned by a scenario test. If it changes one of P1–P15, this table is updated in the same pull
request.

## Alternatives considered
These are the structures considered for the model this ADR records. They are not rejected for good: the choice of a
future decision model (rules, hybrid or planner) is decided separately, in [ADR 0020](0020-hybrid-decision-model.md)
(see Context).

- **A hybrid: reflex rules plus a planner for the squad leader** (for example a hierarchical task network, HTN, that
  turns a mission into squad orders and plans again when something changes). The current code already has its shape:
  the drill under fire is a reflex that drops the order and then waits for orders (P1), and the squad leader's own
  decisions already sit below the platoon leader's orders with stated priority (P5–P8, P12, P13). Today they act on
  the squad directly, not through validated orders; a planner would issue orders instead. Not built so far because
  no ticket has asked for a mission above today's orders; it can be added on top of this model step by step, starting
  with one fixed plan, which is the rules model itself. If it is chosen, P2 (any order ends the drill) needs a rule
  for when a planner may give an order (open point 9).
- **Behaviour trees** (a fixed tree of priority branches, for example "survive, react, tasks, mission, default", with
  rule leaves). They make priority explicit and visible in one place, which is their strength and the main gap in the
  current model (see Consequences). Not chosen so far because the behaviour grew one tested rule at a time, the squad
  (not only the unit) is the decision maker, and much of the behaviour is timed and shared between units (reaction
  times, fire distribution, bounds) that a per-unit tick-through tree does not express directly.
- **State machines or statecharts** per unit or squad. The model already has implicit states (drill stages, halted,
  advancing, holding), but they overlap: a squad can be halted and holding while a member is in its drill. A single
  explicit machine would need many combined states; hierarchical statecharts would help but add a framework for little
  gain at the current size.
- **A planner for everything** (utility AI, HTN or goal-oriented action planning, GOAP, for every agent, reflexes
  included). The most flexible, but the drill's step-by-step scenario tests would become outcome tests, orders would
  become goals, and the system order of ADR 0013 would change to one decision step. Utility AI in particular makes
  behaviour harder to test as a specification: a scenario would assert on the outcome of a weighted sum, and small
  weight changes would move many tests at once; the squad leader's doctrine is written as a decision table. Any
  planner must stay deterministic: ties broken by id, search limited by node count, never by clock time (ADR 0005).
- **A language model choosing behaviour at run time.** Not deterministic and not reproducible from the event log
  (ADR 0005, ADR 0014). A language model belongs outside the simulation, turning natural language into orders (see
  `docs/squad-behaviour.md`, "Toward natural-language control"), where its output is an order the simulation validates.

## Consequences
- Good: each rule is small, tested by scenario tests written before it, deterministic and visible in the event log. The
  four layers give natural-language control a clear target: words map to orders (layer 1) and standing rules
  (layer 2), never straight into layer 3.
- Good: doctrine values change without code changes and are pinned against the backlog's values (`SpecDefaultsTests`).
- Bad: priority is implicit. It is spread over flags (`IsHalted`, `HoldsOnOrder`, `StrikeDecisionAt`, `Quiet`,
  `FiredOn`, `MovingBack`, `Drill`, `Advance`, `Defence`) and over the system order. Knowing what wins in a new
  combination means reading several systems. The table in section 3 is the only overview and has to be kept up to
  date by hand.
- Bad: the squad leader's logic is spread over several systems and helpers, not one component that could be swapped
  for a different leader model (a human player, a scripted leader, a planner, a higher echelon).
- Bad: some decision rules read the true state, not what the agent knows. The squad leader's halt and decision start
  from what it knows (`Unit.KnownEnemies`), but the drill's cover and firing-position search judges against the true
  positions of its attackers (`CoverSearch`, `attacker.Position`), and `KnownEnemies` holds a position only, with no
  time, source or uncertainty. The priority rules do not depend on this, but the inputs of P1, P4, P5 and P9 would
  change if decisions moved onto belief (see Context).

## Open points
1. **An explicit arbitration layer.** Should the priority rules P1–P15 become one place in the code (a small priority
   list, a behaviour tree, or the reflex/planner split of a hybrid), so that a new rule states its place instead of
   adding a flag? Part of the decision on the future decision model (see Context); worth making before a second leader
   level (platoon) is added. **Proposed in ADR 0020** (section 5): the reflex/planner split; the priority rules
   stay in the systems, and a planner meets them only through the order path.
2. **The squad leader as one component.** Gather the leader's decisions behind one interface, so the leader can be a
   rule set, a human or a script. (`ScriptedLeader` in `Command/Leader.cs` already scripts the answers of the leader
   above the squad.) **Proposed in ADR 0020** (section 5): one leader interface; the platoon leader is built behind it,
   the squad leader moves behind it when a backlog item touches its decisions.
3. **Doctrine per squad or per order.** `SquadDoctrine` is one set for the whole simulation and cannot be loaded from a
   scenario file (`ScenarioDefinition.SquadDoctrine`); nor is `Doctrine.Drill` (`ContactDrillRules`), while the rest of
   `Doctrine` is. Different units or experience levels may need their own.
4. **One-tick lags.** ADR 0013's open questions Q1–Q3 are places where a rule sees another's write one tick late. They
   are part of the priority model and should be resolved or accepted there.
5. **Missing combinations.** P1–P15 cover what the backlog asked for. Combinations no ticket has asked about yet (for
   example a hold order given during a break-contact advance, or a direct order to the squad leader while the squad is
   halted) have no stated rule; each new ticket should name the ones it touches. Some are known and left for later: a
   squad defending an area that is fired on keeps its `DefendArea`, but the drill ends a member's `DefendPosition` for
   good and the squad is not placed again until its next order (0009, left for stage D4).
6. **The squad leader's own break contact.** Apart from a reconnoitring squad (P9), the leader never breaks contact on
   its own: backlog 0004 S6b (after casualties or a long fire fight) is not implemented. 0006 Q15 decided on 2026-12-04
   "not for now": a squad acting alone breaks contact on its own against a strong enemy, to be specified with the
   platoon-support rules (RC4). When it is, its priority against an advance and a hold order belongs in this table.
7. **Formation and unit cease-fire orders end the drill.** `OrderSystem.Update` lets `SetSquadFormation` and a unit
   `CeaseFire` end a drill under fire (P2), although elsewhere in the same method it treats both as orders that keep the
   current state (the reconnaissance flags, the watch). Whether that is intended is not recorded; if not, it is a
   behaviour change for a ticket, test first.
8. **Who set the principle in section 2. Decided** (development team, 2026-12-19): the team sets it, and it stands as
   written. `docs/squad-behaviour.md` attributed it to the product owner; backlog 0006 ("Who decided") says such older
   marks most likely record the developer's decisions.
9. **Orders from a planner during a drill.** Under P2 any new order ends a fighter's drill. If a planner (hybrid) starts
   to give orders, it needs a rule: wait until the drill waits for orders, or let some orders through as today's
   posture and squad fire commands are. **Proposed in ADR 0020** (section 5): a planner's order waits at
   the squad until the drill returns fire (or its short drill ends) in every unit the order reaches, with a time limit;
   in the first version this holds for the orders P2 lets through too. Orders from a person keep P2.
10. **Rejected orders.** `OrderValidator` rejects an invalid order by throwing `OrderRejectedException`. That is enough
    for a person or a scenario file, but a leader that decides on its own (a planner especially) needs the rejection
    and its reason back, so it can choose again. **Proposed in ADR 0020** (section 5): a call that returns the rejection with
    a reason from a closed set, logged as an event by that call only; the throwing `Simulation.Issue` stays.
