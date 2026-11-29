# 0005. Deterministic simulation

- Status: Accepted
- Date: 2026-11-07
- Amended: 2026-12-08: randomness moves to streams keyed by entity and purpose, from backlog 0015 R1 on
  ([0018](0018-keyed-random-streams.md))

## Context
TDD needs reproducible results: a test that sometimes fails is worthless. Replays, debugging and any future
lockstep multiplayer need the same.

## Decision
- Time advances only through `Simulation.Step()`, a fixed tick (default 20 Hz) independent of frame rate. Scenario
  files and the spec tests use 2 Hz (spec v0.1 dt = 0.5 s). A timer resolves to the first tick at or after it is due.
- Orders are validated when issued and applied at the start of the next tick, in issue order.
- All randomness comes from `Simulation.Random` (SplitMix64, seeded from `SimulationConfig.Seed`); from backlog 0015
  R1 on, from streams keyed by entity and purpose instead ([0018](0018-keyed-random-streams.md)).
  `System.Random` is banned because its algorithm may change between .NET versions.
- Units are iterated in id order. No wall-clock time, threads, or unordered collections in the simulation.
- `Simulation.ComputeStateHash()` fingerprints the full state; the determinism tests compare runs tick by tick.
- Banned APIs are listed in `src/Twin.Sim/BannedSymbols.txt` and fail the build with RS0030
  (`Microsoft.CodeAnalysis.BannedApiAnalyzers`, Twin.Sim only). Unordered collections are banned as types, because
  enumeration alone cannot be banned (`foreach` and LINQ go through interfaces). `HashCode` and `object.GetHashCode`
  are banned too, so a hand-written `GetHashCode` override cannot use them: use a `record` or `record struct`
  instead. An exception, such as a lookup-only cache, is a small class with a class-level
  `[SuppressMessage("ApiDesign", "RS0030:Do not use banned APIs", Justification = "...")]` that says why it is never
  enumerated. The suppression turns off every ban in that class, so keep such classes small; in a large class, put it
  on the members that use the banned API instead. It is the only marker an exception to these bans needs: the regex
  source scan is gone, and `// determinism-ok` now matters only to the ADR 0018 stream checks in
  `RandomStreamBoundaryTests`.

## Open question
Floating-point results are reproducible on one platform and runtime, but not guaranteed across CPUs and
operating systems. That matters only for lockstep multiplayer. Decide fixed-point vs server-authoritative
before starting networking.

## Consequences
Every bug is reproducible from seed plus orders. Systems must be written as single-threaded, ordered code;
parallelism later needs a deliberate, deterministic design.
