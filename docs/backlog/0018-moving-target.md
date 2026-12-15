# 0018. A moving target: harder to hit, quicker to spot

**Status:** draft for the developer's review (2026-12-15). Nothing is decided or specified. Every rule and value here is
**[PROPOSAL]**; the developer answers the questions at the end or passes them to the product owner. Source: the
developer, while deciding 0006 A4 BF2. Builds on 0002 (P, F), 0003 (SU4), 0004 S5a1 and 0006 A4.

## Why
As a trainer, I want a fighter who runs across the enemy's front to be hard to hit but quick to be seen, one who crawls
to stay as unseen as one lying still, and one who gets up from behind a bank to show as it rises. Then 0006 A4's short
rushes pay off for the right reason: "I'm up, he sees me, I'm down".

- Today a hit and a spot depend on the target's posture only. A fighter running across a field is hit and spotted as
  one standing still in it.
- Movement is what gives a fighter away. 0004 S5a1 left "movement reveals" to a later ticket (product owner,
  2026-11-18).
- A posture takes effect only at the end of its 1 s change, so a fighter getting up still counts as prone, and one
  going down still counts as its old posture (crouching, after an A4 rush).
- **Developer, 2026-12-15 (0006 A4 BF2):** for now a running fighter is hit and spotted as a crouching one (size 0.7,
  aim point 0.7 m). Modelling motion is a ticket of its own: this one. (The A4 branch's committed text still marks
  the crouching target **[PROPOSAL]**, open; the decision goes in with A4's implementation.)

## What exists (on `main`, 2026-12-15, and 0006 A4 as specified)
- **Hit (0002 F, 0003):** per round `P(hit) = P_range(d) · T · Size(posture) · S · W · A · K`. `Size` is 1.0
  standing, 0.7 crouching, 0.4 prone. The sight line runs to the target's aim point, 1.0 / 0.7 / 0.2 m above the
  ground. No motion term.
- **Spotting (0004 S5a1):** `t_spot = t_base · (1 + d / 100 m) · A(angle) / Size(posture) / T`, built up tick by tick.
  No motion term.
- **Suppression (0003 SU4):** a round's pressure has `Cover(posture)` (`SuppressionRules.Cover`), 1.0 / 0.8 / 0.6. No
  motion term.
- **Posture change (0002 P):** takes `PostureChangeSeconds` (1 s), during which the fighter neither moves nor shoots.
  `Unit.Posture` changes at the end, so for that second the fighter is its old posture in every model. Getting up
  from prone it stays a prone target, and hidden behind a 0.5 m rise (0002 PO4); going down from crouching it stays a
  crouching one. A forced drop to prone (suppressed, pinned) is immediate.
- **A rush (0006 A4 BF2, on `claude/0006-a4-bound-under-fire`, being implemented):** 3–5 s from getting up to lying
  prone: 1 s up, 1–3 s running at 2.5 × walking speed (about 3.3 m/s in the open, 2.3 m/s in forest), 1 s down. While
  it runs it is a target as a crouching fighter (the developer's interim rule above). In the A4 work the rusher's own
  posture is `Crouching` while it runs, and `FiringPositionSystem` moves it.
- **Motion is known:** `Unit.Velocity` holds each unit's velocity at the end of the last tick. Spotting and fire run
  after most movement in the step, but before `FiringPositionSystem`, which moves fighters to firing positions, along
  A2g bound routes and, in the A4 work, on every rush.

So with A4 a rusher is a prone target while it gets up, the moment the enemy should see it, and a crouching one while
it runs, across the enemy's front or straight at it alike. An enemy that has not spotted it yet barely does during the
rush (see the examples).

## Terms
| English | Finnish | Meaning here |
|---|---|---|
| rush | syöksy | 0006 A4: up, run 1–3 s, down |
| lead | ennakko | aiming ahead of a moving target |
| crossing speed | to confirm | the target's speed across the line from the shooter or observer to it |

## Model **[PROPOSAL]**
- **MT1 Motion.** A target's motion is its speed over the ground in the last tick (`Unit.Velocity`, X and Y). Its
  **crossing speed** `v_cross` is the part across the line from the shooter or observer to it. Slower than `StillMps`
  (0.3 m/s) counts as still: crawling (0.13 m/s on open ground) draws no eye and spoils no aim.
- **MT2 Harder to hit.** P(hit) per round gets a factor `M = 1 / (1 + v_cross / CrossingHalfMps)`: crossing at 2 m/s
  halves it. It stands for lead and tracking. Motion straight at the shooter or away from it does not count. Range
  does not enter (Q2). Every shooter and fire mode alike (Q3).
- **MT3 Quicker to spot.** The spotting time is divided by `R = 1 + v / RevealMps`, `v` the target's speed in any
  direction: walking on open ground (1.3 m/s) halves it, a rush in the open cuts it to under a third. Still: `R = 1`.
  Progress still builds up tick by tick, so a target that stops keeps what it has given away.
- **MT4 A posture change is in between.** During the 1 s change the fighter's eye height, aim height, size and cover
  go linearly from the old posture's to the new one's, so its eyes stay above its aim point. Getting up it rises out
  of cover during the second; going down it shrinks during it. For MT3 it counts as moving:
  `R = PostureChangeReveal` (2, as a walk). It still neither moves nor shoots. A forced drop to prone stays immediate.
- **MT5 The rush.** While a rusher runs, it is an upright target: a standing fighter's size, aim point and cover (1.0,
  1.0 m, 1.0), with MT2 and MT3 from its real speed. This replaces A4's interim rule. Its own posture stays
  `Crouching` as in A4 (eye 1.1 m, `PostureChanged`, the replay icon); only its target values change. Getting up and
  lying down are MT4 between prone and upright. Nothing else of A4 changes (BF1–BF4, the rush's length and speed).
- **MT6 Unchanged:** one random draw per shot (ADR 0018); only the target can be hit; suppression pressure, apart from
  MT4–MT5's cover; decisions on belief (ADR 0019): A4's choice of rush place, cover and firing-position searches keep
  their fixed posture values and still targets.

### Worked examples
A regular shooter and observer, open flat ground, 100 m, aimed rifle, target in the focus cone. Today a standing
target has P(hit) = 0.6 · e^(−100/150) = 0.31 and a spotting time of 1.25 s · 2 = 2.5 s.

| Target | P(hit) today | P(hit) proposed | Spotting today | Spotting proposed |
|---|---|---|---|---|
| Standing still | 0.31 | 0.31 | 2.5 s | 2.5 s |
| Walking across, 1.3 m/s | 0.31 | 0.19 (M = 0.61) | 2.5 s | 1.25 s (R = 2) |
| Crouched, walking across, 0.65 m/s | 0.22 | 0.16 (M = 0.75) | 3.6 s | 2.4 s (R = 1.5) |
| Crawling, 0.13 m/s | 0.12 | 0.12 (still) | 6.3 s | 6.3 s |
| Rushing across, 3.25 m/s | 0.22 (as crouching) | 0.12 (upright, M = 0.38) | 3.6 s | 0.71 s (R = 3.5) |
| Rushing at 45° to the line | 0.22 | 0.14 (M = 0.47) | 3.6 s | 0.71 s |
| Rushing straight at the shooter | 0.22 | 0.31 | 3.6 s | 0.71 s |
| Getting up from prone to run, 1 s | 0.12 (still prone) | 0.12 rising to 0.31 | 0.16 of a spot | 0.56 of a spot |
| Lying down after the run, 1 s | 0.22 (still crouching) | 0.31 falling to 0.12 | 0.28 of a spot | 0.56 of a spot |

For the second of getting up or lying down, the spotting columns give the progress it adds toward a spot (1 =
spotted).

- **Hits in a rush across:** per shot, averaged over the rush, about 0.18 either way for a 3 s rush, 0.20 → 0.16 for a
  5 s one. What changes is when the danger is: at getting up and lying down, not while running.
- **Spotting a rush nobody has spotted yet:** in the focus cone, today not during a 3 s rush, and in a 5 s one only
  as its run ends; proposed, about 0.3 s into the run. Outside the focus cone (A = 3): today never during a rush;
  proposed, after about 1.7 s of running.

## What would change
- **Not prototyped.** The numbers above are worked by hand from the formulas.
- **Code:** `HitModel.Probability` and the spotting time in `SpottingSystem` take the target's motion; aim point, size
  and cover come from one place that knows a posture change in progress (today `Unit.AimPoint`,
  `CombatRules.For(Posture)` and `SuppressionRules.Cover(Posture)`). Moves made by `FiringPositionSystem`, a rush's
  included, reach spotting and fire a tick late.
- **Tests and demos:** every fight with walking or rushing targets. Walking squads are spotted sooner, so contact comes
  earlier and farther off; walking and running fighters are hit less. Seeded results and demo logs change, perhaps the
  golden log. Tests with still targets that keep their posture keep their numbers. Those where a fighter crouches,
  gets up or lies down by choice may not: 0004 S5a1's halt and crouch (SP8, SP10), a fighter getting back up after
  suppression, one settling into a firing position. The kit's `SpecShooting` and `SpecSpotting.SpotSeconds` get the
  motion terms.
- **Text:** 0002 F, 0004 S5a1 ("movement reveals") and 0006 A4 BF2 (the interim rule) point here.

## Acceptance criteria (scenario-test candidates, draft)
| # | Test | Checks |
|---|---|---|
| MT1 | `A_crawling_target_counts_as_still` | crawling across: P(hit) and spotting time as for a still prone target |
| MT2 | `A_target_crossing_the_line_of_fire_is_hit_less_often` | pure: M at 1.3 and 3.25 m/s |
| MT2 | `A_target_coming_straight_at_the_shooter_is_hit_as_if_still` | `v_cross` = 0: M = 1 |
| MT3 | `A_walking_enemy_is_spotted_in_half_the_time` | SP1's layout, the enemy walking across: spotted after 1.25 s |
| MT4 | `A_fighter_getting_up_behind_a_low_rise_is_seen_before_it_is_up` | 0002 PO4's 0.5 m rise: visible during the change |
| MT4 | `A_fighter_lying_down_is_smaller_before_it_is_down` | at mid-change, size and cover halfway between the postures |
| MT4 | `A_fighter_changing_posture_is_spotted_as_fast_as_a_walking_one` | SP1's layout: R = 2 during the change |
| MT5 | `A_rusher_crossing_the_front_is_hit_less_often_than_one_coming_straight_on` | pure: upright size with M, both ways |
| MT5 | `A_running_rusher_is_spotted_and_suppressed_as_an_upright_fighter` | size 1.0 with R in spotting; cover 1.0 in pressure |

## Questions
Each has a proposed answer to agree to or change.
1. **Crossing speed or all speed?** MT2 counts only the crossing part (lead), MT3 any motion. A runner coming straight
   on still bobs in the sights. *Proposal:* as MT2 and MT3; add a share of the speed along the line only if the demos
   call for it.
2. **Range.** A crossing target is a fast swing near and needs more lead far. *Proposal:* no range term: the two pull
   opposite ways, and the lead angle (crossing speed / bullet speed) is the same at every range.
3. **Who shoots.** Should special forces lead better, and a machine gun's burst, spread along the target's way, lose
   less? *Proposal:* not now; one factor for every shooter and mode. Experience already scales accuracy (0003 X).
4. **The edge of the eye.** Motion is noticed best outside the focus. Should a moving target's angle factor fall too
   (3 → 1.5, say)? *Proposal:* not now; R alone. Look at flank contacts in the demos first.
5. **Posture change:** linear (MT4), the higher posture for the whole second (simplest, most exposed), or the new
   posture from half way? *Proposal:* linear; averaged over the second it is the posture between the two.
6. **Upright or bent low?** A rusher as a standing target (MT5), or as a crouching one with motion on top?
   *Proposal:* standing. A man running bent forward is taller than a crouching one, and MT2 now carries what the
   crouching rule stood in for.
7. **Time to aim.** "He sees me, I'm down" counts on the enemy needing a few seconds to see, aim and fire. Today a
   shooter fires the moment its next shot is due, even at a target that has just come into sight. *Proposal:* a
   ticket of its own, after this one; for a rush it matters more than MT2.
8. **Suppression.** Should motion change pressure, for example rounds passing a runner farther off? *Proposal:* no;
   only MT4–MT5's cover changes it.
9. **The Finnish term** for crossing speed.

## Values **[PROPOSAL]**
| Value | Start | Used by |
|---|---|---|
| `StillMps` | 0.3 m/s (A4's `CrawlMaxMps`) | MT1: slower counts as still |
| `CrossingHalfMps` | 2 m/s | MT2: crossing at this speed halves P(hit) |
| `RevealMps` | 1.3 m/s (a walk on open ground) | MT3: moving at this speed halves the spotting time |
| `PostureChangeReveal` | 2 (as a walk) | MT4: a posture change speeds spotting by this |

## Out of scope
- The shooter's own motion: fire on the move (0002 R8) hits as well as from a halt. A moving observer spots as well
  as a halted one.
- Time to aim at a target that has just come into sight (Q7).
- Darkness, noise, camouflage; vehicles.

## Risks
- Earlier contact wherever a squad walks in the open: contact distances and times in the demos and in the 0004 and
  0006 squad tests shift. Each changed test is listed in the pull request.
- A system that moves a unit without setting `Velocity` leaves it still to these models. Several systems set or zero it
  today; deriving it in one place from the change of position would be safer.
- 0015 B3 (PR 93) gives contacts a believed posture. A believed motion may follow, but no decision uses motion here.

## Done when
- [ ] The developer has reviewed the proposals and answered the questions or passed them on; the answers are recorded
      here ("developer, <date>" or "product owner, <date>").
- [ ] The acceptance criteria are covered by tests a person reviewed before implementation; `./dev check` passes.
- [x] 0002 F and 0004 S5a1 point here.
- [ ] 0006 A4 BF2 points here (with A4's implementation, which holds that text).
