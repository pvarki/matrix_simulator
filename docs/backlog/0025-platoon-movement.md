# 0025. Platoon movement

**Status:** P1 implemented (2026-12-17), in review. Values are the developer's, read from the manual; the product owner
has not confirmed them yet.

## Goal
A jäger platoon moves as one: the platoon leader (JJ) takes a movement order, passes it to its three squads and moves
them in a platoon formation. The squads keep doing everything they already do (0004, 0006, 0011) inside it.

Source: *Jääkärijoukkueen ja ryhmän käsikirja* (Maavoimat 2018), chapters 1.3, 4.2 and 4.3. The spacings come from
figures 30–33.

## Decided (2026-12-17)
- **Scope:** movement first. Battle drills (ISKU, HAKA, TORJUNTA, SIILI, SALPA, IRTI) come later.
- **The platoon:** a leader group and three squads (the existing reference squad, three times).
- **The leader group:** the platoon leader (JJ, "10"), the deputy (VJ, "15"), the forward observer (TJ, "7") and two
  messengers (taistelulähetit). For now a messenger is just a unit that stays close to the platoon leader at all
  times. The medic, radio operator and the rest of the fire-control team are left out.

## What the manual says
- **Platoon file (joukkuejono):** low threat, the fastest formation, for long moves. Squads one behind the other; the JJ
  goes behind the lead squad. A point, flank and rear patrol can be added.
- **Two squad files (ryhmäparijono):** medium speed and good readiness, e.g. one file on each side of a track. The JJ
  goes between the two lead squads; the third squad follows one of them.
- **Platoon wedge (joukkuekiila):** up to contact. The 1st squad leads in a wedge; the other two follow in file on
  each side of the leader group. The JJ is in the middle and can see every squad.
- **Squads in line (ryhmärivi):** an alternative to the wedge; every squad's point team meets the enemy at once.
- **Speed:** 2–3 km/h through cover, 3–5 km/h on tracks (combat kit).
- **Open ground (4.3):** crossed one squad at a time, two covering. (Later slice.)
- **Rally points (4.2.9):** set about every kilometre along the route. A scattered platoon goes back to the last one
  and forms a hedgehog (siili) there. (Later slice.)

## Decided for P1 (2026-12-17, developer; provisional until the product owner confirms)
- **Formations:** platoon file, platoon wedge and squads in line. Two squad files (ryhmäparijono) later.
- **The JJ walks the route** in every formation, as a squad leader does in its squad, and paces the platoon (0004 S2e).
- **Platoon file:** squad 1; the JJ 20 m behind its last member, the TJ and the messengers just behind the JJ;
  squad 2 20 m behind the leader group; squad 3 20 m behind squad 2; the VJ 20 m behind squad 3. Each squad in file.
- **Platoon wedge (fig. 32):** squad 1 in a squad wedge, its leader 50 m ahead of the JJ on the route; squads 2 and 3
  in file 50 m to the left and right, their leaders level with the JJ. The VJ stays with the JJ's group.
- **Joukkueavorivi (2026-12-19):** every squad in open line, side by side so the platoon is one line: left to right
  squads 1, 2, 3, 8 m (one open-line interval) between neighbouring squads' end men. The line walks 10 m ahead of the
  JJ, the middle of squad 2 on the JJ's route; the JJ's group, the VJ with it, follows behind. Replaces the first
  version (three squad files side by side, read from fig. 33), which the developer rejected on seeing it.
- **Leader group:** the TJ and the messengers stay within 10 m of the JJ at all times.
- **The order** to the JJ reaches each squad leader after its own reaction time. No radio or runner delay yet.
- **Requests** (boundaries, exposed bounds) still go to the scripted leader. The JJ decides nothing yet.
- **Arrival:** the platoon is at the destination when its 1st squad is: the 1st squad's foremost member stops at the
  destination and nobody in the platoon goes past it. The JJ and the other squads stop in formation behind or beside.
- **Size:** the reference platoon above is the usual one, but a platoon may have more or fewer squads and leader-group
  members; only the platoon leader is required. A squad may also stand alone, outside any platoon. (Layouts are
  defined only for three squads so far.)
- **Tolerances:** a squad's or member's place ± 5 m; gaps between squads ± 5 m. The leader group keeps within 10 m of
  the JJ from the start in the file; in wedge and line it is checked once the platoon has formed up.

## API the tests expect (`Twin.Sim.Platoons`)
`PlatoonRole`, `PlatoonMember`, `PlatoonDefinition(Id, LeaderGroup, Squads, Formation)`, `PlatoonFormation`,
`Platoon`, `PlatoonDoctrine` (the spacings above) in `SimulationConfig.PlatoonDoctrine`, `Simulation.AddPlatoon`
(throws `ArgumentException` when invalid) and `Simulation.GetPlatoon`. A movement order to the JJ is logged as a
`CommandIssued` by the JJ, and each squad leader's `CommandReceived`.

## Acceptance criteria (P1)
- **PM1** A platoon is formed from a leader group and squads already on the map, of any size with a platoon leader; a
  squad may stay outside it; an invalid one is rejected.
- **PM2** A movement order to the JJ reaches each squad leader after its reaction time.
- **PM7** The same scenario and seed give the same event log.
- **PF1–PF5** Platoon file: order of elements, 20 m gaps, everyone on the route, leader group close, arrival.
- **PW5, PL5** Wedge and line arrive the same way: the 1st squad at the destination, nobody past it.
- **PW1–PW4** Platoon wedge: squad formations, squad leaders' places, side squads' lines, leader group close.
- **PL1–PL4** Joukkueavorivi: squads in open line, one line ahead of the JJ, order 1–2–3 with 8 m gaps, the JJ's group
  behind the line and close to the JJ.

## How it is built (P1)
- `PlatoonMovement` runs at the end of `SquadCohesionSystem` (ADR 0013 unchanged in order). A `MoveTo` to the JJ is
  shortened so that the 1st squad's foremost member ends at the destination.
- Each follower (squad leader or leader-group member) has a place relative to the JJ. Behind it, it walks straight to
  it; level or ahead but off its line, it steps sideways; at its place it is paced to the JJ and waits if ahead.
- The JJ walks at 0.6 of its speed and waits for followers lagging more than 20 m (the squad's S2e numbers).
- Followers take the move through the order queue, so a squad leader briefs its squad as on any `MoveTo`.
- Another order to the JJ ends the move and everyone halts. The JJ out of action: everyone halts too (a successor
  for the JJ is a later slice). An order straight to a follower takes it out of the move.
- A squad's successor rejoins the move once it carries the squad's order on; a squad busy with something else (a
  drill) keeps its place and the platoon waits. Not covered by a test yet.
- The leader group's places stay within 65 % of `LeaderGroupMeters`, leaving the rest for lag.

## Later slices
Two squad files; changing formation on the move; rally points and the hedgehog; crossing open ground one squad at a
time; the battle drills; the JJ deciding (answering its squads instead of the scripted leader).
