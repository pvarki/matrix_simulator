# 0030. What a squad does in contact, given with its movement order (toiminta tulen alla)

**Status:** draft, 2026-12-30, after muzard's review on PR #132. Rules marked **[PROPOSAL]** are not decided. One squad
can be built without the planner. The platoon part needs platoon movement (PR #132), and choosing the action needs the
planner (0026).

## Story
As the platoon leader (JJ), I say in a movement order what the squad does when it meets an enemy and when it comes under
fire, so that it fixes the enemy, goes on, strikes or breaks contact as my plan needs, without waiting for a new order.

## What exists (on `main`, 2026-12-30)
- On a new enemy the squad halts, and its leader (RJ) decides after its reaction time (ADR 0017 P4, P5,
  `SquadAdvancing.Decide`). On a `MoveTo` or `MoveThroughCorridor` it strikes a weak enemy near the route (0006 AW15),
  holds and fires against a strong one (AW5), and goes on by bounds past an enemy off the route (AW15b).
- So the squad already knows all four actions, but the order cannot choose between them. To fix a weak enemy or to pass
  a strong one, the platoon leader has to send a new order after the contact.
- Being fired on changes the leader's decision only on `Reconnoitre` (RC2b, BC5).
- 0028 leaves "the platoon leader's own permission to strike, given in advance with the order" out of its scope. This
  item is that permission.

## Decided (developer, 2026-12-30)
- **Four actions:** fix, go on, strike, break contact. An order that names none works as today.
- **Two situations, each with an action of its own:** an enemy is sighted, and the squad is under fire.
- **Strike is for a weak enemy.** Against a strong one the squad fixes it and reports, both at once: no wait, as its
  leader's own judgement would end in the same (Hugo, PR #174). `Attack` stays the order to strike a strong enemy.
- **When a fixing squad has beaten every enemy it knows of,** it reports and asks its platoon leader how to go on. It
  does not take up the move by itself. With no answer, see CA12.
- **Breaking contact goes to a rally point given in the order,** or without one away from the enemy. It does not go
  straight back, so that the enemy cannot simply pursue (*Sotilaan käsikirja*).
- **In a platoon move, when the leading squad fixes an enemy, the other squads halt and wait** for the platoon leader.
  Oskari and Roope decide this if they have another view of it (open question 2).

## Rules
- **CA1 Which orders [PROPOSAL].** `MoveTo` and `MoveThroughCorridor`. The other squad orders already say what to do:
  `TakeObjective` goes on, `Attack` strikes, `Defend` holds.
- **CA2 The actions** (decided):

  | Action | Weak enemy | Strong enemy |
  |---|---|---|
  | none given | as today | as today |
  | Fix (sido) | holds and fires, no strike | holds and fires (AW5) |
  | Go on (jatka) | by bounds past it to the destination, firing, near the route too | the same (as AW16c) |
  | Strike (iske) | strikes it if on or near the route (AW14), else goes on by bounds | fixes it and reports; off the route, goes on by bounds **[PROPOSAL]** |
  | Break contact (irtaudu) | by bounds to the rally point or away (BC2, BC3), then holds | the same |

- **CA3 Sighted.** The action applies when the squad leader learns of a new enemy. The halt and the reaction time stay
  **[PROPOSAL]**, so a new order can still arrive before the squad acts (P6).
- **CA4 Under fire [PROPOSAL].** The squad is under fire when any member in action is fired at, as in RC2b. The leader
  then changes to this action after its reaction time, also in the middle of a strike or a bound. If the squad first
  learns of the enemy from its fire, this action applies at once in place of the one for a sighting. It does not change
  back in the same contact.
- **CA5 Only one given** (decided). With no action for under fire, the one for a sighting goes on. With none for a
  sighting, the leader decides as today until the squad is under fire.
- **CA6 The fighter comes first.** The drill under fire (P1) is unchanged. The action is the squad's, not the fighter's.
- **CA7 Enemies already known** (decided; changed after Hugo's review of PR #174).
  - The action for a sighting is for a new enemy. One the leader knew of when the order took effect does not start it: the
    squad goes on by bounds past it.
  - The action for under fire covers known enemies too. It starts when the squad is fired on, or at once if the squad is
    under fire when the order takes effect. An order takes 15 s on the air and can wait 120 s for a drill (0025), and the
    squad may learn of the enemy in that time.
  - After `ResumeMovement` a known enemy starts neither. Otherwise a squad told to fix could never be moved on.
- **CA8 Hold fire [PROPOSAL].** `HoldFire` stops the strike (AW18): the squad holds. The other three are carried out
  without firing.
- **CA9 How long.** The actions belong to the order and end with it. A new mission order replaces them; a posture or
  formation command does not.
- **CA10 In the order and the log [PROPOSAL].** The actions are optional fields on the two orders, as `Intent` is on
  `BreakContact`. An order without them has the same text and state hash as today, so the golden logs do not change. A
  new event says which action the leader took and why (sighted or under fire).
- **CA11 A rally point off the map** rejects the order. That it lies straight back is not checked **[PROPOSAL]**: the one
  who gives the order answers for it.
- **CA12 No answer** (decided). A squad that has asked how to go on waits 5 min **[PROPOSAL]** and keeps trying to reach
  its platoon leader or the other squads. If it reaches no one, it goes to the platoon leader's last known position and
  holds there. It does not go on with the task alone, as a squad normally cannot. A squad that has no platoon leader
  at all takes up its movement order again **[PROPOSAL]**.
- **CA13 No time limit on fixing** (decided; Hugo, PR #174). A squad that still fixes its enemy goes on doing so, also
  when its platoon leader has fallen. A timer would turn the fixing into a strike nobody ordered.

## With other items
- **0028 (no own strike).** An action given in the order is the platoon leader's decision, so carrying it out is not the
  squad's own strike. 0028's wait of 60 s is for a situation the order names no action for (decided; Hugo, PR #174): if
  the order only says what to do under fire, 0028 applies to a sighting.
- **0024 (reports).** "Reports" above means its advance and situation reports. Asking how to go on is new there. Until
  it is built, the squad logs an event, as with `SquadCannotMoveReported`. CA12 also needs the platoon leader on the map
  and a squad leader that knows where it last was; neither exists today.
- **PR #132 (platoon movement).** The platoon's order passes its actions to every squad **[PROPOSAL]**. The squad leader
  must know its whole route, or "near the route" goes wrong.
- **0026 (planner).** The planner chooses the actions, for example one squad fixes while another goes on. A person or a
  scenario can give them without it. Whether a squad that reaches no one should go on alone could be a planner choice of
  its own, see open question 1.

## Acceptance criteria (sketch)
1. Fix: a squad that sights a weak enemy near its route holds and fires, and does not strike.
2. When that enemy is out of action, the squad stays, reports and asks how to go on. `ResumeMovement` takes it on.
3. Go on: a squad that sights a strong enemy near its route goes on by bounds and reaches its destination.
4. Strike: the squad strikes a weak enemy near its route. Against a strong one it holds, fires and reports, with no wait.
5. Break contact with a rally point: the squad goes there by bounds and holds.
6. Break contact without one: the squad gets out of contact, and does not go straight back from the enemy.
7. Go on when sighted, fix under fire: the squad bounds past an enemy that does not fire, and holds when fired on.
8. Strike when sighted, break contact under fire: fire during the strike ends it, and the squad breaks contact.
9. Only fix when sighted: the squad still fixes when it is fired on.
10. Only break contact under fire: until it is fired on, the squad does as today.
11. A squad told to fix gets `ResumeMovement`: the known enemy does not halt it again, a new one does.
12. A leader on `HoldFire` does not strike, whatever the order says.
13. A member under fire does its drill as today, with each action.
14. Orders with no action: existing tests and event logs do not change.
15. In a platoon move the leading squad fixes an enemy: the other squads halt and wait.
16. A squad that knows of an enemy gets an order to break contact under fire: it does so when that enemy fires on it, and
    at once if it is under fire when the order takes effect.
17. A squad has beaten the enemy it fixed and gets no answer for 5 min: it goes to the platoon leader's last known position
    and holds. An answer in that time is followed instead.
18. The platoon leader falls while a squad fixes a weak enemy: the squad goes on fixing and does not strike.

The same pull request updates ADR 0017 (P5) and the table in `docs/squad-behaviour.md`.

## Open questions
1. **When should a squad that reaches no one go on alone** (developer, Hugo)? CA12 sends it back, but sometimes going on
   works and is the better choice. That depends on the platoon leader's intent and on the rest of the platoon, so it may
   be a planner task of its own (0026). Also open: what the squad does if only another squad answers.
2. **The other squads in a platoon move** (Oskari, Roope): halt and wait, or something else? What does the platoon do
   when a squad other than the leading one is in contact, or when the leading squad breaks contact toward it?
3. **Which way is "not straight back"?** The least angle from the enemy's direction, and what decides the side (cover,
   the platoon, the map edge). A reconnoitring squad breaks contact straight away from the enemy today (BC5). Should that
   change too?
4. **After a strike or breaking contact** the squad holds (AW4, BC3). Does it also ask how to go on, as after fixing?

## Out of scope
- How the platoon leader chooses the actions (0026, ADR 0020 step 4).
- Actions on `TakeObjective`, `Attack`, `Defend` and `Reconnoitre`.
- Support by fire: keeping an area under fire with no enemy in sight (0025).
- A squad that breaks off its attack after losses (Oskari's 0029).
