# 0031. Support by fire: one squad fires so that another can move (tulituki)

**Status:** draft, 2026-12-30. Rules marked **[PROPOSAL]** are not decided. One supporting squad can be built without
the planner. The planner (0026) uses it, and the platoon leader hears about it once 0024's reports exist.

## Story
As the platoon leader (JJ), I order one squad to take a position and keep an enemy or an area under fire while another
squad crosses open ground or assaults, so that the enemy keeps its head down also when nobody sees it.

## What exists (on `main`, 2026-12-30)
- `Defend(position)` takes a squad to a point, where it holds, fires at enemies it sees, and neither strikes nor chases
  (0006 AW10). When the enemy goes to ground, the fire stops, just when the other squad crosses (0025).
- The machine gunner can fire at a place where it sees nobody (direction fire, 0016), but only while another team **of
  its own squad** bounds. Another squad's move starts nothing.
- Riflemen fire only at enemies they have spotted.
- Nobody fires with an own fighter within 30° of the line of fire, out to the weapon's range (0003 LF). A fallen one
  counts too.
- The gun has 500 rounds in bursts of 5 and keeps 20 % in reserve: 80 bursts. That is 2 min 40 s at a burst every 2 s
  and 6 min 40 s at one every 5 s, the two rates of 0016.
- An order takes 15 s on the air (0027), so fire cannot be stopped at once by radio.

## Decided earlier
- Support by fire is a squad order of its own, with its own item (0025, Hugo's review of PR #123). Id, sender and the
  trip over the net are on `PlatoonOrder`, not on this order.
- 0026 waits for this item to say "in position and firing" instead of "in position".

## Decided (developer, 2026-12-30)
- **The fire opens on the platoon leader's word,** not when the squad is in position. Then it surprises the enemy just
  as the other squad starts.
- **A fallen own fighter in the line of fire stops the support in that direction,** as in 0003. The exception is one known
  to be dead. That is for later: the simulation knows only "out of action", not who is dead (question from Hugo, PR #176).

## Rules
- **SF1 The order [PROPOSAL].** `SupportByFire(Position, Target, WidthMeters)`: where to fire from, the middle of the
  target, and its width across the line of fire. Only a squad's leader takes it. Rejected if a point is off the map, the
  width is not above 0, or the target is out of the machine gun's range from the position.
- **SF2 On the way.** The squad goes there as on `Defend`: in formation, by bounds in contact. It neither strikes nor
  chases on its own.
- **SF3 In position [PROPOSAL].** Members take firing positions near the point, facing the target, and stay near it: no
  one moves forward for a better shot. They do not dig.
- **SF4 Opening fire** (decided: on the platoon leader's word). In position the squad reports that it is ready and holds
  its fire. It opens fire on a second, short order, `OpenSupportFire` **[PROPOSAL]**. If that order comes before the
  machine gunner is in position, the fire opens as soon as it is.
- **SF4b Waiting for the word [PROPOSAL].** Until then no one fires at an enemy just because it is in sight. A member
  that is fired on fires back and does its drill as today; that does not open the support.
- **SF5 What it fires at [PROPOSAL].** Once the fire is open, anyone in the squad fires at enemies it sees, those in the
  target first. The machine gunner also walks direction bursts across the target when it sees nobody there, and also
  when it knows of no enemy there: the order is reason enough. With an enemy in sight in the target, half the bursts are
  aimed (CF11).
- **SF6 The fighter comes first.** Return fire and the drill under fire (P1) go before the support, as in 0016 CF2.
- **SF7 Rate [PROPOSAL].** A burst every 2 s for the first minute after opening, then every 5 s: 30 + 50 bursts, a bit
  over 5 min. The crossing uses some of the dense minute, see "The delay before the crossing".
- **SF8 Own troops [PROPOSAL].** The 30° rule stands. As own troops come into the line of fire, the fire shifts to the
  part of the target that is still clear, and lifts when none is. It starts again when a part is clear. A fallen fighter
  counts as own troops (decided).
- **SF9 A new target [PROPOSAL].** A new `SupportByFire` from the same position shifts the fire, and the squad does not
  move. Fire that is open stays open. `Defend` at the same position lifts it: the squad holds and fires only at what it
  sees.
- **SF10 Hold fire [PROPOSAL].** A member on `HoldFire` does not fire, as today: the order does not change the rules of
  engagement.
- **SF11 How long.** Until the next mission order. At the ammunition reserve the support ends, but the squad holds its
  position and fires back at its attackers.
- **SF12 Reports [PROPOSAL].** The squad reports that it is ready, that it is firing, and that the support has stopped
  and why: own troops in the way, ammunition, or no machine gunner in action. Until 0024's reports exist these are
  events.
- **SF13 Without a machine gunner [PROPOSAL].** The squad takes the order and its riflemen fire at what they see, but it
  reports that it cannot keep the target under fire. Nobody picks up the gun.

## Where the supporting squad must stand
The 30° rule decides how close the assault can come before the fire lifts. With the assault coming in from the side,
at right angles to the line of fire:

| Distance from the gun to the target | Fire lifts when the assault is this close to the aim point |
|---|---|
| 100 m | 58 m |
| 150 m | 87 m |
| 200 m | 115 m |
| 300 m | 173 m |

So the farther the support stands, the earlier it goes quiet, and the assault runs the last stretch without it. A
supporting squad right behind the assault cannot fire at all. See open question 2.

## The delay before the crossing
The crossing starts when the platoon leader has heard "firing" and its order has reached the other squad. The dense fire
of SF7 lasts 60 s from the opening.

| Links | Report | Order | Dense fire left when the crossing squad gets its order |
|---|---|---|---|
| Direct, the normal case at platoon distances | 5 s | 15 s | about 40 s |
| Both messages relayed (0027 task 2) | 15 s | 35 s | about 10 s |

A busy net adds to this. Fine for the first version (Hugo, PR #176), but it is to be measured. If it matters, the
crossing squad could get its order in advance and start when it hears the support open fire.

## With other items
- **0016.** This is its "ordered direction fire" (D3). The walk over the target, the pressure and the small hit chance
  are reused; only the zone comes from the order and not from known enemies.
- **0025.** Both orders are added to the ones a platoon leader may give. `SupportByFire` is a mission order, so it
  replaces a waiting mission. `OpenSupportFire` is not: it waits behind the `SupportByFire` it belongs to.
- **0026.** The plan gets one more step: support in position, then open fire, then the crossing. Each waits for the
  squad's report on the one before. The position comes from the terrain service.
- **0028.** The squad does not strike on its own under this order.
- **0029 (Oskari).** Fire thins out with distance there. Fire on this order must not, or it stops suppressing (0029 Q4
  asks the same about cover fire).
- **0030.** Its "fix" is what a moving squad does on contact. This is a task given in advance, with or without an enemy
  in sight.

## Acceptance criteria (sketch)
1. A squad given the order goes to the position, takes firing positions facing the target and reports that it is ready.
2. It holds its fire there, also at an enemy it sees, until `OpenSupportFire` comes. Then it fires.
3. `OpenSupportFire` that comes on the way there takes effect once the machine gunner is in position.
4. A member fired on while waiting fires back and does its drill, and the support stays closed.
5. The machine gunner keeps firing at the target when the enemy there goes out of sight.
6. It fires at the target also when the squad knows of no enemy there.
7. An enemy in the target is suppressed while another squad crosses open ground in front of it. With `Defend` instead,
   it is not.
8. The squad neither strikes nor chases, whatever it sees.
9. A member under fire does its drill first, and the support goes on after it.
10. Own troops in part of the target: the fire shifts to the rest. In all of it: the fire lifts and nobody fires toward
    them.
11. The fire starts again when own troops have left the line of fire. It does not while one lies fallen there.
12. At the reserve the support ends, the squad stays and still fires back.
13. A new target from the same position shifts the fire, and no one leaves the position.
14. The squad reports that it is firing, and that it has stopped, with the reason.
15. The machine gunner falls: the squad reports that it cannot keep the target under fire.
16. `SupportByFire` is rejected for a point off the map and for a target out of range. `OpenSupportFire` is rejected for
    a squad that has no `SupportByFire`.
17. Sent over the net, both orders work as any other platoon order (0025).

The same pull request updates the order tables in `docs/squad-behaviour.md` and ADR 0017 (P7, P16).

## Open questions
1. **What if the word never comes** (developer, Hugo)? The platoon leader falls, or the radio fails. Proposal: the squad
   goes on waiting. Or does it open fire on its own, for example when the other squad comes under fire?
   Hugo agrees with the proposal (PR #176): the squad has an instruction and may fire back (SF4b). If the word is lost
   on the way, the platoon leader notices that no "firing" report comes (0026's answer limit).
2. **Is 30° right for support by fire** (product owner; also 0016 Q1)? A smaller angle keeps the fire up longer but
   brings it closer to own troops. The simulation has no hits on own troops, so it cannot show the risk.
3. **How does the platoon leader lift the fire in time** (developer, Hugo)? An order takes 15 s on the air. SF8 does it
   without an order. Is that enough, or is an agreed signal needed? The same 15 s delays the opening, so the planner has
   to give that order early. Hugo (PR #176): SF8 is enough for the first version, since it needs no order.
4. **How many squads support, and with what** (Oskari, Roope)? Are two guns on one target ordered as two orders, one per
   squad?
5. **Rate and length** (someone who knows the subject): is a minute of dense fire and then a slower rate right, and
   should the platoon leader choose it?
6. **Do riflemen fire at the area too** (product owner; 0016 D2)? Proposal: no, not in the first version.

## Out of scope
- Choosing the position, the target and the moment (0026).
- Indirect fire, smoke and heavier weapons outside the squad.
- Opening fire at an agreed time or on a signal other than the order.
- Picking up a fallen gunner's weapon, and ammunition supply.
- Hits on own troops.
- Telling a dead fighter from a wounded one, and firing past the dead.

## Doctrine
Not filled yet: nothing above is taken from the manuals. To check: how a squad is ordered to support by fire, when fire
is shifted and lifted before an assault, and the safety angle past own troops.
