# Development workflow

This is the agreed way of working. It applies equally to code written by people and by AI agents.
Rules and commands are summarised in [AGENTS.md](../AGENTS.md); this document explains the process.

## Why test-driven, and why two phases

Working with LLMs makes writing code cheap and checking it expensive. A test written *before* the code,
and reviewed by a person, is the cheapest reliable check: it states what "done" means in a form a
machine can verify. It also gives an agent a clear, objective target and a fast feedback loop.

The known failure mode is an agent that "makes the tests pass" by changing the tests. So the work is split
into two phases, and a human gate sits between them:

```
ticket ──> SPEC phase ──> human reviews tests ──> IMPLEMENT phase ──> refactor ──> PR + CI + review ──> merge
           (tests only,     (the tests are         (src/ only, existing
            src/ locked)     the specification)     tests locked)
```

The phase is a local setting (`./dev phase spec|implement`), set only by a person. In Claude Code, hooks
enforce it; with other tools it is a convention. In every case CI and code review are the final gate.

With no phase set, the phase is `spec`. `./dev phase spec|implement` also records the current commit as the
baseline the stop hook checks against, so commit changes under `src/` and `tests/` first; it refuses
otherwise. Do not stash them: changes popped back after the switch count as the agent's work, and the stop
blocks. Running it again with the same phase re-records the baseline, for example after a merge.

## Step by step

1. **Pick a ticket** with clear acceptance criteria. If criteria are vague, clarify them first.
   Create a branch named after the ticket (see *Commit and branch conventions*).
2. **Spec:** `./dev phase spec`. Write scenario tests, one per criterion (by hand or with an agent using
   the `tdd-feature` skill). Run `./dev test`; each new test must fail for the expected reason.
   - A test that uses a new type (for example a new order) does not compile, because `src/` is locked.
     This is an accepted reason to fail in the spec phase.
3. **Review the tests.** Read them as a specification, not as code: does each test describe the behaviour
   the ticket asks for? Are tolerances and timeouts sensible? Are invalid inputs covered? Commit the tests
   on their own (`test: ...`) so the review history shows them separately.
4. **Implement:** `./dev phase implement`. Make the tests pass with the simplest change in `src/`.
   - If a new type caused a compile error, first add the type with no behaviour. Run `./dev test`.
     Make sure that the tests now fail on an assertion.
   - If the tests pass before you add behaviour, do a mutation check: break the code that makes them pass,
     run the tests, record which tests fail, then restore the code. A test that never fails does not
     show that it can catch an error. Or run `./dev mutate` and read the survivors.
   - An implementation commit does not touch existing tests. If a person agrees that an existing test must
     change, the commit that changes it carries a `Test-change-approved-by: <name>` line (see below).
5. **Refactor** while green, then `./dev check`.
6. **Pull request:** small and focused, linked to the ticket, template filled in. CI must be green and one
   person must approve. Reviewers look at tests first, then implementation.
   `.github/CODEOWNERS` asks the team @pvarki/aalto-sw-26 to review tests, the harness and the build files, so any
   member can approve. "Require review from Code Owners" stays off for now.

## Using AI coding agents

- Claude Code is our primary harness (ADR 0008). It reads `CLAUDE.md`, which imports `AGENTS.md`, and
  runs the hooks in `.claude/settings.json`. Other tools that read `AGENTS.md` work too, without hooks.
- Shared skills, best practices, research and cross-project design live in the team's shared repository,
  `pvarki/matrix-docs` (ADR 0012). Each person keeps their own clone and installs its `matrix` plugin at user
  scope (setup in `AGENTS.md`). The `matrix-context` skill pulls the clone when it reads it. This
  repository's own rules win where the two disagree.
- The person who opens a pull request owns every line in it, however it was written.
- Keep agent sessions scoped to one ticket. Start a new session for a new ticket.
- If an agent is stuck (the stop hook gives up after three red attempts), take over: the problem is
  usually an unclear test or a missing concept, not a missing line of code.
- The paths in `.claude/human-only` (the harness, build, solution and CI files) are changed only by people;
  agents propose such edits in the PR description. At stop, the hook checks everything changed since the
  baseline, committed or not, so a commit does not hide a locked change. Paths that were already uncommitted
  when the baseline was recorded (your own edits, Godot editor files) are left out while their content stays the
  same. The hook reads `.claude/human-only` as it was at the baseline.
- Data rules: synthetic data only in prompts, tests and fixtures (ADR 0008).

## Commit and branch conventions

- Branches: `feature/…`, `fix/…`, `chore/…`; an agent tool's own prefix (e.g. `claude/…`) is fine if the name
  carries the ticket id. Main is protected: merge via pull request only.
- Commit messages: `type: summary` with types `feat`, `fix`, `test`, `refactor`, `docs`, `chore`.
- One package upgrade per pull request.
- A commit whose subject does not start with `test:` must not modify or delete existing files under `tests/`
  (new test files are fine), and a `test:` commit must not change files under `src/`, unless its message has a
  line `Test-change-approved-by: <name>` naming the person who approved the change. A placeholder such as
  `PENDING` is not a name. The line may sit anywhere in the message, for example after the ticket reference:

  ```
  feat: suppression slows command

  The drill test waited 2 s too little once suppression delays orders; agreed in review.

  Refs pvarki/markdown-projectmatrix-pm#70
  Test-change-approved-by: Jane Doe
  ```

  CI checks every commit of a pull request (`test-edits` job); run the same check locally with
  `./dev test-edits` (base defaults to `origin/main`). Anyone can type the line: its value is that test changes
  are named and visible in history. Human review stays the real gate.

## Changing the rules

Rules change through a pull request that updates `AGENTS.md` and adds or amends an ADR. Anyone can propose;
the team agrees in review. This keeps the harness, the docs and actual practice in sync.
