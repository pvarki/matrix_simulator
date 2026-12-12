# 0022. Run metadata in the event log (`RunStarted`)

**Status:** implemented (PR #78, merged 2026-12-10); drafted 2026-12-08. From the simulator-vs-research handoff (step 3 of its plan) and the data requirements
research (a log should record how its run was set up, such as its parameters and seed). Small; no new ADR needed: a new
event type is allowed without a version bump by [ADR 0014](../adr/0014-event-log-compatibility.md), rule 2. The model
below was proposed for the test review and confirmed there. Independent of the belief work.

## Story
As a developer or tester looking at an odd replay, I can read from the log itself which run and which code produced
it, rerun exactly that, and tell a changed result after a rule change apart from a determinism bug. A seed
reproduces a run only on the same code, so the seed alone is not enough.

## What exists (on `main`, 2026-12-08)
- The event log is JSON Lines with `v` on every line (`EventLog.cs`, `SchemaVersion = 1`). Nothing in it says which
  seed, scenario, terrain or code produced it.
- `SimulationConfig(TickRateHz, Seed)` holds the seed and tick rate. Scenarios come from `scenarios/<name>/`
  (`scenario.json` and a `world/` folder of rasters); `./dev replay` writes logs to `replays/` (`ScenarioReplay.cs`).
  The Godot client and the tests build simulations in code.
- No terrain checksum exists, and the build does not record the git commit.

## Model
- **New event `RunStarted`**, type tag `RunStarted`, logged by `Simulation` when it is created, at time 0, so it is
  the first line of every log, whoever runs the simulation (headless runner, client, tests). Fields:

  | Field | Meaning | Comes from |
  |---|---|---|
  | `seed` | `SimulationConfig.Seed`, as a decimal string (for example `"7"`) | the simulation |
  | `tickRateHz` | `SimulationConfig.TickRateHz` | the simulation |
  | `terrain` | checksum of the loaded terrain (heights, classes, cliffs), hex | the simulation, from the raster it uses |
  | `scenario` | scenario id, for example `st1-ambush`, or a built-in demo's name such as `st1-combat`; empty if none is given | the caller |
  | `variant` | run variant, for example the leader's answer `Grant`; empty if none (the built-in demos) | the caller |
  | `engineVersion` | the build's version number, for example `1.0.0`; `unknown` if not known | the caller (from the build) |
  | `commit` | git commit, with `-dirty` if the code, scenarios or root build files had uncommitted changes; `unknown` if not known | the caller (from the build) |

- **The simulation never reads git or files for this.** The caller passes a
  `RunInfo(Scenario, Variant, Commit, EngineVersion)` in `SimulationConfig`; with none given, the defaults are empty
  and `unknown`. The build puts the version and the commit into the assembly's informational version
  (`<version>+<commit>`; MSBuild, from `git rev-parse` and `git status`), and `Twin.Headless` reads both from there.
- **Engine version:** the project has no numbered releases yet, so it reads the .NET default `1.0.0` for now. It is
  logged anyway, so that logs carry it from the start: once the team sets a version for its releases, the field
  shows it with no change to the log format.
- **Terrain checksum from the raster, not the files:** the same terrain gives the same checksum whether it was loaded
  from `world/` or built by a test, and it checks what the simulation actually used. A stable hash (for example
  FNV-1a 64 over the raster values in a fixed order); not `GetHashCode`.
- **Not in the state hash:** `RunInfo` and the `RunStarted` event do not change `ComputeStateHash()`. Seed and tick
  rate already shape the state.
- **Readers:** `EventReplay` and the client skip `RunStarted` when they rebuild the state. Logs without it (all logs
  recorded before this change) still read as today.
- `./dev replay` prints the run line when it replays a log.

## Acceptance criteria
1. The first event of every simulation's log is `RunStarted` at time 0, with the seed and tick rate of its config.
2. A scenario run with `./dev replay st1-ambush` writes `scenario: st1-ambush` and its variant.
3. Two simulations on the same terrain have the same `terrain` checksum; changing one height cell changes it.
4. Without `RunInfo`, `scenario` and `variant` are empty, and `engineVersion` and `commit` are `unknown`. The engine
   version and commit the caller gives, directly or through a scenario file, are logged, the version before the commit.
5. Two runs that differ only in `RunInfo` have identical state-hash sequences.
6. A log without `RunStarted` (an existing replay in `replays/`) still reads and replays as before.
7. The golden log gets a `RunStarted` line (ADR 0014 rule 5) and the type-coverage test passes.
8. The headless build records the commit; a build with uncommitted changes in `src/`, `scenarios/` or a root build
   file (`Directory.Build.props`, `Directory.Packages.props`, `global.json`) records it with `-dirty`. (Checked once by hand or in CI, not in a unit test: tests must not depend on the state of the
   working tree.)
9. The seed is written as a decimal string, so a reader without 64-bit integers (JavaScript, a web client) gets it
   exactly: the largest seed, 18446744073709551615, appears in the line as `"seed":"18446744073709551615"` and reads
   back as the same number. The golden log's `RunStarted` line and the line in `RunStartedEventLogTests` change from
   `"seed":7` to `"seed":"7"`; neither is on `main` yet, so no released log has the number form.

## Notes
- Format and golden log tests in `tests/Twin.Sim.Tests/Core` (`EventLogContractTests`); criteria 1, 3–5 as tests in
  `tests/Twin.Sim.Tests` or `tests/Twin.Scenarios.Tests`; criterion 2 by hand or in CI (there is no test project for `Twin.Headless`), or by a scenario test that passes the
  `RunInfo` the runner would build.
- Tests that count events or read the first event may shift by one line; few do today (`ScenarioRun.cs` counts events
  from a point, which is unaffected). Any existing test that changes is reviewed, not edited to pass.
- `replays/` logs recorded again after this change gain the line; old ones stay readable (criterion 6).

## Out of scope
- Showing run information in the Godot client.
- A database or index of runs (later).
- A checksum of the rules and the scenario (`CombatRules`, doctrine, `scenario.json`): a later ticket (decided
  2026-12-08, the scenario added 2026-12-09), once a stable hash of the config exists. Until then `-dirty` covers
  uncommitted scenario edits in this repository, but not scenario folders kept elsewhere.
- Where the map lies: the terrain checksum covers the grid and its values, not the map's ETRS origin, so the same
  grid placed elsewhere gives the same checksum. A scenario checksum would cover it.

## Open questions
- **Decided 2026-12-08:** a rules checksum is a later ticket.
- **Decided 2026-12-09:** the line carries an engine version next to the commit, so that logs carry a release
  version from the start, once the team numbers its releases. (On 2026-12-08 it was the commit alone.)
- **Decided 2026-12-08, golden log order:** `RunStarted` is always at time 0 in a real log, but the golden log gets its
  line at the end (t = 118), as ADR 0014 rule 5 asks: the golden log tests the format, not a realistic order.
- **Decided 2026-12-09, seed as a string (criterion 9):** a JSON number above 2^53 loses precision in JavaScript,
  and ADR 0015 proposes the event log as the data contract for any client, a web client included. Only the string
  form is read: no released log has a `RunStarted` line yet. Agreed with the reviewer of pull request #78, who reviews
  it with the golden log line.
- **Docs drift:** the ADR index lists 0014 as "Accepted, new-type rule open", but ADR 0014 rule 2 records the new-type
  rule as decided on 2026-11-22. Which is current?

## Done when
Definition of done in AGENTS.md is met, `docs/testing.md` or the replay docs say what `RunStarted` holds, and the
`./dev replay` help text mentions it.
