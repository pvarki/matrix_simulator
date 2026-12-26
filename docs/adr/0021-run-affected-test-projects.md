# 0021. `./dev test` runs the test projects a change affects; CI runs everything

- Status: Accepted
- Date: 2026-12-26

## Context
`./dev test` and the agent Stop hook ran all 1,784 tests in `Twin.Core.slnf` for every change (issue #138), though most
changes touch one area.

## Decision
`./dev test` runs only the core test projects the change reaches. `./dev test --all`, or any option such as
`--filter`, runs every project. CI runs everything. No test traits and no per-test coverage selection for now.

Which projects run:
- The change is everything since the merge base with `origin/main`: commits, uncommitted edits and untracked files. A
  moved file counts at both its old and new path.
- A file in a project's folder selects every core test project that is that project or references it, directly or
  through others, as read from the `.csproj` files.
- `docs/`, `.claude/`, `.github/`, `docker/`, `prep/`, `tools/`, and `*.md` outside `src/`, `tests/` and `scenarios/`
  select nothing.
- Any `.csproj`, any other file outside the project folders (`scenarios/`, `Directory.*.props`, `global.json`, ...) and
  a git failure run every project.

## Alternatives considered
Measured on this repository on a shared Mac (medians of three or four runs; `./dev test` took 133 s before):

| Option | Upkeep | Risk of skipping a test that should run | `./dev test` after |
|---|---|---|---|
| **By project** (chosen) | none | low | 4 s for a `Twin.Sim.Tests` change, 23 s for Acceptance, 123 s for Scenarios, unchanged for `src/Twin.Sim` (42% of code commits) |
| Traits by layer | a trait on every test class | low | no better than by project: the projects are the layers |
| A `Slow` trait, skipped by default | tag 344 slow methods and every new one | high: it skips the squad behaviour tests a simulation change most often breaks | 24 s for every change |
| Per-test coverage (third-party tools, .NET 11 preview) | a new tool and coverage maps | medium | not measured |
| Do nothing | none | none | 133 s |

## Consequences
- A docs-only change runs no tests; `./dev test` says what it selected and why.
- Selection saves nothing on `src/Twin.Sim` changes, because every test project references `Twin.Sim` and
  `Twin.Scenarios.Tests` takes nearly as long as the whole suite. Revisit a slow tier or coverage selection if that
  becomes the bottleneck.
- The Stop hook can use the same selection. A rebase during the session, or a branch change reverted during it, can
  make it select fewer projects than the hook's baseline would; CI still runs everything.
- A killed `./dev test` that ran several projects leaves a small temporary solution filter in the temp folder.
