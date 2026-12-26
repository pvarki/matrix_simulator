# 0021. `./dev test` runs the test projects a change affects; CI runs everything

- Status: Proposed
- Date: 2026-12-26

## Context
`./dev test` and the agent Stop hook ran all of `Twin.Core.slnf`: 1,784 test cases in four projects (issue #138).
Most changes touch one area, so much of that time is wasted, locally and for agents. We want to run only the affected
tests, but only if the complexity pays off now.

Measured on this repository on 2026-12-26 (Apple M5 Max, 18 cores, .NET 10, Debug, an up-to-date build). Other agents
ran test suites on the same Mac the whole time, with load averages from 7 to 130, so each time is a median of three or
four interleaved runs, with the range in brackets. The same run took twice as long at load 50 as at load 10.

| What runs | Test cases | Wall time |
|---|---|---|
| all four projects in parallel (`./dev test` before this ADR) | 1,784 | 133 s (99–215) |
| `Twin.Scenarios.Tests` | 1,023 | 123 s (103–168) |
| `Twin.Acceptance.Tests` | 42 | 23 s (22–23) |
| `Twin.Sim.Tests` | 691 | 4 s (3–6) |
| `Twin.Architecture.Tests` | 28 | 1 s |
| all four projects without the 344 slowest test methods (a stand-in for a `Slow` trait) | 1,408 | 24 s (24–50) |

What decides the time:
- **Scenarios is the long pole.** 344 test methods take 1 s or more; together they are 96% of the summed test time.
  The median test takes 105 ms in Scenarios, 850 ms in Acceptance and 1 ms in Sim. The slowest single test took 96 s
  under load, and a project cannot finish before its slowest test.
- **The projects run in parallel**, so a run takes about as long as its slowest project. Running Scenarios alone takes
  nearly as long as running everything; only a run without Scenarios is much faster.
- **Every test project references `Twin.Sim`**, so a change under `src/Twin.Sim` reaches all four.

Which projects a path mapping would have selected for the last 300 commits on main (182 of them change code or tests):

| The commit changes | Commits | Selected |
|---|---|---|
| `src/Twin.Sim`, a `.csproj`, `scenarios/` or a build file | 76 (42%) | all four projects |
| `Twin.Testing`, or tests in more than one project | 28 (15%) | two or three, almost always with Scenarios |
| tests of Scenarios only | 33 (18%) | Scenarios |
| tests of Sim, Acceptance or Architecture only, or `Twin.Headless` | 45 (25%) | one project other than Scenarios |
| docs, tools, harness or the Godot client only (not counted above) | 118 | none |

## Decision
1. **`./dev test` runs the core test projects the change affects** (prototype in `tools/dev.cs`). The change is
   everything since the merge base with `origin/main`: commits, uncommitted edits and untracked files. A moved file
   counts at its old and its new path, so the project it left is selected too. A file in a project's folder selects
   every core test project that is that project or references it, directly or through others. The references come
   from the `.csproj` files, so a new project needs no upkeep. `docs/`, `.claude/`, `.github/`, `docker/`, `prep/`,
   `tools/` and `*.md` outside `src/`, `tests/` and `scenarios/` select nothing; no test reads them. A `*.md` inside
   those folders counts like any other file there: a test checks that `scenarios/st1/README.md` exists. Any `.csproj`,
   any other file outside the project folders (`scenarios/`, `Directory.*.props`, `global.json`, `Twin.Core.slnf`) and a
   git failure run every project. It prints what it selected and why.
2. **`./dev test --all` runs every project**, and so does `./dev test` with any option such as `--filter MoveTo`, so a
   filter never misses a test in a skipped project. **CI runs everything**, unchanged.
3. **No test traits for now.** The projects already separate fast unit tests (`Twin.Sim.Tests`,
   `Twin.Architecture.Tests`) from simulation runs (`Twin.Scenarios.Tests`) and real maps (`Twin.Acceptance.Tests`,
   alone with `./dev smoke`). Traits by layer would repeat that split, and a `Slow` trait would skip the tests that
   matter most (below).
4. **No per-test coverage selection for now.** Revisit when a trigger under Consequences fires.

| Option | Setup | Upkeep | Risk of skipping a test that should run | Time saved on a typical change |
|---|---|---|---|---|
| **By project** (chosen) | about 100 lines in `tools/dev.cs`, done | none for new projects; the six "no test reads this" folders must stay so | low: a test would have to read, by path, a file in one of those six folders or in another project's folder that it does not reference; CI still runs it | 133 s → 4 s (23 s for Acceptance) for a change that selects one project other than Scenarios (25% of code commits); 133 s → 123 s for a Scenarios change; nothing for a `src/Twin.Sim` change (42%), which pays 0.25 s for the selection |
| **By category: traits by layer** (`Unit`, `Scenario`, `Acceptance`) | a trait on every test class (a `test:` commit) | each new class needs the right trait | low | nothing beyond the project split: the layers are the projects |
| **By category: a `Slow` trait**, skipped by default | tag 344 methods in 100 classes (a `test:` commit) | tag each new slow test; durations drift as the simulation changes | high: the slow tests are the squad behaviour tests that a `src/Twin.Sim` change is most likely to break, and the implement phase and the Stop hook would stop running them | 133 s → 24 s for every change, `src/Twin.Sim` included, by skipping 376 test cases |
| **By coverage** (TestDetta, testtrace, the experimental `dotnet test --affected-tests` of .NET 11) | a third-party tool (its own PR under ADR 0006) or a preview SDK; coverage maps recorded on main | refresh the maps; the tools are from 2026 | medium: tests that read source text (architecture), data files (`scenarios/`) or whole logs (determinism, golden logs) need fallbacks the tool must get right | not measured: it needs the tool installed on a shared Mac. On a `src/Twin.Sim` change it skips only the tests that do not run the changed code; the squad tests run the whole tick loop, so a change to a core system still reaches most of the slow ones |
| **Do nothing**, make the slowest tests faster | none | none | none | nothing now; a faster slow test speeds up every run, CI included |

## Alternatives considered
See the table. Selection by project costs nothing to keep and cannot hide a test behind a forgotten tag. It cuts a
run from about two minutes to seconds for a quarter of code commits, mostly spec-phase `test:` commits. It saves
nothing for `src/Twin.Sim` changes. Only a `Slow` trait or coverage would, and today the first skips the tests most
worth running and the second depends on young tools we have not measured.

## Consequences
- **`./dev test` on a clean branch or a docs-only change runs nothing** and says so; `./dev test --all` runs everything.
- **The Stop hook can use the same rule** (issue #137, `.claude/hooks/verify.cs`). It already knows the changed paths
  since its baseline. The simplest use is to call `./dev test`. Its merge base is usually at or before the hook's
  baseline, so it usually selects the same projects or more. It can select fewer in two cases: the branch was rebased
  onto or merged with a newer main during the session, which moves the merge base past the baseline; or a file the
  branch changed before the session is changed back to main's version during it. Using the hook's own baseline avoids
  both, but needs the rule copied into the hook. File-based apps cannot share code, so both copies would then carry a
  "same rule in" comment, as the TDD phase rule does. Either way CI still runs everything.
- **A killed `./dev test` leaves a temporary solution filter** of about 300 bytes in the temp folder when it ran several
  projects. Ctrl-C does not: it waits for `dotnet test` to stop, then deletes the filter.
- **A timed test fails under load.** SM10 (`St1AmbushTests`) went over its 17 s budget in 4 of 9 full runs on this busy
  Mac (19.6 to 22.4 s). Selection runs it less often but does not fix it.
- **Revisit coverage selection or a slow tier** when `./dev test` on a `src/Twin.Sim` change takes more than 2 minutes
  on a quiet machine, or when `dotnet test --affected-tests` leaves preview in a .NET release we use.
- **Speeding up the slowest Scenarios tests deserves its own issue**: the ten slowest took 33 to 96 s each under load
  and bound every run, CI included.
