# 0006. Advancing by bounds, caterpillar style (telaketjuna eteneminen)

**Status:** draft for review (2026-12-02). Model described by the product owner on 2026-12-02; acceptance criteria not yet
reviewed, no tests yet. Builds on [0004](0004-squad-movement-and-leadership.md) (squad, chain of command, S5b fire
control) and [0005](0005-firing-positions-in-contact.md) (firing positions, the team position search). It replaces
0004's part **S6a** (bounding forward); S6b (breaking contact) stays in 0004. Values marked **[PROPOSAL]** are starting
values; tests read them from one place in `tests/Twin.Testing`.

## Why
Smoke test II asks whether single fighters can be made to work together as a squad. The squad can now move, spot, report,
distribute fire and find firing positions, but in contact it stays where it halted. The next step is the squad's main
manoeuvre in a fire fight: moving forward under its own covering fire.

## The model (product owner, 2026-12-02)
The squad leader (RJ) advances the squad like a caterpillar track: the teams (partio) bound **past** each other, one at a
time, each to the **next suitable piece of terrain** (not a fixed distance), while the others fire.

1. **The objective.** The RJ advances toward an objective: a piece of terrain worth fighting from (the bigger picture: a
   nearby hill, in case the fight drags on), or the one its platoon leader (JJ) ordered it to take.
2. **Bounds go past.** A team's bound ends ahead of the team that is furthest forward: the rear link of the track goes to
   the front.
3. **Each bound ends at the next suitable terrain**, an intermediate point on the way to the objective: the best team
   position (0005's score: cover, concealment, height, less the way there, more so over open ground).
4. **Which team moves:**
   - a team **off to the side** (the wrong direction) or **left behind** moves first, toward the right place, with the best
     terrain on the way as its intermediate point. It moves **forward at the same time, not only level** with the others,
     unless there is a weighty reason, such as bringing it level so that with its support another team can reach a good
     piece of terrain;
   - when the teams are **in line**, the team nearest the best intermediate point moves (field on the left, a small hump on
     the right: the right-hand team moves).
   The RJ **decides the place first and the team then** (2026-12-02): it picks the next intermediate point, then which
   team goes there. A team behind or off to the side may come level first, and another team then advances from there.
5. **The rest of the platoon** (other squads) should be taken into account. There is only one squad in the simulation for
   now, so this is left for later.
6. **It starts** on an order from outside (the JJ), or on the RJ's own decision against a weak enemy (0004 UF8: at most 3
   fighters, no heavy machine gun).
7. **It ends** at assault distance from the enemy, or when the dominant terrain is held (for example the JJ ordered it to
   be taken: once it is held, the squad stops).

## Parts
Each part is its own spec → review → implement cycle and pull request.

| Part | Content |
|---|---|
| **A1** | The ordered advance: a squad order to take an objective; teams bound past each other to the best intermediate terrain toward it, one at a time, the others firing; the rearmost (or most out-of-place) team bounds; it ends when a team holds the objective or the front team is at assault distance |
| **A2** | The RJ's own decisions: it advances on its own against a weak enemy (UF8) and picks the objective itself, the best terrain within a radius toward the enemy |
| **A3** | The finer choice of team: in line, the team nearest the best intermediate point; bringing a team level to support another (the "weighty reason") |
| **A4** | A bound under fire: the team leader judges whether its team can go and the RJ urges the others to fire harder (open question Q1); an inexperienced team's bound ends on its team leader's word (0004 BO3); a suppressed member stays and follows (BO4); a team that cannot bound reports it and the next one goes (BO5) |
| **A5** | The st1 ambush and patrol demos advance; the Godot replay shows the objective, the bounding team and its intermediate point |

## A1: acceptance criteria (draft for review)
Terms: a team's **place** is the mean position of its members in action; its **progress** is how much nearer the
objective its place is than the squad leader was when the order arrived; the **front** is the largest progress of any
team; the **axis** runs from where the RJ was when the order arrived to the objective.

- **AD1** `TakeObjective(objective)`, a squad order, is accepted only by a squad leader and only for a point on the map. It
  reaches the members through the chain of command (0004 S1) and keeps no other movement order: the squad's corridor
  order is suspended, as on a halt (0004 S5a1). While the RJ knows of no enemy the squad moves to the objective in
  formation, as on `MoveTo`; the bounds start when it learns of one.
- **AD2** Exactly one team bounds at a time; the others hold their positions and fire as they do today (0004 S5b, 0005).
  The next bound is ordered only when the bounding team has arrived (every member in action at its spot, or unable to
  move).
- **AD3** The place first: the RJ picks the next intermediate point, the best team position (0005 `TeamSpots`: the most
  members able to fire, then the highest score) in the band at least `BoundMinAheadMeters` (`10 m` **[PROPOSAL]**) ahead
  of the front along the axis and at most `BoundMaxMeters` (`50 m` **[PROPOSAL]**) from the bounding team's place,
  searched around the axis, so a team off to the side moves back toward the axis while moving forward. **The team must
  be able to fire at the enemy from it** (decided 2026-12-02: otherwise it is not dominant terrain); a point scored well
  but without a line of fire does not count.
- **AD4** The team then: the one with the least progress (the rearmost) goes; when two are within `InLineDepthMeters`
  (`10 m` **[PROPOSAL]**) of each other, the one farther from the axis goes first. (The finer choice in line, and
  bringing a team level so another can advance, are A3.)
- **AD5** If that team has no such point in its band, the next team in the order of AD4 gets the bound. If no team has
  one, the advance ends (`AdvanceEnded`, reason "no position") and the squad holds and fires.
- **AD6** The RJ orders each bound as a squad command (`CommandIssued`, team and intermediate point), delivered with the
  chain of command's delays, **whatever the fire situation** (decided 2026-12-02). In A1 the team leader moves its team
  as soon as the command reaches it; whether it judges it can go is A4 (see Q1). The team's members move as in 0005
  (`MovingToFiringPosition`: crouching when free, crawling when lightly suppressed).
- **AD7** The advance ends, and the squad holds where it is and keeps firing, when a team's place is within
  `ObjectiveRadiusMeters` (`15 m` **[PROPOSAL]**) of the objective (held), or the front team is within
  `AssaultDistanceMeters` (`50 m` **[PROPOSAL]**) of the nearest enemy the RJ knows of. Logged as `AdvanceEnded(squad,
  reason)`.
- **AD8** A new movement order or `Stop` to the RJ ends the advance (0004 UF10: an order overrides).
- **AD9** Deterministic: the same seed gives the same bounds (the state hash covers the advance's state).

## Decisions (product owner, 2026-12-02)
- **No enemy known:** `TakeObjective` is a plain squad move to the objective in formation (as `MoveTo`); the caterpillar
  starts on contact.
- **No suitable terrain:** see AD3 and AD5. The intermediate point must let the team fire; otherwise the next team.
- **The machine gun:** the support team bounds in its turn like the others.

## Open questions
- **Q1 May the team go? Needs more thought (2026-12-02).** The RJ gives the bound whatever the situation (AD6), but the
  team leader has to judge whether its team can go. It could use 0005's fire superiority formula (the squad's rounds in
  the last 10 s at least twice the enemy rounds its members heard; with no fire either way the squad has it). If it does
  not hold, the RJ could urge the others to fire harder. Not part of A1; decide before A4.
- **Q2 0005's team logic needs a second look (2026-12-02).** How a team leader decides to move its team to a firing
  position, asks the RJ, and how the RJ grants on fire superiority (backlog 0005, FP6–FP9, `FiringPositionSystem`) should be
  reviewed together with Q1, so a team's move in contact and a bound follow one logic.
- **Q3 After the end.** At assault distance the squad holds and fires; the assault itself is a later ticket.

## Values
| Name | Value | Meaning |
|---|---|---|
| `BoundMinAheadMeters` | 10 m **[PROPOSAL]** | A bound ends at least this far ahead of the front, along the axis |
| `BoundMaxMeters` | 50 m **[PROPOSAL]** | A bound ends at most this far from the team's place |
| `InLineDepthMeters` | 10 m **[PROPOSAL]** | Teams within this progress of each other are in line |
| `ObjectiveRadiusMeters` | 15 m **[PROPOSAL]** | A team this near the objective holds it |
| `AssaultDistanceMeters` | 50 m **[PROPOSAL]** | The advance stops when the front team is this near a known enemy |
