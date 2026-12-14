# 0018. Keyed random streams per entity and purpose

- Status: Accepted
- Date: 2026-12-08
- Amends [0005](0005-determinism.md): replaces its rule "All randomness comes from `Simulation.Random`", and the same
  statement in [0017](0017-behaviour-model-and-interrupt-priority.md) section 1

## Context
[ADR 0005](0005-determinism.md) makes all randomness come from one generator, `Simulation.Random`, and
[ADR 0017](0017-behaviour-model-and-interrupt-priority.md) records the same for the behaviour model. Runs are
deterministic, but every draw takes the next number of one shared sequence, so the value a draw gets depends on every
draw made before it in the run, by any agent, in any system.

Today only the hit roll draws (`FireSystem`, through `HitModel.Roll`). The truth and belief work
([ADR 0019](0019-agents-decide-on-belief.md)) adds draws for position error and report error, and later work may add
more. With one shared sequence:
- adding one agent, or one draw anywhere, changes the outcome of unrelated events elsewhere on the map;
- scenario tests whose expected outcome depends on the seed break when unrelated code starts or stops drawing;
- comparing two variants of a scenario over the same seeds mixes the effect of the change with reshuffled luck, so a
  study needs more runs to see a difference;
- results depend on the order the systems run in, which makes reordering systems, or a later deterministic parallel
  design, harder.

## Decision
- Randomness comes from **streams keyed by entity and purpose**: `Simulation.RandomFor(entityId, RandomPurpose)`. An
  entity is an agent (a unit), keyed by its id. `RandomPurpose` is an enum with one member per
  kind of draw (`Fire`, `FiredUponError`, `ReportError`, ...). Its numeric values are never renumbered.
- A stream's seed is derived from `SimulationConfig.Seed` and the key with a **stable** 64-bit hash: for example FNV-1a
  over the UTF-8 id, mixed with the purpose and the run seed through SplitMix64. `string.GetHashCode` is not allowed;
  it differs between processes.
- Each stream is a `DeterministicRandom` (SplitMix64), as in ADR 0005. A stream is created on first use and held in an
  ordered collection or on its entity, so lookup is cheap and iteration order stays deterministic.
- **Only units have streams** (decision 2026-12-12, from the review of #76). A group's decision (a squad, later a
  platoon) draws from its leader's stream, with a purpose of its own so the leader's other draws do not shift it. When
  the leader changes, the draws come from the new leader's stream; the run stays deterministic. Group ids are never
  keys, so they cannot share a stream with a unit of the same id. If a group ever needs a stream of its own, its key
  gets a prefix then (for example `squad:`), which changes no unit's results.
- A draw that belongs to no entity uses the world stream, `RandomFor(RandomPurpose.World)`: keyed by purpose alone,
  so no unit id can clash with it.
- `Simulation.Random` is removed, so new code cannot draw from a shared sequence by mistake. The architecture tests
  check that nothing in `src/Twin.Sim` draws other than through `RandomFor`.
- `Simulation.ComputeStateHash()` includes the state of every stream.

ADR 0005 otherwise stays in force.

## Alternatives considered
- **Keep one shared generator.** Simplest, but it has every problem in Context, and they grow with each new draw.
- **One stream per system** (fire, perception, ...). Separates the systems from each other, but an added agent still
  shifts every other agent's draws within a system.
- **Stateless counter-based draws** (a hash of seed, entity, purpose, tick and draw number). More robust still: a draw
  no longer depends on how often its entity drew before. Harder to use correctly and not needed yet; it can replace the
  stream implementation later without changing the callers of `RandomFor`.

## Consequences
- **All seeded results change once.** Every result that depends on a hit roll changes: the seed-dependent tests (for
  example `EngagementOnSt1Tests`, `SuppressionTests`, `CombatDeterminismTests`) and the outcome of demos such as `./dev
  replay st1-combat`, whose log is regenerated, not committed. A test whose expected outcome changes is reviewed by a
  person, not edited to pass (golden rule 5). The change is cheapest now, while only one system draws. Open pull
  requests that change seed-dependent tests land before it, or are rebased onto it and their expected values reviewed
  again.
- Adding agents, draws or purposes no longer changes unrelated outcomes. Seeded tests are more stable, and variants of a
  scenario share their luck where nothing changed.
- Random values no longer depend on the system order, which keeps a deterministic parallel design possible.
- The cost is negligible: a stream held on its entity is a field read, and one SplitMix64 draw costs about a
  nanosecond, far less than one line-of-sight check.
- Authors must choose the right key. A draw keyed to the wrong entity or purpose silently couples behaviours again, so
  review checks the key of every new draw.
- A later decision layer, such as a planner (ADR 0017, Alternatives), needs no random draws. If it ever does, it gets a
  purpose of its own, so plans never shift combat or perception draws.
