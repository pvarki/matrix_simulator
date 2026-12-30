# 0032. A squad's radio changes hands when its carrier falls

**Status:** draft, 2026-12-30. The first follow-up of pm#113; radio silence and runners come later. Rules marked
**[PROPOSAL]** are not decided. Part 1 does not depend on an open pull request (see "Parts").

## Story
As a squad, when the fighter carrying our radio falls, one of us takes the radio, so that the platoon leader's orders
reach us again and we can report.

## What exists (on `main`, 2026-12-30)
- A radio belongs to a named fighter (`Simulation.AddRadio`), at most one each. While its carrier is out of action it
  neither sends nor receives. A pinned or wounded carrier's radio works.
- Nothing moves a radio. A squad whose only radio falls is cut off for the rest of the run. An order sent to it is lost,
  and the platoon leader is not told.
- An order is for the squad, not its leader: any working radio in the squad brings it to whoever leads (0025). So the
  carrier need not be the leader.
- A successor takes command in 5 s, slower when suppressed (0004). It does not get the radio.
- Nobody goes to a fallen squad mate or takes anything from one. On Oskari's branch `feature/0029-defence-fire` a member
  short of rounds takes those of a fallen mate within 10 m, in a lull of 30 s, without moving (0029 AM6). Nobody takes
  over a machine gun there either.
- A squad on a movement order halts for a fallen member (0004 SM9). One advancing by bounds goes on without it (0006
  AD2), so it can leave the radio behind.

## Decided before
- Moving a radio takes time, depending on the radio (pm#113).
- A message on the air or waiting when its sender falls is lost (0027).

## Decided (developer, 2026-12-30)
- **A member beside the fallen carrier takes the radio also under fire,** once its own drill allows it (RH3).
- **The nearest member takes it,** not the new leader (RH2). It is faster and leaves the leader free to lead.

## Doctrine
The manual pages cited in 0027 say that the platoon leader's runners can stand in for its signaller. No source has been
found for who takes a squad's radio, when, or how long it takes. **The rules and values below are not from the manuals.**

## Rules
- **RH1 When it is taken [PROPOSAL].** When a squad's carrier is out of action and nobody else in the squad has a working
  radio on that net. The radio itself is never damaged.
- **RH2 Who takes it** (decided). The nearest member able to. It need not be the leader. Able means: in action, not
  pinned, under the squad's control (not on a direct order), and carrying no radio **[PROPOSAL]**. At equal distances
  the first in squad order **[PROPOSAL]**.
- **RH3 Beside the fallen, also under fire** (decided). A member beside it takes it even while the squad is fired on, but
  its own safety comes first: it is not suppressed, and it is out of the drill or at `ReturningFire`. Beside is within
  10 m **[PROPOSAL]**, as in 0029.
- **RH4 Farther away, only in a lull [PROPOSAL].** With nobody within 10 m, a member up to 50 m away goes to the radio once
  neither it nor any other member has fired or been fired on for 30 s. It does not cross a hard boundary. It then goes
  back to its place.
- **RH5 How long [PROPOSAL].** The taker's reaction time (0004), then 10 s for the handheld. The time belongs to the radio
  set, so a heavier set can take longer. The taker stays still and does not fire meanwhile. Taking the radio at up to
  10 m is a simplification: the 10 s covers reaching it.
- **RH6 Interrupted [PROPOSAL].** If the taker is hit or suppressed, goes into the drill, or gets an order or a bound, it
  stops. The next attempt starts from the beginning, by whoever is then nearest.
- **RH7 Without a leader too [PROPOSAL].** The taker acts on its own, without a command. The takeover of command and of the
  radio run side by side, and neither waits for the other.
- **RH8 The same radio.** It keeps its net and its set **[PROPOSAL]**. Its reach is worked out from the new carrier's
  position. What the fallen carrier had received stays with that fighter; an order that had arrived waits at the squad
  (0025).
- **RH9 Messages [PROPOSAL].** The lost message is not sent again. The new carrier hears a message whose time on the air
  ends after it has the radio, as 0027 decides reception at that moment. An order sent earlier stays lost.
- **RH10 An answer nobody could send [PROPOSAL].** If an order lapsed or was refused while the squad had no working radio,
  the new carrier tells the platoon leader once it has the radio.
- **RH11 Nobody can take it [PROPOSAL].** The radio stays with the fallen, and the squad is cut off as today. It is taken
  as soon as somebody meets RH2 to RH4, with no time limit.
- **RH12 Log.** Two new events: a member starts taking a radio, and a radio has changed hands (from whom, to whom, the
  net) **[PROPOSAL]**. One golden line each (ADR 0014).
- **RH13 Determinism.** Who carries which radio is already in the state hash. The taking under way (who, from whom, when
  it is done) and RH10's unsent answers are added. Nothing is drawn at random (ADR 0018).

**Priority (ADR 0017):** the drill (P1) and any order (P2) come before taking the radio, and it comes before the
member's free fire. A new row in the table, in the same pull request. If the rule gets a system of its own, ADR 0013
gets a row too.

## Handing it over on purpose: later
A leader giving its radio to someone else, or getting it back from the taker, is left out of the first version:
- The squad does not need it: any working radio in the squad serves the leader.
- The old carrier is alive, so its messages on the air, in the queue and due as a relay need rules of their own. In
  PR #130 the net looks up the sender's radio when a message ends; without such rules that lookup would fail.

## Parts
| Part | Content | Waits for |
|---|---|---|
| **1** | Taking it from beside (RH1–RH3, RH5–RH9, RH11–RH13), one time for every radio | Nothing. The spec can start now. The code touches the same files as PR #130, so writing it after that merge saves conflicts |
| **2** | The time on the radio set (RH5); the set moves with the radio (RH8) | PR #130 (`RadioSet`) |
| **3** | The unsent answer (RH10) | PR #175 (lapses), part 1 |
| **4** | Going to it in a lull (RH4) | Part 1. Best after 0029, to share its "lull" |

In file and wedge, neighbours are 10 m apart, in open line 8 m, but a drill spreads them. The first scenario runs
should measure how often somebody is within 10 m: that tells how much part 4 is needed.

## With other items
- **0024 (reports; the platoon is PR #132).** Its reports are sent by the squad leader. They must go out through any
  working radio in the squad, as 0025's answers do, or a squad whose rifleman has the radio still cannot report. An "on
  the net again" report from the new carrier would tell the platoon leader to repeat a lost order; it belongs there.
- **0025 (PR #175).** The squad's answer already goes through any member with a working radio on the net, so a new carrier
  is found without a change. An order can wait 120 s, so a radio taken in time still carries the news of a lapse.
- **0027 task 2 (PR #130).** A relay whose carrier falls is still dropped. An order the fallen carrier had heard can reach
  the new one again by relay; 0025 takes each order only once.
- **0029.** The same "beside" and "lull" values, kept in one place once both are on `main`.
- **0012 (withdrawal).** A carrier carried away takes its radio along, unless somebody has taken it first.
- **Related, not solved here:** acknowledging orders, and an old relayed order overriding a newer one (Hugo on pm#113). A
  follow-up of 0025.

## Acceptance criteria (sketch)
Part 1:
1. The leader falls with the squad's only radio, a member 5 m away: that member has the radio after its reaction time and
   10 s, and an order sent after that reaches the squad.
2. An order whose time on the air ends before that is lost, and does not arrive later.
3. Of two members within 10 m the nearer takes it; at equal distances the first in squad order.
4. The squad has another working radio on the net: nobody takes the fallen one's.
5. A member in the drill before `ReturningFire`, or suppressed, does not start. It does once that is over, also while the
   squad is still fired on.
6. The taker falls or is suppressed halfway: the radio has not moved, and the next attempt takes the full time.
7. The successor takes command at the same time as without a radio to take.
8. Nobody is within 10 m: the squad stays cut off, and nobody moves.
9. A member of another squad does not take it.
10. The log shows the start and the change of hands. The state hash differs while a taking is under way.
11. Scenarios without radios: event logs do not change.

Later parts:

12. A set with a longer time takes longer to change hands, and the new carrier sends with the same set.
13. An order lapses while the squad has no radio: the platoon leader hears of it after the radio is taken.
14. In a lull a member 30 m away goes to the radio, takes it and returns to its place. Under fire it does not go.

No existing test should change, on `main` or in PR #175: where a squad's only radio falls with its carrier, the
nearest member is 20 m away and the squad is still under fire.

## Open questions
1. **From farther away** (developer; Hugo in review)? RH4 waits for a lull. The alternatives: go for the radio under fire
   too, or never go for it.
2. **How long does it take** (someone who knows the radios)? 10 s is a guess for a handheld worn by a fallen fighter.
3. **Must the leader be near the carrier** (developer, Hugo)? Today an order heard by any member reaches the leader at
   once, however far apart they are. That matters more once a rifleman carries the radio. Voice range is 30 m (0004).

## Out of scope
- Runners and radio silence (pm#113): items of their own. A runner builds on 0024's reports.
- The platoon leader's own radio, and who takes over when the platoon leader falls (0024).
- A radio broken by a hit, taken by the enemy, or given by another squad.
- Taking over a machine gun or other equipment, and casualty care (0004 CC, 0012).
