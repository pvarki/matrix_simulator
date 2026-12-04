# 0008. Withdrawal (*vetäytyminen*): the squad leader breaks contact after casualties or with its ammunition spent, and takes its wounded along

**Status:** decided by the product owner on 2026-12-04 (when, with whose permission, where to, the wounded taken along);
the details below marked **[PROPOSAL]** and the open questions are to settle in the spec phase. Its own pull request,
after 0006 A2e2. Builds on [0006 A2e](0006-caterpillar-advance.md) (`BreakContact`, a squad breaking contact on its own,
BC5), [0004](0004-squad-movement-and-leadership.md) S6b and CC, and [0002](0002-shooting.md)'s casualty foundation. It
takes over 0004's S6b (the RJ's own break-contact) and its part of CC (the wounded carried or helped), and settles the
casualty and ammunition part of 0006 Q15. Values marked **[PROPOSAL]** are starting values; tests read them from one
place in `tests/Twin.Testing`.

## Why
A squad in a fire fight today fights on whatever happens to it. Found with 0006 A2e2 (BC4b): after half an hour of
breaking contact every member was down to its ammunition reserve (0003: fire without an order stops at 20 %), so the
squad sat in the enemy's sight unable to fire. A squad that has taken casualties or spent its ammunition should get out,
and it must not leave its wounded behind.

## Story
As an exercise designer, I see a squad that has taken casualties, or has fired off its ammunition, ask its platoon
leader to withdraw; given leave, it breaks contact by bounds toward its fallback area, carrying or dragging its wounded,
and holds there out of the enemy's sight, waiting for the platoon leader.

## Decided (product owner, 2026-12-04)
- **WT1 When the RJ withdraws: casualties or ammunition spent.** In contact, the RJ decides to withdraw when
  - **casualties:** at least **2 [PROPOSAL]** members of the squad are wounded or out of action (`Wounded`,
    `OutOfAction`). A member **pinned** by a hit (`Pinned`, 0002's first 60 s) **does not cause a withdrawal**; it counts
    only once it is `Wounded`;
  - **ammunition spent:** at least **half [PROPOSAL]** of the members in action are at their ammunition reserve (0003),
    so they can no longer fire without an order.

  Not a trigger (not chosen): a long fire fight without the enemy going out of action (0004 S6b's 120 s proposal).
- **WT2 The RJ asks the platoon leader's permission.** The RJ asks to withdraw, giving the reason; while it waits the
  squad holds and fires, as it does while asking to cross a boundary (0006 AC). Granted, it withdraws (WT3). Refused, it
  holds and fights on: the platoon leader's order stands over the RJ's own decision (0006 AW8). The answer comes through
  the leader model the boundary permissions use (`ScriptedLeader`); no answer: Q2.
- **WT3 Where to: as BC5, by default to the squad's fallback area (*tukeutumisalue*).** The squad breaks contact by
  bounds, the others firing, until out of contact (0006 BC2, BC3), toward its fallback area: an area the platoon leader
  gives the squad (Q3). Out of contact it goes on to the area, holds there and waits for the platoon leader. With no
  fallback area, it withdraws as a reconnoitring squad breaks contact on its own (BC5): straight away from the middle of
  the enemies it knows of, ten `BoundMaxMeters`, kept on the map; out of contact it holds where it is. The contact is
  dropped as in BC4.
- **WT4 The wounded are taken along: carrying and dragging.** No wounded member is left behind (0004 S6b, CC).
  Carrying and dragging (*kantaminen*, *raahaaminen*) are implemented with this ticket (they were 0004's part CC, and
  0002 only prepared for them). The details are Q4 to Q6.

## [PROPOSAL] details, for the spec phase
- **Wounded who can walk** (`Wounded`) move on their own at 0.5 × speed (0002) and the bounds wait for them (0004
  cohesion).
- **Wounded who cannot** (`Pinned`, `OutOfAction`) are dragged to the nearest cover within **15 m [PROPOSAL]**, or carried
  by **one** member (fireman's carry) over longer distances. The carrier is the nearest member of the same team not hit
  (the pair principle, 0006 Q16). A dragger moves at **0.3 ×**, a carrier at **0.5 ×** its speed **[PROPOSAL]**; neither
  fires, and their activity is `GivingAid` (reserved by 0002). A carrier is not part of its team's bound; the bounds wait
  for it, as for a slow member.
- **The request and its answer** are events: `WithdrawalRequested(Time, AgentId, SquadId, Reason)` with
  `WithdrawalReason { Casualties, Ammunition }`, and `WithdrawalAnswered(Time, AgentId, SquadId, Granted)`.
- **The withdrawal** is a break-contact advance the RJ starts on its own (0006's `Start` with `BreakContact`, as BC5),
  its own `AdvanceEnded` reason when out of contact, and the state hash covers the request, the fallback area and who
  carries whom.

## Open questions
- **Q1 Counting.** Do casualties count only since the contact began, or all the squad has had? Does the machine gunner
  at its reserve count for more than a rifleman (the squad's fire power)?
- **Q2 No answer.** If the platoon leader does not answer within the permission timeout (`PermissionRules.TimeoutSeconds`),
  does the squad withdraw anyway (**[PROPOSAL]**: yes, it can no longer fight) or hold on?
- **Q3 The fallback area.** How the platoon leader gives it: with the mission order, or an order of its own
  (`SetFallbackArea`); a point and a radius, or a polygon? Is one given by default (for example where the squad started)?
- **Q4 The dead and the badly wounded.** 0004 CC: the dead are left, the wounded are carried. Today `OutOfAction` does not
  tell them apart. Until it does, are all members out of action carried (**[PROPOSAL]**: yes, none left behind)?
- **Q5 Two carriers.** One carrier, or two over long distances? Does the squad leave a weapon or kit behind?
- **Q6 First aid.** Does a member stop to give first aid before moving (time, effect on the casualty)? 0002 left open
  whether care changes the casualty's state.
- **Q7 Re-forming.** After the withdrawal, does the squad re-form and take up its corridor (0004 S6b), or wait for an order?
- **Q8 Acting alone.** 0006 Q15 also decided that a squad acting alone, with no platoon support nearby, breaks contact
  on its own against a strong enemy. Does that go with this ticket or with the platoon-support rules?

## Parts (proposal)
| Part | Content |
|---|---|
| **W1** | WT1 and WT2: the triggers, the request and the answer; withdrawing as BC5 with no fallback area |
| **W2** | WT3: the fallback area, withdrawing to it and holding there |
| **W3** | WT4: carrying and dragging the wounded; the bounds wait for the slow |

## Values
| Name | Value | Meaning |
|---|---|---|
| `CasualtiesToWithdraw` | 2 | Members wounded or out of action (not pinned) that make the RJ ask to withdraw (WT1) |
| `AmmunitionShareToWithdraw` | 0.5 | Share of members in action at their ammunition reserve that makes the RJ ask to withdraw (WT1) |
| `DragMeters` | 15 | A wounded member who cannot walk is dragged to cover this near; farther, carried (WT4) |
| `DragSpeedFactor` | 0.3 | A member dragging a wounded one moves at this share of its speed (WT4) |
| `CarrySpeedFactor` | 0.5 | A member carrying a wounded one moves at this share of its speed (WT4) |
