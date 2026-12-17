# 0027. The platoon's radio net

**Status:** draft, 2026-12-17. The radio that carries the squads' reports up (backlog 0024, PR #121) and the platoon
leader's orders down (0025, PR #123). Both build on this item instead of defining a radio of their own. Radio range,
moving a radio, radio silence and runners extend it later (pm#113).

## Story
As the platoon leader (JJ) and its squad leaders (RJ), we talk on one platoon net. A message takes time to say, only
one of us can speak at a time, and a busy net delays what is waiting. So the picture and the orders arrive as late as
the net allows, not at once.

## What exists (on `main`, 2026-12-17)
- No radio. Inside a squad, reports are spoken within voice range and relayed (`SpotReported`, `SpotReceived`).
- Squad orders take effect at the next tick, whoever gives them.
- Backlog 0004 left "command range and radios" out: commands reach every member, only delayed.

## Doctrine
Sources: *Jääkärijoukkueen ja -ryhmän käsikirja* (2018), pp. 19, 28, 51; *Johtajan käsikirja* (2022), p. 103.
- Spoken traffic is short and follows the call signs of the signal order. A message is thought out before sending.
- Radio discipline matters, and a unit prepares to fight with the radios not working; runners carry messages then.
- The platoon leader's runners usually move with it and can stand in for its signaller.
- Under jamming, traffic carries on as normal, the jamming is always reported to the company command post, and the
  net moves to an alternate frequency on the company commander's order (later: pm#113 or beyond).
- During fighting: fast, short, concise reports; the most urgent first.

## Decisions (developer, 2026-12-17)
- **Its own item.** 0024 and 0025 send and receive through this net; pm#113 extends it.
- **A radio is carried by a named fighter,** given by the scenario: usually each squad leader and the platoon leader.
  A fighter without a radio cannot use the net. If the carrier falls, the radio is out of use until pm#113 adds moving
  it to another fighter.
- **One net per platoon, one speaker at a time.** A message takes the time it takes to say; while one is on the air,
  others wait their turn in a fixed order. A busy net delays what is waiting.
- **The time on the air depends on the kind of message:** a short advance report, an order, a six-part situation
  report. Values are doctrine values **[PROPOSAL]** until studied (tiksu): advance report 5 s, order 10 s, situation
  report 20 s. They replace 0024's single 15 s placeholder; the sender's own reaction time comes before.
- **In this version the radio always works within the net:** no range, no terrain, no jamming, no silence (pm#113).

## Acceptance criteria (sketch)
1. A message from a fighter with a radio reaches every other radio on the net when its time on the air ends.
2. A fighter without a radio, or whose radio carrier is out of action, cannot send; the attempt is refused with a
   reason, so 0024 and 0025 can fall back (pm#113: a runner).
3. Two messages waiting at once go one after the other, in a fixed order (see Q1); the second arrives one time on the
   air after the first.
4. The time on the air follows the kind of message (doctrine values).
5. A message that is on the air when its sender falls is lost (see Q3).
6. Log: a transmission's start and end are events (ADR 0014, one golden line each). A replay shows who spoke and who
   waited.
7. Determinism: the queue and its order are in the state hash; the same scenario gives the same traffic.

## Out of scope
- What is said: the reports (0024) and the orders (0025).
- Range and terrain, moving a radio, radio silence, runners (pm#113); jamming and alternate frequencies.
- The company net and more than one platoon.

## Open questions
- **Q1 Order of the queue.** Doctrine says the most urgent first. Proposal: advance reports, then orders, then
  situation reports; within a kind, the one that waited longest; then the sender's id. Or simply first come, first
  served?
- **Q2 Talking under fire.** Can a carrier speak while it is in a drill under fire (before `ReturningFire`) or
  suppressed? If not, the message waits.
- **Q3 A transmission cut short.** Is a message lost when its sender falls mid-message, or does it count as sent?
- **Q4 Listening.** Does every radio on the net hear every message (the platoon leader also hears squad to squad), or
  only the one it is addressed to? Hearing all is closer to a real net and costs nothing in v1.
