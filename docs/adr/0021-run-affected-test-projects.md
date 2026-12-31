# 0021. `./dev test` runs the test projects a change affects; CI runs everything

- Status: Accepted
- Date: 2026-12-26

## Context
`./dev test` and the Stop hook ran all 1,784 tests for every change (#138), though most changes touch one area.

## Decision
`./dev test` runs only the core test projects the change since the merge base with `origin/main` reaches (commits,
edits, untracked files; a moved file counts at both paths). A file selects its project and every test project that
references it, directly or not. `docs/`, `.claude/`, `.github/`, `docker/`, `prep/`, `tools/` and `*.md` outside
`src/`, `tests/` and `scenarios/` select nothing. A `.csproj`, any other path outside the project folders, or a git
failure runs everything, as do `--all` and any option such as `--filter`. CI runs everything.
No test traits or coverage selection for now.

## Alternatives considered
| Option | Risk of skipping a test | `./dev test` (133 s before) |
|---|---|---|
| **By project** (chosen) | low | 4 s for Sim tests only, 123 s for Scenarios only, unchanged for `src/Twin.Sim` |
| A `Slow` trait | high: skips the squad tests | 24 s |
| Traits by layer / coverage / do nothing | low / medium / none | no gain / not measured / 133 s |

## Consequences
- Changes that run everything (`src/Twin.Sim`, a `.csproj`, `scenarios/`, build files: 42% of code commits) gain
  nothing; revisit if that gets too slow.
- The Stop hook (#137) uses the same rule through `./dev affected`, on the paths changed since its last green stop,
  so a rebase during its session does not make it select fewer projects.
- A killed run may leave a small temp `.slnf`.
