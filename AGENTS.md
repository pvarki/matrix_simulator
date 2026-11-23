# AGENTS.md

Instructions for everyone who changes this repository: people and AI coding agents alike.
Keep this file short and concrete. The reasoning behind each rule lives in `docs/adr/`.

## What this is

A digital twin of a military operating environment. A deterministic simulation (`src/Twin.Sim`)
models terrain and agents (units); a Godot client (`src/Twin.Client`) shows it as a top-down 2D map.
The world model is 2.5D: one ground height per map position (ADR 0004).

## Commands

| Task | Command |
|---|---|
| First-time setup | `./dev setup` (Windows: `dev setup`) |
| Fast tests (run constantly) | `./dev test` — filter: `./dev test --filter MoveTo` |
| Everything CI checks | `./dev check` |
| Format code | `./dev format` |
| Show TDD phase | `./dev phase` |
| Headless demo | `./dev run -- --seconds 60` |
| Check commits for unapproved test edits (CI runs it) | `./dev test-edits` |
| Acceptance tests on real map data only | `./dev smoke` |
| Mutation test the simulation code you changed (slow, ≥8 min) | `./dev mutate` — all of Twin.Sim: `./dev mutate --full` |
| Run a scenario and replay its event log | `./dev replay st1 --answer Grant --every 60` |
| Watch that replay on the map in Godot | `./dev replay st1 --godot` |
| Watch a fire fight (built-in demo) | `./dev replay st1-combat --godot` |
| Watch a squad run into an ambush (scenario file) | `./dev replay st1-ambush --godot` |
| Watch a squad patrol: file, then wedge, then an ambush (built-in demo) | `./dev replay st1-patrol --godot` |
| The same patrol ambushed from a rise 125 m off (built-in demo) | `./dev replay st1-hill --godot` |
| Core tests in Docker, timed | `./dev docker-test` |
| Map preprocessing toolbox (GDAL) | `./dev prep <command>` (see `prep/README.md`) |

## Golden rules

1. **Tests first.** Every behaviour change starts with a failing test. See "Workflow" below.
2. **The simulation knows nothing about Godot.** No engine, UI or rendering code in `src/Twin.Sim`.
   Game rules never go in `src/Twin.Client`. (ADR 0002, enforced by `tests/Twin.Architecture.Tests`)
3. **The simulation is deterministic.** No `DateTime.Now`, `Stopwatch`, `System.Random`, `Guid.NewGuid`,
   threads, `Dictionary`/`HashSet` iteration. Use `Simulation.TimeSeconds`, the keyed random streams of ADR 0018 (`Simulation.RandomFor`),
   `SortedDictionary`/`List`. (ADR 0005, enforced by architecture and determinism tests)
4. **Coordinates:** meters; X east, Y north, Z up. Conversion to Godot happens only in
   `src/Twin.Client/CoordinateMapper.cs`. (ADR 0003)
5. **Never weaken a test to make it pass.** If a test looks wrong, stop and say why.

## Workflow (test-driven, in two phases)

The TDD phase is set by a human with `./dev phase spec|implement`. Hooks enforce it for Claude Code.

1. **Spec phase** (`./dev phase spec`): turn the ticket's acceptance criteria into scenario tests.
   `src/` is locked. Run `./dev test` and confirm the new tests fail *for the expected reason*.
2. **Human review:** a person reads the tests and agrees they describe the right behaviour.
   This is the most important step: the tests are the specification.
3. **Implement phase** (`./dev phase implement`): make the tests pass with the simplest code in `src/`.
   Existing test files are locked; new test files (e.g. for edge cases you discover) are allowed.
   Changing an existing test outside a `test:` commit, or `src/` inside one, needs a
   `Test-change-approved-by: <name>` line in the commit message; CI checks it.
4. **Refactor** with tests green. Run `./dev check`.
5. **Pull request:** small, linked to its ticket, CI green, one human review.

## Writing tests

- Behaviour of agents: `tests/Twin.Scenarios.Tests`, written with the scenario kit (`tests/Twin.Testing`).
  Reference example: `tests/Twin.Scenarios.Tests/Movement/MoveToTests.cs`. Guide: `docs/testing.md`.
- Pure logic (terrain, math, random): `tests/Twin.Sim.Tests`.
- One behaviour per test. Name it as a sentence: `Unit_reaches_destination_and_becomes_idle`.
- Arrange with `Scenario.Create()...Build()`, act with `Order(...)`/`Step()`/`RunFor()`/`RunUntil()`,
  assert with `sim.Unit("id").Should()...`.
- Never loop on real time. Use `RunUntil(condition, timeout)`, which fails with a diagnostic instead of hanging.
- Missing vocabulary (a new assertion, terrain shape, builder option)? Add it to `tests/Twin.Testing`
  in the spec phase, with a doc comment, instead of writing ad-hoc helpers inside a test.

AGENTS.md and the paths in `.claude/human-only` are human-only: agents propose edits in the PR description.

## Code conventions

- C# latest, nullable on, warnings are errors everywhere (the Godot client too). Analyzers at
  `10.0-recommended` (ADR 0006). File-scoped namespaces.
- Public simulation types get XML doc comments.
- New simulation behaviour goes in an `ISimSystem` (`src/Twin.Sim/Systems`). Orders are immutable
  records in `src/Twin.Sim/Orders`, validated in `Simulation.Issue`.
- NuGet versions live only in `Directory.Packages.props`, .NET tool versions only in `.config/dotnet-tools.json`.
  Adding or upgrading either is its own PR, for NuGet together with the regenerated `packages.lock.json` files.

## Shared team knowledge (`matrix-docs`)

The team's shared knowledge lives in its own repository, `pvarki/matrix-docs` (not public yet): decisions,
research, glossary, open questions and agent skills for all Project Matrix projects. It is not part of this
repository and is not this repository's AI harness (hooks, TDD phase). Each person uses their own clone. (ADR 0012)

- Setup, once per machine: clone `matrix-docs` (e.g. next to this repository) and set `MATRIX_DOCS` to its
  path. Install its `matrix` plugin at user scope as its README describes. Keep the clone on `main`.
- Read it with the `matrix-context` skill before designing something new, or when a question is not
  answered by this repository's own docs. Record new findings with `matrix-capture` if the human agrees.
- This file and `docs/adr/` win over `matrix-docs` where they disagree. Say so if you notice a conflict.
- It is optional: nothing in the build, tests, hooks or CI depends on it. No clone and no access? Carry on
  without it and say so; never guess its contents.
- While `matrix-docs` is private, do not copy its content into this public repository. Findings you add
  to it follow the data rules of ADR 0008.

## Definition of done

- [ ] Acceptance criteria are covered by tests that a human reviewed before implementation
- [ ] CI is green
- [ ] No architecture rule needed an exception (or an ADR explains it)
- [ ] Docs updated if behaviour, commands or conventions changed

## Data and AI use

Do not paste classified, personal or customer data into prompts, tests or fixtures. Use synthetic terrain
and invented units. See ADR 0008 for what may be sent to cloud AI services.

## When unsure

Ask the human rather than guessing, especially about intended behaviour. A short question is cheaper
than a wrong implementation backed by a wrong test.
