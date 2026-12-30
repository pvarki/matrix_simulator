# 0027. The platoon's radio net

**Status:** task 1 merged (PR #128, 2026-12-29); task 2 implemented (PR #130). The radio that carries the squads' reports
up (backlog 0024, PR #121) and the platoon leader's orders down (0025, PR #123). Both build on this item instead of
defining a radio of their own. Moving a radio, radio silence and runners extend it later (pm#113).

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
  report. Values are doctrine values **[PROPOSAL]** until studied (tiksu): advance report 5 s, order 15 s, situation
  report 20 s (order changed from 10 s, developer, 2026-12-17). They replace 0024's single 15 s placeholder; the sender's own reaction time comes before.
- **In task 1 the radio always works within the net.** Range, terrain and jamming come in task 2 (below); silence
  in pm#113.
- **First come, first served.** Messages waiting for the net go in the order they were queued; at the same time, by
  the sender's id. No priority by kind, a simplification for now: doctrine puts the most urgent first, and it can be
  added in the queue's order later.
- **Two starting at once wait 5 s.** When two or more senders queue a message on a free net at the same time, they
  first settle who speaks: the first of them in the queue's order goes on the air 5 s later than it otherwise would,
  and the rest follow it as usual. A message already on the air is not part of a collision: the others hear the net
  busy and wait. A net is free only when nothing is on the air and nothing waits: a message queued while another
  waits, settling or not, is behind it and never collides (Hugo, PR #128). "At the same time" was "in the same whole
  second": with today's callers, messages queued in one tick are always queued at the same moment, so the floor could
  not be tested and is dropped (developer, 2026-12-19). One sender's own messages do not collide with each other: it
  has no one to settle with, so it says them one after the other without the wait (Hugo, PR #128, 2026-12-29).
- **When a message goes on the air.** `RadioNetSystem` runs last in the tick (ADR 0013). A message queued between
  ticks goes on the air in the next tick; one queued by a system inside a tick (0024) goes on the air in that same
  tick, except a refusal or a lapse (0025), which this system queues itself and which goes on the air in the next tick. An order
  acted on at receipt takes effect one tick after it arrives, like any order through `Issue`.
- **A carrier can always speak,** under fire and suppressed too. Fire does not hold a message back.
- **A message cut short is lost.** If the sender falls or is put out of action while on the air, no one gets the
  message, the log shows the cut, and the net is free at once.
- **A waiting message whose sender falls is lost too** (developer, 2026-12-17, found in implementation): the radio is
  out of use, so it is logged as `TransmissionCut` with no `TransmissionStarted` before it, and the messages behind it
  move up. If the first of two colliding messages is lost during its 5 s wait, the wait is over: the collision was
  settled once, and the next one goes on the air at once, without the rest of the wait (developer, 2026-12-19). If
  the second is lost instead, the first still waits the full 5 s (Hugo, PR #128).
- **Received messages for 0024.** `MessagesReceivedBy` hands out a list that grows for the whole run and is in the
  state hash. Fine for task 1; 0024 needs a way to take messages off it once read (Hugo, PR #128).
- **What was received is state** (Hugo, PR #128, 2026-12-29). The state hash has the whole received message, its payload
  too, not only its id: 0024 and 0025 will act on it. A payload that is not an `Order` is hashed by its `ToString()`
  only, so 0024 must give its reports a hash of their own (`AddTo`) before it sends them.
- **An undefined kind of message throws at `TryTransmit`** (Hugo, PR #128, 2026-12-29). It is a fault in the caller, not
  a refusal, and it must not surface later in the tick where the message would go on the air.
- **Refusal texts name the unit without quotes** (`red1 carries no radio.`): the event log's JSON writer escapes `'`,
  which would make the log harder to read.
- **Everyone on the net hears every message,** as on a real net. A squad leader who hears another squad's enemy report
  gets that enemy into its belief as reported (source `Reported`), not only the platoon leader. This can change how
  squads act, so it has tests of its own (in 0024, where the report is made).

## Decisions for the spec (developer, 2026-12-17)
- **The net carries any payload.** It does not know what is said. In this version a payload is an `Order`; 0024 adds
  reports. The net decides only whether, when and to whom a message arrives: after its time on the air, lost, or
  not at all.
- **Sent through `Simulation.TryTransmit`,** like `TryIssue`: the sender, the kind of message and the payload. It
  returns the message's acceptance or a refusal with a reason. 0024 and 0025 call the same.
- **Arriving is not acting.** A received order does not take effect here; 0025 decides what an arriving order does.
- **Every radio has a net id.** A message is heard only on its own net. One platoon net now; squad and company nets
  can be added later without changing the format.
- **Criterion 7 is delivery only.** Every radio on the net receives every message. A heard enemy report entering a
  listener's belief belongs to 0024, where the report is made.

## Two tasks, two pull requests (developer, 2026-12-17)
- **Task 1, the net:** criteria 1–9 below. The radio always works within the net. 0024 can start after this.
- **Task 2, propagation and jamming:** a message can be lost on the way, to one listener and not another. Its own
  spec, after task 1.

### Task 2 decisions (developer, 2026-12-17)
- **One link budget for both weak signal and jamming.** Received power
  `P_RX = P_TX + G_TX + G_RX − L_path`. A listener misses a message when `P_RX` is below the receiver's sensitivity,
  or when a jammer's power at the listener drowns it (signal to jamming ratio below a threshold). Jamming needs the
  wanted signal's level anyway, so weak signal comes with it.
- **Path loss: the log-distance model plus knife-edge diffraction.** `PL(d) = PL(d0) + 10 n log10(d / d0)`, and the
  worst ridge of the map's height profile above the line between the antennas adds diffraction loss through the
  Fresnel parameter `v`. Formulas from the user's digest on radio coverage in Finnish forest terrain (FSPL,
  log-distance, Fresnel zone, knife-edge).
- **Forest depth later,** when better forest data exists (ITU-R P.833 then). The exponent `n` stands for the forest
  in the meantime **[PROPOSAL]**.
- **No random shadowing (`X_σ`) yet.** The same positions give the same result.
- **One number each** for transmit power and frequency: the mean of the radio's available range **[PROPOSAL]**.
  Antenna gains, antenna height, sensitivity and the jamming threshold are **[PROPOSAL]** too, until studied.
- **A jammer** is carried by an enemy unit in the scenario, with its own power, and jams one net. Whether a listener
  gets a message is decided when its time on the air ends, from the positions then.
- **Reach is worked out for each pair of radios.** A listener the sender does not reach can still get the message
  through a radio on the same net that both reach: that radio receives it, waits 5 s and sends it on, so it arrives
  `x + 5 + x` seconds after it started (`x` its time on the air). The relay uses the net like any message.

## Acceptance criteria (sketch, task 1)
1. A message from a fighter with a radio reaches every other radio on the net when its time on the air ends.
2. A fighter without a radio, or whose radio carrier is out of action, cannot send; the attempt is refused with a
   reason, so 0024 and 0025 can fall back (pm#113: a runner).
3. Two messages waiting at once go one after the other, first queued first, then by the sender's id; the second
   arrives one time on the air after the first. Messages from different senders queued on a free net at the same time
   wait 5 s before the first goes on the air; one sender's own messages do not wait. If the first sender falls during
   the wait, the next goes on the air at once. A message queued while another waits does not collide.
4. The time on the air follows the kind of message (doctrine values).
5. A message that is on the air when its sender falls is lost, and the net is free at once.
6. A carrier under fire or suppressed still sends.
7. Every radio on the net receives every message; a radio on another net does not. (A heard enemy report in a
   listener's belief: 0024.)
8. Log: a transmission's start, end and cut are events (ADR 0014, one golden line each). A replay shows who spoke
   and who waited.
9. Determinism: the queue and its order are in the state hash; the same scenario gives the same traffic.

## Task 2 values and rules (developer, 2026-12-17)
- **A radio set per radio.** `AddRadio` takes a radio set; more sets can be added later. The first and default set is
  a squad leader's UHF handheld **[PROPOSAL]**: 300–512 MHz, so 406 MHz; 2 W (33 dBm); antenna 0 dBi, 1.5 m above the
  ground; sensitivity −110 dBm; path loss exponent `n = 3.5` from `d0 = 1 m` (free-space loss at `d0`). On flat ground
  it reaches about 2–3 km, so terrain decides on a small map.
- **Knife-edge loss** from the worst ridge on the height profile between the antennas, sampled every 2 m **[PROPOSAL]**
  (the v0.1 cell size; a setting in the radio rules):
  `J(v) = 6.9 + 20 log10(√((v − 0.1)² + 1) + v − 0.1)` dB for `v > −0.78`, else 0 (ITU-R P.526).
- **A jammer** is a 50 W (47 dBm) transmitter carried by an enemy unit, jamming one net, with the same propagation
  model **[PROPOSAL]**. A listener gets a message only if the signal is at least as strong as the jamming there
  (`S/J ≥ 0 dB`). A jammer whose carrier is out of action is silent.
  - *Note:* this is a first model. Who jams, with what power and antenna, and the radios' anti-jamming (frequency
    hopping, spreading, which raise the threshold) are worth modelling better later.
- **The relay is the strongest link.** Of the radios on the net that got the message and reach the listener, the one
  whose weaker link (sender to relay, relay to listener) is strongest relays; at equal margins, by id. It queues the
  message 5 s after receiving it, like any message, and it reaches every radio on the net that missed it and that the
  relay reaches. One hop: a relayed message is not relayed again.
  - *Note:* this breaks the truth boundary. The relay is chosen from exact link margins that no one in the field
    knows. Radio operators do have a feel for who hears whom, so it stands for that until a belief model exists.

- **A ridge costs only what it adds to the ground** (Hugo, PR #130, 2026-12-30). The exponent `n` already stands for the
  ground along the straight line between the two antennas' ground points. So a profile point above that line costs
  `J(v) − J(v_ground)`, where `v_ground` is for the ground line at the same point, and the worst ridge is the point that
  costs most (a lower ridge near an antenna can outweigh a higher one in the middle). Flat or evenly sloping ground adds
  nothing, a small bump next to nothing: at 1000 m, 0.01 dB for 1 cm halfway and 17.6 dB for 30 m. For each point, `h`
  is its height above the line between the antennas, as in the formula.
- **A relay that falls before its relay is due drops it;** no other radio takes it over.
- **Several jammers on one net add up** (in watts) at the listener.

## Later, beyond this item (developer, 2026-12-19)
- **Relay chains.** In larger units, signal stations work in a chain on purpose and pass messages on over more than
  one leg. Task 2 allows one hop; a chain of relays belongs with the company net.
- **Equipment changes.** Signal equipment changes over time and between units (sets, frequencies, power, antennas,
  anti-jamming), and that changes the reach and jamming results. Keep the radio set a per-radio choice so new sets
  are data, not code.

## Acceptance criteria (sketch, task 2)
1. A listener within reach of the sender gets the message; one out of reach misses it, and the log says why
   (weak signal).
2. A ridge between sender and listener can cut a link that the same distance over flat ground keeps.
3. Reach is worked out for each listener: one can get a message that another misses.
4. A listener the sender does not reach gets the message through a relay, `x + 5 + x` seconds after it started (within
   a tick of the queue); the relay is the strongest link, at equal margins the lowest id; a relayed message is not
   relayed again.
5. A jammer on the net makes a listener miss a message where the jamming is stronger than the signal, and the log
   says why (jammed); a listener nearer the sender still gets it. A jammer on another net, or out of action, does not.
6. A radio set with more power reaches further.
7. Whether a listener gets a message is decided when its time on the air ends, from the positions then.
8. Log and determinism: a missed message is an event (one golden line); jammers are in the state hash; the same
   scenario gives the same traffic.

## Out of scope
- What is said: the reports (0024) and the orders (0025).
- In task 1: range, terrain and jamming (task 2). In this item: forest depth, random shadowing, moving a radio, radio
  silence, runners (pm#113), alternate frequencies.
- The company net and more than one platoon.
